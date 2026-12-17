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
        /// Vassal share (11 §6.3): <c>Валовый_доход_вассала × Ставка(Ряд сеньора, уклад сеньора)</c>. The opinion,
        /// privilege and remoteness multipliers need systems that do not exist yet and are 1.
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
