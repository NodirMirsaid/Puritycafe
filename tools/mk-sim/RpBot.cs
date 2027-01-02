using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Events;
using MK.Sim.Roleplay;

namespace MK.Tools.Sim;

/// <summary>How the bot chooses among the open options of a «Весть» (18 §14.9).</summary>
internal enum RpBotMode
{
    /// <summary>The first open option (plain --autoplay).</summary>
    First,

    /// <summary>Always «в нраве» when there is such an option.</summary>
    InTrait,

    /// <summary>Always «против нрава» when there is such an option.</summary>
    Against,

    /// <summary>«В нраве» with 60 %, else against (Rng).</summary>
    Mixed,

    /// <summary>The <c>as_history</c> option when there is one.</summary>
    History,

    /// <summary>A random open option (Rng).</summary>
    Random,
}

/// <summary>
/// The role-play side of the bot (18 §14.9): option choice by mode, the vow on offer, one personal action every three months.
/// Acts only through commands; its randomness is <c>Rng(seed, RPBOT, day, instance)</c>, so a run replays from the journal.
/// </summary>
internal static class RpBot
{
    private const ulong Stream = 0x5250424F_54000000UL; // "RPBOT"

    public static RpBotMode Parse(string s) => s switch
    {
        "in_trait" => RpBotMode.InTrait,
        "against" => RpBotMode.Against,
        "mixed" => RpBotMode.Mixed,
        "history" => RpBotMode.History,
        "random" => RpBotMode.Random,
        "first" => RpBotMode.First,
        _ => throw new System.FormatException("--rp-bot must be in_trait, against, mixed, history, random or first"),
    };

    /// <summary>The option the bot picks for an open «Весть» (always an open one).</summary>
    public static int Choose(World w, CharacterId p, EventInstance e, RpBotMode mode)
    {
        EventDef? d = w.EventCatalog.Find(e.Def);
        if (d == null || d.Options.Count == 0)
        {
            return 0;
        }

        var open = new List<int>();
        for (int i = 0; i < d.Options.Count; i++)
        {
            if (!w.RoleplayEnabled || ActCost.IsOpen(w, p, d.Options[i]))
            {
                open.Add(i);
            }
        }

        if (open.Count == 0)
        {
            return 0;
        }

        Rng rng = Rng.For(w.Seed, Stream, (ulong)w.Date.Days, (ulong)e.Id);
        if (!w.RoleplayEnabled || mode == RpBotMode.First)
        {
            return open[0];
        }

        bool wantIn = mode == RpBotMode.InTrait || (mode == RpBotMode.Mixed && rng.NextInt(100) < 60);
        switch (mode)
        {
            case RpBotMode.History:
                foreach (int i in open)
                {
                    if (d.Options[i].AsHistory)
                    {
                        return i;
                    }
                }

                return open[0];
            case RpBotMode.Random:
                return open[rng.NextInt(open.Count)];
            default:
                foreach (int i in open)
                {
                    CostResult c = ActCost.ForOption(w, p, d, i);
                    if (wantIn ? c.InCount > 0 && c.AgainstCount == 0 : c.AgainstCount > 0)
                    {
                        return i;
                    }
                }

                return open[0];
        }
    }

    /// <summary>Commands of the day: the vow when offered, a personal action on the 1st of every third month.</summary>
    public static void Daily(Simulation sim, CharacterId p, RpBotMode mode, ref int vows, ref int actions)
    {
        World w = sim.World;
        if (!w.RoleplayEnabled)
        {
            return;
        }

        VowRow? vr = w.Roleplay.VowOf(p);
        if (!w.Roleplay.Reign.VowChosen && (vr == null || vr.State != VowState.Active) && w.Date.Day == 2)
        {
            List<(VowDef Vow, bool Chronicle)> offer = VowSystem.Offer(w, p);
            if (offer.Count > 0 && VowSystem.CanTake(w, p, offer[0].Vow, false) == null)
            {
                sim.Submit(new ChooseVowCommand(p, "vow." + offer[0].Vow.Id));
                vows++;
            }
        }

        if (w.Date.Day != 1 || w.Date.Month % 3 != 1)
        {
            return;
        }

        InteractCommand? cmd = PickAction(w, p, mode);
        if (cmd != null && cmd.Validate(w, sim.Balance) == null)
        {
            sim.Submit(cmd);
            actions++;
        }
    }

    private static InteractCommand? PickAction(World w, CharacterId p, RpBotMode mode)
    {
        bool Ok(string action, CharacterId t, int arg) => Interactions.Check(w, p, Interactions.Find(action), t, arg) == null;
        InnerRow? inner = w.Roleplay.InnerOf(p);
        int stress = inner?.Stress ?? 0;
        RpCircle circle = RpCircle.Of(w, p);
        List<CharacterId> people = circle.All();

        // Against nature (always for «against», 40 % for «mixed»): the first catalogue action whose price has a crack.
        bool goAgainst = mode == RpBotMode.Against
            || (mode == RpBotMode.Mixed && Rng.For(w.Seed, Stream, (ulong)w.Date.Days, 0xAC7UL).NextInt(100) < 40);
        if (goAgainst)
        {
            foreach (InteractionDef d in Interactions.All)
            {
                if (d.Trait != null)
                {
                    continue;
                }

                bool self = d.Self || d.Id == "feast" || d.Id == "coping";
                foreach (CharacterId c in self ? new List<CharacterId> { p } : people)
                {
                    int arg = d.Id == "gift" ? 25 : 0;
                    if (!Ok(d.Id, c, arg))
                    {
                        continue;
                    }

                    InteractionForecast f = Interactions.Forecast(w, p, d, c, arg, CharacterId.None);
                    if (f.Cost.AgainstCount > 0 && f.Verdict != "no")
                    {
                        return new InteractCommand(p, d.Id, c, arg, CharacterId.None);
                    }

                    break;
                }
            }
        }

        // Grief first: a breaking soul relieves itself by nature (confide, coping, confession, feast).
        if (stress >= 100 && mode != RpBotMode.Against && !goAgainst)
        {
            foreach (CharacterId c in people)
            {
                if (Ok("confide", c, 0))
                {
                    return new InteractCommand(p, "confide", c, 0, CharacterId.None);
                }
            }

            for (int bit = 0; bit < 8; bit++)
            {
                if (Ok("coping", p, bit))
                {
                    return new InteractCommand(p, "coping", p, bit, CharacterId.None);
                }
            }

            foreach (CharacterId c in circle.Clergy)
            {
                if (Ok("confess", c, 0))
                {
                    return new InteractCommand(p, "confess", c, 0, CharacterId.None);
                }
            }

            if (Ok("feast", p, 0))
            {
                return new InteractCommand(p, "feast", p, 0, CharacterId.None);
            }
        }

        // An occasion: reconcile with someone who bears a grudge.
        foreach (CharacterId c in people)
        {
            if (Ok("reconcile", c, 0) && Interactions.Forecast(w, p, Interactions.Find("reconcile"), c, 0, CharacterId.None).Verdict != "no")
            {
                return new InteractCommand(p, "reconcile", c, 0, CharacterId.None);
            }
        }

        // A trait action of the ruler (in nature).
        if (mode != RpBotMode.Against)
        {
            foreach (InteractionDef d in Interactions.All)
            {
                if (d.Trait == null || Rp.Depth(w, p, d.Trait) == 0)
                {
                    continue;
                }

                if (d.Self)
                {
                    if (Ok(d.Id, p, 0))
                    {
                        return new InteractCommand(p, d.Id, p, 0, CharacterId.None);
                    }

                    continue;
                }

                foreach (CharacterId c in people)
                {
                    if (Ok(d.Id, c, 0))
                    {
                        return new InteractCommand(p, d.Id, c, 0, CharacterId.None);
                    }
                }
            }
        }

        // Warm the coldest vassal or courtier: a gift, else praise.
        CharacterId coldest = CharacterId.None;
        int cold = int.MaxValue;
        foreach (CharacterId c in people)
        {
            if (!Rp.Adult(w, c))
            {
                continue;
            }

            int op = RoleplayOpinion.Total(w, c, p);
            if (op < cold || (op == cold && c.CompareTo(coldest) < 0))
            {
                cold = op;
                coldest = c;
            }
        }

        if (!coldest.IsNone && Ok("gift", coldest, 25))
        {
            return new InteractCommand(p, "gift", coldest, 25, CharacterId.None);
        }

        if (!coldest.IsNone && Ok("praise", coldest, 0))
        {
            return new InteractCommand(p, "praise", coldest, 0, CharacterId.None);
        }

        return null;
    }
}

/// <summary>Role-play metrics of one seed (18 §16, AC-RP-05/06/18/21 and the stress, scheme and bond counts).</summary>
internal static class RpReport
{
    public static string Seed(ulong seed, World w, int years)
    {
        if (!w.RoleplayEnabled)
        {
            return "  seed " + seed.ToString(CultureInfo.InvariantCulture) + ": role-play off\n";
        }

        RpMetrics m = w.RpLog.Metrics;
        var perReign = new SortedDictionary<int, List<ulong>>();
        foreach (KeyValuePair<int, ulong> kv in m.CourtByReign)
        {
            if (!perReign.TryGetValue(kv.Key, out List<ulong>? l))
            {
                perReign[kv.Key] = l = new List<ulong>();
            }

            l.Add(kv.Value);
        }

        int repeats = 0;
        var reignText = new StringBuilder();
        foreach (KeyValuePair<int, List<ulong>> kv in perReign)
        {
            var distinct = new HashSet<ulong>(kv.Value);
            repeats += kv.Value.Count - distinct.Count;
            reignText.Append(reignText.Length > 0 ? ", " : string.Empty).Append('#').Append(kv.Key).Append(':').Append(distinct.Count);
        }

        int monthsTotal = m.StressLevels[0] + m.StressLevels[1] + m.StressLevels[2] + m.StressLevels[3];
        string Pct(int a, int b) => b == 0 ? "0" : (a * 1000L / b / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
        double y = years <= 0 ? 1 : years;
        double courtPerYear = m.CourtFired / y;
        double requestsPerYear = m.AiRequests / y;
        int silentPct = m.DirectorMonths == 0 ? 0 : m.DirectorSilent * 100 / m.DirectorMonths;
        bool okRepeats = repeats == 0 && m.Repeats == 0;
        bool okSilence = silentPct <= 25;
        bool okCourt = courtPerYear >= 1.0 && courtPerYear <= 4.0;
        bool okRequests = requestsPerYear >= 1.0 && requestsPerYear <= 3.0;
        bool okEliminate = m.Eliminations * 25 <= years + 24;
        bool okBonds = m.BondsFormed > 0;
        bool okSchemes = m.SchemesStarted > 0;
        string F(bool ok) => ok ? "ok" : "OUT";
        CharacterId ruler = Rp.Ruler(w);
        InnerRow? inner = ruler.IsNone ? null : w.Roleplay.InnerOf(ruler);
        var sb = new StringBuilder();
        sb.Append("  seed ").Append(seed.ToString(CultureInfo.InvariantCulture)).Append(": reigns ").Append(w.Roleplay.Reign.Number)
            .Append(", court Вести ").Append(m.CourtFired).Append(" (").Append(courtPerYear.ToString("0.00", CultureInfo.InvariantCulture)).Append("/yr ").Append(F(okCourt)).Append(')')
            .Append(", distinct per reign [").Append(reignText).Append("], repeats ").Append(repeats + m.Repeats).Append(' ').Append(F(okRepeats))
            .Append(", silent ").Append(silentPct).Append("% of ").Append(m.DirectorMonths).Append(" gap months ").Append(F(okSilence)).Append('\n');
        sb.Append("    ruler stress (months): calm ").Append(Pct(m.StressLevels[0], monthsTotal)).Append("%, heavy ").Append(Pct(m.StressLevels[1], monthsTotal))
            .Append("%, edge ").Append(Pct(m.StressLevels[2], monthsTotal)).Append("%, break ").Append(Pct(m.StressLevels[3], monthsTotal)).Append("%; breakdowns ").Append(m.Breakdowns)
            .Append(", first ").Append(m.FirstBreak.Days == 0 ? "never" : m.FirstBreak.ToString()).Append(", max ").Append(m.RulerStressMax)
            .Append("; ruler now: level ").Append(Rp.StressLevel(inner?.Stress ?? 0)).Append(", integrity ").Append(inner?.Integrity ?? 50).Append('\n');
        sb.Append("    schemes started ").Append(m.SchemesStarted).Append(" ").Append(F(okSchemes)).Append(", finished ").Append(m.SchemesFinished).Append(", discovered ").Append(m.SchemesDiscovered)
            .Append(", against player ").Append(m.SchemesAgainstPlayer).Append(", eliminations ").Append(m.Eliminations).Append(' ').Append(F(okEliminate))
            .Append("; bonds formed ").Append(m.BondsFormed).Append(' ').Append(F(okBonds)).Append(", memories ").Append(m.MemoriesAdded)
            .Append("; AI moves ").Append(m.AiMoves).Append(", requests to player ").Append(m.AiRequests).Append(" (").Append(requestsPerYear.ToString("0.00", CultureInfo.InvariantCulture)).Append("/yr ").Append(F(okRequests)).Append(')')
            .Append("; interactions ").Append(m.Interactions).Append(" (refused ").Append(m.InteractionsRefused).Append(')')
            .Append("; vow milestones ").Append(m.VowMilestones).Append(", annals ").Append(w.RpLog.Annals.Count).Append('\n');
        return sb.ToString();
    }

    /// <summary>True when every corridor of the seed holds.</summary>
    public static bool Within(World w, int years)
    {
        if (!w.RoleplayEnabled)
        {
            return true;
        }

        RpMetrics m = w.RpLog.Metrics;
        int silentPct = m.DirectorMonths == 0 ? 0 : m.DirectorSilent * 100 / m.DirectorMonths;
        var seen = new HashSet<(int, ulong)>();
        foreach (KeyValuePair<int, ulong> kv in m.CourtByReign)
        {
            if (!seen.Add((kv.Key, kv.Value)))
            {
                return false;
            }
        }

        double y = years <= 0 ? 1 : years;
        return m.Repeats == 0 && silentPct <= 25 && m.CourtFired / y >= 1.0 && m.CourtFired / y <= 4.0 && m.AiRequests / y >= 1.0 && m.AiRequests / y <= 3.0
            && m.Eliminations * 25 <= years + 24 && m.BondsFormed > 0 && m.SchemesStarted > 0;
    }
}
