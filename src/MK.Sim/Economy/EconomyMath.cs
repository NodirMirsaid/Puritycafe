using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Pure economy formulas of 11 §6.1–6.3 and §6.6 (no trade yet). Every number comes from
    /// <see cref="BalanceTables"/>; the only literals here are unit conversions (percent → fraction).
    /// </summary>
    public static class EconomyMath
    {
        /// <summary>
        /// Monthly tax of one holding (11 §6.1):
        /// <c>База_типа × М_рельефа × (1 + Обжитость × k) × (1 + Σ%_построек) + Σ плоские_построек</c>.
        /// Building percentages apply to the holding they stand in (and only for the holding kinds in the
        /// line's <c>tax_applies_to</c>). Empty holdings pay nothing.
        /// </summary>
        public static Fx HoldingTax(BalanceTables b, in HoldingRow h, in CountyRow county)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            if (h.Kind == HoldingKind.Empty)
            {
                return Fx.Zero;
            }

            HoldingTypeDef def = b.Holding(h.Kind);
            TerrainDef terrain = b.Terrain(county.Terrain);
            Fx pct = Fx.Zero;
            Fx flat = Fx.Zero;
            for (int s = 0; s < HoldingRow.BuildingSlots; s++)
            {
                ushort packed = h.GetBuilding(s);
                int level = packed & 0xFF;
                if (level == 0)
                {
                    continue;
                }

                BuildingDef bd = b.Buildings[packed >> 8];
                if (level > BuildingDef.MaxLevel)
                {
                    throw new InvalidOperationException("Building level " + level + " above " + BuildingDef.MaxLevel);
                }

                if (bd.TaxAppliesTo(h.Kind))
                {
                    pct += bd.TaxPercent[level - 1];
                    flat += bd.TaxFlat[level - 1];
                }
            }

            Fx devFactor = Fx.One + (b.Economy.DevelopmentTaxPerPoint * county.Development);
            return (def.Tax * terrain.Tax * devFactor * (Fx.One + pct)) + flat;
        }

        /// <summary>Control of a county as a fraction (0..1).</summary>
        public static Fx ControlFactor(in CountyRow county) => Fx.FromRatio(county.Control, 100);

        /// <summary>
        /// Monthly income of a whole county before the holder's multipliers (11 §6.2):
        /// <c>(Σ Налог_вл + торговля[0 в v0]) × Контроль</c>, over all holdings whoever owns them.
        /// </summary>
        public static Fx CountyIncome(World world, BalanceTables b, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref CountyRow c = ref world.Counties.Get(county);
            Fx sum = Fx.Zero;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId h = c.GetHolding(s);
                if (world.Holdings.Contains(h))
                {
                    sum += HoldingTax(b, world.Holdings.Get(h), c);
                }
            }

            return sum * ControlFactor(c);
        }

        /// <summary>
        /// Domain limit (05 §10.3 with 11 §2.3): <c>min(base + ⌊Хоз / d⌋, base_max) + бонус_ранга</c>, capped at
        /// the absolute maximum.
        /// </summary>
        public static int DomainLimit(EconomyConstants e, int stewardship, TitleTier tier)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            int limit = Math.Min(e.DomainLimitBase + (stewardship / e.DomainLimitStewardshipDivisor), e.DomainLimitBaseMax);
            limit += e.DomainLimitRankBonus[(int)tier];
            return Math.Min(limit, e.DomainLimitAbsoluteMax);
        }

        /// <summary>Domain-limit multiplier (11 §6.2): <c>max(floor, 1 − k × лишние_графства)</c>.</summary>
        public static Fx DomainLimitMultiplier(EconomyConstants e, int counties, int limit)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            int excess = Math.Max(0, counties - limit);
            return Fx.Max(e.DomainPenaltyFloor, Fx.One - (e.DomainPenaltyPerExcess * excess));
        }

        /// <summary>
        /// Domain income (11 §6.2): <c>Σ Доход_графства × (1 + k × Хозяйство) × (1 + бонусы_правителя) × Штраф_Предела</c>.
        /// Ruler bonuses (traits, council, modifiers) do not exist yet and are 0.
        /// </summary>
        public static Fx DomainIncome(EconomyConstants e, Fx rawCountyIncome, int stewardship, Fx limitMultiplier)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            Fx stew = Fx.One + (e.StewardshipIncomePerPoint * stewardship);
            return rawCountyIncome * stew * limitMultiplier;
        }

        /// <summary>
        /// Share of an unnamed holder of a county in abstract tenure (11 §6.3): <c>Валовый_доход × Ставка(Ряд сеньора, уклад сеньора)</c>.
        /// There is no person behind it, so no opinion and no autonomy; a real vassal pays <see cref="VassalContracts.TaxShare(World, BalanceTables, Fx, CharacterId, CharacterId, out Fx)"/>.
        /// </summary>
        public static Fx VassalShare(BalanceTables b, Fx vassalGross, in RulerRow liege)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            Fx rate = b.Government(liege.Government).VassalTax[(int)liege.TaxLevel];
            return vassalGross * rate;
        }

        /// <summary>Retinue upkeep (11 §6.6.1): <c>Σ ставка × полки × Индекс_цен × М_уклада</c>.</summary>
        public static Fx RetinueUpkeep(BalanceTables b, in RulerRow r, Fx priceIndex)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            Fx sum = Fx.Zero;
            for (int k = 0; k < b.Economy.RetinueUpkeep.Length; k++)
            {
                sum += b.Economy.RetinueUpkeep[k] * r.GetRegiments((RegimentKind)k);
            }

            return sum * priceIndex * b.Government(r.Government).RetinueGoldMultiplier;
        }

        /// <summary>Upkeep of raised levy (11 §6.6.2): <c>k × численность × Индекс_цен</c>.</summary>
        public static Fx LevyUpkeep(EconomyConstants e, int raisedMen, Fx priceIndex)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return e.LevyUpkeepPerMan * raisedMen * priceIndex;
        }

        /// <summary>Court upkeep (11 §6.6.4): <c>Валовый_доход × Ставка_пышности × М_ранга</c>.</summary>
        public static Fx CourtUpkeep(EconomyConstants e, Fx gross, CourtPomp pomp, TitleTier tier)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return gross * e.CourtRate[(int)pomp] * e.CourtRankMultiplier[(int)tier];
        }

        /// <summary>Upkeep of one regiment of <paramref name="kind"/> (11 §6.6.1): <c>ставка × Индекс_цен × М_уклада</c>.</summary>
        public static Fx RegimentUpkeep(BalanceTables b, RegimentKind kind, Fx priceIndex, int government)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return b.Economy.RetinueUpkeep[(int)kind] * priceIndex * b.Government(government).RetinueGoldMultiplier;
        }

        /// <summary>Hire cost of one regiment of <paramref name="kind"/> (05 §14.2 × Индекс цен, 11 §4.7).</summary>
        public static Fx RegimentHireCost(BalanceTables b, RegimentKind kind, Fx priceIndex)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return b.Economy.RetinueHireCost[(int)kind] * priceIndex;
        }

        /// <summary>
        /// Price of building level <paramref name="level"/> (11 §5.1):
        /// <c>База × Индекс_цен × М_рельефа_построек × max(мин; (1 − k₁ × Хозяйство) × (1 − k₂ × ур. Посада))</c>.
        /// The minimum (60 %) bounds the product of the two discounts.
        /// </summary>
        public static Fx ConstructionCost(BalanceTables b, int level, Fx priceIndex, int terrain, int stewardship, int craftQuarterLevel)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            if (level < 1 || level > BuildingDef.MaxLevel)
            {
                throw new ArgumentOutOfRangeException(nameof(level));
            }

            EconomyConstants e = b.Economy;
            Fx discount = (Fx.One - (e.ConstructionStewardshipDiscount * stewardship)) * (Fx.One - (e.ConstructionCraftQuarterDiscount * craftQuarterLevel));
            discount = Fx.Max(e.ConstructionMinCostShare, discount);
            return e.ConstructionCost[level - 1] * priceIndex * b.Terrain(terrain).BuildCost * discount;
        }

        /// <summary>
        /// Highest level of building line <paramref name="line"/> under government <paramref name="gov"/> (11 §5.2): the
        /// government's <see cref="GovernmentDef.MaxBuildingLevel"/>; a government limited below level 4 may still raise a
        /// line up to its <see cref="BuildingDef.LimitedMaxLevel"/> (tribal palisades: walls level 2).
        /// </summary>
        public static int MaxBuildingLevel(GovernmentDef gov, BuildingDef line)
        {
            if (gov is null)
            {
                throw new ArgumentNullException(nameof(gov));
            }

            if (line is null)
            {
                throw new ArgumentNullException(nameof(line));
            }

            int max = Math.Min(BuildingDef.MaxLevel, gov.MaxBuildingLevel);
            return max > 0 && max < BuildingDef.MaxLevel ? Math.Max(max, Math.Min(BuildingDef.MaxLevel, line.LimitedMaxLevel)) : max;
        }

        /// <summary>
        /// Demand factor of mercenary prices (11 §7.3): <c>min(1 + шаг × компаний в регионе, предел)</c>.
        /// </summary>
        public static Fx MercenaryDemand(MercenaryRules m, int companiesInRegion)
        {
            if (m is null)
            {
                throw new ArgumentNullException(nameof(m));
            }

            return Fx.Min(m.DemandMax, Fx.One + (m.DemandStep * Math.Max(0, companiesInRegion)));
        }

        /// <summary>
        /// Monthly upkeep (retention) of a mercenary company (11 §7.3):
        /// <c>Σ ставок полков × 1,6 × Индекс_цен × Спрос</c>; <paramref name="regimentRates"/> is the Σ of the retinue rates of
        /// its regiments (<see cref="EconomyConstants.RetinueUpkeep"/>). Hook for the war stream: no AI hires companies yet.
        /// </summary>
        public static Fx MercenaryUpkeep(BalanceTables b, Fx regimentRates, Fx priceIndex, int companiesInRegion)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            MercenaryRules m = b.Economy.Mercenaries;
            return regimentRates * m.UpkeepMultiplier * priceIndex * MercenaryDemand(m, companiesInRegion);
        }

        /// <summary>One-off hire price of a company (11 §7.3): <c>3 × Содержание_мес</c>.</summary>
        public static Fx MercenaryHireCost(BalanceTables b, Fx monthlyUpkeep)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return monthlyUpkeep * b.Economy.Mercenaries.HireMonths;
        }

        /// <summary>Price of renewing a contract after its term (11 §7.3: новый наём × 0,5).</summary>
        public static Fx MercenaryRenewalCost(BalanceTables b, Fx monthlyUpkeep)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return MercenaryHireCost(b, monthlyUpkeep) * b.Economy.Mercenaries.RenewalShare;
        }

        /// <summary>True when a realm at <paramref name="stage"/> may hire or renew companies (11 §7.3, §8.1: not from «Долг»).</summary>
        public static bool MercenariesAllowed(BalanceTables b, DebtStage stage)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return stage <= b.Economy.Mercenaries.MaxDebtStage;
        }

        /// <summary>Build time of level <paramref name="level"/> in months (11 §5.1).</summary>
        public static int ConstructionMonths(EconomyConstants e, int level)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return e.ConstructionMonths[level - 1];
        }

        /// <summary>
        /// Next МД12 (moving average of the monthly recurring net over <see cref="EconomyConstants.Md12Months"/> months):
        /// <c>МД12 + (net − МД12) / n</c>.
        /// </summary>
        public static Fx NextMd12(EconomyConstants e, Fx md12, Fx monthlyNet)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return md12 + ((monthlyNet - md12) / e.Md12Months);
        }

        /// <summary>
        /// Scale of the debt stages (11 §8.1 «× МД12»): <c>max(МД12; k × валовый доход/мес)</c>. The lower bound keeps the
        /// stages meaningful for a realm whose МД12 is zero or negative [оценка].
        /// </summary>
        public static Fx DebtScale(EconomyConstants e, Fx md12, Fx monthlyGross)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return Fx.Max(md12, e.DebtScaleMinGrossShare * Fx.Max(Fx.Zero, monthlyGross));
        }

        /// <summary>Debt stage of a treasury (11 §8.1): thresholds 0 / −2 / −6 / −12 × <paramref name="scale"/>.</summary>
        public static DebtStage DebtStageOf(EconomyConstants e, Fx gold, Fx scale)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            if (gold >= Fx.Zero)
            {
                return DebtStage.None;
            }

            Fx debt = -gold;
            if (debt > e.DebtStageLimitMd12 * scale)
            {
                return DebtStage.Limit;
            }

            if (debt > e.DebtStageInsolvencyMd12 * scale)
            {
                return DebtStage.Insolvency;
            }

            return debt > e.DebtStageDebtMd12 * scale ? DebtStage.Debt : DebtStage.Empty;
        }

        /// <summary>Order of court splendour: modest 0 &lt; proper 1 &lt; splendid 2.</summary>
        public static int PompRank(CourtPomp pomp) => pomp == CourtPomp.Modest ? 0 : (pomp == CourtPomp.Proper ? 1 : 2);

        /// <summary>
        /// True when <paramref name="holding"/> is in the personal domain of <paramref name="ruler"/>: the county title is
        /// held by the ruler in direct tenure and the holding has no other owner.
        /// </summary>
        public static bool IsDomainHolding(World world, CharacterId ruler, HoldingId holding)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Holdings.Contains(holding))
            {
                return false;
            }

            ref HoldingRow h = ref world.Holdings.Get(holding);
            if (h.Kind == HoldingKind.Empty || !world.Counties.Contains(h.County))
            {
                return false;
            }

            ref CountyRow c = ref world.Counties.Get(h.County);
            if (c.Tenure != CountyTenure.Direct || !world.Titles.Contains(c.Title))
            {
                return false;
            }

            CharacterId holder = world.Titles.Get(c.Title).Holder;
            return holder == ruler && (h.Owner.IsNone || h.Owner == ruler);
        }

        /// <summary>Highest level of the craft quarter (<c>craft_quarter</c>) in any holding of the county; 0 without one.</summary>
        public static int CraftQuarterLevel(World world, BalanceTables b, in CountyRow county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            int line = b.CraftQuarterLine;
            int best = 0;
            for (int s = 0; s < CountyRow.HoldingSlots && line >= 0; s++)
            {
                HoldingId hid = county.GetHolding(s);
                if (!world.Holdings.Contains(hid))
                {
                    continue;
                }

                ref HoldingRow h = ref world.Holdings.Get(hid);
                for (int k = 0; k < HoldingRow.BuildingSlots; k++)
                {
                    ushort packed = h.GetBuilding(k);
                    if ((packed & 0xFF) > 0 && (packed >> 8) == line)
                    {
                        best = Math.Max(best, packed & 0xFF);
                    }
                }
            }

            return best;
        }

        /// <summary>Monthly prestige (11 §3.3): rank income plus the court bonus per rank point.</summary>
        public static Fx MonthlyPrestige(EconomyConstants e, CourtPomp pomp, TitleTier tier)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return e.PrestigeMonthlyByTier[(int)tier] + (e.CourtPrestigePerRank[(int)pomp] * (int)tier);
        }
    }
}
