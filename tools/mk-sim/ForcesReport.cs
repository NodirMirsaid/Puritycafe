using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MK.Content.Loading;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Tools.Sim;

/// <summary>
/// «Силы игрока в войне» (23 §6.6, <c>mk-sim forces</c>): the slice bi-867, the player is the king of Wessex, 867–878,
/// difficulty normal. A bot plays the wars of the player by commands (<see cref="PlayerWar"/>: none, all, lazy, late30), one
/// more run goes without a player (<c>world</c>) and one plays the game itself through the host for ten years to count
/// the stops of the clock (<c>pace</c>). Every game leaves one line of counters in <c>forces_raw.csv</c>; the table of §6.6
/// (rows 1–10, 17, 22) is printed from all the lines of that file, so the 64 seeds may be run in parts. The numbers are
/// printed as measured: the corridors of §6.6 are not checked here. Deterministic: content, balance and seeds only.
/// </summary>
internal static class ForcesReport
{
    private const string Player = "ch.aethelred_i";
    private const string RawFile = "forces_raw.csv";
    private const int HostMen = 2500;       // row 7 of the table counts the formations of the Great Army from this size
    private const int LateFromYear = 872;   // rows 1 and 6 split the years into 867–871 and 872–878
    private const int MusteredCards = 3;    // row 5
    private const int PaceYears = 10;       // row 17
    private const int NodesUntilYear = 871; // row 19: the camps of the chronicle that end by this year
    private const int HungerDays = 30;      // row 20
    private static readonly GameDate End = GameDate.FromYmd(879, 1, 1);

    private static readonly string[] Names =
    {
        "wars", "won", "lost", "other",
        "h1n_early", "h1pm_early", "h1n_late", "h1pm_late", "h1our_late", "h1foe_late",
        "harm_wars", "harm_late", "war_battles", "war_battles_3", "first_late", "first_late_2x",
        "host_formed", "host_wars", "host_battles", "host_wins",
        "levies", "levies_harm", "levies_ready", "home_host", "home_host_won",
        "musters", "pauses", "pause_days", "vassal_revolt_pauses",
        "days", "field_days", "field_mendays", "nodes_seen", "nodes_all", "hunger30", "court_lock_n", "court_lock_days", "harvest_calls",
        "node_0", "node_1", "node_2", "node_3", "node_4", "node_5", "hunger30_norule", "hunger30_away", "host_formed_any",
        "host_out_won", "host_out_beaten", "host_out_bought", "host_out_other", "battles", "peaces",
        "m1n_early", "m1pm_early", "m1n_late", "m1pm_late", "m1our_late", "m1foe_late",
    };

    private sealed class Threat
    {
        public WarId War;
        public bool Raid;
        public CountyId Target;
        public ArmyId Army;
        public bool WeAttack;
        public bool Harm;
        public bool HostBattle;
        public bool MainBattle;
        public bool AnyBattle;
        public ArmyId Muster;
        public bool Marched;
    }

    public static int Execute(string content, string balanceDir, string outDir, string behaviour, int seeds, ulong seedBase, bool quiet)
    {
        string[] all = { "none", "all", "lazy", "late30", "near", "world", "pace" };
        string[] run = behaviour == "table" ? all : behaviour == "print" ? Array.Empty<string>() : behaviour.Split(',');
        foreach (string b in run)
        {
            if (Array.IndexOf(all, b) < 0)
            {
                Console.Error.WriteLine("mk-sim: forces: --player-war must be none, all, lazy, late30, near, world, pace, table or print");
                return 2;
            }
        }

        LoadResult load = ContentLoader.Load(content, "bi-867", new LoadOptions());
        if (load.Pack == null)
        {
            Console.Error.WriteLine("mk-sim: forces: content pack bi-867 not loaded");
            return 1;
        }

        var jobs = new List<(string Behaviour, ulong Seed)>();
        foreach (string b in run)
        {
            for (int s = 0; s < seeds; s++)
            {
                jobs.Add((b, seedBase + (ulong)s));
            }
        }

        var done = new ConcurrentDictionary<string, int[]>(StringComparer.Ordinal);
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(3, Environment.ProcessorCount - 1)) }, job =>
        {
            int[] c = job.Behaviour == "pace" ? Pace(content, balanceDir, job.Seed) : Game(load, balanceDir, job.Behaviour, job.Seed);
            done[job.Behaviour + "," + job.Seed.ToString(CultureInfo.InvariantCulture)] = c;
            if (!quiet)
            {
                Console.Error.WriteLine("forces: " + job.Behaviour + " seed " + job.Seed + " done");
            }
        });

        // The raw lines: what the file already holds, with the games of this run in place of the old ones.
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, RawFile);
        var raw = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        if (File.Exists(path))
        {
            foreach (string line in File.ReadAllLines(path).Skip(1))
            {
                string[] f = line.Split(',');
                if (f.Length == Names.Length + 2)
                {
                    raw[f[0] + "," + f[1].PadLeft(6, '0')] = f.Skip(2).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                }
            }
        }

        foreach (KeyValuePair<string, int[]> kv in done)
        {
            string[] k = kv.Key.Split(',');
            raw[k[0] + "," + k[1].PadLeft(6, '0')] = kv.Value;
        }

        var csv = new StringBuilder("behaviour,seed," + string.Join(",", Names) + "\n");
        foreach (KeyValuePair<string, int[]> kv in raw)
        {
            string[] k = kv.Key.Split(',');
            csv.Append(k[0]).Append(',').Append(k[1].TrimStart('0')).Append(',').Append(string.Join(",", kv.Value.Select(x => x.ToString(CultureInfo.InvariantCulture)))).Append('\n');
        }

        File.WriteAllText(path, csv.ToString());
        string text = Table(raw, balanceDir);
        File.WriteAllText(Path.Combine(outDir, "forces.txt"), text);
        Console.Write(text);
        return 0;
    }

    private static int I(string name) => Array.IndexOf(Names, name);

    // One game of the simulation itself: 867–878, the bot of the behaviour (none for «world»).
    private static int[] Game(LoadResult load, string balanceDir, string behaviour, ulong seed)
    {
        BalanceTables balance = BalanceLoader.LoadDirectory(balanceDir);
        StartRules start = BalanceLoader.LoadStartRules(balanceDir, load.Pack?.Manifest.Era ?? string.Empty);
        DemographyTables demography = DemographyLoader.LoadDirectory(balanceDir);
        WarRules rules = balance.War ?? throw new InvalidOperationException("no war rules");
        rules.Difficulty = AiDifficulty.Normal;
        LoadedWorld lw = WorldLoader.Build(load, balance, start, new WorldLoadOptions { Seed = seed });
        World w = lw.World;
        var sim = new Simulation(w, balance, new LifeSettings(demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        bool player = behaviour != "world";
        AutoPlayer? bot = null;
        if (player)
        {
            PlayerControl.SetPlayer(w, lw.Character(Player));
            AutoPlayer.TryParseWar(behaviour, out PlayerWar war);
            bot = new AutoPlayer(sim, RpBotMode.First, war);
        }

        var c = new int[Names.Length];
        c[I("pauses")] = -1;
        c[I("pause_days")] = -1;
        c[I("vassal_revolt_pauses")] = -1;
        var open = new Dictionary<string, Threat>(StringComparer.Ordinal);
        var court = new Dictionary<ulong, GameDate>();
        var hungry = new HashSet<ulong>();
        var courtDone = new HashSet<ulong>();
        var nodeAt = rules.Attacks.Nodes.Select(n => Rivers.Resolve(w, n.County)).ToArray();
        var nodeSeen = new bool[nodeAt.Length];
        var hostWars = new HashSet<ulong>();
        var levies = new Dictionary<ulong, Threat>();
        int eventN = 0;
        int battleN = 0;
        ArmyId mainWas = ArmyId.None; // the army of the Great Army itself as the day began: a battle may be its last
        while (w.Date < End)
        {
            bot?.BeforeTick();
            sim.Tick();
            bot?.AfterTick();
            CharacterId me = player ? PlayerControl.Current(w) : CharacterId.None;
            var host = w.Wars.Ext.Attack.Host;
            if (host.Formed && !host.War.IsNone)
            {
                hostWars.Add(host.War.Packed);
            }

            // Row 19: the camps of the chronicle of 867–871 the Great Army stood in, in their years.
            if (host.Formed && w.Armies.Contains(host.Army))
            {
                CountyId at = w.Armies.Get(host.Army).Location;
                for (int n = 0; n < rules.Attacks.Nodes.Count; n++)
                {
                    HostNode node = rules.Attacks.Nodes[n];
                    if (node.Until <= NodesUntilYear && w.Date.Year >= node.From && w.Date.Year <= node.Until && at == nodeAt[n])
                    {
                        nodeSeen[n] = true;
                    }
                }
            }

            if (!me.IsNone)
            {
                Days(w, me, balance, rules, bot!, court, courtDone, hungry, c);
            }

            IReadOnlyList<WarEvent> ev = w.Wars.Log.Events;
            for (; eventN < ev.Count; eventN++)
            {
                WarEvent e = ev[eventN];
                if (e.Kind == WarEventKind.Raised && host.Formed && e.War.IsNone && e.B.IsNone && e.A == host.Leader && e.Value >= Fx.FromInt(HostMen))
                {
                    c[I("host_formed")]++;
                }

                if (e.Kind == WarEventKind.Raised && host.Formed && e.War.IsNone && e.B.IsNone && e.A == host.Leader && e.Value >= Fx.FromInt(HostMen / 2))
                {
                    c[I("host_formed_any")]++;
                }

                if (e.Kind == WarEventKind.Peace)
                {
                    // The campaigns of the Great Army by their end (the row of docs/dev/forces.md).
                    c[I("peaces")]++;
                    if (hostWars.Contains(e.War.Packed))
                    {
                        var end = (WarOutcome)e.Value.RoundToInt();
                        c[I(end == WarOutcome.AttackerWon ? "host_out_won" : end == WarOutcome.DefenderWon ? "host_out_beaten" : end == WarOutcome.BoughtPeace ? "host_out_bought" : "host_out_other")]++;
                    }
                }

                if (me.IsNone)
                {
                    continue;
                }

                if (e.Kind == WarEventKind.Occupied && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, e.County)) == me)
                {
                    foreach (Threat t in open.Values)
                    {
                        if (!t.Raid && t.War == e.War)
                        {
                            Harm(w, me, t, c);
                        }
                    }
                }

                if (e.Kind == WarEventKind.RaidPillageBegan && e.B == me)
                {
                    foreach (Threat t in open.Values)
                    {
                        if (t.Raid && t.Target == e.County)
                        {
                            Harm(w, me, t, c);
                        }
                    }
                }

                if (e.Kind == WarEventKind.Peace && open.TryGetValue("w" + e.War.Packed, out Threat? war))
                {
                    var outcome = (WarOutcome)e.Value.RoundToInt();
                    bool won = (outcome == WarOutcome.AttackerWon && war.WeAttack) || (outcome == WarOutcome.DefenderWon && !war.WeAttack);
                    bool decided = outcome == WarOutcome.AttackerWon || outcome == WarOutcome.DefenderWon;
                    c[I(won ? "won" : decided ? "lost" : "other")]++;
                    open.Remove("w" + e.War.Packed);
                }
            }

            if (!me.IsNone)
            {
                Watch(w, me, open, levies, c);
            }

            IReadOnlyList<BattleReport> log = w.Wars.Log.Battles;
            for (; battleN < log.Count; battleN++)
            {
                BattleReport b = log[battleN];
                c[I("battles")]++;
                LineBattleRecord? line = b.Line;
                if (line == null)
                {
                    continue;
                }

                if (line.A.Host || line.D.Host)
                {
                    c[I("host_battles")]++;
                    c[I("host_wins")] += b.AttackerWon == line.A.Host ? 1 : 0;
                }

                if (me.IsNone)
                {
                    continue;
                }

                bool oa = b.AttackerLead == me || line.A.Units.Exists(u => u.Owner == me);
                bool od = b.DefenderLead == me || line.D.Units.Exists(u => u.Owner == me);
                if (oa == od)
                {
                    continue;
                }

                LineSideRecord us = oa ? line.A : line.D;
                LineSideRecord them = oa ? line.D : line.A;
                Fx ours = oa ? b.AttackerPower : b.DefenderPower;
                Fx foes = oa ? b.DefenderPower : b.AttackerPower;
                bool late = b.Date.Year >= LateFromYear;
                if (!b.War.IsNone)
                {
                    c[I("war_battles")]++;
                    c[I("war_battles_3")] += us.Units.Count(u => u.Owner == me && Mustered(w, rules, u)) >= MusteredCards ? 1 : 0;
                }

                if (them.Host && !oa && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, b.County)) == me)
                {
                    c[I("home_host")]++;
                    c[I("home_host_won")] += b.AttackerWon ? 0 : 1;
                }

                foreach (Threat t in open.Values)
                {
                    bool same = t.Raid ? them.Armies.Contains(t.Army) : !b.War.IsNone && t.War == b.War;
                    if (!same)
                    {
                        continue;
                    }

                    Harm(w, me, t, c);
                    if (!t.Raid && !t.AnyBattle)
                    {
                        t.AnyBattle = true;
                        if (late)
                        {
                            c[I("first_late")]++;
                            c[I("first_late_2x")] += foes >= ours * 2 ? 1 : 0;
                        }
                    }

                    if (!t.Raid && them.Host && !t.HostBattle && foes > Fx.Zero)
                    {
                        t.HostBattle = true;
                        c[I(late ? "h1n_late" : "h1n_early")]++;
                        c[I(late ? "h1pm_late" : "h1pm_early")] += (ours * 1000 / foes).RoundToInt();
                        if (late)
                        {
                            c[I("h1our_late")] += us.Men;
                            c[I("h1foe_late")] += them.Men;
                        }
                    }

                    // Row 1 as the specification words it — «к главному войску»: the side holds the army of the Great Army
                    // itself, not a forage party of it (a party of three cards made half of the «first battles» above).
                    bool main = them.Host && ((!mainWas.IsNone && them.Armies.Contains(mainWas)) || (host.Formed && !host.Army.IsNone && them.Armies.Contains(host.Army)));
                    if (!t.Raid && main && !t.MainBattle && foes > Fx.Zero)
                    {
                        t.MainBattle = true;
                        c[I(late ? "m1n_late" : "m1n_early")]++;
                        c[I(late ? "m1pm_late" : "m1pm_early")] += (ours * 1000 / foes).RoundToInt();
                        if (late)
                        {
                            c[I("m1our_late")] += us.Men;
                            c[I("m1foe_late")] += them.Men;
                        }
                    }
                }
            }

            mainWas = host.Formed && w.Armies.Contains(host.Army) ? host.Army : ArmyId.None;
        }

        c[I("host_wars")] = hostWars.Count;
        int nodes = 0;
        int seen = 0;
        for (int n = 0; n < nodeAt.Length; n++)
        {
            if (rules.Attacks.Nodes[n].Until <= NodesUntilYear)
            {
                if (nodes < 6)
                {
                    c[I("node_" + nodes)] = nodeSeen[n] ? 1 : 0;
                }

                nodes++;
                seen += nodeSeen[n] ? 1 : 0;
            }
        }

        c[I("nodes_seen")] = seen;
        c[I("nodes_all")] = nodes > 0 && seen == nodes ? 1 : 0;
        c[I("musters")] = bot?.Musters ?? 0;
        return c;
    }

    // A card of the levy (called by the banners or with the levy of the land), not of the court: by the card itself while
    // it lives, by its kind when the battle was its last.
    private static bool Mustered(World w, WarRules rules, LineUnitRecord u)
    {
        foreach (ArmyUnitRow card in w.Wars.Units)
        {
            if (card.Id == u.Id)
            {
                return card.Pool == UnitClass.Levy;
            }
        }

        return u.Kind >= 0 && u.Kind < rules.Catalog.Kinds.Count && rules.Catalog.Kinds[u.Kind].Class == UnitClass.Levy;
    }

    // The days of the player: the levy in the field (row 15), the court held by the muster (row 23), hunger in the first
    // thirty days of a call (row 20), the calls in the harvest days.
    private static void Days(World w, CharacterId me, BalanceTables balance, WarRules rules, AutoPlayer bot, Dictionary<ulong, GameDate> court, HashSet<ulong> courtDone, HashSet<ulong> hungry, int[] c)
    {
        c[I("days")]++;
        int levy = 0;
        bool called = bot.LastMuster.Days > 0 && w.Date - bot.LastMuster < HungerDays;
        if (bot.LastMuster == w.Date && ((w.Date.Month == 8) || (w.Date.Month == 9 && w.Date.Day <= 29)))
        {
            c[I("harvest_calls")]++;
        }

        foreach (ArmyId id in w.Armies)
        {
            ArmyRow a = w.Armies.Get(id);
            if (a.Owner != me)
            {
                continue;
            }

            if (Shires.IsBannerArmy(w, id))
            {
                levy += a.LevyMen + ArmyUnits.PendingMen(w, id, UnitClass.Levy);
            }

            // Row 23: an army that gathers with men-at-arms already in it — the court joined the muster and is held by it
            // until the share of the men that lets an army with an order march has come (muster.march_share).
            if (Held(w, rules, id) && !court.ContainsKey(id.Packed) && !courtDone.Contains(id.Packed))
            {
                court[id.Packed] = w.Date;
            }

            // Row 20: the rule of the window «Голод в войске» of the host (men of the player in the county above one and a
            // half of its limit), for an army that stands on the player's land and does not eat its own food.
            // «at the muster point» is an army that still stands where it was called to (ArmyRow.MusteredOn). Counted with
            // the rule of own food (hunger30), as it would be without the rule (hunger30_norule), and away from the point.
            if (called && a.State != ArmyState.Mustering && a.NextCounty.IsNone && w.Counties.Contains(a.Location)
                && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, a.Location)) == me)
            {
                int men = 0;
                int fed = 0;
                foreach (ArmyId other in w.Armies)
                {
                    ArmyRow o = w.Armies.Get(other);
                    if (o.Owner == me && o.Location == a.Location)
                    {
                        men += o.Men;
                        fed += Mobilization.OwnFoodDaysLeft(w, rules, other) > 0 ? o.Men : 0;
                    }
                }

                Fx limit = WarMath.SupplyLimit(balance, rules, w.Counties.Get(a.Location), w.Date.Month) * Fx.FromRatio(3, 2);
                bool own = Mobilization.OwnFoodDaysLeft(w, rules, id) > 0;
                ulong key = id.Packed ^ ((ulong)(uint)a.Location.Index << 40);
                if (a.MusteredOn.Days > 0)
                {
                    c[I("hunger30")] += !own && Fx.FromInt(men - fed) > limit && hungry.Add(key) ? 1 : 0;
                    c[I("hunger30_norule")] += Fx.FromInt(men) > limit && hungry.Add(key ^ (1UL << 63)) ? 1 : 0;
                }
                else if (Fx.FromInt(men - fed) > limit && hungry.Add(key ^ (1UL << 62)))
                {
                    c[I("hunger30_away")]++;
                }
            }
        }

        if (levy > 0)
        {
            c[I("field_days")]++;
            c[I("field_mendays")] += levy / 100;
        }

        foreach (ulong key in court.Keys.ToList())
        {
            ArmyId id = ArmyId.FromPacked(key);
            if (!Held(w, rules, id))
            {
                courtDone.Add(key);
                c[I("court_lock_n")]++;
                c[I("court_lock_days")] += w.Date - court[key];
                court.Remove(key);
            }
        }
    }

    private static bool Held(World w, WarRules rules, ArmyId id)
    {
        if (!w.Armies.Contains(id))
        {
            return false;
        }

        ArmyRow a = w.Armies.Get(id);
        if (a.State != ArmyState.Mustering || a.Men - a.LevyMen <= 0 || (a.Flags & (ArmyFlags.Guard | ArmyFlags.Household | ArmyFlags.Relief)) != 0 || w.Wars.Ext.IsAutonomous(id))
        {
            return false;
        }

        int all = a.Men + ArmyUnits.PendingMen(w, id, -1);
        return Fx.FromRatio(a.Men, System.Math.Max(1, all)) < rules.Catalog.MarchShare;
    }

    // New wars and bands, the armies called against them and the day they may march.
    private static void Watch(World w, CharacterId me, Dictionary<string, Threat> open, Dictionary<ulong, Threat> levies, int[] c)
    {
        foreach (WarId id in w.Wars.Wars)
        {
            WarSide side = w.Wars.DirectSide(id, me);
            if (side != WarSide.None && !open.ContainsKey("w" + id.Packed))
            {
                open["w" + id.Packed] = new Threat { War = id, WeAttack = side == WarSide.Attacker };
                c[I("wars")]++;
            }
        }

        foreach (RaidRow r in w.Wars.Ext.Raids)
        {
            string key = "r" + r.Army.Packed + "@" + r.Target.Packed;
            if (r.Stage != AlertStage.None && AttackQueries.Victim(w, r) == me && !open.ContainsKey(key))
            {
                open[key] = new Threat { Raid = true, Target = r.Target, Army = r.Army };
            }
        }

        foreach (string key in open.Where(kv => kv.Value.Raid && !w.Wars.Ext.Raids.Exists(r => r.Army == kv.Value.Army && w.Armies.Contains(r.Army))).Select(kv => kv.Key).ToList())
        {
            open.Remove(key);
        }

        // The levy of the land raised against a band: one measure for each, closed by the first harm.
        foreach (LocalLevyRow l in w.Wars.Ext.Attack.LocalLevies)
        {
            // A «Подмога» of a levy (23 §2.8) has a row of its own: it is the same levy, not one more.
            if (l.Owner != me || levies.ContainsKey(l.Army.Packed) || (w.Armies.Contains(l.Army) && (w.Armies.Get(l.Army).Flags & ArmyFlags.Relief) != 0))
            {
                continue;
            }

            Threat? band = open.Values.FirstOrDefault(t => t.Raid && !t.Harm && t.Muster.IsNone);
            levies[l.Army.Packed] = band ?? new Threat { Raid = true };
            c[I("levies")]++;
            if (band != null)
            {
                band.Muster = l.Army;
            }
        }

        foreach (Threat t in open.Values)
        {
            if (!t.Muster.IsNone && !t.Marched && !t.Harm)
            {
                t.Marched = !w.Armies.Contains(t.Muster) || w.Armies.Get(t.Muster).State != ArmyState.Mustering;
            }
        }
    }

    // The first harm of a war: was any called army of the player able to march by that day? Of a band: was the levy of
    // the land raised against it?
    private static void Harm(World w, CharacterId me, Threat t, int[] c)
    {
        if (t.Harm)
        {
            return;
        }

        t.Harm = true;
        if (!t.Raid)
        {
            bool inField = false;
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                inField |= a.Owner == me && a.State != ArmyState.Mustering && a.LevyMen > 0 && Shires.IsBannerArmy(w, id);
            }

            c[I("harm_wars")]++;
            c[I("harm_late")] += inField ? 0 : 1;
        }
        else if (!t.Muster.IsNone)
        {
            bool ready = t.Marched || (w.Armies.Contains(t.Muster) && w.Armies.Get(t.Muster).State != ArmyState.Mustering);
            c[I("levies_harm")]++;
            c[I("levies_ready")] += ready ? 1 : 0;
        }
    }

    // Row 17: the game itself (the host, difficulty normal) for ten years with the bot «all»; every stop of the clock is counted.
    private static int[] Pace(string content, string balanceDir, ulong seed)
    {
        var c = new int[Names.Length];
        Session s = Session.Create(content, balanceDir, new GameOptions { Seed = seed, Difficulty = "warlord", Player = Player });
        var bot = new AutoPlayer(s.Sim, RpBotMode.First, PlayerWar.All);
        int days = 0;
        for (int day = 0; day < PaceYears * 365; day++)
        {
            bot.BeforeTick();
            using JsonDocument doc = JsonDocument.Parse(s.Advance(1));
            bot.AfterTick();
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("gameOver", out JsonElement over) && over.ValueKind == JsonValueKind.True)
            {
                break;
            }

            days++;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement e in root.GetProperty("events").EnumerateArray())
            {
                string mode = e.GetProperty("mode").GetString() ?? string.Empty;
                if (mode != "pause" && mode != "window")
                {
                    continue;
                }

                c[I("pauses")]++;
                seen.Add(e.TryGetProperty("title", out JsonElement t) ? t.GetString() ?? string.Empty : string.Empty);
                string kind = e.GetProperty("kind").GetString() ?? string.Empty;
                c[I("vassal_revolt_pauses")] += kind.Contains("revolt", StringComparison.Ordinal) || kind.Contains("rebel", StringComparison.Ordinal) ? 1 : 0;
            }

            foreach (JsonElement e in root.GetProperty("rpEvents").EnumerateArray())
            {
                c[I("pauses")] += seen.Contains(e.GetProperty("titleRu").GetString() ?? string.Empty) ? 0 : 1;
            }
        }

        c[I("pause_days")] = days;
        c[I("musters")] = bot.Musters;
        return c;
    }

    private static string Table(SortedDictionary<string, int[]> raw, string balanceDir)
    {
        var sum = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var games = new Dictionary<string, int>(StringComparer.Ordinal);
        var seedsOf = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int[]> kv in raw)
        {
            string[] k = kv.Key.Split(',');
            if (!sum.TryGetValue(k[0], out int[]? acc))
            {
                acc = new int[Names.Length];
                sum[k[0]] = acc;
                games[k[0]] = 0;
                seedsOf[k[0]] = new List<int>();
            }

            games[k[0]]++;
            seedsOf[k[0]].Add(int.Parse(k[1], CultureInfo.InvariantCulture));
            for (int i = 0; i < acc.Length; i++)
            {
                acc[i] += kv.Value[i];
            }
        }

        string No(string b) => "нет прогона «" + b + "»";
        string Ratio(string b, string num, string den, string format = "0.00", double scale = 1)
            => !sum.ContainsKey(b) ? No(b) : sum[b][I(den)] == 0 ? "— (0 случаев)" : (sum[b][I(num)] * scale / sum[b][I(den)]).ToString(format, CultureInfo.InvariantCulture) + " (" + sum[b][I(den)] + ")";
        string PerGame(string b, string num, string format = "0.00")
            => !sum.ContainsKey(b) ? No(b) : (sum[b][I(num)] / (double)games[b]).ToString(format, CultureInfo.InvariantCulture);
        string GameShare(string b, string num) => !sum.ContainsKey(b) ? No(b) : (sum[b][I(num)] * 100.0 / games[b]).ToString("0.0", CultureInfo.InvariantCulture) + " % (" + games[b] + ")";
        string Share(string b, string num, string den) => Ratio(b, num, den, "0.0", 100) + (sum.ContainsKey(b) && sum[b][I(den)] > 0 ? " %" : string.Empty);

        var t = new StringBuilder();
        t.Append("mk-sim forces — 23 §6.6, срез bi-867, Уэссекс, 867–878, сложность normal. Числа «как есть»; коридоры — balance/corridors.yaml → war_player.\n");
        t.Append("Партий в замере: ");
        t.Append(string.Join("; ", seedsOf.Select(kv => kv.Key + " " + kv.Value.Count + " (зёрна " + kv.Value.Min() + "…" + kv.Value.Max() + ")")));
        t.Append("\nВ скобках — число случаев, по которым считан показатель.\n\n");
        t.Append(" №  Показатель — значение\n");
        string Power(string b, string pre) => "867–871 — " + Ratio(b, pre + "pm_early", pre + "n_early", "0.00", 0.001) + "; 872–878 — " + Ratio(b, pre + "pm_late", pre + "n_late", "0.00", 0.001);
        string Men(string b, string pre) => "людей в таком бою 872–878: наших " + Ratio(b, pre + "our_late", pre + "n_late", "0") + " против " + Ratio(b, pre + "foe_late", pre + "n_late", "0");
        t.Append("  1 Мощь наша к главному войску (само войско, не ватага) в первом бою с ним за войну, «всех» (all): ").Append(Power("all", "m1")).Append("; ").Append(Men("all", "m1")).Append('\n');
        t.Append("    то же при зове на 30-й день (late30): ").Append(Power("late30", "m1")).Append('\n');
        t.Append("    то же без зова (none): ").Append(Power("none", "m1")).Append('\n');
        t.Append("    прежняя мера — первый бой с любым войском Великого войска, и с ватагой: all — ").Append(Power("all", "h1")).Append("; ").Append(Men("all", "h1"))
            .Append("; late30 — ").Append(Power("late30", "h1")).Append("; none — ").Append(Power("none", "h1")).Append('\n');
        t.Append("  2 То же, «ближних» (near): ").Append(Power("near", "m1")).Append("; ").Append(Men("near", "m1"))
            .Append("; прежняя мера: ").Append(Power("near", "h1")).Append("; ").Append(Men("near", "h1")).Append('\n');
        t.Append("  3 Оборона дома от главного войска, ведёт воевода: ").Append(Lab(balanceDir))
            .Append("; в партиях бои в своей земле с Великим войском и его ватагами (любого размера) удержаны: all — ").Append(Share("all", "home_host_won", "home_host")).Append(", none — ").Append(Share("none", "home_host_won", "home_host")).Append('\n');
        t.Append("  4 К первой беде войны (бой или занятое графство) в поле не было созванного войска, готового идти: all — ").Append(Share("all", "harm_late", "harm_wars")).Append("; late30 — ").Append(Share("late30", "harm_late", "harm_wars")).Append("; lazy — ").Append(Share("lazy", "harm_late", "harm_wars")).Append('\n');
        t.Append("  5 Доля боёв игрока в войне, где у него не меньше трёх созванных карт, all: ").Append(Share("all", "war_battles_3", "war_battles")).Append("; late30 — ").Append(Share("late30", "war_battles_3", "war_battles")).Append('\n');
        t.Append("  6 Первые бои войны, где враг сильнее вдвое и более, 872–878: all — ").Append(Share("all", "first_late_2x", "first_late")).Append("; late30 — ").Append(Share("late30", "first_late_2x", "first_late")).Append("; none — ").Append(Share("none", "first_late_2x", "first_late")).Append('\n');
        t.Append("  7 Возникновений Великого войска от ").Append(HostMen).Append(" человек за партию: all — ").Append(PerGame("all", "host_formed")).Append("; мир без игрока — ").Append(PerGame("world", "host_formed"))
            .Append("; от ").Append(HostMen / 2).Append(" человек (с возвращениями после разгрома): all — ").Append(PerGame("all", "host_formed_any")).Append("; мир без игрока — ").Append(PerGame("world", "host_formed_any")).Append('\n');
        t.Append("  8 Войн Великого войска на партию (мир без игрока): ").Append(PerGame("world", "host_wars", "0.0")).Append("; доля его побед в боях: ").Append(Share("world", "host_wins", "host_battles")).Append('\n');
        t.Append("    исходы его походов, мир без игрока (победа / отбит / откуп / война отпала): ").Append(sum.ContainsKey("world") ? sum["world"][I("host_out_won")] + " / " + sum["world"][I("host_out_beaten")] + " / " + sum["world"][I("host_out_bought")] + " / " + sum["world"][I("host_out_other")] : No("world"))
            .Append("; боёв в мире на партию ").Append(PerGame("world", "battles", "0.0")).Append("; миров на партию ").Append(PerGame("world", "peaces", "0.0")).Append('\n');
        t.Append("  9 Проиграно войн на партию: all — ").Append(PerGame("all", "lost")).Append(" (выиграно ").Append(PerGame("all", "won")).Append(", войн ").Append(PerGame("all", "wars", "0.0")).Append("); none — ")
            .Append(PerGame("none", "lost")).Append(" (выиграно ").Append(PerGame("none", "won")).Append(", войн ").Append(PerGame("none", "wars", "0.0")).Append("); late30 — ")
            .Append(PerGame("late30", "lost")).Append(" (выиграно ").Append(PerGame("late30", "won")).Append(", войн ").Append(PerGame("late30", "wars", "0.0")).Append(")\n");
        t.Append(" 10 Фирд своего края, поднятый по слуху, встал до первого вреда: all — ").Append(Share("all", "levies_ready", "levies_harm")).Append("; поднято за партию ").Append(PerGame("all", "levies", "0.0")).Append('\n');
        t.Append(" 15 Доля дней 867–878, когда ополчение игрока-бота в поле (бот зовёт только в войне и распускает войско в день мира): all — ").Append(Share("all", "field_days", "days"))
            .Append("; near — ").Append(Share("near", "field_days", "days")).Append("; late30 — ").Append(Share("late30", "field_days", "days")).Append('\n');
        t.Append(" 17 Автопауз за 10 лет, игра через хост, бот all: ").Append(sum.ContainsKey("pace") ? (sum["pace"][I("pauses")] * (PaceYears * 365.0) / Math.Max(1, sum["pace"][I("pause_days")])).ToString("0.0", CultureInfo.InvariantCulture) : No("pace"))
            .Append("; из них о мятежах вассалов: ").Append(sum.ContainsKey("pace") ? (sum["pace"][I("vassal_revolt_pauses")] / (double)games["pace"]).ToString("0.0", CultureInfo.InvariantCulture) : No("pace")).Append('\n');
        t.Append(" 19 Станы 867–").Append(NodesUntilYear).Append(" пройдены главным войском в свои годы, мир без игрока: все — в ").Append(GameShare("world", "nodes_all"))
            .Append(" партий; станов на партию ").Append(PerGame("world", "nodes_seen")).Append(" из ").Append(NodeCount(balanceDir))
            .Append("; по станам: ").Append(string.Join(", ", NodeNames(balanceDir).Select((n, i) => n + " " + GameShare("world", "node_" + i)))).Append('\n');
        t.Append(" 20 Условий окна «Голод в войске» за первые ").Append(HungerDays).Append(" дней после зова, войско стоит в месте сбора, за партию: all — ").Append(PerGame("all", "hunger30")).Append("; lazy — ").Append(PerGame("lazy", "hunger30"))
            .Append("; без правила «свой припас» было бы: all — ").Append(PerGame("all", "hunger30_norule")).Append("; lazy — ").Append(PerGame("lazy", "hunger30_norule"))
            .Append("; уйдя с места сбора, на своей земле (обычные правила снабжения): all — ").Append(PerGame("all", "hunger30_away")).Append('\n');
        t.Append(" 21 «Ближних» выгоднее «всех» (по партиям одного зерна, не по войнам: проиграно не больше, выиграно не меньше, человеко-дней ополчения в поле меньше, зовов в жатву не больше): ").Append(NearBetter(raw)).Append('\n');
        t.Append("    человеко-дней ополчения в поле за партию, сотни: all — ").Append(PerGame("all", "field_mendays", "0")).Append("; near — ").Append(PerGame("near", "field_mendays", "0")).Append("; зовов в дни жатвы за партию: all — ").Append(PerGame("all", "harvest_calls")).Append("; near — ").Append(PerGame("near", "harvest_calls")).Append('\n');
        t.Append("    проиграно войн на партию, near: ").Append(PerGame("near", "lost")).Append(" (выиграно ").Append(PerGame("near", "won")).Append(", войн ").Append(PerGame("near", "wars", "0.0")).Append(")\n");
        t.Append(" 22 Проиграно войн на партию ленивым игроком (lazy): ").Append(PerGame("lazy", "lost")).Append(" (выиграно ").Append(PerGame("lazy", "won")).Append(", войн ").Append(PerGame("lazy", "wars", "0.0")).Append(")\n");
        t.Append(" 23 Дней, которые Двор заперт в сборе после зова (в войске сбора с дружиной ещё нет доли людей, с которой войско с приказом выступает): all — ").Append(Ratio("all", "court_lock_days", "court_lock_n", "0.0"))
            .Append("; near — ").Append(Ratio("near", "court_lock_days", "court_lock_n", "0.0")).Append('\n');
        t.Append("\nЗовов знамён за партию: ").Append(string.Join("; ", sum.Keys.Where(k => k != "world").Select(k => k + " " + PerGame(k, "musters", "0.0")))).Append('\n');

        // 23 §6.6: the numbers of the rows by their keys, against the corridors of balance/corridors.yaml → war_player.
        double? R(string b, string num, string den, double scale = 1) => sum.ContainsKey(b) && sum[b][I(den)] > 0 ? sum[b][I(num)] * scale / sum[b][I(den)] : (double?)null;
        double? G(string b, string num) => sum.ContainsKey(b) ? sum[b][I(num)] / (double)games[b] : (double?)null;
        double? campaigns = sum.ContainsKey("world") ? sum["world"][I("host_out_won")] + sum["world"][I("host_out_beaten")] + sum["world"][I("host_out_bought")] + sum["world"][I("host_out_other")] : (double?)null;
        (int better, int pairs) = NearBetterCount(raw);
        var rows = new List<(int Row, string Key, double? Value)>
        {
            (1, "first_battle_power_all", R("all", "m1pm_late", "m1n_late", 0.001)),
            (2, "first_battle_power_near", R("near", "m1pm_late", "m1n_late", 0.001)),
            (3, "home_battles_held_all_pct", R("all", "home_host_won", "home_host", 100)),
            (4, "no_army_at_first_harm_all_pct", R("all", "harm_late", "harm_wars", 100)),
            (5, "battles_with_three_cards_all_pct", R("all", "war_battles_3", "war_battles", 100)),
            (6, "first_battle_foe_double_all_pct", R("all", "first_late_2x", "first_late", 100)),
            (7, "host_formed_full_world", G("world", "host_formed")),
            (7, "host_formed_any_world", G("world", "host_formed_any")),
            (8, "host_wars_world", G("world", "host_wars")),
            (8, "host_battle_wins_world_pct", R("world", "host_wins", "host_battles", 100)),
            (8, "host_campaigns_won_world_pct", campaigns > 0 ? sum["world"][I("host_out_won")] * 100.0 / campaigns : null),
            (9, "wars_lost_all", G("all", "lost")),
            (9, "wars_lost_none", G("none", "lost")),
            (10, "levy_ready_before_harm_all_pct", R("all", "levies_ready", "levies_harm", 100)),
            (15, "levy_days_in_field_all_pct", R("all", "field_days", "days", 100)),
            (17, "autopauses_10y_all", sum.ContainsKey("pace") ? sum["pace"][I("pauses")] * (PaceYears * 365.0) / Math.Max(1, sum["pace"][I("pause_days")]) : null),
            (19, "camps_stood_world", G("world", "nodes_seen")),
            (20, "hunger_at_muster_all", G("all", "hunger30")),
            (21, "near_better_pct", pairs > 0 ? better * 100.0 / pairs : null),
            (22, "wars_lost_lazy", G("lazy", "lost")),
            (23, "court_locked_days_all", sum.ContainsKey("all") ? R("all", "court_lock_days", "court_lock_n") ?? 0 : null),
        };
        double D(Fx x) => x.Raw / (double)Fx.OneRaw; // a report only: the simulation never sees it
        BalanceCorridors? corridors = null;
        try
        {
            corridors = BalanceCorridors.LoadDirectory(balanceDir);
        }
        catch (Exception ex) when (ex is BalanceLoadException || ex is IOException)
        {
            t.Append("\nКоридоры не прочитаны: ").Append(ex.Message).Append('\n');
        }

        t.Append("\nСтроки по ключам (balance/corridors.yaml → war_player):\n");
        int outside = 0;
        foreach ((int row, string key, double? value) in rows)
        {
            WarPlayerCorridor? c = corridors?.WarPlayerRow(key);
            string v = value.HasValue ? value.Value.ToString("0.00", CultureInfo.InvariantCulture) : "нет прогона";
            string verdict = c == null ? "коридора нет"
                : !value.HasValue ? "не измерено"
                : value.Value >= D(c.Range.Min) - 0.005 && value.Value <= D(c.Range.Max) + 0.005 ? "в коридоре" : "ВНЕ КОРИДОРА";
            outside += verdict == "ВНЕ КОРИДОРА" ? 1 : 0;
            t.Append(' ').Append(row.ToString(CultureInfo.InvariantCulture).PadLeft(2)).Append(' ').Append(key).Append(" = ").Append(v);
            if (c != null)
            {
                t.Append(" — коридор ").Append(D(c.Range.Min).ToString("0.##", CultureInfo.InvariantCulture)).Append('…').Append(D(c.Range.Max).ToString("0.##", CultureInfo.InvariantCulture));
            }

            t.Append(" — ").Append(verdict).Append('\n');
        }

        t.Append("Вне коридора строк: ").Append(outside).Append('\n');
        return t.ToString();
    }

    private static List<string> NodeNames(string balanceDir)
        => BalanceLoader.LoadDirectory(balanceDir).War!.Attacks.Nodes.Where(n => n.Until <= NodesUntilYear).Take(6).Select(n => n.NameRu + " " + n.From + (n.Until != n.From ? "–" + n.Until : string.Empty)).ToList();

    private static int NodeCount(string balanceDir) => BalanceLoader.LoadDirectory(balanceDir).War!.Attacks.Nodes.Count(n => n.Until <= NodesUntilYear);

    // Row 21, by games of one seed: «near» loses no more wars, wins no fewer, keeps fewer men-days of levy in the field
    // and calls in the harvest days no more often than «all».
    private static string NearBetter(SortedDictionary<string, int[]> raw)
    {
        (int better, int pairs) = NearBetterCount(raw);
        return pairs == 0 ? "нет пар near и all" : (better * 100.0 / pairs).ToString("0.0", CultureInfo.InvariantCulture) + " % (" + pairs + " пар)";
    }

    private static (int Better, int Pairs) NearBetterCount(SortedDictionary<string, int[]> raw)
    {
        int pairs = 0;
        int better = 0;
        foreach (KeyValuePair<string, int[]> kv in raw)
        {
            string[] k = kv.Key.Split(',');
            if (k[0] != "near" || !raw.TryGetValue("all," + k[1], out int[]? all))
            {
                continue;
            }

            int[] near = kv.Value;
            pairs++;
            better += near[I("lost")] <= all[I("lost")] && near[I("won")] >= all[I("won")] && near[I("field_mendays")] < all[I("field_mendays")]
                && near[I("harvest_calls")] <= all[I("harvest_calls")] ? 1 : 0;
        }

        return (better, pairs);
    }

    // Row 3, the lab part: the scene «Великое войско на Уэссекс дома» of battle_lab.yaml, both sides led by the commander.
    private static string Lab(string balanceDir)
    {
        const int Battles = 4000;
        WarRules war = BalanceLoader.LoadDirectory(balanceDir).War!;
        if (war.Line == null)
        {
            return "лаб: нет battle.yaml";
        }

        LineLabScene? home = BalanceLoader.LoadBattleLab(balanceDir, war.Line, war.Catalog).Find(x => x.Id == "home");
        if (home == null)
        {
            return "лаб: нет сцены home";
        }

        int attacker = LineLab.PerMille(war.Line, home, Battles, 42);
        return "лаб, сцена home (полный зов против полного войска, " + Battles + " боёв): оборона держится в " + ((1000 - attacker) / 10.0).ToString("0.0", CultureInfo.InvariantCulture)
            + " из 100 (сцены войска в 1 870 и «ближних»/«никого» в battle_lab.yaml нет)";
    }
}
