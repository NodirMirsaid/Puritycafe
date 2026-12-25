using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Views
{
    /// <summary>View models of the prototype sheets (17 §4.1): S2 county, S3 holding, S6 treasury and council. Read-only.</summary>
    public static class Sheets
    {
        private static readonly string[] StallCodes = { "none", "gold", "raid", "siege", "debt", "waiting" };
        private static readonly string[] SeatCodes = { "envoy", "marshal", "treasurer", "spymaster", "chaplain" };
        private static readonly string[] SeatRu = { "Посланник", "Воевода", "Казначей", "Соглядатай", "Духовник" };
        private static readonly string[] TaskCodes = { "none", "develop", "taxes", "defend", "levy", "watch", "church", "guardCourt", "findSecrets" };
        private static readonly string[] TaskRu = { "Без задачи", "Обустраивать графство", "Собирать подати", "Укрепить рубеж", "Сбор ополчения", "Дозор", "Ладить с церковью", "Беречь двор", "Искать тайны" };
        private static readonly string[] DebtCodes = { "none", "empty", "debt", "deep", "limit" };

        /// <summary>Stall code of a project.</summary>
        public static string Stall(StallReason r) => StallCodes[(int)r];

        /// <summary>Name of a title (Russian form from the content, see <see cref="ViewNames"/>).</summary>
        public static string TitleName(World world, TitleId t) => ViewNames.Title(world, t);

        /// <summary>Name of a character (see <see cref="ViewNames"/>).</summary>
        public static string CharacterName(World world, CharacterId c) => ViewNames.Character(world, c);

        /// <summary>
        /// How <paramref name="viewer"/> holds <paramref name="county"/> (20 §3.1): <c>direct</c> — the own domain, <c>abstract</c> — the
        /// own title under an unnamed ealdorman, <c>vassal</c> — a vassal's; null outside the viewer's realm.
        /// </summary>
        public static string? TenureOf(World world, CharacterId viewer, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId holder = Construction.CountyHolder(world, county);
            if (holder.IsNone)
            {
                return null;
            }

            if (holder == viewer)
            {
                return world.Counties.Get(county).Tenure == CountyTenure.Abstract ? "abstract" : "direct";
            }

            return WarQueries.InRealmOf(world, holder, viewer) ? "vassal" : null;
        }

        /// <summary>County sheet (S2) as seen by <paramref name="viewer"/>.</summary>
        public static CountyView County(World world, BalanceTables b, CharacterId viewer, CountyId county)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            ref CountyRow c = ref world.Counties.Get(county);
            CharacterId holder = Construction.CountyHolder(world, county);
            var v = new CountyView
            {
                Id = county.Packed,
                NameRu = TitleName(world, c.Title),
                Holder = holder.Packed,
                HolderRu = CharacterName(world, holder),
                Tenure = TenureOf(world, viewer, county),
                Development = c.Development,
                DevelopmentLimit = DevelopmentGrowthSystem.Limit(b, c, world.Date.Year),
                GrowthPerYear = DevelopmentGrowthSystem.YearlyDelta(world, b, county, world.Date.Year).ToString(2),
                Control = c.Control,
                Income = EconomyMath.CountyIncome(world, b, county).ToString(2),
                Levy = b.War != null ? WarMath.CountyLevy(world, b, b.War, county).RoundToInt() : 0,
                HoldingSlots = Construction.HoldingSlotsOf(world, b, county),
                AutoBuild = c.AutoBuild,
                Siege = Forecasts.Siege(world, b, county, Forecasts.ReferenceMen, false, Forecasts.ReferenceMartial),
            };
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (world.Holdings.Contains(hid) && world.Holdings.Get(hid).Kind != HoldingKind.Empty)
                {
                    v.Holdings.Add(Holding(world, b, viewer, hid));
                }
            }

            var sites = world.Sites.Sites;
            for (int i = 0; i < sites.Count; i++)
            {
                SiteDef site = sites[i];
                if (site.County != county || site.GreatWork || Construction.SiteTaken(world, county, i + 1))
                {
                    continue;
                }

                v.FreeSites.Add(new SiteView
                {
                    Site = i + 1,
                    Place = site.Place,
                    Kind = site.Kind.ToString().ToLowerInvariant(),
                    NameRu = site.NameRu,
                    Quote = Forecasts.FoundQuote(world, b, viewer, i + 1),
                });
            }

            return v;
        }

        /// <summary>Holding sheet (S3): slots with levels and projects, the «+» options with quotes.</summary>
        public static HoldingView Holding(World world, BalanceTables b, CharacterId viewer, HoldingId holding)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            ref HoldingRow h = ref world.Holdings.Get(holding);
            ref CountyRow c = ref world.Counties.Get(h.County);
            SiteDef? site = world.Sites.Get(h.Site);
            var v = new HoldingView
            {
                Id = holding.Packed,
                NameRu = site != null ? site.NameRu : Forecasts.KindRu(h.Kind),
                Kind = h.Kind.ToString().ToLowerInvariant(),
                Tax = (EconomyMath.HoldingTax(b, h, c) * EconomyMath.ControlFactor(c)).ToString(2),
                U = Fortifications.HoldingU(world, b, h).ToString(2),
                Garrison = Fortifications.HoldingGarrison(world, b, h),
                Burh = Construction.HasBurh(world, b, h),
            };
            for (int s = 0; s < HoldingRow.BuildingSlots; s++)
            {
                ushort packed = h.GetBuilding(s);
                if ((packed & 0xFF) == 0)
                {
                    continue;
                }

                int line = packed >> 8, level = packed & 0xFF;
                var slot = new SlotView { Line = line, LineRu = Forecasts.LineName(b, line), Level = level, LevelRu = Forecasts.LevelName(b, line, level) };
                Project(world, b, holding, line, slot);
                v.Slots.Add(slot);
            }

            // A project of a new line shows in its own slot.
            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Kind == ProjectKind.Build && list[i].Holding == holding && Construction.SlotOf(h, list[i].Line) < 0)
                {
                    var slot = new SlotView { Line = list[i].Line, LineRu = Forecasts.LineName(b, list[i].Line) };
                    Project(world, b, holding, list[i].Line, slot);
                    v.Slots.Add(slot);
                }
            }

            int slots = b.Holding(h.Kind).BuildingSlots;
            while (v.Slots.Count < slots)
            {
                v.Slots.Add(new SlotView());
            }

            for (int line = 0; line < b.Buildings.Count; line++)
            {
                if (b.Buildings[line].CanBuildIn(h.Kind))
                {
                    v.Options.Add(Forecasts.BuildQuote(world, b, viewer, holding, line));
                }
            }

            return v;
        }

        private static void Project(World world, BalanceTables b, HoldingId holding, int line, SlotView slot)
        {
            int i = world.Works.ProjectOf(holding, line);
            if (i < 0)
            {
                return;
            }

            BuildProject p = world.Works.Projects[i];
            slot.MonthsTotal = p.MonthsTotal;
            slot.MonthsDone = p.MonthsTotal - p.MonthsLeft;
            slot.BuildingRu = Forecasts.LevelName(b, p.Line, p.Level);
            slot.Stall = Stall(p.Stall);
            slot.Paid = p.Paid.ToString(2);
            slot.Refund = Construction.RefundOf(b, p);
        }

        /// <summary>
        /// Treasury tab of S6: gold, net, ≤ 5 income and ≤ 5 expense lines from the last pulse, the queue and the plan, «Лучшее вложение».
        /// </summary>
        public static TreasuryView Treasury(World world, BalanceTables b, Simulation? sim, CharacterId ruler)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            var v = new TreasuryView { QueueSize = Construction.QueueSize(b) };
            if (!world.Rulers.Contains(ruler))
            {
                return v;
            }

            ref RulerRow r = ref world.Rulers.Get(ruler);
            v.Gold = r.Gold.ToString(2);
            v.Md12 = r.Md12.ToString(2);
            v.DebtStage = DebtCodes[Math.Min(DebtCodes.Length - 1, (int)r.DebtStage)];
            v.AutoBuild = r.AutoBuild;
            if (sim != null && sim.Economy.TryGetLedger(ruler, out RealmLedger l))
            {
                v.NetMonthly = l.NetWithWar.ToString(2);
                // 17 §4.1 S6: income and expenses in five lines together.
                Line(v.Income, "Свой удел", l.DomainIncome);
                Line(v.Income, "Вассалы и добыча", l.VassalIncome + Fx.Max(Fx.Zero, l.War.OtherNet));
                Line(v.Expenses, "Войско и бурги", l.RetinueUpkeep + l.LevyUpkeep + l.BurhUpkeep + l.War.MercenarySpend + Fx.Max(Fx.Zero, -l.War.OtherNet));
                Line(v.Expenses, "Двор и сюзерен", l.CourtUpkeep + l.PaidToLiege);
                Line(v.Expenses, "Стройки", l.ConstructionSpend + l.GreatWorkSpend - l.War.Construction);
            }
            else
            {
                v.NetMonthly = r.LastBalance.ToString(2);
            }

            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                BuildProject p = list[i];
                if (Construction.PayerOf(world, p) != ruler)
                {
                    continue;
                }

                v.Queue.Add(new ProjectView
                {
                    Id = p.Id,
                    Holding = p.Holding.Packed,
                    County = p.County.Packed,
                    NameRu = p.Kind == ProjectKind.Found ? "Основание: " + (world.Sites.Get(p.Site)?.NameRu ?? string.Empty) : Forecasts.LevelName(b, p.Line, p.Level),
                    Line = p.Kind == ProjectKind.Found ? -1 : p.Line,
                    MonthsDone = p.MonthsTotal - p.MonthsLeft,
                    MonthsTotal = p.MonthsTotal,
                    Monthly = p.Monthly.ToString(2),
                    Stall = Stall(p.Stall),
                    Paid = p.Paid.ToString(2),
                    Refund = Construction.RefundOf(b, p),
                });
            }

            var plans = world.Works.Plans;
            for (int i = 0; i < plans.Count; i++)
            {
                if (plans[i].Ruler == ruler)
                {
                    v.Plan.Add(Forecasts.BuildQuote(world, b, ruler, plans[i].Holding, plans[i].Line));
                }
            }

            // «Лучшее вложение»: the automation's own pick over the whole domain, shown even when the queue is full.
            if (BestInvestment(world, b, ruler, out HoldingId best, out int bestLine))
            {
                v.BestInvestment = Forecasts.BuildQuote(world, b, ruler, best, bestLine);
                v.BestInvestmentHolding = best.Packed;
            }

            return v;
        }

        /// <summary>The best payback income building of the domain (ignoring the queue and the gold).</summary>
        public static bool BestInvestment(World world, BalanceTables b, CharacterId ruler, out HoldingId holding, out int line)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            holding = HoldingId.None;
            line = -1;
            Fx bestCost = Fx.Zero, bestGain = Fx.Zero;
            foreach (TitleId t in world.Indexes.TitlesOf(world, ruler))
            {
                if (!world.Titles.Contains(t) || world.Titles.Get(t).Tier != TitleTier.County)
                {
                    continue;
                }

                CountyId cid = world.Titles.Get(t).Capital;
                if (!world.Counties.Contains(cid))
                {
                    continue;
                }

                ref CountyRow c = ref world.Counties.Get(cid);
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId hid = c.GetHolding(s);
                    if (!world.Holdings.Contains(hid))
                    {
                        continue;
                    }

                    int[] lines = b.Economy.AiBudget.BuildLines;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (Construction.CheckTarget(world, b, ruler, hid, lines[i]) != BuildRefusal.None)
                        {
                            continue;
                        }

                        Fx gain = AutoBuild.Gain(b, world.Holdings.Get(hid), c, lines[i]);
                        if (gain <= Fx.Zero)
                        {
                            continue;
                        }

                        Fx cost = Construction.QuoteBuild(world, b, ruler, hid, lines[i]).Price;
                        if (holding.IsNone || cost * bestGain < bestCost * gain)
                        {
                            holding = hid;
                            line = lines[i];
                            bestCost = cost;
                            bestGain = gain;
                        }
                    }
                }
            }

            return !holding.IsNone;
        }

        private static void Line(List<MoneyLineView> lines, string label, Fx amount)
        {
            if (amount != Fx.Zero && lines.Count < 5)
            {
                lines.Add(new MoneyLineView { LabelRu = label, Amount = amount.ToString(2) });
            }
        }

        /// <summary>Council tab of S6: the five seats with member, skill, task, target and a line of effect.</summary>
        public static CouncilView Council(World world, BalanceTables b, CharacterId ruler)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            var v = new CouncilView();
            if (!world.Rulers.Contains(ruler))
            {
                return v;
            }

            ref RulerRow r = ref world.Rulers.Get(ruler);
            for (int s = 0; s < RulerRow.CouncilSeats; s++)
            {
                var kind = (CouncilSeatKind)s;
                CouncilSeat seat = r.GetSeat(kind);
                bool valid = Works.Council.SeatValid(world, b, ruler, seat);
                var sv = new SeatView
                {
                    Seat = SeatCodes[s],
                    SeatRu = SeatRu[s],
                    Member = valid ? seat.Member.Packed : 0,
                    MemberRu = valid ? CharacterName(world, seat.Member) : string.Empty,
                    Skill = valid ? Works.Council.Skill(world.Characters.Get(seat.Member), kind) : 0,
                    Task = TaskCodes[(int)seat.Task],
                    TaskRu = TaskRu[(int)seat.Task],
                    Target = seat.Target.Packed,
                };
                sv.EffectRu = Effect(world, b, ruler, kind, seat, sv.Skill, valid);
                v.Seats.Add(sv);
            }

            return v;
        }

        /// <summary>What the task would give with <paramref name="member"/> in its seat, before the order: the line of <see cref="Council"/>.</summary>
        public static string TaskEffectRu(World world, BalanceTables b, CharacterId ruler, CharacterId member, CouncilTask task, CountyId target)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            if (task == CouncilTask.None)
            {
                return TaskRu[0]; // no seat to ask: «Без задачи», whoever sits there
            }

            CouncilSeatKind kind = Works.Council.SeatOf(task);
            var seat = new CouncilSeat { Member = member, Task = task, Target = target };
            return Effect(world, b, ruler, kind, seat, Works.Council.Skill(world.Characters.Get(member), kind), true);
        }

        private static int Percent(Fx share) => (share * 100).RoundToInt();

        /// <summary>Russian name of a council task: the word of the seat, the forecast and «Замыслы».</summary>
        public static string TaskName(CouncilTask task) => TaskRu[(int)task];

        private static string Effect(World world, BalanceTables b, CharacterId ruler, CouncilSeatKind kind, in CouncilSeat seat, int skill, bool valid)
        {
            if (!valid)
            {
                return "Место пусто";
            }

            if (skill < b.Works.Council.MinSkill && seat.Task != CouncilTask.None)
            {
                return "Неумел: задача не действует";
            }

            string target = world.Counties.Contains(seat.Target) ? TitleName(world, world.Counties.Get(seat.Target).Title) : string.Empty;
            switch (seat.Task)
            {
                case CouncilTask.Develop:
                {
                    Fx gain = world.Counties.Contains(seat.Target) ? DevelopmentGrowthSystem.TreasurerGain(world, b, seat.Target, world.Date.Year, skill) : Fx.Zero;
                    return gain > Fx.Zero ? "Обжитость: " + target + " +" + Forecasts.Ru(gain, 2) + " к росту в год" : "Обжитость: " + target + " на пределе, задача ничего не прибавит";
                }

                case CouncilTask.Taxes:
                    return "Доход удела +" + Forecasts.Ru(b.Works.Council.TreasurerTaxPerPoint * skill * 100, 1) + " %";
                case CouncilTask.Defend:
                    return target + ": гарнизон +" + (b.Works.Council.MarshalGarrisonPct * 100).RoundToInt() + " %, осада дольше на " + (b.Works.Council.MarshalSiegeSlow * 100).RoundToInt() + " %";
                case CouncilTask.Levy:
                    return target + ": ополчение +" + (b.Works.Council.MarshalLevyPct * 100).RoundToInt() + " %";
                case CouncilTask.Watch:
                    return skill >= b.Works.Council.SpymasterSpotIntrigue ? "Набеги видны заранее" : "Набеги заранее не увидит: нужна Тень " + b.Works.Council.SpymasterSpotIntrigue;
                case CouncilTask.GuardCourt:
                {
                    MK.Sim.Roleplay.RoleplayRules rp = b.Roleplay;
                    return "Защита двора +" + (skill / rp.GuardDefenceDiv) + "; недобрый замысел против вас раскроет до полпути с шансом "
                        + Percent(MK.Sim.Roleplay.Spies.GuardChance(rp, skill)) + " % в месяц";
                }

                case CouncilTask.FindSecrets:
                    return "Каждый месяц шанс " + Percent(MK.Sim.Roleplay.Spies.SeekChance(b.Roleplay, skill)) + " % узнать тайну при дворе или у вассала, если она есть";
                case CouncilTask.Church:
                    return "Благочестие +" + Forecasts.Ru(b.Works.Council.ChaplainPietyPer5 * (skill / 5), 2) + " в месяц";
                default:
                    return kind == CouncilSeatKind.Envoy ? "Посольства — позже" : "Без задачи";
            }
        }
    }
}
