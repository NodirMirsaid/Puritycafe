using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Strength of one side of a battle (05 §14.6).</summary>
    public sealed class BattleSide
    {
        /// <summary>Armies of the side, by slot.</summary>
        public List<ArmyId> Armies { get; } = new List<ArmyId>();

        /// <summary>Owners of the armies (distinct, by first army).</summary>
        public List<CharacterId> Owners { get; } = new List<CharacterId>();

        /// <summary>Men by unit class (<see cref="UnitClass"/>).</summary>
        public int[] Units { get; } = new int[UnitClass.Count];

        /// <summary>Owner of the largest army (ties: lower slot).</summary>
        public CharacterId Lead { get; set; }

        /// <summary>Best commander by martial (none when no army has one).</summary>
        public CharacterId Commander { get; set; }

        /// <summary>Martial of <see cref="Commander"/> (0 without one).</summary>
        public int Martial { get; set; }

        /// <summary>Knights fighting with the side.</summary>
        public List<CharacterId> Knights { get; } = new List<CharacterId>();

        /// <summary>Σ prowess of <see cref="Knights"/>.</summary>
        public int KnightProwess { get; set; }

        /// <summary>Total men.</summary>
        public int Men { get; set; }

        /// <summary>Clears the side.</summary>
        public void Clear()
        {
            Armies.Clear();
            Owners.Clear();
            Knights.Clear();
            Array.Clear(Units, 0, Units.Length);
            Lead = CharacterId.None;
            Commander = CharacterId.None;
            Martial = 0;
            KnightProwess = 0;
            Men = 0;
        }
    }

    /// <summary>
    /// Auto-battle (05 §14.6): power with counters and knights, advantage from commanders, terrain, river crossing and
    /// walls, ratio with ±10 % chance, casualties with pursuit, knight and commander fates, war score and prestige.
    /// </summary>
    public static class Battles
    {
        /// <summary>RNG stream of battles.</summary>
        public const ulong StreamBattle = 0x57415242_41544C45UL; // "WARBATLE"

        /// <summary>Fills a span with the men of an army by unit class.</summary>
        public static void UnitsOf(in ArmyRow army, Span<int> into)
        {
            into[UnitClass.Levy] = army.LevyMen;
            for (int k = 0; k < UnitClass.Count - 1; k++)
            {
                into[k + 1] = army.GetRegimentMen((RegimentKind)k);
            }
        }

        /// <summary>
        /// Gathers the side <paramref name="side"/> of <paramref name="war"/> at <paramref name="county"/>: armies of its
        /// direct participants that stand there, are not busy and not on a retreat step.
        /// </summary>
        public static void Gather(World world, WarRules rules, WarId war, WarSide side, CountyId county, bool withKnights, BattleSide into)
        {
            if (world is null || rules is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(into));
            }

            into.Clear();
            int largest = -1;
            Span<int> units = stackalloc int[UnitClass.Count];
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location != county || !CanFight(world, a) || world.Wars.DirectSide(war, a.Owner) != side)
                {
                    continue;
                }

                into.Armies.Add(id);
                if (!into.Owners.Contains(a.Owner))
                {
                    into.Owners.Add(a.Owner);
                }

                UnitsOf(a, units);
                for (int u = 0; u < UnitClass.Count; u++)
                {
                    into.Units[u] += units[u];
                }

                into.Men += a.Men;
                if (a.Men > largest)
                {
                    largest = a.Men;
                    into.Lead = a.Owner;
                }

                if (WarQueries.IsFitForWar(world, a.Commander, 0))
                {
                    int m = world.Characters.Get(a.Commander).Martial;
                    if (into.Commander.IsNone || m > into.Martial)
                    {
                        into.Commander = a.Commander;
                        into.Martial = m;
                    }
                }
            }

            if (!withKnights)
            {
                return;
            }

            var tmp = new List<CharacterId>();
            for (int i = 0; i < into.Owners.Count; i++)
            {
                Mobilization.Knights(world, rules, into.Owners[i], tmp);
                int slots = rules.KnightSlots[(int)world.TopTier(into.Owners[i])];
                for (int k = 0; k < tmp.Count && k < slots; k++)
                {
                    if (!into.Knights.Contains(tmp[k]) && tmp[k] != into.Commander)
                    {
                        into.Knights.Add(tmp[k]);
                        into.KnightProwess += world.Characters.Get(tmp[k]).Prowess;
                    }
                }
            }
        }

        /// <summary>True when an army can take part in a battle today: not busy and not on a retreat march.</summary>
        public static bool CanFight(World world, in ArmyRow a)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return a.Men > 0 && world.Date >= a.BusyUntil && a.State != ArmyState.Retreating;
        }

        /// <summary>
        /// Advantages of the battle (05 §14.6): the better commander gets the martial difference (capped); the defender gets
        /// terrain and +2 per wall level when the county is under its control; the attacker −5 when it crossed a river.
        /// </summary>
        public static void Advantages(World world, WarRules rules, WarId war, CountyId county, BattleSide attacker, BattleSide defender, WarSide defenderSide, bool riverCrossing, out int attackerAdvantage, out int defenderAdvantage)
        {
            if (world is null || rules is null || attacker is null || defender is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int diff = WarMath.CommanderAdvantage(rules, attacker.Martial, defender.Martial);
            attackerAdvantage = Math.Max(0, diff);
            defenderAdvantage = Math.Max(0, -diff);
            ref CountyRow c = ref world.Counties.Get(county);
            if (c.Terrain < rules.TerrainDefense.Length)
            {
                defenderAdvantage += rules.TerrainDefense[c.Terrain];
            }

            if (WarQueries.ControllerSide(world, war, county) == defenderSide)
            {
                defenderAdvantage += rules.FortAdvantagePerLevel * WarQueries.FortLevel(world, rules, county);
            }

            if (riverCrossing)
            {
                attackerAdvantage -= rules.RiverCrossingPenalty;
            }
        }

        /// <summary>Attacker's chance without the random factor (the forecast of 05 §14.6).</summary>
        public static Fx Chance(WarRules rules, BattleSide attacker, BattleSide defender, int attackerAdvantage, int defenderAdvantage)
        {
            if (rules is null || attacker is null || defender is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx pa = WarMath.Power(rules, attacker.Units, defender.Units, attacker.KnightProwess);
            Fx pd = WarMath.Power(rules, defender.Units, attacker.Units, defender.KnightProwess);
            return WarMath.WinChance(WarMath.Ratio(rules, pa, attackerAdvantage, pd, defenderAdvantage));
        }

        /// <summary>
        /// Fights a battle at <paramref name="county"/> between the two sides of <paramref name="war"/> present there. The
        /// battle attacker is the side that arrived last (ties: the war attacker). Returns the report (also logged), or null
        /// when one side is absent. Character deaths are queued in <paramref name="deaths"/> for the caller.
        /// </summary>
        public static BattleReport? Fight(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, List<CharacterId> deaths)
        {
            if (world is null || balance is null || rules is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            var att = new BattleSide();
            var def = new BattleSide();
            Gather(world, rules, war, WarSide.Attacker, county, true, att);
            Gather(world, rules, war, WarSide.Defender, county, true, def);
            if (att.Men <= 0 || def.Men <= 0)
            {
                return null;
            }

            // The side that came last attacks.
            GameDate lastAtt = LastArrival(world, att);
            GameDate lastDef = LastArrival(world, def);
            WarSide attackerSide = lastDef > lastAtt ? WarSide.Defender : WarSide.Attacker;
            BattleSide a = attackerSide == WarSide.Attacker ? att : def;
            BattleSide d = attackerSide == WarSide.Attacker ? def : att;
            WarSide defenderSide = WarQueries.Opposite(attackerSide);
            bool river = false;
            for (int i = 0; i < a.Armies.Count; i++)
            {
                ref ArmyRow r = ref world.Armies.Get(a.Armies[i]);
                river |= r.StepRiver && r.ArrivedOn == world.Date;
            }

            Advantages(world, rules, war, county, a, d, defenderSide, river, out int aAdv, out int dAdv);
            Fx pa = WarMath.Power(rules, a.Units, d.Units, a.KnightProwess);
            Fx pd = WarMath.Power(rules, d.Units, a.Units, d.KnightProwess);
            Fx ratio = WarMath.Ratio(rules, pa, aAdv, pd, dAdv);
            Fx chance = WarMath.WinChance(ratio);

            var rng = Rng.For(world.Seed, StreamBattle, war.Packed, county.Packed, (ulong)world.Date.Days);
            Fx noisy = ratio * (Fx.One + rng.NextFx(-rules.RandomR, rules.RandomR));
            bool attackerWon = rng.Chance(WarMath.WinChance(noisy));
            BattleSide winner = attackerWon ? a : d;
            BattleSide loser = attackerWon ? d : a;

            Fx loserShare = WarMath.LoserLossShare(
                rules,
                rng.NextFx(rules.LoserLossesMin, rules.LoserLossesMax),
                WarMath.PursuitPoints(rules, winner.Units, false),
                WarMath.PursuitPoints(rules, loser.Units, true));
            Fx winnerShare = rng.NextFx(rules.WinnerLossesMin, rules.WinnerLossesMax);
            int days = rules.ClashDays + WarMath.MeleeDays(rules, chance) + rules.PursuitDays;

            // The winner cannot lose more men than the beaten side brought to the field ([ИГРА]: a host crushing a
            // remnant does not bleed 8–20 % of itself).
            winnerShare = Fx.Min(winnerShare, Fx.FromRatio(loser.Men, Math.Max(1, winner.Men)));
            int loserLosses = Casualties(world, rules, loser, loserShare, true);
            int winnerLosses = Casualties(world, rules, winner, winnerShare, true);
            loserLosses += DestroyRemnants(world, rules, loser, winner.Men - winnerLosses);

            // Fates of knights and commanders.
            Fates(world, rules, ref rng, winner, true, deaths, war, winner.Lead);
            Fates(world, rules, ref rng, loser, false, deaths, war, winner.Lead);

            // War score and prestige.
            ref WarRow w = ref world.Wars.Wars.Get(war);
            WarSide winnerSide = attackerWon ? attackerSide : defenderSide;
            int loserStrength = winnerSide == WarSide.Attacker ? w.DefenderStrength : w.AttackerStrength;
            Fx score = WarMath.BattleScore(rules, loserLosses, loserStrength);
            if (winnerSide == WarSide.Attacker)
            {
                w.AttackerBattleScore += score;
            }
            else
            {
                w.DefenderBattleScore += score;
            }

            Fx prestige = WarMath.VictoryPrestige(rules, loserLosses);
            if (WarQueries.IsLiving(world, winner.Lead))
            {
                world.EnsureRuler(winner.Lead).Prestige += prestige;
            }

            // Busy for the battle's days; the loser retreats, emptied armies vanish.
            GameDate until = world.Date.AddDays(days);
            for (int i = 0; i < winner.Armies.Count; i++)
            {
                ref ArmyRow r = ref world.Armies.Get(winner.Armies[i]);
                r.BusyUntil = until;
                r.ReplanDue = true;
            }

            var pf = new Pathfinder();
            for (int i = 0; i < loser.Armies.Count; i++)
            {
                ArmyId id = loser.Armies[i];
                ref ArmyRow r = ref world.Armies.Get(id);
                if (r.Men <= 0)
                {
                    Mobilization.Disband(world, id);
                    continue;
                }

                CountyId refuge = Refuge(world, rules, pf, r.Owner, county);
                if (refuge.IsNone)
                {
                    Mobilization.Disband(world, id);
                    continue;
                }

                // The retreat turns back from a step in progress (the army still stands at its origin).
                r = ref world.Armies.Get(id);
                r.NextCounty = CountyId.None;
                r.StepDays = Fx.Zero;
                r.StepProgress = Fx.Zero;
                r.BusyUntil = until;
                r.Order = ArmyOrder.Move;
                r.OrderCounty = refuge;
                r.OrderArmy = ArmyId.None;
                for (int k = 0; k < 4; k++)
                {
                    r.SetWaypoint(k, CountyId.None);
                }

                r.WaypointIndex = 4;
                r.State = ArmyState.Retreating;
                r.ReplanDue = true;
            }

            ClearSiegeAt(world, county, loser);

            for (int i = 0; i < att.Owners.Count; i++)
            {
                Mobilization.SyncRaisedLevy(world, att.Owners[i]);
            }

            for (int i = 0; i < def.Owners.Count; i++)
            {
                Mobilization.SyncRaisedLevy(world, def.Owners[i]);
            }

            var report = new BattleReport
            {
                Date = world.Date,
                War = war,
                County = county,
                AttackerLead = a.Lead,
                DefenderLead = d.Lead,
                AttackerMen = a.Men,
                DefenderMen = d.Men,
                AttackerLosses = attackerWon ? winnerLosses : loserLosses,
                DefenderLosses = attackerWon ? loserLosses : winnerLosses,
                AttackerPower = pa,
                DefenderPower = pd,
                AttackerAdvantage = aAdv,
                DefenderAdvantage = dAdv,
                Chance = chance,
                AttackerWon = attackerWon,
                Days = days,
                Score = score,
                Prestige = prestige,
                AttackerKnights = a.Knights.Count,
                DefenderKnights = d.Knights.Count,
                RiverCrossing = river,
            };
            world.Wars.Log.Add(report);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Battle, war, county, winner.Lead, loser.Lead, score));
            return report;
        }

        /// <summary>
        /// Takes <paramref name="share"/> of the men of every army of the side (floor per army, split over unit classes in
        /// proportion), records the losses at the owners (05 §14.6: half of the levy lost is scattered for 6 months when
        /// <paramref name="scatter"/>). Returns the men lost.
        /// </summary>
        public static int Casualties(World world, WarRules rules, BattleSide side, Fx share, bool scatter)
        {
            if (world is null || rules is null || side is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int total = 0;
            for (int i = 0; i < side.Armies.Count; i++)
            {
                total += TakeLosses(world, rules, side.Armies[i], share, scatter);
            }

            return total;
        }

        /// <summary>
        /// Destroys the beaten armies left with fewer men than <see cref="WarRules.RoutDestroyRatio"/> × the winners'
        /// remaining men ([ИГРА]); their men count as battle losses. Returns the men lost.
        /// </summary>
        public static int DestroyRemnants(World world, WarRules rules, BattleSide loser, int winnerMen)
        {
            if (world is null || rules is null || loser is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(loser));
            }

            int lost = 0;
            Fx floor = rules.RoutDestroyRatio * Math.Max(0, winnerMen);
            for (int i = 0; i < loser.Armies.Count; i++)
            {
                int men = world.Armies.Get(loser.Armies[i]).Men;
                if (men > 0 && Fx.FromInt(men) < floor)
                {
                    lost += TakeLosses(world, rules, loser.Armies[i], Fx.One, true);
                }
            }

            return lost;
        }

        /// <summary>Takes <paramref name="share"/> of an army's men; see <see cref="Casualties"/>.</summary>
        public static int TakeLosses(World world, WarRules rules, ArmyId army, Fx share, bool scatter)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            ref ArmyRow a = ref world.Armies.Get(army);
            int lost = (Fx.Clamp(share, Fx.Zero, Fx.One) * a.Men).FloorToInt();
            lost = Math.Max(0, Math.Min(a.Men, lost));
            if (lost == 0)
            {
                return 0;
            }

            Span<int> units = stackalloc int[UnitClass.Count];
            Span<int> loss = stackalloc int[UnitClass.Count];
            UnitsOf(a, units);
            WarMath.Apportion(lost, units, loss);
            a.LevyMen -= loss[UnitClass.Levy];
            for (int k = 0; k < UnitClass.Count - 1; k++)
            {
                a.SetRegimentMen((RegimentKind)k, a.GetRegimentMen((RegimentKind)k) - loss[k + 1]);
            }

            a.RecountMen();
            if (!world.Wars.Ext.IsCompanyArmy(army))
            {
                RecordLosses(world, rules, a.Owner, loss, scatter);
            }

            return lost;
        }

        /// <summary>Records losses by unit class at the owner: levy lost / scattered, men-at-arms lost per type.</summary>
        public static void RecordLosses(World world, WarRules rules, CharacterId owner, ReadOnlySpan<int> loss, bool scatter)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Characters.Contains(owner))
            {
                return;
            }

            ref RulerRow r = ref world.EnsureRuler(owner);
            int levy = loss[UnitClass.Levy];
            int scattered = scatter ? (rules.LevyScatteredShare * levy).FloorToInt() : 0;
            if (scattered > 0)
            {
                r.LevyScattered += scattered;
                r.LevyScatteredReturn = world.Date.AddDays(30 * rules.LevyScatteredReturnMonths);
            }

            r.LevyLost += levy - scattered;
            for (int k = 0; k < UnitClass.Count - 1; k++)
            {
                if (loss[k + 1] > 0)
                {
                    r.SetLost((RegimentKind)k, r.GetLost((RegimentKind)k) + loss[k + 1]);
                }
            }
        }

        /// <summary>
        /// Nearest county (travel days, ties: lower slot) other than <paramref name="from"/> that is friendly ground for
        /// <paramref name="owner"/> and holds no enemy army; none when there is no such county.
        /// </summary>
        public static CountyId Refuge(World world, WarRules rules, Pathfinder pf, CharacterId owner, CountyId from)
        {
            if (world is null || rules is null || pf is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            pf.Run(world.Adjacency, rules.Travel, from);
            CountyId best = CountyId.None;
            Fx bestDist = Fx.MaxValue;
            foreach (CountyId c in world.Counties)
            {
                if (c == from || !pf.Reachable(c))
                {
                    continue;
                }

                Fx d = pf.Distance(c);
                if (d >= bestDist || !WarQueries.IsFriendly(world, owner, c) || HasEnemyArmy(world, owner, c))
                {
                    continue;
                }

                best = c;
                bestDist = d;
            }

            return best;
        }

        /// <summary>True when an army of an enemy (in any war) of <paramref name="owner"/> stands at <paramref name="county"/>.</summary>
        public static bool HasEnemyArmy(World world, CharacterId owner, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location == county && a.Men > 0 && !WarQueries.EnemyWar(world, owner, a.Owner).IsNone)
                {
                    return true;
                }
            }

            return false;
        }

        private static GameDate LastArrival(World world, BattleSide side)
        {
            GameDate last = new GameDate(0);
            for (int i = 0; i < side.Armies.Count; i++)
            {
                GameDate d = world.Armies.Get(side.Armies[i]).ArrivedOn;
                if (d > last)
                {
                    last = d;
                }
            }

            return last;
        }

        // Knights: death 3 % (win) / 10 % (loss), wound ×3 that (−1 health). Commanders of the losing side: death 2 %,
        // capture 5 %, wound 10 % (05 §14.3–§14.4).
        private static void Fates(World world, WarRules rules, ref Rng rng, BattleSide side, bool won, List<CharacterId> deaths, WarId war, CharacterId captor)
        {
            Fx death = won ? rules.KnightDeathWin : rules.KnightDeathLoss;
            Fx wound = death * rules.KnightWoundMultiplier;
            for (int i = 0; i < side.Knights.Count; i++)
            {
                CharacterId k = side.Knights[i];
                Fx roll = rng.NextFx01();
                if (roll < death)
                {
                    Queue(deaths, k);
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.FellInBattle, war, CountyId.None, k, CharacterId.None, Fx.Zero));
                }
                else if (roll < death + wound)
                {
                    Wound(world, k, rules.KnightWoundHealth);
                }
            }

            if (won)
            {
                return;
            }

            for (int i = 0; i < side.Armies.Count; i++)
            {
                ref ArmyRow a = ref world.Armies.Get(side.Armies[i]);
                CharacterId c = a.Commander;
                if (!WarQueries.IsFitForWar(world, c, 0) || deaths.Contains(c))
                {
                    continue;
                }

                Fx roll = rng.NextFx01();
                if (roll < rules.CommanderDeathLoss)
                {
                    Queue(deaths, c);
                    a.Commander = CharacterId.None;
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.FellInBattle, war, a.Location, c, CharacterId.None, Fx.One));
                }
                else if (roll < rules.CommanderDeathLoss + rules.CommanderCaptureLoss && WarQueries.IsLiving(world, captor))
                {
                    a.Commander = CharacterId.None;
                    Capture(world, rules, war, c, captor);
                }
                else if (roll < rules.CommanderDeathLoss + rules.CommanderCaptureLoss + rules.CommanderWoundLoss)
                {
                    Wound(world, c, rules.CommanderWoundHealth);
                }
            }
        }

        /// <summary>
        /// Takes <paramref name="prisoner"/> captive (05 §14.4): the prisoner flag, a record with the war-score value (the
        /// enemy war leader +50, its heir +25, others 0).
        /// </summary>
        public static void Capture(World world, WarRules rules, WarId war, CharacterId prisoner, CharacterId captor)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (world.Wars.PrisonerIndex(prisoner) >= 0)
            {
                return;
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            Fx score = Fx.Zero;
            if (prisoner == w.Attacker || prisoner == w.Defender)
            {
                score = rules.ScoreCaptureRuler;
            }
            else if (WarDiplomacy.IsHeir(world, w.Attacker, prisoner) || WarDiplomacy.IsHeir(world, w.Defender, prisoner))
            {
                score = rules.ScoreCaptureHeir;
            }

            world.Characters.Get(prisoner).Flags |= CharacterFlags.Prisoner;
            world.Wars.Prisoners.Add(new PrisonerRecord(prisoner, captor, war, score));
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Captured, war, CountyId.None, prisoner, captor, score));
        }

        private static void Queue(List<CharacterId> deaths, CharacterId id)
        {
            if (!deaths.Contains(id))
            {
                deaths.Add(id);
            }
        }

        // A wound costs health but never the last point (dying of wounds is the life system's business).
        private static void Wound(World world, CharacterId id, Fx health)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            Fx h = Fx.Max(Fx.Min(Fx.One, c.Health.ToFx()), c.Health.ToFx() - health);
            c.Health = Fx16.FromFx(h);
        }

        private static void ClearSiegeAt(World world, CountyId county, BattleSide loser)
        {
            ref CountyWarRow cw = ref world.Wars.County(county.Index);
            if (!cw.SiegeWar.IsNone && loser.Owners.Contains(cw.Besieger))
            {
                cw.ClearSiege();
            }
        }
    }
}
