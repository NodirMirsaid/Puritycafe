using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Day-0 economic setup of the realms, called by the world loader after the holders and governments are set:
    /// abstract holdings for counties without an attested holder (ADR-S3-01), the starting retinue and the starting
    /// treasury (11 §6.6.1, §10.3, §10.4). No people are created.
    /// </summary>
    public static class RealmSetup
    {
        /// <summary>
        /// Puts counties without an attested holder into abstract tenure where they would overload the domain of their
        /// holder (ADR-S3-01, 05 §10.1, review R-13). For every ruler (slot order) whose direct counties exceed the domain
        /// limit (11 §6.2, 05 §10.3), the candidates the ruler holds are ranked by county income (highest first, ties in
        /// the order of <paramref name="unattested"/>); the best stay in the domain, the rest become abstract holdings.
        /// The capital of the ruler's primary title and the county of a county-tier primary title never leave the domain.
        /// Returns the counties put into abstract tenure, in ruler slot order then rank order.
        /// </summary>
        /// <param name="world">Day-0 world with holders, lieges and primary titles set.</param>
        /// <param name="balance">Balance tables.</param>
        /// <param name="unattested">Counties held by their liege because the county holder is not attested (12 §2.8), in content order.</param>
        public static List<CountyId> AssignAbstractTenure(World world, BalanceTables balance, IReadOnlyList<CountyId> unattested)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            if (unattested is null)
            {
                throw new ArgumentNullException(nameof(unattested));
            }

            var result = new List<CountyId>();
            var mine = new List<int>();
            foreach (CharacterId ruler in world.Rulers)
            {
                if (!world.Characters.Contains(ruler) || !world.Characters.Get(ruler).IsAlive)
                {
                    continue;
                }

                int direct = 0;
                foreach (CountyId cid in world.Counties)
                {
                    ref CountyRow c = ref world.Counties.Get(cid);
                    if (c.Tenure == CountyTenure.Direct && world.Titles.Contains(c.Title) && world.Titles.Get(c.Title).Holder == ruler)
                    {
                        direct++;
                    }
                }

                ref CharacterRow ch = ref world.Characters.Get(ruler);
                int limit = EconomyMath.DomainLimit(balance.Economy, ch.Stewardship, world.TopTier(ruler));
                if (direct <= limit)
                {
                    continue;
                }

                CountyId keep = CapitalOf(world, ruler);
                mine.Clear();
                for (int i = 0; i < unattested.Count; i++)
                {
                    CountyId cid = unattested[i];
                    if (!world.Counties.Contains(cid) || cid == keep)
                    {
                        continue;
                    }

                    ref CountyRow c = ref world.Counties.Get(cid);
                    if (c.Tenure == CountyTenure.Direct && world.Titles.Get(c.Title).Holder == ruler)
                    {
                        mine.Add(i);
                    }
                }

                // Insertion sort by income descending, then candidate order (a total order, no delegates).
                var income = new Fx[mine.Count];
                for (int i = 0; i < mine.Count; i++)
                {
                    income[i] = EconomyMath.CountyIncome(world, balance, unattested[mine[i]]);
                }

                for (int i = 1; i < mine.Count; i++)
                {
                    int m = mine[i];
                    Fx v = income[i];
                    int j = i - 1;
                    while (j >= 0 && (income[j] < v || (income[j] == v && mine[j] > m)))
                    {
                        mine[j + 1] = mine[j];
                        income[j + 1] = income[j];
                        j--;
                    }

                    mine[j + 1] = m;
                    income[j + 1] = v;
                }

                int excess = direct - limit;
                for (int i = mine.Count - 1; i >= 0 && excess > 0; i--)
                {
                    CountyId cid = unattested[mine[i]];
                    world.Counties.Get(cid).Tenure = CountyTenure.Abstract;
                    excess--;
                }

                for (int i = 0; i < mine.Count; i++)
                {
                    CountyId cid = unattested[mine[i]];
                    if (world.Counties.Get(cid).Tenure == CountyTenure.Abstract)
                    {
                        result.Add(cid);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Starting retinue and treasury of every ruler (11 §6.6.1, §10.3, §10.4): <see cref="StartRules.RetinueStart"/>
        /// regiments by tier, trimmed so that their upkeep does not exceed the top of the army corridor
        /// (<see cref="AiBudgetRules.ArmyShareMax"/>) of the day-0 gross income; then МД12 = the day-0 recurring net and
        /// gold = МД12 × <see cref="StartRules.TreasuryMonths"/> (0 when the net is not positive).
        /// </summary>
        public static void SetUpTreasuries(World world, BalanceTables balance, StartRules start, GameDate date)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            if (start is null)
            {
                throw new ArgumentNullException(nameof(start));
            }

            var economy = new EconomySystem(balance);
            economy.Compute(world, date);
            Fx price = balance.Economy.PriceIndexAt(date.Year);
            foreach (CharacterId id in world.Rulers)
            {
                if (!economy.TryGetLedger(id, out RealmLedger l))
                {
                    continue;
                }

                ref RulerRow r = ref world.Rulers.Get(id);
                Fx unit = EconomyMath.RegimentUpkeep(balance, start.RetinueRegiment, price, r.Government);
                int n = Math.Min(start.RetinueStart[(int)l.Tier], balance.Economy.RetinueLimit[(int)l.Tier]);
                Fx cap = l.Gross * balance.Economy.AiBudget.ArmyShareMax[(int)l.Tier];
                while (n > 0 && unit * n > cap)
                {
                    n--;
                }

                r.SetRegiments(start.RetinueRegiment, (byte)Math.Max(0, n));
            }

            economy.Compute(world, date);
            foreach (CharacterId id in world.Rulers)
            {
                if (!economy.TryGetLedger(id, out RealmLedger l))
                {
                    continue;
                }

                ref RulerRow r = ref world.Rulers.Get(id);
                Fx net = l.RecurringNet;
                r.Md12 = net;
                r.Gold = net > Fx.Zero ? net * start.TreasuryMonths[(int)l.Tier] : Fx.Zero;
                r.DebtStage = EconomyMath.DebtStageOf(balance.Economy, r.Gold, EconomyMath.DebtScale(balance.Economy, r.Md12, l.Gross));
            }
        }

        /// <summary>
        /// Day-0 rows of the Great works (11 §5.4): one row per <see cref="EconomyConstants.GreatWorks"/> entry, its county
        /// resolved through <paramref name="countyOf"/> (content id → handle). A work whose county is empty or not in the pack
        /// stays off the map (<see cref="CountyId.None"/>) and is never built. No work starts with paid phases: the spec
        /// rows on the British Isles map are all «доступна к закладке» or later at 867 and 1066.
        /// </summary>
        public static void SetUpGreatWorks(World world, BalanceTables balance, Func<string, CountyId> countyOf)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            if (countyOf is null)
            {
                throw new ArgumentNullException(nameof(countyOf));
            }

            IReadOnlyList<GreatWorkDef> defs = balance.Economy.GreatWorks;
            world.GreatWorks.Reset(defs.Count);
            for (int i = 0; i < defs.Count; i++)
            {
                world.GreatWorks[i].County = defs[i].County.Length == 0 ? CountyId.None : countyOf(defs[i].County);
            }
        }

        /// <summary>
        /// The county a ruler never gives away: the capital of the primary title, or the county of a county-tier primary
        /// title; <see cref="CountyId.None"/> when unknown.
        /// </summary>
        public static CountyId CapitalOf(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            TitleId primary = world.Characters.Get(ruler).PrimaryTitle;
            if (!world.Titles.Contains(primary))
            {
                return CountyId.None;
            }

            CountyId cap = world.Titles.Get(primary).Capital;
            if (world.Counties.Contains(cap))
            {
                return cap;
            }

            // A county title without a capital (synthetic and hand-built worlds): its own county.
            return world.Titles.Get(primary).Tier == TitleTier.County ? CountyOfTitle(world, primary) : CountyId.None;
        }

        /// <summary>
        /// True when <paramref name="county"/> is the county <paramref name="ruler"/> never gives away (<see cref="CapitalOf"/>),
        /// without scanning the counties: the capital of the primary title, or the county of a county-tier primary title.
        /// </summary>
        public static bool IsKeptCounty(World world, CharacterId ruler, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Characters.Contains(ruler) || !world.Counties.Contains(county))
            {
                return false;
            }

            TitleId primary = world.Characters.Get(ruler).PrimaryTitle;
            if (!world.Titles.Contains(primary))
            {
                return false;
            }

            return world.Counties.Get(county).Title == primary || world.Titles.Get(primary).Capital == county;
        }

        /// <summary>The county whose county title is <paramref name="title"/>; <see cref="CountyId.None"/> when none (slot order scan).</summary>
        public static CountyId CountyOfTitle(World world, TitleId title)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Titles.Contains(title))
            {
                CountyId cap = world.Titles.Get(title).Capital;
                if (world.Counties.Contains(cap) && world.Counties.Get(cap).Title == title)
                {
                    return cap;
                }
            }

            foreach (CountyId c in world.Counties)
            {
                if (world.Counties.Get(c).Title == title)
                {
                    return c;
                }
            }

            return CountyId.None;
        }
    }
}
