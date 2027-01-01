using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Economy;
using MK.Sim.Events;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The offer to call the banners (23 §2.2, §7.3): one answer — the query <c>muster_offer</c>, the field <c>muster</c> of the
    /// events of a war, and the sign <c>map.me.muster</c>. Read-only and outside the hash: the men, the days and the right to call
    /// come from <see cref="Mobilization.Status"/> and <see cref="Mobilization.Plan"/>, the enemy — through the fog of the map.
    /// </summary>
    public sealed partial class Session
    {
        private static readonly HashSet<ulong> NoneSpotted = new HashSet<ulong>();
        private bool _musterShown;
        private int _musterShownOn = -1;

        /// <summary>What the offer is asked about; nothing set — every war of the player.</summary>
        private struct MusterAsk
        {
            /// <summary>The war of the window; none — the one with the biggest known enemy army.</summary>
            public WarId War;

            /// <summary>The enemy army of the window: its men are named there already.</summary>
            public ArmyId Army;

            /// <summary>The defender of a war not declared yet.</summary>
            public CharacterId Target;

            /// <summary>The muster point the page asks about; none — the point of the rule.</summary>
            public CountyId Point;

            /// <summary>The war of an ally not joined yet: no enemy line.</summary>
            public bool Join;

            /// <summary>The war came with the crown.</summary>
            public bool Inherited;

            /// <summary>The window says what the enemy wants.</summary>
            public bool Stake;

            /// <summary>The report of a battle: the enemy is in it already.</summary>
            public bool NoEnemy;

            /// <summary>There is no war yet: «can» tells of the day after the word is given.</summary>
            public bool NotYet => Join || !Target.IsNone;
        }

        private MusterStatus Muster => Mobilization.Status(World, Balance, Rules!, Player);

        // Two rulers on the two sides of one war, each in it by himself.
        private bool Opposed(WarId war, CharacterId who)
        {
            WarSide mine = World.Wars.DirectSide(war, Player);
            return mine != WarSide.None && World.Wars.DirectSide(war, who) == WarQueries.Opposite(mine);
        }

        // ------------------------------------------------------------------ the sign of the war strip

        // The day the offer appeared: the sign blinks on it and then stands still. Lived day by day, so a replayed save has it too.
        private void UpdateMusterSign()
        {
            bool show = Rules != null && Muster.Show;
            if (show && !_musterShown)
            {
                _musterShownOn = World.Date.Days;
            }

            _musterShown = show;
        }

        // «Повод» in words (23 §2.1); null — there is none.
        private static string? CauseRu(MusterCause cause) => cause == MusterCause.War ? "Идёт война" : cause == MusterCause.Threat ? "Великое войско рядом" : null;

        private void WriteMusterSign(JsonOut o)
        {
            if (Rules == null)
            {
                o.Key("muster").Null();
                return;
            }

            MusterStatus s = Muster;
            o.Key("muster").Obj().Prop("show", s.Show).Prop("causeRu", CauseRu(s.CauseKind)).Prop("homeMen", s.Home)
                .Prop("pulse", s.Show && _musterShownOn == World.Date.Days).End();
        }

        // ------------------------------------------------------------------ the field «muster» of the events

        /// <summary>
        /// The short form at an event of a war. In a window it is there while the war goes on (the forces are worth seeing even when
        /// there is nobody to call); a toast carries it only with a living offer, and then it stays (<c>keep</c>).
        /// </summary>
        private void WriteMusterProp(JsonOut o, string kind, in MusterAsk ask)
        {
            if (Rules == null || !World.Wars.IsAtWar(Player))
            {
                return;
            }

            bool toast = kind.Length > 0 && _settings.Mode(kind) == "toast";
            if (toast && !Muster.Show)
            {
                return;
            }

            WriteMuster(o.Key("muster"), ask, false);
            if (toast)
            {
                o.Prop("keep", true).Prop("keepWhile", "muster");
            }
        }

        // A lost battle of a war that goes on: how many more may come.
        private void WriteMusterAgain(JsonOut o, string kind, bool won)
        {
            if (won || Rules == null || !World.Wars.IsAtWar(Player))
            {
                return;
            }

            MusterStatus s = Muster;
            if (s.Show)
            {
                o.Key("musterAgain").Obj().Prop("show", true).Prop("homeMen", s.Home).Prop("textRu", "Дома ещё " + Thousands(s.Home) + Ru.Men(s.Home).Substring(Ru.Int(s.Home).Length)).End();
                WriteMusterProp(o, kind, new MusterAsk { NoEnemy = true });
            }
        }

        // ------------------------------------------------------------------ «Вести» that call to a war

        // The option joins a war of an ally, and there is one to join today.
        private bool JoinsWar(EventOptionDef d)
        {
            foreach (EventTermDef t in d.Effects)
            {
                if (t.Kind == "join_war" && !EventEngine.JoinableWar(World, Player, EventEngine.ByKey(World, t.Character)).IsNone)
                {
                    return true;
                }
            }

            return false;
        }

        private EventDef? EventDefOf(int instance)
        {
            foreach (EventInstance i in World.Events.Active)
            {
                if (i.Id == instance)
                {
                    return World.EventCatalog.Find(i.Def);
                }
            }

            return null;
        }

        // The event «event»: its options are sent along only when one of them goes to war.
        private void WriteJoinOptions(JsonOut o, int instance)
        {
            EventDef? d = Rules == null ? null : EventDefOf(instance);
            bool any = false;
            for (int i = 0; d != null && i < d.Options.Count; i++)
            {
                any |= JoinsWar(d.Options[i]);
            }

            if (!any)
            {
                return;
            }

            o.Key("options").Arr();
            for (int i = 0; i < d!.Options.Count; i++)
            {
                o.Obj().Prop("index", i).Prop("labelRu", d.Options[i].LabelRu);
                WriteJoinOption(o, d.Options[i]);
                o.End();
            }

            o.End();
        }

        private void WriteJoinOption(JsonOut o, EventOptionDef d)
        {
            if (Rules != null && JoinsWar(d))
            {
                o.Prop("musterOptionRu", "Вступить и созвать всех");
                WriteMuster(o.Key("muster"), new MusterAsk { Join = true }, false);
            }
        }

        // The query «events»: the cards of the sim, with the offer at the options that go to war.
        private string EventsJson()
        {
            List<EventCard> cards = EventViews.Open(World, Player, Namer);
            var o = new JsonOut();
            o.Arr();
            foreach (EventCard c in cards)
            {
                EventDef? d = EventDefOf(c.Instance);
                o.Obj();
                foreach (KeyValuePair<string, JsonValue> m in JsonValue.Parse(Dto(c)).Members)
                {
                    o.Key(m.Key);
                    if (m.Key != "options" || d == null)
                    {
                        Write(o, m.Value);
                        continue;
                    }

                    o.Arr();
                    for (int i = 0; i < m.Value.Items.Count; i++)
                    {
                        o.Obj();
                        foreach (KeyValuePair<string, JsonValue> p in m.Value.Items[i].Members)
                        {
                            o.Key(p.Key);
                            Write(o, p.Value);
                        }

                        WriteJoinOption(o, d.Options[i]);
                        o.End();
                    }

                    o.End();
                }

                o.End();
            }

            o.End();
            return o.ToString();
        }

        // ------------------------------------------------------------------ the query

        /// <summary>
        /// <c>muster_offer</c>: <c>{}</c> — for the sign and the window «Созыв»; <c>{war}</c> — for the window of this war;
        /// <c>{cb, target}</c>, as in <c>declare_war</c>, — for the question «Объявить войну?». With <c>point</c> («cty.…») the days,
        /// the men and «Ближние» are of that muster point, and the answer names it back.
        /// </summary>
        private void QMusterOffer(JsonOut o, JsonValue args)
        {
            if (Rules == null)
            {
                o.Obj().Prop("show", false).Prop("can", false).Prop("whyNotRu", "Войны в этой партии нет").End();
                return;
            }

            var ask = new MusterAsk { Stake = true, Point = County(args.Str("point")) };
            if (args.Str("cb") != null)
            {
                if (!Enum.TryParse(args.Str("cb"), out CasusBelli cb))
                {
                    o.Obj().Prop("show", false).Prop("can", false).Prop("whyNotRu", "Неизвестное Право меча").End();
                    return;
                }

                string? why = WarDiplomacy.CheckDeclare(World, Rules, Player, cb, Title(args.Str("target")), out CharacterId defender);
                if (why != null || defender.IsNone)
                {
                    o.Obj().Prop("show", false).Prop("can", false).Prop("whyNotRu", Ru.Reason(why)).End();
                    return;
                }

                ask.Target = defender;
            }
            else if (args.Str("war") != null)
            {
                WarId war = WarId.FromPacked(ParseH(args.Str("war")));
                ask.War = World.Wars.Wars.Contains(war) ? war : WarId.None;
            }

            WriteMuster(o, ask, true);
        }

        private void WriteMuster(JsonOut o, in MusterAsk ask, bool full)
        {
            World w = World;
            MusterStatus s = Muster;
            UnitCatalog cat = Rules!.Catalog;

            // The war is a word away: the same rule as of the sign, less the war itself.
            int least = Math.Max(1, cat.MinCardMen);
            CountyId point = ask.Point.IsNone ? Mobilization.MusterPoint(w, Rules, Player) : ask.Point;
            string? refusal = ask.Point.IsNone ? s.Refusal : Mobilization.CheckRaise(w, Balance, Rules, Player, Mobilization.WhoAll, ask.Point);
            bool can = ask.NotYet ? s.Home >= least : refusal == null;
            bool show = ask.NotYet ? can && s.Home >= (cat.OfferMinHomeShare * s.Full).CeilToInt() : s.Show;
            string? whyNot = can ? null : RefusalRu(ask.NotYet ? "no men to raise" : refusal, point);

            MusterEnemy foe = ask.Join || ask.NoEnemy ? default : EnemyOf(ask);
            WarId war = !ask.War.IsNone ? ask.War : foe.War;
            string? cause = ask.Join ? "Идёт война союзника"
                : ask.Inherited && foe.Name != null ? "Вам досталась война с " + WithWhom(war)
                : ask.NotYet ? "Идёт война" : CauseRu(s.CauseKind);

            o.Obj().Prop("show", show).Prop("can", can).Prop("whyNotRu", whyNot).Prop("causeRu", cause)
                .Prop("stakeRu", ask.Stake && !ask.NotYet ? StakeRu(war) : null);
            WriteMusterEnemy(o, foe);
            int field = FieldMen();
            o.Key("field").Obj().Prop("men", field).End();

            var plan = new List<MusterPlanRow>();
            Mobilization.PlanCall(w, Balance, Rules, Player, Mobilization.WhoAll, ask.Point, plan);

            o.Key("home").Obj().Prop("men", s.Home).Prop("shires", plan.Count).Prop("absentRu", RebelsAbsent() ? "не придут: люди мятежника" : null).End();

            RulerRow ru = w.Rulers.Contains(Player) ? w.Rulers.Get(Player) : default;
            Fx income = MonthlyNet(Books(out _), ru.LastBalance);

            // The retinue at home answers the call too (the court on the map is in the field already).
            int retinue = Mobilization.FreeMenAtArms(w, Rules, Player);
            int coming = retinue + MenOf(plan);
            o.Key("options").Arr();
            WriteMusterOption(o, "all", s.Repeat ? "Созвать подмогу" : "Созвать всех", plan, retinue, show, full, income, ru.Gold, point);

            // «Ближних» is a choice only while it is another call than «всех»: nobody near, or everybody is near — no button.
            // The words «Вступить и созвать всех» and «Объявить и созвать всех» name one call, and there is no second one there.
            if (!ask.NotYet && can && Mobilization.CheckRaise(w, Balance, Rules, Player, Mobilization.WhoNear, ask.Point) == null)
            {
                var near = new List<MusterPlanRow>();
                Mobilization.PlanCall(w, Balance, Rules, Player, Mobilization.WhoNear, ask.Point, near);
                if (MenOf(near) < MenOf(plan))
                {
                    WriteMusterOption(o, "near", "Ближних", near, retinue, show, full, income, ru.Gold, point);
                }
            }

            o.End();
            if (full)
            {
                o.Key("noMusterRu").Null().Prop("incomeMonth", income, 1).Prop("treasury", ru.Gold, 0).Prop("serveRu", ServeRu()).Key("harvestRu").Null();
                o.Prop("textRu", (cause == null ? "Мир" : cause) + ". В поле " + Thousands(field) + ", дома " + Thousands(s.Home) + ".");
                if (!ask.NotYet)
                {
                    WriteMusterPoints(o, ask, foe, point, coming, retinue);
                }
            }

            o.End();
        }

        private static int MenOf(List<MusterPlanRow> plan)
        {
            int n = 0;
            foreach (MusterPlanRow r in plan)
            {
                n += r.Men;
            }

            return n;
        }

        private void WriteMusterOption(JsonOut o, string who, string name, List<MusterPlanRow> plan, int retinue, bool show, bool full, Fx income, Fx gold, CountyId point)
        {
            int men = MenOf(plan), first = int.MaxValue, last = 0;
            foreach (MusterPlanRow r in plan)
            {
                first = Math.Min(first, r.Days);
                last = Math.Max(last, r.Days);
            }

            // How long the purse lasts once the called men are paid: the purse by what it loses each month — the pay less the
            // income of today. An income that covers the pay is said in words: the purse does not melt, and a count of months
            // would read as a term. With no offer worth making there is no such talk: a handful of men is paid for centuries.
            Fx cost = EconomyMath.LevyUpkeep(Balance.Economy, men, Balance.Economy.PriceIndexAt(World.Date.Year));
            Fx drain = cost - income;
            bool covered = show && cost > Fx.Zero && drain <= Fx.Zero;
            o.Obj().Prop("who", who).Prop("nameRu", name).Prop("men", men + retinue);
            NumOrNull(o, "firstDays", plan.Count > 0 ? first : (int?)null);
            NumOrNull(o, "lastDays", plan.Count > 0 ? last : (int?)null);
            o.Prop("goldPerMonth", cost, 1);
            NumOrNull(o, "monthsAffordable", show && cost > Fx.Zero && !covered ? (Fx.Max(Fx.Zero, gold) / drain).FloorToInt() : (int?)null);
            o.Prop("purseRu", covered ? "Доход покрывает плату" : null).Key("warnRu").Null();
            if (full)
            {
                // «Отобьёмся» is of the next package (23 §9).
                o.Prop("supplyRu", CallSupplyRu(point, men + retinue)).Key("chance").Null().Key("chanceTextRu").Null();
            }

            o.End();
        }

        // ------------------------------------------------------------------ the muster point (23 §2.3, §2.5)

        // The refusal of the engine in words; the place of «enemy at the muster point» is named.
        private string RefusalRu(string? why, CountyId point)
            => why == "enemy at the muster point" && World.Counties.Contains(point)
                ? "В графстве " + ShortName(CountyName(point)) + " стоит враг — там не собраться" : Ru.Reason(why);

        private void WriteMusterPoints(JsonOut o, in MusterAsk ask, in MusterEnemy foe, CountyId point, int coming, int retinue)
        {
            o.Prop("point", point.IsNone ? null : CountyKey(point)).Key("points").Arr();
            CountyId rule = Mobilization.MusterPoint(World, Rules!, Player);
            var plan = new List<MusterPlanRow>();
            foreach (CountyId c in MusterPoints(rule, ask.Point, foe))
            {
                string? why = Mobilization.CheckPoint(World, Player, c);
                int? days = EnemyDays(foe, c);
                int? by = null;
                if (days.HasValue)
                {
                    by = 0;
                    if (why == null)
                    {
                        Mobilization.PlanCall(World, Balance, Rules!, Player, Mobilization.WhoAll, c, plan);
                        by = retinue + MenOf(plan.FindAll(r => r.Days <= days.Value));
                    }
                }

                string? note = why != null || !days.HasValue ? null
                    : days.Value == 0 ? "враг уже здесь"
                    : "враг дойдёт за " + Ru.Days(days.Value) + "; к тому дню " + (by >= coming ? "соберутся все" : "соберётся " + Thousands(by!.Value) + " из " + Thousands(coming));
                o.Obj().Prop("county", CountyKey(c)).Prop("nameRu", ShortName(CountyName(c))).Prop("noteRu", note);
                NumOrNull(o, "enemyDays", days);
                NumOrNull(o, "menByThen", by);
                o.Prop("supplyRu", why == null ? CallSupplyRu(c, coming) : null).Prop("isDefault", c == rule).Prop("ok", why == null).Prop("whyNotRu", why == null ? null : RefusalRu(why, c)).End();
            }

            o.End();
        }

        // The point of the rule, the capital when it is not the one, two counties of the domain with the biggest levy and the
        // free one nearest to the enemy: the point of the rule and up to three more, and the one the page asks about.
        private List<CountyId> MusterPoints(CountyId rule, CountyId asked, in MusterEnemy foe)
        {
            const int Most = 4;
            var list = new List<CountyId>();
            var own = new List<CountyId>();
            Mobilization.DomainCounties(World, Player, own);
            own.RemoveAll(c => World.Counties.Get(c).Tenure != CountyTenure.Direct);
            if (rule.IsNone || own.Count == 0)
            {
                return list;
            }

            list.Add(rule);
            CountyId capital = WarQueries.Capital(World, Player);
            if (own.Contains(capital) && capital != rule)
            {
                list.Add(capital);
            }

            CountyId near = CountyId.None;
            int best = int.MaxValue;
            foreach (CountyId c in own)
            {
                int? d = Mobilization.CheckPoint(World, Player, c) == null ? EnemyDays(foe, c) : null;
                if (d < best)
                {
                    best = d!.Value;
                    near = c;
                }
            }

            own.Sort((a, b) =>
            {
                int k = WarMath.CountyLevy(World, Balance, Rules!, b).CompareTo(WarMath.CountyLevy(World, Balance, Rules!, a));
                return k != 0 ? k : a.Index.CompareTo(b.Index);
            });
            int big = 0;
            foreach (CountyId c in own)
            {
                if (big < 2 && list.Count < Most && !list.Contains(c))
                {
                    list.Add(c);
                    big++;
                }
            }

            if (!near.IsNone && list.Count < Most && !list.Contains(near))
            {
                list.Add(near);
            }

            if (own.Contains(asked) && !list.Contains(asked))
            {
                list.Add(asked);
            }

            return list;
        }

        // Days until the first of the enemy armies the player knows of could stand at the county: its road, and the camp the
        // host does not leave before its day. Null — no enemy army is known, or there is no road.
        private int? EnemyDays(in MusterEnemy foe, CountyId to)
        {
            int? best = null;
            if (foe.Armies == null)
            {
                return null;
            }

            foreach (ArmyId id in foe.Armies)
            {
                int d = RoadDays(id, to);
                if (d < 0)
                {
                    continue;
                }

                d = d == 0 ? 0 : d + HostWait(id);
                best = best.HasValue ? Math.Min(best.Value, d) : d;
            }

            return best;
        }

        // Days of the road of an army to a county, the started step counted; 0 — it stands there; −1 — there is no road.
        private int RoadDays(ArmyId id, CountyId to)
        {
            ArmyRow a = World.Armies.Get(id);
            if (a.NextCounty.IsNone && a.Location == to)
            {
                return 0;
            }

            PathTo(a.NextCounty.IsNone ? a.Location : a.NextCounty, to, out Fx days);
            Fx left = a.NextCounty.IsNone ? Fx.Zero : Fx.Max(Fx.Zero, a.StepDays - a.StepProgress);
            return days == Fx.MaxValue ? -1 : Math.Max(1, (days + left).CeilToInt());
        }

        // Days the Great Army still stands in its camp after it declared its war (23 §6.3); 0 — it may march.
        private int HostWait(ArmyId id)
        {
            HostRow h = World.Wars.Ext.Attack.Host;
            return h.Formed && h.Army == id ? Math.Max(0, h.MarchOn.Days - World.Date.Days) : 0;
        }

        // ------------------------------------------------------------------ «Свой припас»

        private string? CallSupplyRu(CountyId point, int coming)
        {
            int days = Rules!.Catalog.OwnFoodDays;
            string? after = point.IsNone || days <= 0 ? null : AfterOwnFoodRu(point, coming + TotalMenIn(point, Player), days);
            return after == null ? null : "Свой припас — " + Ru.Days(days) + ". " + after;
        }

        /// <summary>«Свой припас — ещё 5 дней…» of an army called by the banners; null — it eats by the ordinary rules.</summary>
        private string? FoodRu(ArmyId id)
        {
            int days = Rules == null ? 0 : Mobilization.OwnFoodDaysLeft(World, Rules, id);
            if (days <= 0)
            {
                return null;
            }

            CountyId at = World.Armies.Get(id).Location;
            string? after = AfterOwnFoodRu(at, TotalMenIn(at, Player), days);
            return "Свой припас — ещё " + Ru.Days(days) + (after == null ? string.Empty : ". " + after);
        }

        // What the county feeds on the day the own food is over, when that is less than the men who stand there.
        private string? AfterOwnFoodRu(CountyId at, int men, int days)
        {
            CountyRow c = World.Counties.Get(at);
            int month = World.Date.AddDays(days).Month;
            int limit = WarMath.SupplyLimit(Balance, Rules!, c, month).FloorToInt();
            bool winter = Rules!.IsWinterMonth(month) && (Rules.WinterRegionMask & (1 << (int)c.Region)) != 0;
            return men <= limit ? null : "Потом " + ShortName(CountyName(at)) + (winter ? " зимой" : string.Empty) + " прокормит " + Thousands(limit);
        }

        /// <summary>The men of a ruler the county has to feed: an army that eats its own food is not among them (23 §2.5).</summary>
        internal int EatersIn(CountyId county, CharacterId owner)
        {
            int n = 0;
            foreach (ArmyId id in World.Armies)
            {
                ArmyRow a = World.Armies.Get(id);
                if (a.Owner == owner && a.Location == county && (Rules == null || Mobilization.OwnFoodDaysLeft(World, Rules, id) <= 0))
                {
                    n += a.Men;
                }
            }

            return n;
        }

        // «У нас в поле»: every army of the player, the «Двор» too, the men who have come and those on the road (23 §8.1: at the
        // start of a war it reads «в поле 400» — the household that stands on the map). The levy alone is MusterStatus.Field.
        private int FieldMen()
        {
            int n = 0;
            foreach (ArmyId id in World.Armies)
            {
                ArmyRow a = World.Armies.Get(id);
                if (a.Owner == Player)
                {
                    n += a.Men + ArmyUnits.PendingMen(World, id, -1);
                }
            }

            return n;
        }

        private static void NumOrNull(JsonOut o, string key, int? n)
        {
            if (n.HasValue)
            {
                o.Prop(key, n.Value);
            }
            else
            {
                o.Key(key).Null();
            }
        }

        // «Срок фирда 60 дней, тэнов 90…» by units.yaml.
        private string? ServeRu()
        {
            UnitCatalog cat = Rules!.Catalog;
            if (cat.Sets.Count == 0 || !World.Characters.Contains(Player))
            {
                return null;
            }

            UnitSetDef set = cat.SetOf(World.Characters.Get(Player).Culture) ?? cat.Sets[0];
            int fyrd = cat.Kind(set.Role[UnitCatalog.Fyrd])?.ServeDays ?? 0;
            int thegns = cat.Kind(set.Role[UnitCatalog.Thegns])?.ServeDays ?? 0;
            return fyrd <= 0 ? null
                : "Срок фирда " + Ru.Days(fyrd) + (thegns > 0 ? ", тэнов " + Ru.Int(thegns) : string.Empty) + ". После срока десятая часть уходит каждый месяц.";
        }

        // A vassal of the player fights against him: his men are not in the count.
        private bool RebelsAbsent()
        {
            if (!World.Wars.IsAtWar(Player))
            {
                return false;
            }

            foreach (CharacterId v in World.Indexes.VassalsOf(World, Player))
            {
                if (!WarQueries.EnemyWar(World, v, Player).IsNone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>What the attacker wants of us: the goal of the war, a few words without «чего хотят»; null when the war is not against us.</summary>
        private string? StakeRu(WarId war)
        {
            if (war.IsNone || !World.Wars.Wars.Contains(war))
            {
                return null;
            }

            WarRow r = World.Wars.Wars.Get(war);
            if (!InMyRealm(r.Defender) || r.Attacker == Player)
            {
                return null;
            }

            switch (r.CasusBelli)
            {
                case CasusBelli.GreatHost: return "стан и дань";
                case CasusBelli.Independence: return "независимость";
                case CasusBelli.Overthrow: return "ваш престол";
                case CasusBelli.Subjugation: return "вашу присягу";
                case CasusBelli.Retaliation: return "возмездие";
                default: return World.Titles.Contains(r.Target) ? TitleName(r.Target) : Ru.Cb(r.CasusBelli);
            }
        }

        // ------------------------------------------------------------------ the enemy through the fog

        private struct MusterEnemy
        {
            public WarId War;

            public string? Name;

            /// <summary>The men, counted exactly; null — not known to a man.</summary>
            public int? Men;

            public string? MenText;

            public string? Where;

            public int? Days;

            public bool Known;

            /// <summary>The armies the player knows the place of; null — none.</summary>
            public List<ArmyId>? Armies;

            /// <summary>«Выступят не раньше 21 ноября»: the Great Army stands in its camp; null — nothing holds it.</summary>
            public string? MarchOn;

            /// <summary>The known men are not all he has: his levy is still at home. Null — nothing to add.</summary>
            public string? Rest;
        }

        private static void WriteMusterEnemy(JsonOut o, in MusterEnemy e)
        {
            if (e.Name == null)
            {
                o.Key("enemy").Null();
                return;
            }

            o.Key("enemy").Obj().Prop("nameRu", e.Name);
            NumOrNull(o, "men", e.Men);
            o.Prop("menTextRu", e.MenText).Prop("whereRu", e.Where);
            NumOrNull(o, "daysToUs", e.Days);
            o.Prop("marchOnRu", e.MarchOn).Prop("known", e.Known).Prop("restRu", e.Rest).End();
        }

        // The armies of the other side the player knows of, all together; the place and the road are of the biggest of them.
        // An army known by rumour only, or not at all, gives no number. The window «Враг у границы» speaks of its own army.
        private MusterEnemy EnemyOf(in MusterAsk ask)
        {
            World w = World;
            var e = default(MusterEnemy);
            ArmyId best = ArmyId.None;
            bool exact = true;
            int most = -1;
            int sum = 0;
            bool apart = false;
            CountyId first = CountyId.None;
            CharacterId top = ask.Target.IsNone ? CharacterId.None : WarQueries.TopLiege(w, ask.Target);

            // Повод «Великое войско рядом»: no war yet, the enemy is the Great Army itself, its forage parties too.
            CharacterId host = ask.NotYet || Mobilization.Cause(w, Rules!, Player) != MusterCause.Threat ? CharacterId.None : w.Wars.Ext.Attack.Host.Leader;
            ComputeFog();
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                if (RaidIndex(id) >= 0 && (host.IsNone || a.Owner != host) || InMyRealm(a.Owner) && WarQueries.EnemyWar(w, Player, a.Owner).IsNone)
                {
                    continue;
                }

                WarId war = !top.IsNone || !host.IsNone ? WarId.None : ask.War.IsNone ? WarQueries.EnemyWar(w, Player, a.Owner) : ask.War;
                bool foe = !host.IsNone ? a.Owner == host
                    : !top.IsNone ? WarQueries.TopLiege(w, a.Owner) == top
                    : !war.IsNone && WarQueries.SideOf(w, war, a.Owner) is WarSide side && side != WarSide.None && side == WarQueries.Opposite(WarQueries.SideOf(w, war, Player));
                string? vis = foe ? id == ask.Army ? "exact" : ArmyVis(id, a, "enemy", NoneSpotted) : null;
                if (vis != "exact" && vis != "seen")
                {
                    continue;
                }

                (e.Armies ??= new List<ArmyId>()).Add(id);

                // the army of the window «Враг у границы» — with the number of its own text
                int men = id == ask.Army ? a.Men : SeenMen(id, a) + ArmyUnits.PendingMen(w, id, -1);
                if (ask.Army.IsNone)
                {
                    sum += men;
                    exact &= vis == "exact";
                    apart |= !first.IsNone && first != a.Location;
                    first = first.IsNone ? a.Location : first;
                }

                if (id == ask.Army || (best != ask.Army || best.IsNone) && men > most)
                {
                    best = id;
                    most = men;
                    e.War = war;
                }
            }

            if (e.War.IsNone && top.IsNone && host.IsNone)
            {
                e.War = ask.War.IsNone ? FirstWar() : ask.War;
            }

            CharacterId leader = !host.IsNone ? host : EnemyLeader(e.War);
            e.Name = !ask.Target.IsNone ? ShortName(SideName(ask.Target)) : leader.IsNone ? null : Name(leader);
            if (best.IsNone || e.Name == null)
            {
                e.MenText = "Сколько у врага воинов, неизвестно";
                return e;
            }

            bool own = !ask.Army.IsNone && best == ask.Army;
            int all = own ? most : sum;
            exact = own || exact;
            apart &= !own;
            ArmyRow b = w.Armies.Get(best);
            e.Known = true;
            e.Men = exact ? all : (int?)null;
            e.MenText = exact ? null : "У врага около " + MenText(all, "seen").Replace("≈ ", string.Empty, StringComparison.Ordinal) + " воинов";
            // Коротко: окно «Война!» держит норму слов (docs/play/text-budget.json), а предложного падежа у названий нет.
            e.Where = (apart ? "больше всего — " : b.NextCounty.IsNone ? "стоят: " : "идут, сейчас: ") + ShortName(CountyName(b.Location));
            e.Days = DaysToUs(b);
            e.MarchOn = HostWait(best) > 0 ? "Выступят не раньше " + Ru.DayMonth(w.Wars.Ext.Attack.Host.MarchOn) : null;

            // The armies on the map are a part, not the whole, while the levy of the enemy is at home: the same rule as of our
            // own sign «Созвать» (units.yaml → muster.offer_min_home_share), told in words — the fog gives no number.
            CharacterId head = !top.IsNone ? top : leader;
            if (!ask.Inherited && LevyStillAtHome(head))
            {
                e.Rest = "Ополчение врага ещё дома";
            }

            return e;
        }

        private bool LevyStillAtHome(CharacterId ruler)
        {
            if (ruler.IsNone || !World.Rulers.Contains(ruler))
            {
                return false;
            }

            UnitCatalog cat = Rules!.Catalog;
            int full = Mobilization.RealmLevyMen(World, Balance, Rules, ruler);
            int home = Mobilization.CallableLevy(World, Balance, Rules, ruler);
            return home >= Math.Max(Math.Max(1, cat.MinCardMen), (cat.OfferMinHomeShare * full).CeilToInt());
        }

        private WarId FirstWar()
        {
            foreach (WarId w in World.Wars.Wars)
            {
                if (World.Wars.DirectSide(w, Player) != WarSide.None)
                {
                    return w;
                }
            }

            return WarId.None;
        }

        // The leader of the side against the player.
        private CharacterId EnemyLeader(WarId war)
        {
            if (war.IsNone || !World.Wars.Wars.Contains(war))
            {
                return CharacterId.None;
            }

            WarRow r = World.Wars.Wars.Get(war);
            WarSide mine = World.Wars.DirectSide(war, Player);
            mine = mine == WarSide.None ? WarQueries.SideOf(World, war, Player) : mine;
            return mine == WarSide.Attacker ? r.Defender : r.Attacker;
        }

        // «с Хальфданом»: only the form that is safe to build (a man's single name on a hard consonant); the rest stay as they are.
        private string WithWhom(WarId war)
        {
            CharacterId who = EnemyLeader(war);
            string name = Name(who);
            bool safe = name.Length > 2 && name.IndexOf(' ') < 0 && name.IndexOf('-') < 0 && "бвгдзклмнпрстфх".IndexOf(name[name.Length - 1]) >= 0
                && (World.Characters.Get(who).Flags & CharacterFlags.Female) == 0;
            return safe ? name + "ом" : "врагом по имени " + name;
        }

        // The road of the army to the nearest county of ours; 0 — it stands in one; null — there is no road.
        private int? DaysToUs(in ArmyRow a)
        {
            if (MyCounty(a.Location))
            {
                return 0;
            }

            var pf = new Pathfinder();
            pf.Run(World.Adjacency, Rules!.Travel, a.NextCounty.IsNone ? a.Location : a.NextCounty);
            Fx best = Fx.MaxValue;
            foreach (CountyId c in World.Counties)
            {
                if (MyCounty(c) && pf.Reachable(c))
                {
                    best = Fx.Min(best, pf.Distance(c));
                }
            }

            return best == Fx.MaxValue ? (int?)null : Math.Max(1, best.CeilToInt());
        }
    }
}
