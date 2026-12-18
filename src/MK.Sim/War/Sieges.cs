using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Sieges (05 §14.7): daily progress <c>1 / дней_до_падения</c>, the minimum of garrison × 1,5, the fork at half the
    /// progress for walls ≥ 2 (assault / wait / bribe), occupation with loot of 2 months of income, liberation of own
    /// counties occupied by the enemy.
    /// </summary>
    public static class Sieges
    {
        /// <summary>RNG stream of siege decisions.</summary>
        public const ulong StreamSiege = 0x57415253_49454745UL; // "WARSIEGE"

        private static readonly Fx ProgressSnap = Fx.FromRatio(1, 100000);

        /// <summary>
        /// True when the army besieges its location today: a siege order at that county, not on a step, not busy.
        /// </summary>
        public static bool IsBesieging(World world, in ArmyRow a)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return a.Order == ArmyOrder.Siege && a.OrderCounty == a.Location && a.NextCounty.IsNone && world.Date >= a.BusyUntil
                && a.State != ArmyState.Mustering && a.State != ArmyState.Retreating && a.Men > 0;
        }

        /// <summary>Men of the side's besieging armies at <paramref name="county"/> and whether any has siege engines; the lead owner and best martial.</summary>
        public static int Besiegers(World world, WarId war, WarSide side, CountyId county, out bool engines, out CharacterId lead, out int martial)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int men = 0;
            int largest = -1;
            engines = false;
            lead = CharacterId.None;
            martial = 0;
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location != county || !IsBesieging(world, a) || world.Wars.DirectSide(war, a.Owner) != side)
                {
                    continue;
                }

                men += a.Men;
                engines |= a.SiegeEngines > 0;
                if (a.Men > largest)
                {
                    largest = a.Men;
                    lead = a.Owner;
                }

                if (WarQueries.IsFitForWar(world, a.Commander, 0))
                {
                    martial = Math.Max(martial, (int)world.Characters.Get(a.Commander).Martial);
                }
            }

            return men;
        }

        /// <summary>
        /// Advances the siege of <paramref name="county"/> by one day for <paramref name="war"/> and <paramref name="side"/>
        /// (whose armies besiege it). Returns true when the county fell today.
        /// </summary>
        public static bool Advance(World world, BalanceTables balance, WarRules rules, WarId war, WarSide side, CountyId county)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            int men = Besiegers(world, war, side, county, out bool engines, out CharacterId lead, out int martial);
            if (men <= 0 || lead.IsNone || EnemyPresent(world, war, side, county))
            {
                return false;
            }

            int garrison = WarQueries.Garrison(world, rules, county);
            if (Fx.FromInt(men) < rules.SiegeMinRatio * garrison)
            {
                return false;
            }

            AttackRules ar = rules.Attacks;
            Fx u = AttackQueries.FortU(world, rules, county);
            ref CountyWarRow cw = ref world.Wars.County(county.Index);
            if (cw.SiegeWar != war || world.Wars.DirectSide(war, cw.Besieger) != side)
            {
                cw.ClearSiege();
                cw.SiegeWar = war;
                cw.Besieger = lead;
                cw.Supplies = SupplyDays(world, rules, county, u);
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.SiegeStarted, war, county, lead, WarQueries.CountyHolder(world, county), men));
            }

            // 16 §2.6: an unwalled county is occupied in a few days; walls take 45 × U days, sooner when the stores run out.
            Fx days = u <= Fx.Zero ? Fx.FromInt(Math.Max(1, ar.OccupyDays)) : SiegeDaysU(rules, u, men, engines, martial);
            if (cw.Supplies > 0)
            {
                cw.Supplies--;
                if (cw.Supplies == 0 && u > Fx.Zero)
                {
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Starvation, war, county, lead, WarQueries.CountyHolder(world, county), Fx.Zero));
                }
            }
            else if (u > Fx.Zero)
            {
                days = days / ar.StarveFactor;
            }

            Fx before = cw.SiegeProgress;
            cw.SiegeProgress = days <= Fx.One ? Fx.One : Fx.Min(Fx.One, cw.SiegeProgress + (Fx.One / days));
            if (Fx.One - cw.SiegeProgress < ProgressSnap)
            {
                // Fixed-point steps of 1/days fall a few raw units short of 1: N days of 1/N take N days, not N + 1.
                cw.SiegeProgress = Fx.One;
            }
            if (u > Fx.Zero)
            {
                CheckBreach(world, rules, war, county, before, engines);
            }

            cw = ref world.Wars.County(county.Index);
            if (u >= ar.ForkMinU && !cw.ForkReached && cw.SiegeProgress >= rules.ForkProgress && cw.SiegeProgress < Fx.One)
            {
                cw.ForkReached = true;
                if ((world.Characters.Get(cw.Besieger).Flags & CharacterFlags.Player) == 0)
                {
                    SiegeChoice choice = AiChoice(world, rules, county, men, cw.Besieger);
                    if (Decide(world, balance, rules, county, choice))
                    {
                        return true;
                    }
                }
            }

            if (world.Wars.County(county.Index).SiegeProgress >= Fx.One)
            {
                Take(world, balance, rules, war, county);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Days to take walls of strength U (16 §2.6.2): <c>45 × max(U; 0,5) × √(1000 / max(n, 500)) × (1 − 0,25·[машины]) × (1 − Меч × 0,01)</c>
        /// — the core formula (05 §14.7) with the fractional U of the burh.
        /// </summary>
        public static Fx SiegeDaysU(WarRules rules, Fx u, int men, bool engines, int martial)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx size = WarMath.Sqrt(Fx.FromRatio(rules.SiegeReferenceMen, Math.Max(men, rules.SiegeMinMen)));
            Fx d = rules.SiegeBaseDays * Fx.Max(u, rules.Attacks.SiegeMinU) * size;
            if (engines)
            {
                d *= Fx.One - rules.SiegeEnginesFactor;
            }

            return d * Fx.Max(Fx.Zero, Fx.One - (rules.SiegeMartialFactor * martial));
        }

        /// <summary>Days of stores of a besieged county (16 §2.6.2): <c>60 + 30 × U + 0,5 × обжитость</c>.</summary>
        public static int SupplyDays(World world, WarRules rules, CountyId county, Fx u)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            AttackRules ar = rules.Attacks;
            Fx d = Fx.FromInt(ar.SupplyBase) + (u * ar.SupplyPerU) + (ar.SupplyPerDevelopment * world.Counties.Get(county).Development);
            return Math.Max(1, d.FloorToInt());
        }

        // A breach (16 §2.6.2) may open when the siege passes 50 % and 80 %: 30 % (+20 % with engines); the garrison loses 20 %.
        private static void CheckBreach(World world, WarRules rules, WarId war, CountyId county, Fx before, bool engines)
        {
            AttackRules ar = rules.Attacks;
            ref CountyWarRow cw = ref world.Wars.County(county.Index);
            for (int k = 0; k < ar.BreachChecks.Length && k < 8; k++)
            {
                if ((cw.BreachChecks & (1 << k)) != 0 || cw.SiegeProgress < ar.BreachChecks[k] || before >= ar.BreachChecks[k])
                {
                    continue;
                }

                cw.BreachChecks |= (byte)(1 << k);
                var rng = Rng.For(world.Seed, StreamSiege, county.Packed, war.Packed, ((ulong)world.Date.Days * 16UL) + (uint)(k + 1));
                if (rng.Chance(ar.BreachChance + (engines ? ar.BreachEngines : Fx.Zero)))
                {
                    cw.Breach = true;
                    cw.GarrisonLoss = Fx.Min(Fx.One, cw.GarrisonLoss + ar.BreachGarrisonLoss);
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Breach, war, county, cw.Besieger, WarQueries.CountyHolder(world, county), cw.GarrisonLoss));
                }
            }
        }

        /// <summary>The garrison left after breaches (16 §2.6.2).</summary>
        public static int EffectiveGarrison(World world, WarRules rules, CountyId county)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            Fx g = Fx.FromInt(WarQueries.Garrison(world, rules, county)) * (Fx.One - world.Wars.PeekCounty(county.Index).GarrisonLoss);
            return Math.Max(0, g.FloorToInt());
        }

        /// <summary>
        /// Chance of an assault (16 §2.6.3 «Штурм»): the besiegers' men against the garrison left after breaches, the walls
        /// adding <see cref="AttackRules.AssaultAdvantagePerU"/> × U to the defence.
        /// </summary>
        public static Fx AssaultChance(World world, WarRules rules, CountyId county, int men)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int g = Math.Max(1, EffectiveGarrison(world, rules, county));
            int adv = (Fx.FromInt(rules.Attacks.AssaultAdvantagePerU) * AttackQueries.FortU(world, rules, county)).FloorToInt();
            return WarMath.WinChance(WarMath.Ratio(rules, Fx.FromInt(men), 0, Fx.FromInt(g), adv));
        }

        /// <summary>
        /// AI fork decision: assault when the besiegers reach garrison × 3; else a bribe when the treasury holds 3× its
        /// cost; else wait.
        /// </summary>
        public static SiegeChoice AiChoice(World world, WarRules rules, CountyId county, int men, CharacterId besieger)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int garrison = EffectiveGarrison(world, rules, county);
            if (Fx.FromInt(men) >= rules.AssaultRatio * garrison)
            {
                return SiegeChoice.Assault;
            }

            Fx cost = WarMath.BribeCost(rules, WarQueries.FortLevel(world, rules, county), world.Counties.Get(county).Development);
            if (world.Rulers.Contains(besieger) && world.Rulers.Get(besieger).Gold >= cost * rules.AiBribeGoldRatio)
            {
                return SiegeChoice.Bribe;
            }

            return SiegeChoice.Wait;
        }

        /// <summary>Null when the besieger may take <paramref name="choice"/> at the fork of <paramref name="county"/>, else the reason.</summary>
        public static string? CheckDecision(World world, WarRules rules, CharacterId author, CountyId county, SiegeChoice choice)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Counties.Contains(county))
            {
                return "county does not exist";
            }

            CountyWarRow cw = world.Wars.PeekCounty(county.Index);
            if (cw.SiegeWar.IsNone || !world.Wars.Wars.Contains(cw.SiegeWar))
            {
                return "no siege at the county";
            }

            if (cw.Besieger != author)
            {
                return "author does not lead the siege";
            }

            if (!cw.ForkReached || cw.ForkResolved)
            {
                return "the siege is not at its fork";
            }

            WarSide side = world.Wars.DirectSide(cw.SiegeWar, author);
            int men = Besiegers(world, cw.SiegeWar, side, county, out _, out _, out _);
            switch (choice)
            {
                case SiegeChoice.Wait:
                    return null;
                case SiegeChoice.Assault:
                    return Fx.FromInt(men) >= rules.AssaultRatio * EffectiveGarrison(world, rules, county) ? null : "an assault needs garrison × " + rules.AssaultRatio.ToString(1) + " men";
                case SiegeChoice.Bribe:
                    {
                        Fx cost = WarMath.BribeCost(rules, WarQueries.FortLevel(world, rules, county), world.Counties.Get(county).Development);
                        return world.Rulers.Contains(author) && world.Rulers.Get(author).Gold >= cost ? null : "not enough gold for the bribe";
                    }

                default:
                    return "unknown choice";
            }
        }

        /// <summary>
        /// Applies a fork decision: assault — the county falls, each besieging army loses 20–35 %; bribe — pay, 60 % the
        /// county falls, else −20 % progress; wait — nothing. Returns true when the county fell.
        /// </summary>
        public static bool Decide(World world, BalanceTables balance, WarRules rules, CountyId county, SiegeChoice choice)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            ref CountyWarRow cw = ref world.Wars.County(county.Index);
            WarId war = cw.SiegeWar;
            CharacterId besieger = cw.Besieger;
            cw.ForkResolved = true;
            var rng = Rng.For(world.Seed, StreamSiege, county.Packed, war.Packed, (ulong)world.Date.Days);
            switch (choice)
            {
                case SiegeChoice.Assault:
                    {
                        WarSide side = world.Wars.DirectSide(war, besieger);
                        Fx share = rng.NextFx(rules.AssaultLossesMin, rules.AssaultLossesMax);
                        int men = Besiegers(world, war, side, county, out _, out _, out _);
                        bool won = rng.Chance(AssaultChance(world, rules, county, men));
                        if (!won)
                        {
                            // A failed assault costs more (×1,5) and leaves the walls standing.
                            share = Fx.Min(Fx.One, share * Fx.FromRatio(3, 2));
                        }

                        int lost = 0;
                        foreach (ArmyId id in world.Armies)
                        {
                            ref ArmyRow a = ref world.Armies.Get(id);
                            if (a.Location == county && IsBesieging(world, a) && world.Wars.DirectSide(war, a.Owner) == side)
                            {
                                lost += Battles.TakeLosses(world, rules, id, share, true);
                            }
                        }

                        world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Assault, war, county, besieger, CharacterId.None, won ? lost : -lost));
                        if (!won)
                        {
                            return false;
                        }

                        Take(world, balance, rules, war, county);
                        return true;
                    }

                case SiegeChoice.Bribe:
                    {
                        Fx cost = WarMath.BribeCost(rules, WarQueries.FortLevel(world, rules, county), world.Counties.Get(county).Development);
                        Treasury.Spend(world, besieger, GoldFlow.SiegeBribe, cost);
                        bool ok = rng.Chance(rules.BribeChance);
                        world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Bribe, war, county, besieger, CharacterId.None, ok ? cost : -cost));
                        if (ok)
                        {
                            Take(world, balance, rules, war, county);
                            return true;
                        }

                        ref CountyWarRow c2 = ref world.Wars.County(county.Index);
                        c2.SiegeProgress = Fx.Max(Fx.Zero, c2.SiegeProgress - rules.BribeFailProgress);
                        return false;
                    }

                default:
                    return false;
            }
        }

        /// <summary>
        /// The county falls to the besieger of <paramref name="war"/>: an own county occupied by the enemy is liberated;
        /// an enemy county is occupied and looted (2 × monthly county income to the besieger, 05 §14.7). Armies of the war
        /// replan.
        /// </summary>
        public static void Take(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            ref CountyWarRow cw = ref world.Wars.County(county.Index);
            CharacterId besieger = cw.Besieger;
            WarSide side = world.Wars.DirectSide(war, besieger);
            cw.ClearSiege();
            if (WarQueries.OwnerSide(world, war, county) == side)
            {
                cw.Occupier = CharacterId.None;
                cw.OccupiedIn = WarId.None;
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Liberated, war, county, besieger, CharacterId.None, Fx.Zero));
            }
            else
            {
                cw.Occupier = besieger;
                cw.OccupiedIn = war;
                Fx loot = Fx.Max(Fx.Zero, EconomyMath.CountyIncome(world, balance, county)) * rules.LootMonths;
                Treasury.Earn(world, besieger, GoldFlow.SiegeLoot, loot);
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Occupied, war, county, besieger, WarQueries.CountyHolder(world, county), loot));
            }

            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (world.Wars.DirectSide(war, a.Owner) != WarSide.None)
                {
                    a.ReplanDue = true;
                    if (a.Order == ArmyOrder.Siege && a.OrderCounty == county)
                    {
                        a.Order = ArmyOrder.None;
                        a.OrderCounty = CountyId.None;
                        if (a.State == ArmyState.Sieging)
                        {
                            a.State = ArmyState.Idle;
                        }
                    }
                }
            }
        }

        /// <summary>True when an army of the other side of <paramref name="war"/> stands at the county.</summary>
        public static bool EnemyPresent(World world, WarId war, WarSide side, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarSide enemy = WarQueries.Opposite(side);
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location == county && a.Men > 0 && a.State != ArmyState.Retreating && world.Wars.DirectSide(war, a.Owner) == enemy)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
