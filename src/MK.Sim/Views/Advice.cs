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

        /// <summary>
        /// Months a dismissal («×») hides this advice; 0 = the catalogue's <see cref="AdviceCatalog.DismissYears"/> (play/fix: the
        /// standing opportunities come back sooner, so «Совет» is never empty for long).
        /// </summary>
        public int DismissMonths { get; set; }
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

        /// <summary>
        /// «Что построить дальше» (24 §4.6): after this many income buildings in a row the next advice is one of use to the army.
        /// </summary>
        public int ArmyAfterIncome { get; set; } = 2;

        /// <summary>«Что построить дальше»: a work that adds fewer points to «шанс дома» is not advised (24 §4.6).</summary>
        public int MinHomeGain { get; set; } = 1;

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
            if (root.Has("army_after_income"))
            {
                cat.ArmyAfterIncome = root.Int("army_after_income", 1, 20);
            }

            if (root.Has("min_home_gain"))
            {
                cat.MinHomeGain = root.Int("min_home_gain", 1, 50);
            }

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
                    DismissMonths = a.Has("dismiss_months") ? a.Int("dismiss_months", 1, 120) : 0,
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

        /// <summary>Days a dismissal of <paramref name="id"/> lasts (per-entry months, else the catalogue's years).</summary>
        public int DismissDays(string id)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (string.Equals(Entries[i].Id, id, StringComparison.Ordinal) && Entries[i].DismissMonths > 0)
                {
                    return Entries[i].DismissMonths * 30;
                }
            }

            return DismissYears * 365;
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
            "start_paused", "free_slot", "build_started_paused", "treasurer_idle", "heir_unmarried", "pending_decision", "war_levy_home",
            "threat_levy_home", "peace_levy_field", "army_idle", "over_domain_limit", "enemy_near", "raid_spotted", "siege_fork", "war_losing", "levy_overdue", "ruler_ill",
            "best_investment", "innovation_new", "save_for_build", "council_empty", "council_idle", "child_unmarried", "ruler_unmarried",
            "build_running", "steady",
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
                bool sticky = e.Rule == "steady";
                if ((!sticky && state.IsDismissed(e.Id, world.Date)) || (e.Class == AdviceClass.First && state.IsDone(e.Id)))
                {
                    continue;
                }

                var v = new AdviceView { Id = e.Id, Priority = (int)e.Class, Screen = e.Screen, Sticky = sticky };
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
                    values["growth"] = Forecasts.Ru(world.Counties.Contains(best)
                        ? DevelopmentGrowthSystem.TreasurerGain(world, b, best, world.Date.Year, Works.Council.SeatSkill(world, b, player, CouncilSeatKind.Treasurer)) : Fx.Zero, 2);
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
                case "war_levy_home":
                case "threat_levy_home":
                {
                    // 23 §2.2, §6.5: the war goes on and the levy is at home — the same condition as the sign of the war strip.
                    // The household is no «войско знамён»: it does not hide the advice; once the levy is called the advice
                    // goes, and it comes back each time men are at home again. «В поле» is every army of the player, the
                    // household too, as in the window «Война!».
                    // The sign also stands by the Повод «Великое войско рядом» (23 §2.1), with no war: «Идёт война» is not
                    // said then — that is the calmer advice «threat_levy_home», with its own words.
                    if (b.War == null)
                    {
                        return false;
                    }

                    MusterStatus offer = Mobilization.Status(world, b, b.War, player);
                    if (offer.CauseKind != (rule == "war_levy_home" ? MusterCause.War : MusterCause.Threat))
                    {
                        return false;
                    }

                    int field = 0;
                    foreach (ArmyId a in world.Armies)
                    {
                        if (world.Armies.Get(a).Owner == player)
                        {
                            field += world.Armies.Get(a).Men + ArmyUnits.PendingMen(world, a, -1);
                        }
                    }

                    values["field"] = field.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    values["home"] = offer.Home.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return offer.Show;
                }

                case "peace_levy_field":
                {
                    // 23 §2.1 «Повод пропал»: the war is over (and no Great Army is near) while the called men still stand in
                    // the field. Nobody sends them home for the player, and their pay goes on — the advice says so and
                    // leads to the army, where «Распустить» is.
                    if (b.War == null || Mobilization.Cause(world, b.War, player) != MusterCause.None)
                    {
                        return false;
                    }

                    int men = 0;
                    int most = 0;
                    ArmyId at = ArmyId.None;
                    foreach (ArmyId a in world.Armies)
                    {
                        ArmyRow army = world.Armies.Get(a);
                        if (army.Owner != player || !Shires.IsBannerArmy(world, a))
                        {
                            continue;
                        }

                        int levy = army.LevyMen + ArmyUnits.PendingMen(world, a, UnitClass.Levy);
                        men += levy;
                        if (levy > most)
                        {
                            most = levy;
                            at = a;
                        }
                    }

                    if (men <= 0)
                    {
                        return false;
                    }

                    values["field"] = men.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    Target(v, "army", at.Packed);
                    return true;
                }

                case "army_idle":
                    // While the banners are not called and «Созовите знамёна» stands, the court alone is not led to the enemy.
                    return world.Wars.IsAtWar(player) && HasArmy(world, player, true)
                        && (b.War == null || Shires.HasBannerArmy(world, player) || !Mobilization.Status(world, b, b.War, player).Show);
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
                    // play/fix: never into the county the enemy already holds — a free county next to it where walls can be
                    // started now (no dead end at «Не ваш удел», «уже строят» or an empty purse).
                    HoldingId walls = ThreatenedWalls(world, b, player);
                    if (walls.IsNone)
                    {
                        return false;
                    }

                    values["county"] = Sheets.TitleName(world, world.Counties.Get(world.Holdings.Get(walls).County).Title);
                    Target(v, "holding", walls.Packed);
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
                {
                    WarId lost = Losing(world, player);
                    if (lost.IsNone)
                    {
                        return false;
                    }

                    Target(v, "war", lost.Packed);
                    return true;
                }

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
                case "save_for_build":
                {
                    // play/fix (AC-P-22): the best investment exists but the treasury is short — say when it will be affordable.
                    if (!Sheets.BestInvestment(world, b, player, out HoldingId hid, out int line)
                        || Construction.CheckBuild(world, b, player, hid, line, out BuildQuote q) != BuildRefusal.NoGold)
                    {
                        return false;
                    }

                    ref HoldingRow h = ref world.Holdings.Get(hid);
                    Fx short_ = q.Price - row.Gold;
                    Fx net = row.LastBalance;
                    values["line"] = Forecasts.LevelName(b, line, q.Level);
                    values["county"] = Sheets.TitleName(world, world.Counties.Get(h.County).Title);
                    values["price"] = q.Price.RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture);
                    values["months"] = net > Fx.Zero ? Math.Max(1, (short_ / net).CeilToInt()).ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";
                    Target(v, "holding", hid.Packed);
                    return true;
                }

                case "council_empty":
                    for (int k = 0; k < SeatOrder.Length; k++)
                    {
                        if (!Works.Council.SeatValid(world, b, player, row.GetSeat(SeatOrder[k])))
                        {
                            values["seat"] = SeatRu[k];
                            Target(v, "seat", (ulong)SeatOrder[k]);
                            return true;
                        }
                    }

                    return false;
                case "council_idle":
                    for (int k = 0; k < SeatOrder.Length; k++)
                    {
                        CouncilSeat seat = row.GetSeat(SeatOrder[k]);
                        if (SeatOrder[k] != CouncilSeatKind.Treasurer && SeatTask[k] != CouncilTask.None
                            && Works.Council.SeatValid(world, b, player, seat) && seat.Task == CouncilTask.None)
                        {
                            values["seat"] = SeatRu[k];
                            values["task"] = TaskRu[k];
                            Target(v, "seat", (ulong)SeatOrder[k]);
                            return true;
                        }
                    }

                    return false;
                case "child_unmarried":
                {
                    // Not only the first lesson (A-05): every child of age without a spouse keeps the line alive (play/fix).
                    CharacterId child = Heir(world, player);
                    if (child.IsNone)
                    {
                        return false;
                    }

                    values["heir"] = Sheets.CharacterName(world, child);
                    Target(v, "character", child.Packed);
                    return true;
                }

                case "ruler_unmarried":
                {
                    ref CharacterRow me = ref world.Characters.Get(player);
                    if (!me.PrimarySpouse.IsNone || world.Date.YearsSince(me.Birth) < 16 || world.Date.YearsSince(me.Birth) > 60)
                    {
                        return false;
                    }

                    Target(v, "character", player.Packed);
                    return true;
                }

                case "build_running":
                {
                    // The nearest own construction to finish (a standing note while the clock runs).
                    int best = -1;
                    var list = world.Works.Projects;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (Construction.PayerOf(world, list[i]) == player && (best < 0 || list[i].MonthsLeft < list[best].MonthsLeft
                            || (list[i].MonthsLeft == list[best].MonthsLeft && list[i].Id < list[best].Id)))
                        {
                            best = i;
                        }
                    }

                    if (best < 0 || !world.Counties.Contains(list[best].County))
                    {
                        return false;
                    }

                    values["county"] = Sheets.TitleName(world, world.Counties.Get(list[best].County).Title);
                    values["months"] = list[best].MonthsLeft.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    Target(v, "county", list[best].County.Packed);
                    return true;
                }

                case "steady":
                    values["delta"] = (row.LastBalance >= Fx.Zero ? "+" : "−") + Fx.Abs(row.LastBalance).ToString(1).Replace('.', ',');
                    Target(v, "county", capital.Packed);
                    return true;
                default:
                    return false;
            }
        }

        // Council seats in the order «Совет» names them, with the task a seat is advised to take (play/fix).
        private static readonly CouncilSeatKind[] SeatOrder = { CouncilSeatKind.Treasurer, CouncilSeatKind.Marshal, CouncilSeatKind.Spymaster, CouncilSeatKind.Chaplain, CouncilSeatKind.Envoy };
        private static readonly string[] SeatRu = { "Казначея", "Воеводы", "Соглядатая", "Духовника", "Посланника" };
        private static readonly CouncilTask[] SeatTask = { CouncilTask.Develop, CouncilTask.Defend, CouncilTask.Watch, CouncilTask.Church, CouncilTask.None };
        private static readonly string[] TaskRu = { "обустраивать графство", "укрепить рубеж", "нести дозор", "ладить с церковью", string.Empty };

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

        // A realm county next to an enemy army (A-10; one step stands for «≤ 3 переходах» in the prototype), free of enemies and
        // not besieged, with a holding of the player where the walls can be started now; the first by county index.
        private static HoldingId ThreatenedWalls(World world, BalanceTables b, CharacterId player)
        {
            HoldingId best = HoldingId.None;
            int bestIndex = int.MaxValue;
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow army = ref world.Armies.Get(a);
                if (!world.Counties.Contains(army.Location) || !Alerts.AreEnemies(world, army.Owner, player) || army.Location.Index >= world.Adjacency.SlotCount)
                {
                    continue;
                }

                foreach (MK.Sim.Map.CountyLink link in world.Adjacency.Neighbours(army.Location))
                {
                    CountyId c = link.To;
                    if (!world.Counties.Contains(c) || c.Index >= bestIndex || !Alerts.InRealm(world, player, c) || EnemyIn(world, player, c)
                        || !world.Wars.PeekCounty(c.Index).Besieger.IsNone)
                    {
                        continue;
                    }

                    ref CountyRow row = ref world.Counties.Get(c);
                    for (int s = 0; s < CountyRow.HoldingSlots; s++)
                    {
                        HoldingId hid = row.GetHolding(s);
                        if (world.Holdings.Contains(hid) && Construction.CheckBuild(world, b, player, hid, b.Works.WallsLine, out _) == BuildRefusal.None)
                        {
                            best = hid;
                            bestIndex = c.Index;
                            break;
                        }
                    }
                }
            }

            return best;
        }

        private static bool EnemyIn(World world, CharacterId player, CountyId c)
        {
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow army = ref world.Armies.Get(a);
                if (army.Location == c && Alerts.AreEnemies(world, army.Owner, player))
                {
                    return true;
                }
            }

            return false;
        }

        // At war for 3 months or more with the enemy side ahead in battle and goal score (A-13): that war, else none.
        private static WarId Losing(World world, CharacterId player)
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
                    return id;
                }
            }

            return WarId.None;
        }
    }
}
