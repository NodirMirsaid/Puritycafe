using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Views
{
    /// <summary>Priority class of an advice (17 §5.2 rule 1).</summary>
    public enum AdviceClass
    {
        /// <summary>A red alert without an answer.</summary>
        Red = 1,

        /// <summary>A Scroll or an Event waits.</summary>
        Decision = 2,

        /// <summary>A first action (§6) not done yet, in catalogue order.</summary>
        First = 3,

        /// <summary>An orange alert.</summary>
        Orange = 4,

        /// <summary>An opportunity.</summary>
        Opportunity = 5,
    }

    /// <summary>One catalogue entry of <c>balance/advice_ru.yaml</c>: when (a named rule), the text, «Почему?» and the screen.</summary>
    public sealed class AdviceEntry
    {
        /// <summary>Id (A-01…).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Rule name (<see cref="Advice.Rules"/>).</summary>
        public string Rule { get; set; } = string.Empty;

        /// <summary>Priority class.</summary>
        public AdviceClass Class { get; set; }

        /// <summary>Text with <c>{placeholders}</c> filled by the rule.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>«Почему?» template (lines separated by <c>|</c>).</summary>
        public string Why { get; set; } = string.Empty;

        /// <summary>Screen of «Сделать».</summary>
        public string Screen { get; set; } = string.Empty;
    }

    /// <summary>The advice catalogue (17 §5.3), data-driven: the rules are named here, the texts live in the data file.</summary>
    public sealed class AdviceCatalog
    {
        /// <summary>File name in the balance directory.</summary>
        public const string FileName = "advice_ru.yaml";

        /// <summary>Entries in file order.</summary>
        public List<AdviceEntry> Entries { get; } = new List<AdviceEntry>();

        /// <summary>Years a dismissed advice stays hidden.</summary>
        public int DismissYears { get; set; } = 2;

        /// <summary>Loads <c>advice_ru.yaml</c> from <paramref name="directory"/>.</summary>
        public static AdviceCatalog Load(string directory) => Parse(File.ReadAllText(Path.Combine(directory, FileName)), FileName);

        /// <summary>Parses the catalogue (strict: unknown keys, rules and classes are errors).</summary>
        public static AdviceCatalog Parse(string yaml, string file)
        {
            var stream = new YamlStream();
            try
            {
                stream.Load(new StringReader(yaml));
            }
            catch (YamlException ex)
            {
                throw new BalanceLoadException(file + ":" + ex.Start.Line + ": YAML syntax error: " + ex.Message);
            }

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode node))
            {
                throw new BalanceLoadException(file + ": expected one YAML mapping");
            }

            var root = new StrictYamlNode(node, file, string.Empty, m => new BalanceLoadException(m));
            if (root.Str("schema") != "mk.views.advice/1")
            {
                throw root.Error("schema", "expected mk.views.advice/1");
            }

            root.Str("owner");
            var cat = new AdviceCatalog { DismissYears = root.Int("dismiss_years", 0, 100) };
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (StrictYamlNode a in root.List("advice"))
            {
                var e = new AdviceEntry
                {
                    Id = a.Str("id"),
                    Rule = a.Str("rule"),
                    Text = a.Str("text"),
                    Why = a.Has("why") ? a.Str("why") : string.Empty,
                    Screen = a.Str("screen"),
                };
                string cls = a.Str("class");
                e.Class = cls switch
                {
                    "red" => AdviceClass.Red,
                    "decision" => AdviceClass.Decision,
                    "first" => AdviceClass.First,
                    "orange" => AdviceClass.Orange,
                    "opportunity" => AdviceClass.Opportunity,
                    _ => throw a.Error("class", "unknown class '" + cls + "'"),
                };
                if (Array.IndexOf(Advice.Rules, e.Rule) < 0)
                {
                    throw a.Error("rule", "unknown rule '" + e.Rule + "'");
                }

                if (!ids.Add(e.Id))
                {
                    throw a.Error("id", "duplicate id '" + e.Id + "'");
                }

                a.Done();
                cat.Entries.Add(e);
            }

            root.Done();
            return cat;
        }
    }

    /// <summary>
    /// «Совет» (17 §5.2): the first matching catalogue entries by class, then catalogue order; dismissed advice stays hidden for
    /// <see cref="AdviceCatalog.DismissYears"/>; a first action that was done is not advised again. Up to 3 (the plate and the 2 behind it).
    /// </summary>
    public static class Advice
    {
        /// <summary>The rule names the catalogue may use.</summary>
        public static readonly string[] Rules =
        {
            "start_paused", "free_slot", "build_started_paused", "treasurer_idle", "heir_unmarried", "pending_decision", "war_no_army",
            "army_idle", "over_domain_limit", "enemy_near", "raid_spotted", "siege_fork", "war_losing", "levy_overdue", "ruler_ill",
            "best_investment", "innovation_new",
        };

        /// <summary>Most advice returned.</summary>
        public const int MaxShown = 3;

        /// <summary>The advice for <paramref name="player"/> now, best first.</summary>
        public static List<AdviceView> For(World world, BalanceTables b, CharacterId player, ViewState state, AdviceCatalog catalog)
        {
            if (world is null || b is null || state is null || catalog is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : b is null ? nameof(b) : state is null ? nameof(state) : nameof(catalog));
            }

            var found = new List<(AdviceEntry Entry, int Order, AdviceView View)>();
            if (!world.Rulers.Contains(player))
            {
                return new List<AdviceView>();
            }

            for (int i = 0; i < catalog.Entries.Count; i++)
            {
                AdviceEntry e = catalog.Entries[i];
                if (state.IsDismissed(e.Id, world.Date) || (e.Class == AdviceClass.First && state.IsDone(e.Id)))
                {
                    continue;
                }

                var v = new AdviceView { Id = e.Id, Priority = (int)e.Class, Screen = e.Screen };
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                if (Evaluate(world, b, player, state, e.Rule, v, values))
                {
                    v.TextRu = Fill(e.Text, values);
                    if (e.Why.Length > 0)
                    {
                        foreach (string line in Fill(e.Why, values).Split('|'))
                        {
                            v.WhyRu.Add(line.Trim());
                        }
                    }

                    found.Add((e, i, v));
                }
            }

            found.Sort((x, y) => x.Entry.Class != y.Entry.Class ? x.Entry.Class.CompareTo(y.Entry.Class) : x.Order.CompareTo(y.Order));
            var result = new List<AdviceView>();
            for (int i = 0; i < found.Count && result.Count < MaxShown; i++)
            {
                result.Add(found[i].View);
            }

            return result;
        }

        private static string Fill(string template, Dictionary<string, string> values)
        {
            // Walks the template left to right (no enumeration of the dictionary); unknown keys stay as they are.
            var sb = new System.Text.StringBuilder(template.Length + 16);
            int i = 0;
            while (i < template.Length)
            {
                int open = template.IndexOf('{', i);
                int close = open < 0 ? -1 : template.IndexOf('}', open + 1);
                if (open < 0 || close < 0)
                {
                    sb.Append(template, i, template.Length - i);
                    break;
                }

                sb.Append(template, i, open - i);
                string key = template.Substring(open + 1, close - open - 1);
                sb.Append(values.TryGetValue(key, out string? value) ? value : template.Substring(open, close - open + 1));
                i = close + 1;
            }

            return sb.ToString();
        }

        private static bool Evaluate(World world, BalanceTables b, CharacterId player, ViewState state, string rule, AdviceView v, Dictionary<string, string> values)
        {
            ref RulerRow row = ref world.Rulers.Get(player);
            values["gold"] = row.Gold.RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture);
            CountyId capital = RealmSetup.CapitalOf(world, player);
            values["capital"] = world.Counties.Contains(capital) ? Sheets.TitleName(world, world.Counties.Get(capital).Title) : string.Empty;
            switch (rule)
            {
                case "start_paused":
                    if (!state.Paused || world.Works.Projects.Count > 0 && Construction.ActiveProjects(world, player) > 0)
                    {
                        return false;
                    }

                    Target(v, "county", capital.Packed);
                    return true;
                case "free_slot":
                case "best_investment":
                {
                    if (!Sheets.BestInvestment(world, b, player, out HoldingId hid, out int line)
                        || Construction.CheckBuild(world, b, player, hid, line, out BuildQuote q) != BuildRefusal.None)
                    {
                        return false;
                    }

                    ref HoldingRow h = ref world.Holdings.Get(hid);
                    Fx gain = AutoBuild.Gain(b, h, world.Counties.Get(h.County), line) * EconomyMath.ControlFactor(world.Counties.Get(h.County)) * 12;
                    values["line"] = Forecasts.LevelName(b, line, q.Level);
                    values["county"] = Sheets.TitleName(world, world.Counties.Get(h.County).Title);
                    values["price"] = q.Price.RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture);
                    values["payback"] = gain > Fx.Zero ? (q.Price / gain).ToString(0) : "—";
                    Target(v, "holding", hid.Packed);
                    v.Line = line;
                    return true;
                }

                case "build_started_paused":
                    return state.Paused && Construction.ActiveProjects(world, player) > 0;
                case "treasurer_idle":
                {
                    CouncilSeat t = row.Treasurer;
                    if (!Works.Council.SeatValid(world, b, player, t) || t.Task != CouncilTask.None)
                    {
                        return false;
                    }

                    CountyId best = Works.Council.DefaultTarget(world, b, player, CouncilTask.Develop);
                    values["county"] = world.Counties.Contains(best) ? Sheets.TitleName(world, world.Counties.Get(best).Title) : string.Empty;
                    values["growth"] = Forecasts.Ru(b.Works.Council.TreasurerDevelopPerPoint * Works.Council.SeatSkill(world, b, player, CouncilSeatKind.Treasurer), 2);
                    Target(v, "seat", (ulong)CouncilSeatKind.Treasurer);
                    return true;
                }

                case "heir_unmarried":
                {
                    CharacterId heir = Heir(world, player);
                    if (heir.IsNone)
                    {
                        return false;
                    }

                    values["heir"] = Sheets.CharacterName(world, heir);
                    Target(v, "character", heir.Packed);
                    return true;
                }

                case "pending_decision":
                    return state.PendingDecisions > 0;
                case "war_no_army":
                    return world.Wars.IsAtWar(player) && !HasArmy(world, player, false);
                case "army_idle":
                    return world.Wars.IsAtWar(player) && HasArmy(world, player, true);
                case "over_domain_limit":
                {
                    int counties = 0;
                    foreach (TitleId t in world.Indexes.TitlesOf(world, player))
                    {
                        counties += world.Titles.Contains(t) && world.Titles.Get(t).Tier == TitleTier.County
                            && world.Counties.Contains(world.Titles.Get(t).Capital) && world.Counties.Get(world.Titles.Get(t).Capital).Tenure == CountyTenure.Direct ? 1 : 0;
                    }

                    int limit = EconomyMath.DomainLimit(b.Economy, world.Characters.Get(player).Stewardship, world.TopTier(player));
                    values["counties"] = counties.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    values["limit"] = limit.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return counties > limit;
                }

                case "enemy_near":
                {
                    CountyId threatened = Threatened(world, player);
                    if (threatened.IsNone)
                    {
                        return false;
                    }

                    values["county"] = Sheets.TitleName(world, world.Counties.Get(threatened).Title);
                    Target(v, "county", threatened.Packed);
                    v.Line = b.Works.WallsLine;
                    return true;
                }

                case "raid_spotted":
                    foreach (AlertView a in Alerts.For(world, b, player, null))
                    {
                        if (a.Code == "raid")
                        {
                            Target(v, "county", a.TargetId);
                            return true;
                        }
                    }

                    return false;
                case "siege_fork":
                    foreach (CountyId c in world.Counties)
                    {
                        CountyWarRow w = world.Wars.PeekCounty(c.Index);
                        if (w.ForkReached && !w.ForkResolved && w.Besieger == player)
                        {
                            Target(v, "county", c.Packed);
                            return true;
                        }
                    }

                    return false;
                case "war_losing":
                    return Losing(world, player);
                case "levy_overdue":
                    foreach (ArmyId a in world.Armies)
                    {
                        ref ArmyRow army = ref world.Armies.Get(a);
                        if (army.Owner == player && army.LevyMen > 0 && army.State != ArmyState.Mustering && world.Date - army.ReadyOn > 60)
                        {
                            Target(v, "army", a.Packed);
                            return true;
                        }
                    }

                    return false;
                case "ruler_ill":
                    return world.Characters.Get(player).Health.ToFx() < Fx.FromInt(3);
                case "innovation_new":
                    return Alerts.FreshInnovations(world, player) > 0;
                default:
                    return false;
            }
        }

        private static void Target(AdviceView v, string kind, ulong id)
        {
            v.TargetKind = kind;
            v.TargetId = id;
        }

        // The eldest living unmarried child of age (sons first), as the heir to marry (A-05).
        private static CharacterId Heir(World world, CharacterId player)
        {
            CharacterId best = CharacterId.None;
            foreach (CharacterId c in world.Indexes.ChildrenOf(world, player))
            {
                ref CharacterRow ch = ref world.Characters.Get(c);
                if (!ch.IsAlive || !ch.PrimarySpouse.IsNone || world.Date.YearsSince(ch.Birth) < 16)
                {
                    continue;
                }

                if (best.IsNone)
                {
                    best = c;
                    continue;
                }

                ref CharacterRow b = ref world.Characters.Get(best);
                bool better = (!ch.IsFemale && b.IsFemale) || (ch.IsFemale == b.IsFemale && (ch.Birth < b.Birth || (ch.Birth == b.Birth && c.CompareTo(best) < 0)));
                if (better)
                {
                    best = c;
                }
            }

            return best;
        }

        private static bool HasArmy(World world, CharacterId player, bool idleOnly)
        {
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow army = ref world.Armies.Get(a);
                if (army.Owner == player && (!idleOnly || army.State == ArmyState.Idle))
                {
                    return true;
                }
            }

            return false;
        }

        // A realm county with an enemy army in it or next to it (A-10; one step stands for «≤ 3 переходах» in the prototype).
        private static CountyId Threatened(World world, CharacterId player)
        {
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow army = ref world.Armies.Get(a);
                if (!world.Counties.Contains(army.Location) || !Alerts.AreEnemies(world, army.Owner, player))
                {
                    continue;
                }

                if (Alerts.InRealm(world, player, army.Location))
                {
                    return army.Location;
                }

                if (army.Location.Index < world.Adjacency.SlotCount)
                {
                    foreach (MK.Sim.Map.CountyLink link in world.Adjacency.Neighbours(army.Location))
                    {
                        if (world.Counties.Contains(link.To) && Alerts.InRealm(world, player, link.To))
                        {
                            return link.To;
                        }
                    }
                }
            }

            return CountyId.None;
        }

        // At war for 3 months or more with the enemy side ahead in battle and goal score (A-13).
        private static bool Losing(World world, CharacterId player)
        {
            foreach (WarId id in world.Wars.Wars)
            {
                ref WarRow w = ref world.Wars.Wars.Get(id);
                bool attacker = world.Wars.DirectSide(id, player) == WarSide.Attacker;
                bool defender = world.Wars.DirectSide(id, player) == WarSide.Defender;
                if ((!attacker && !defender) || world.Date - w.Started < 90)
                {
                    continue;
                }

                Fx mine = attacker ? w.AttackerBattleScore + w.AttackerHold : w.DefenderBattleScore + w.DefenderHold;
                Fx theirs = attacker ? w.DefenderBattleScore + w.DefenderHold : w.AttackerBattleScore + w.AttackerHold;
                if (theirs > mine)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
