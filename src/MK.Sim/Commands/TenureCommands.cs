using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Commands
{
    /// <summary>
    /// «Взять в удел» / «Поставить элдормена» (20 §3.4): the holder of a county title takes the county into his domain
    /// (<see cref="CountyTenure.Direct"/>) or leaves it to an unnamed holder (<see cref="CountyTenure.Abstract"/>, ADR-S3-01). The
    /// numbers are in <c>economy.yaml</c> <c>tenure</c>; the income follows on the next monthly pulse.
    /// </summary>
    public sealed class SetCountyTenureCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetCountyTenureCommand(CharacterId author, CountyId county, CountyTenure tenure)
            : base(author)
        {
            County = county;
            Tenure = tenure;
        }

        /// <summary>County.</summary>
        public CountyId County { get; }

        /// <summary>Wanted tenure.</summary>
        public CountyTenure Tenure { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetCountyTenure;

        /// <summary>
        /// Why <paramref name="ruler"/> may not order the tenure of <paramref name="county"/> now; null when he may. The screens show
        /// the same reason beforehand. Stable English codes; the parts after «; » carry a number or a date.
        /// </summary>
        public static string? Check(World world, BalanceTables balance, CharacterId ruler, CountyId county, CountyTenure tenure)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WarQueries.IsLiving(world, ruler))
            {
                return "author is dead or unknown";
            }

            if (tenure != CountyTenure.Direct && tenure != CountyTenure.Abstract)
            {
                return "unknown tenure";
            }

            if (!world.Counties.Contains(county) || Construction.CountyHolder(world, county) != ruler || !world.Rulers.Contains(ruler))
            {
                return "author does not hold the county";
            }

            CountyRow c = world.Counties.Get(county);
            if (c.Tenure == tenure)
            {
                return "the county is already held this way";
            }

            if (Construction.EnemyIn(world, ruler, county))
            {
                return "the county is occupied or besieged";
            }

            EconomyConstants e = balance.Economy;
            if (tenure == CountyTenure.Abstract)
            {
                if (RealmSetup.IsKeptCounty(world, ruler, county))
                {
                    return "the capital stays in the domain";
                }

                if (BuildsIn(world, ruler, county))
                {
                    return "a construction of the author runs in the county";
                }
            }
            else if (DomainCounties(world, ruler) >= e.DomainLimitAbsoluteMax)
            {
                return "the domain is at its absolute cap; " + e.DomainLimitAbsoluteMax.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            GameDate? free = AvailableOn(world, balance, county);
            return free != null ? "the tenure was changed lately; " + free.Value : null;
        }

        /// <summary>The first day the tenure of <paramref name="county"/> may be ordered again; null when no cooldown runs.</summary>
        public static GameDate? AvailableOn(World world, BalanceTables balance, CountyId county)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            GameDate last = world.Counties.Get(county).TenureChangedOn;
            if (last == default)
            {
                return null;
            }

            GameDate free = last.AddMonths(balance.Economy.TenureCooldownMonths);
            return world.Date < free ? free : (GameDate?)null;
        }

        /// <summary>Counties in the domain of <paramref name="ruler"/> (direct tenure), as the ledger counts them.</summary>
        public static int DomainCounties(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int n = 0;
            foreach (CountyId cid in world.Counties)
            {
                n += world.Counties.Get(cid).Tenure == CountyTenure.Direct && Construction.CountyHolder(world, cid) == ruler ? 1 : 0;
            }

            return n;
        }

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance) => Check(world, balance, Author, County, Tenure);

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            ref CountyRow c = ref world.Counties.Get(County);
            c.Control = ControlAfter(balance, c, Tenure);
            c.Tenure = Tenure;
            c.TenureChangedOn = world.Date;
        }

        /// <summary>Control of the county after the order: a county taken from its holder loses <c>take_control_hit</c> points.</summary>
        public static byte ControlAfter(BalanceTables balance, in CountyRow county, CountyTenure tenure)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            return tenure == CountyTenure.Direct && county.Tenure == CountyTenure.Abstract
                ? (byte)Math.Max(0, county.Control - balance.Economy.TenureTakeControlHit)
                : county.Control;
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", County.Packed.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("tenure", Tenure.ToString()));
        }

        private static bool BuildsIn(World world, CharacterId ruler, CountyId county)
        {
            List<BuildProject> projects = world.Works.Projects;
            for (int i = 0; i < projects.Count; i++)
            {
                BuildProject p = projects[i];
                CountyId at = p.Kind == ProjectKind.Build && world.Holdings.Contains(p.Holding) ? world.Holdings.Get(p.Holding).County : p.County;
                if (at == county && Construction.PayerOf(world, p) == ruler)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Forecast of <see cref="SetCountyTenureCommand"/> (20 §3.4): the difference of two previews of the monthly ledger, today's world
    /// and the same world with the order done, so it is the pulse itself and not a second formula.
    /// </summary>
    public readonly struct TenureQuote
    {
        private TenureQuote(in RealmLedger before, in RealmLedger after, Fx countyBefore, Fx countyAfter, int controlHit, int levyBefore, int levyAfter)
        {
            DomainBefore = before.DomainCounties;
            DomainAfter = after.DomainCounties;
            Limit = after.DomainLimit;
            MultiplierBefore = before.DomainLimitMultiplier;
            MultiplierAfter = after.DomainLimitMultiplier;
            CountyBefore = countyBefore;
            CountyAfter = countyAfter;
            DeltaDomain = after.DomainIncome + after.AbstractIncome - before.DomainIncome - before.AbstractIncome - (countyAfter - countyBefore);
            DeltaTotal = after.NetPeace - before.NetPeace;
            ControlHit = controlHit;
            LevyBefore = levyBefore;
            LevyAfter = levyAfter;
        }

        /// <summary>Counties in the domain now.</summary>
        public int DomainBefore { get; }

        /// <summary>Counties in the domain after the order.</summary>
        public int DomainAfter { get; }

        /// <summary>Domain limit.</summary>
        public int Limit { get; }

        /// <summary>Domain-limit multiplier now.</summary>
        public Fx MultiplierBefore { get; }

        /// <summary>Domain-limit multiplier after the order.</summary>
        public Fx MultiplierAfter { get; }

        /// <summary>Monthly income from the county now.</summary>
        public Fx CountyBefore { get; }

        /// <summary>Monthly income from the county after the order.</summary>
        public Fx CountyAfter { get; }

        /// <summary>Change of the income from the other counties (the domain-limit multiplier and the realm bonuses).</summary>
        public Fx DeltaDomain { get; }

        /// <summary>Change of the income from the county.</summary>
        public Fx DeltaCounty => CountyAfter - CountyBefore;

        /// <summary>Change of the monthly balance in peace: income, dues to the liege, garrisons of the burhs and the court.</summary>
        public Fx DeltaTotal { get; }

        /// <summary>Control points the county loses.</summary>
        public int ControlHit { get; }

        /// <summary>Full levy of the realm now, men.</summary>
        public int LevyBefore { get; }

        /// <summary>Full levy of the realm after the order, men.</summary>
        public int LevyAfter { get; }

        /// <summary>
        /// Computes the forecast of a tenure order (also of a refused one, as long as the ruler holds the county). The county row is
        /// changed for the second preview and put back: the world after the call is the world before it.
        /// </summary>
        public static TenureQuote Of(World world, BalanceTables balance, CharacterId ruler, CountyId county, CountyTenure tenure)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            var economy = new EconomySystem(balance);
            RealmLedger before = Preview(world, balance, economy, ruler, county, out Fx takeBefore, out int levyBefore);
            CountyRow kept = world.Counties.Get(county);
            RealmLedger after;
            Fx takeAfter;
            int levyAfter;
            byte control = SetCountyTenureCommand.ControlAfter(balance, kept, tenure);
            try
            {
                ref CountyRow c = ref world.Counties.Get(county);
                c.Control = control;
                c.Tenure = tenure;
                after = Preview(world, balance, economy, ruler, county, out takeAfter, out levyAfter);
            }
            finally
            {
                world.Counties.Get(county) = kept;
            }

            return new TenureQuote(before, after, takeBefore, takeAfter, kept.Control - control, levyBefore, levyAfter);
        }

        private static RealmLedger Preview(World world, BalanceTables balance, EconomySystem economy, CharacterId ruler, CountyId county, out Fx take, out int levy)
        {
            economy.Preview(world, world.Date);
            economy.TryGetLedger(ruler, out RealmLedger l);
            var rows = new List<CountyIncomeRow>();
            economy.CountiesOf(ruler, rows);
            take = Fx.Zero;
            foreach (CountyIncomeRow r in rows)
            {
                take += r.County == county ? r.Take : Fx.Zero;
            }

            levy = balance.War != null ? Mobilization.RealmLevyMen(world, balance, balance.War, ruler) : 0;
            return l;
        }
    }
}
