using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Monthly control recovery of a county (11 §3.1, 05 §13.1: +1 %/month up to 100 %). The remoteness
    /// cap (11 §11.3) and the treasurer bonus come later.
    /// </summary>
    public sealed class ControlGrowthSystem : ICountyMonthlySystem
    {
        /// <inheritdoc/>
        public string Name => "control_growth";

        /// <inheritdoc/>
        public void Run(World world, CountyId county, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            EconomyConstants e = ctx.Balance.Economy;
            ref CountyRow c = ref world.Counties.Get(county);
            if (c.Control < e.ControlMax)
            {
                c.Control = (byte)Math.Min(e.ControlMax, c.Control + e.ControlMonthlyGrowth);
            }
        }
    }

    /// <summary>
    /// Yearly development growth of a county (11 §4.6), run in the county's yearly bucket:
    /// <c>Δ = (Б + П) × [столица × k] × М_рельефа × М_эпохи × (1 − Обжитость / Предел_рельефа)</c>.
    /// The treasurer (К) and spreading (Р, needs adjacency) terms and the losses come later; the era
    /// multiplier uses the column of the county's <see cref="CountyRow.Region"/> (R-06). Fractional growth accumulates in
    /// <see cref="CountyRow.DevelopmentProgress"/>.
    /// </summary>
    public sealed class DevelopmentGrowthSystem : ICountyYearlySystem
    {
        /// <inheritdoc/>
        public string Name => "development_growth";

        /// <inheritdoc/>
        public void Run(World world, CountyId county, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            BalanceTables b = ctx.Balance;
            ref CountyRow c = ref world.Counties.Get(county);
            int limit = Limit(b, c, ctx.Date.Year);
            if (c.Development >= limit)
            {
                c.DevelopmentProgress = Fx.Zero;
                return;
            }

            Fx delta = YearlyDelta(world, b, county, ctx.Date.Year);
            Fx progress = c.DevelopmentProgress + delta;
            int whole = progress.FloorToInt();
            int dev = Math.Min(limit, c.Development + whole);
            c.Development = (byte)dev;
            c.DevelopmentProgress = dev >= limit ? Fx.Zero : progress - whole;
        }

        /// <summary>Development limit of the county in <paramref name="year"/>: the terrain limit capped by the era limit (13 §6.1: era 1 — 45).</summary>
        public static int Limit(BalanceTables b, in CountyRow c, int year)
            => Math.Min(Math.Min(b.Terrain(c.Terrain).DevelopmentLimit, 100), b.Works.EraAt(year).DevelopmentLimit);

        /// <summary>
        /// Development gained in a year (11 §4.6, 16 §1.11): (base + buildings) × capital, + К (Treasurer) + Р (spread), × terrain × era
        /// × (1 − development / limit). 0 at the limit.
        /// </summary>
        public static Fx YearlyDelta(World world, BalanceTables b, CountyId county, int year)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            return YearlyDelta(world, b, county, year, TreasurerGrowth(world, b, county, world.Counties.Get(county)));
        }

        /// <summary>
        /// What the Treasurer of <paramref name="skill"/> adds to the growth of a year by «Обустраивать графство»: the growth with the
        /// task minus the growth without it, by the very sum of <see cref="YearlyDelta(World, BalanceTables, CountyId, int)"/>, so the
        /// forecast names what then comes and not the bare 0,24 per point (20 §8.4).
        /// </summary>
        public static Fx TreasurerGain(World world, BalanceTables b, CountyId county, int year, int skill)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            return YearlyDelta(world, b, county, year, b.Works.Council.TreasurerDevelopPerPoint * skill) - YearlyDelta(world, b, county, year, Fx.Zero);
        }

        // «treasurer»: К of 16 §1.11.
        private static Fx YearlyDelta(World world, BalanceTables b, CountyId county, int year, Fx treasurer)
        {
            EconomyConstants e = b.Economy;
            ref CountyRow c = ref world.Counties.Get(county);
            int limit = Limit(b, c, year);
            if (c.Development >= limit)
            {
                return Fx.Zero;
            }

            Fx sum = e.DevelopmentBaseGrowth + BuildingGrowth(world, b, c);
            if (IsCapital(world, county, c))
            {
                sum *= e.DevelopmentCapitalMultiplier;
            }

            // 16 §1.11: К — the Treasurer's «Обустраивать графство» (0,24 × stewardship a year); Р — spread from land
            // neighbours at least 10 points ahead (0,05 each).
            sum += treasurer + SpreadGrowth(world, b, county, c);
            Fx room = Fx.One - Fx.FromRatio(c.Development, limit);
            return sum * b.Terrain(c.Terrain).DevelopmentGrowth * e.EraGrowthAt(year, c.Region) * room;
        }

        /// <summary>К of 16 §1.11: 0,24 × the Treasurer's stewardship while the task «Обустраивать графство» targets the county.</summary>
        public static Fx TreasurerGrowth(World world, BalanceTables b, CountyId county, in CountyRow c)
        {
            if (!world.Titles.Contains(c.Title))
            {
                return Fx.Zero;
            }

            CharacterId holder = world.Titles.Get(c.Title).Holder;
            if (!Works.Council.TaskActiveOn(world, b, holder, CouncilSeatKind.Treasurer, CouncilTask.Develop, county))
            {
                return Fx.Zero;
            }

            return b.Works.Council.TreasurerDevelopPerPoint * Works.Council.SeatSkill(world, b, holder, CouncilSeatKind.Treasurer);
        }

        /// <summary>Р of 16 §1.11: 0,05 per land neighbour whose development is at least 10 points higher.</summary>
        public static Fx SpreadGrowth(World world, BalanceTables b, CountyId county, in CountyRow c)
        {
            if (b.Works.SpreadPerNeighbour <= Fx.Zero || county.Index >= world.Adjacency.SlotCount)
            {
                return Fx.Zero;
            }

            int n = 0;
            foreach (MK.Sim.Map.CountyLink link in world.Adjacency.Neighbours(county))
            {
                if (link.Kind == MK.Sim.Map.LinkKind.Land && world.Counties.Contains(link.To)
                    && world.Counties.Get(link.To).Development >= c.Development + b.Works.SpreadGap)
                {
                    n++;
                }
            }

            return b.Works.SpreadPerNeighbour * n;
        }

        private static Fx BuildingGrowth(World world, BalanceTables b, in CountyRow c)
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
                    int level = packed & 0xFF;
                    if (level > 0)
                    {
                        sum += b.Buildings[packed >> 8].DevelopmentGrowthPerLevel * level;
                    }
                }
            }

            return sum;
        }

        // Capital: the capital county of the holder's primary title, or the county of a count whose primary title is this county.
        private static bool IsCapital(World world, CountyId county, in CountyRow c)
        {
            if (!world.Titles.Contains(c.Title))
            {
                return false;
            }

            CharacterId holder = world.Titles.Get(c.Title).Holder;
            if (!world.Characters.Contains(holder))
            {
                return false;
            }

            TitleId primary = world.Characters.Get(holder).PrimaryTitle;
            if (primary == c.Title)
            {
                return true;
            }

            return world.Titles.Contains(primary) && world.Titles.Get(primary).Capital == county;
        }
    }
}
