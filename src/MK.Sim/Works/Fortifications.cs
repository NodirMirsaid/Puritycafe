using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>
    /// Fortification level U, garrison, burh completeness and the building effects of the slice on a county (16 §1.4.1, §1.4.1.1, §2.3.2).
    /// Read-only helpers; <see cref="SyncCounty"/> writes the result into <see cref="CountyRow.FortLevel"/> / <see cref="CountyRow.Garrison"/>
    /// for the war systems (which take an integer level: ⌊U⌋, at least 1).
    /// </summary>
    public static class Fortifications
    {
        /// <summary>Burh completeness «Полнота» = assigned hides / listed hides (0…1); 0 without a burh.</summary>
        public static Fx Completeness(World world, BalanceTables b, in HoldingRow h)
        {
            int listed = Construction.BurhHidesOf(world, b, h);
            if (listed <= 0 || !Construction.HasBurh(world, b, h))
            {
                return Fx.Zero;
            }

            return Fx.Clamp(Fx.FromRatio(h.BurhHides, listed), Fx.Zero, Fx.One);
        }

        /// <summary>
        /// U of a holding (16 §1.4.1): the walls level's <c>fort_u</c> (+ completeness for a burh level); a Roman town without a burh adds
        /// <see cref="WorksRules.RomanTownU"/> (old walls 0,5, patched 1,5). A burh in a Roman town is 1 + completeness, as in the
        /// worked example and AC-16-B-05 (Winchester, completeness 1 → U = 2).
        /// </summary>
        public static Fx HoldingU(World world, BalanceTables b, in HoldingRow h)
        {
            if (h.Kind == HoldingKind.Empty)
            {
                return Fx.Zero;
            }

            WorksRules w = b.Works;
            int line = h.Kind == HoldingKind.Town ? w.TownWallsLine : w.WallsLine;
            int level = line >= 0 ? Construction.LevelOf(h, line) : 0;
            bool roman = h.Kind == HoldingKind.Town && Construction.IsRoman(world, h);
            if (level == 0)
            {
                return roman ? w.RomanTownU : Fx.Zero;
            }

            LevelSlice? s = w.Level(line, level);
            if (s is null)
            {
                return Fx.FromInt(level);
            }

            if (s.Burh)
            {
                return s.FortU + Completeness(world, b, h);
            }

            return s.FortU + (roman ? w.RomanTownU : Fx.Zero);
        }

        /// <summary>Garrison of a holding (16 §1.4.1): a burh holds hides × 0,25; a town 100 × U; a castle the walls level's garrison.</summary>
        public static int HoldingGarrison(World world, BalanceTables b, in HoldingRow h)
        {
            WorksRules w = b.Works;
            if (Construction.HasBurh(world, b, h))
            {
                return BurhGarrison(b, h);
            }

            if (h.Kind == HoldingKind.Town)
            {
                return (HoldingU(world, b, h) * w.TownGarrisonPerU).RoundToInt();
            }

            int level = w.WallsLine >= 0 ? Construction.LevelOf(h, w.WallsLine) : 0;
            LevelSlice? s = w.Level(w.WallsLine, level);
            return s != null ? s.Garrison : 0;
        }

        /// <summary>Burh garrison = assigned hides × 0,25 (16 §1.4.1.1); 0 without a burh level.</summary>
        public static int BurhGarrison(BalanceTables b, in HoldingRow h) => (b.Works.BurhGameScale * h.BurhHides).RoundToInt();

        /// <summary>Highest U among the holdings of the county.</summary>
        public static Fx CountyU(World world, BalanceTables b, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            Fx best = Fx.Zero;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (world.Holdings.Contains(hid))
                {
                    best = Fx.Max(best, HoldingU(world, b, world.Holdings.Get(hid)));
                }
            }

            return best;
        }

        /// <summary>Σ garrison of the county's holdings, × (1 + 25 %) while the Marshal's task «Укрепить рубеж» targets the county.</summary>
        public static int CountyGarrison(World world, BalanceTables b, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            int sum = 0;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (world.Holdings.Contains(hid))
                {
                    sum += HoldingGarrison(world, b, world.Holdings.Get(hid));
                }
            }

            if (Council.TaskActiveOn(world, b, Construction.CountyHolder(world, county), CouncilSeatKind.Marshal, CouncilTask.Defend, county))
            {
                sum = (Fx.FromInt(sum) * (Fx.One + b.Works.Council.MarshalGarrisonPct)).RoundToInt();
            }

            return sum;
        }

        /// <summary>Σ burh garrison of the county (the men kept on the walls instead of the field levy).</summary>
        public static int CountyBurhGarrison(World world, BalanceTables b, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            int sum = 0;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (world.Holdings.Contains(hid) && Construction.HasBurh(world, b, world.Holdings.Get(hid)))
                {
                    sum += BurhGarrison(b, world.Holdings.Get(hid));
                }
            }

            return sum;
        }

        /// <summary>True when some holding of the county has a walls or town walls level.</summary>
        public static bool HasWalls(World world, BalanceTables b, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (!world.Holdings.Contains(hid))
                {
                    continue;
                }

                ref HoldingRow h = ref world.Holdings.Get(hid);
                if ((b.Works.WallsLine >= 0 && Construction.LevelOf(h, b.Works.WallsLine) > 0)
                    || (b.Works.TownWallsLine >= 0 && Construction.LevelOf(h, b.Works.TownWallsLine) > 0))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Writes U and the garrison of a county with walls into <see cref="CountyRow.FortLevel"/> (⌊U⌋, at least 1) and
        /// <see cref="CountyRow.Garrison"/>. A county without walls keeps its values (the war base level applies).
        /// </summary>
        public static void SyncCounty(World world, BalanceTables b, CountyId county)
        {
            if (!world.Counties.Contains(county) || !HasWalls(world, b, county))
            {
                return;
            }

            ref CountyRow c = ref world.Counties.Get(county);
            c.FortLevel = (byte)Math.Max(1, Math.Min(byte.MaxValue, CountyU(world, b, county).FloorToInt()));
            c.Garrison = Math.Max(1, CountyGarrison(world, b, county));
        }

        /// <summary>
        /// Days to take the fort (16 §2.3.2): <c>45 × max(U, 0,5) × √(1000 / max(N, 500)) × (1 − 0,25 × машины) × (1 − 0,01 × Меч)</c>,
        /// × (1 + 20 %) while the Marshal defends the county. U = 0 → <see cref="WorksRules.OccupyDaysNoWalls"/>.
        /// </summary>
        public static Fx SiegeDays(BalanceTables b, Fx u, int men, bool engines, int martial, bool marshalDefends)
        {
            WorksRules w = b.Works;
            if (u <= Fx.Zero)
            {
                return Fx.FromInt(w.OccupyDaysNoWalls);
            }

            Fx d = w.SiegeBaseDays * Fx.Max(u, w.SiegeMinU) * War.WarMath.Sqrt(Fx.FromRatio(w.SiegeReferenceMen, Math.Max(men, w.SiegeMinMen)));
            if (engines)
            {
                d *= Fx.One - w.SiegeEnginesFactor;
            }

            d *= Fx.Max(Fx.Zero, Fx.One - (w.SiegeMartialFactor * martial));
            return marshalDefends ? d * (Fx.One + w.Council.MarshalSiegeSlow) : d;
        }

        /// <summary>Σ <c>levy_pct</c> of the buildings of the county (barracks, craft quarter; 16 §1.4.2).</summary>
        public static Fx LevyPercent(World world, BalanceTables b, in CountyRow c)
        {
            Fx sum = Fx.Zero;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (!world.Holdings.Contains(hid))
                {
                    continue;
                }

                ref HoldingRow h = ref world.Holdings.Get(hid);
                for (int k = 0; k < HoldingRow.BuildingSlots; k++)
                {
                    ushort packed = h.GetBuilding(k);
                    LevelSlice? ls = b.Works.Level(packed >> 8, packed & 0xFF);
                    if (ls != null)
                    {
                        sum += ls.LevyPct;
                    }
                }
            }

            return sum;
        }

        /// <summary>Monthly piety of the slice buildings of a holding (church, school; 16 §1.4.3).</summary>
        public static Fx HoldingPiety(BalanceTables b, in HoldingRow h)
        {
            Fx sum = Fx.Zero;
            for (int k = 0; k < HoldingRow.BuildingSlots; k++)
            {
                ushort packed = h.GetBuilding(k);
                LevelSlice? ls = b.Works.Level(packed >> 8, packed & 0xFF);
                if (ls != null)
                {
                    sum += ls.Piety;
                }
            }

            return sum;
        }

        /// <summary>Monthly upkeep of the burh garrisons of a holding: 0,002 gold a man (16 §1.4.1.1).</summary>
        public static Fx BurhUpkeep(World world, BalanceTables b, in HoldingRow h)
            => Construction.HasBurh(world, b, h) ? b.Works.BurhUpkeepPerMan * BurhGarrison(b, h) : Fx.Zero;

        /// <summary>
        /// Domain income bonus of the mints of <paramref name="ruler"/> (16 §1.4.3: first mint at full value, the second and third
        /// × 0,5; mints in domain holdings in slot order).
        /// </summary>
        public static Fx MintBonus(World world, BalanceTables b, CharacterId ruler)
        {
            int line = b.Works.MintLine;
            if (line < 0)
            {
                return Fx.Zero;
            }

            Fx sum = Fx.Zero;
            int n = 0;
            foreach (HoldingId hid in world.Holdings)
            {
                ref HoldingRow h = ref world.Holdings.Get(hid);
                int level = Construction.LevelOf(h, line);
                if (level == 0 || !EconomyMath.IsDomainHolding(world, ruler, hid) || n >= b.Works.MintMaxPerRealm)
                {
                    continue;
                }

                LevelSlice? ls = b.Works.Level(line, level);
                Fx pct = ls != null ? ls.DomainIncomePct : Fx.Zero;
                sum += n == 0 ? pct : pct * b.Works.MintExtraShare;
                n++;
            }

            return sum;
        }
    }
}
