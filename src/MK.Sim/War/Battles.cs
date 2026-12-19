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
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location != county || !CanFight(world, a) || world.Wars.DirectSide(war, a.Owner) != side)
                {
                    continue;
                }

                AddArmy(world, into, id);
            }

            if (withKnights)
            {
                AddKnights(world, rules, into);
            }
        }

        /// <summary>Adds one army to a side (men, units, the lead by the largest army, the best commander).</summary>
        public static void AddArmy(World world, BattleSide into, ArmyId id)
        {
            if (world is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(into));
            }

            ref ArmyRow a = ref world.Armies.Get(id);
            Span<int> units = stackalloc int[UnitClass.Count];
            int largest = -1;
            for (int i = 0; i < into.Armies.Count; i++)
            {
                largest = Math.Max(largest, world.Armies.Contains(into.Armies[i]) ? world.Armies.Get(into.Armies[i]).Men : 0);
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

        /// <summary>Adds the knights of the side's owners (by the slots of their tiers).</summary>
        public static void AddKnights(World world, WarRules rules, BattleSide into)
        {
            if (world is null || rules is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(into));
            }

            if (rules.Catalog.Enabled)
            {
                // 19 §4.4: the nobles (знать) are chosen once at the muster and kept on the army.
                for (int i = 0; i < into.Armies.Count; i++)
                {
                    if (!world.Armies.Contains(into.Armies[i]))
                    {
                        continue;
                    }

                    ArmyRow a = world.Armies.Get(into.Armies[i]);
                    for (int k = 0; k < 3; k++)
                    {
                        CharacterId n = a.GetNoble(k);
                        if (!n.IsNone && n != into.Commander && !into.Knights.Contains(n) && WarQueries.IsFitForWar(world, n, 0))
                        {
                            into.Knights.Add(n);
                            into.KnightProwess += world.Characters.Get(n).Prowess;
                        }
                    }
                }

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
            return FightSides(world, balance, rules, war, county, att, def, deaths);
        }

        /// <summary>
        /// Fights a battle between two gathered sides (<paramref name="att"/> is the war attacker's side, or the raid's side
        /// when <paramref name="war"/> is none). Null when a side is empty.
        /// </summary>
        public static BattleReport? FightSides(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, BattleSide att, BattleSide def, List<CharacterId> deaths)
        {
            if (world is null || balance is null || rules is null || att is null || def is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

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
            bool river = RiverCrossing(world, a);
            // «Ратный стол» at once (19 §5.1, §6): the same rules, the commanders choose the cards.
            DiceKey key = DiceKey.InstantOf(world.Seed, war.IsNone ? RaidKey(world, a, d) : war.Packed, county.Packed, world.Date.Days);
            BattleSetup setup = DiceBuild.Build(world, rules, war, county, a, d, defenderSide, key, -1, river);
            var record = new DiceRecord();
            DiceBuild.Header(world, setup, record, world.Date);
            DiceOutcome o = DiceBattle.ResolveInstant(setup, record);
            return Resolve(world, balance, rules, war, county, a, d, attackerSide, o, river, deaths);
        }

        /// <summary>The war key of a battle outside a war (19 §5.12): the raid index + 1, shifted.</summary>
        public static ulong RaidKey(World world, BattleSide a, BattleSide d)
        {
            if (world is null || a is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(a));
            }

            for (int k = 0; k < 2; k++)
            {
                BattleSide s = k == 0 ? a : d;
                for (int i = 0; i < s.Armies.Count; i++)
                {
                    int r = world.Wars.Ext.RaidIndex(s.Armies[i]);
                    if (r >= 0)
                    {
                        return (ulong)(r + 1) << 48;
                    }
                }
            }

            return 1UL << 47;
        }

        /// <summary>
        /// Applies the outcome of a battle on the table (19 §5.8): the shares of losses by the dice, the fates by the dice
        /// (the fallen are queued, the captured taken, the wounded hurt; a commander lost leaves his army), the captured
        /// banner (+50 prestige), «Слава» (+5 prestige per natural 20), then the score, the retreat and the report with
        /// the record attached. Logs the record (WarLog 37–39) and returns the report.
        /// </summary>
        public static BattleReport Resolve(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, BattleSide a, BattleSide d, WarSide attackerSide, DiceOutcome outcome, bool river, List<CharacterId> deaths)
        {
            if (world is null || balance is null || rules is null || a is null || d is null || outcome is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            ConsumeEdges(world, a, d);
            bool attackerWon = outcome.AttackerWon;
            BattleSide winner = attackerWon ? a : d;
            BattleSide loser = attackerWon ? d : a;
            Fx loserShare = Fx.Clamp(outcome.LoserShare, Fx.Zero, Fx.One);
            Fx winnerShare = Fx.Min(Fx.Clamp(outcome.WinnerShare, Fx.Zero, Fx.One), Fx.FromRatio(loser.Men, Math.Max(1, winner.Men)));
            int loserLosses = Casualties(world, rules, loser, loserShare, true);
            winnerShare = Fx.Min(winnerShare, Fx.FromRatio(loserLosses, Math.Max(1, winner.Men)) * WinnerLossCapOfLoser);
            int winnerLosses = Casualties(world, rules, winner, winnerShare, true);
            loserLosses += DestroyRemnants(world, rules, loser, winner.Men - winnerLosses);

            DiceRecord rec = outcome.Record;
            for (int i = 0; i < rec.Fates.Count; i++)
            {
                DiceFateRecord f = rec.Fates[i];
                if (f.Fate == DiceFate.Ok || !WarQueries.IsLiving(world, f.Who) || deaths.Contains(f.Who))
                {
                    continue;
                }

                BattleSide own = f.Attacker ? a : d;
                BattleSide foe = f.Attacker ? d : a;
                if (f.Fate == DiceFate.Dead)
                {
                    LeaveCommand(world, own, f.Who);
                    Queue(deaths, f.Who);
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.FellInBattle, war, county, f.Who, foe.Lead, Fx.One));
                }
                else if (f.Fate == DiceFate.Captured && WarQueries.IsLiving(world, foe.Lead) && (war.IsNone || world.Wars.Wars.Contains(war)))
                {
                    LeaveCommand(world, own, f.Who);
                    Capture(world, rules, war, f.Who, foe.Lead);
                }
                else
                {
                    Wound(world, f.Who, rules.CommanderWoundHealth);
                }
            }

            // The captured banner and «Слава» (19 §5.8, §5.4).
            if (rec.Banner && WarQueries.IsLiving(world, winner.Lead))
            {
                world.EnsureRuler(winner.Lead).Prestige += Fx.FromInt(50);
            }

            for (int k = 0; k < 2; k++)
            {
                BattleSide s = k == 0 ? a : d;
                int glory = k == 0 ? outcome.GloryA : outcome.GloryD;
                if (glory > 0 && WarQueries.IsLiving(world, s.Lead))
                {
                    world.EnsureRuler(s.Lead).Prestige += Fx.FromInt(5 * glory);
                }
            }

            int days = Math.Max(1, outcome.Days);
            BattleReport report = Conclude(world, balance, rules, war, county, a, d, attackerSide, attackerWon, winnerLosses, loserLosses, outcome.ModA, outcome.ModD, outcome.PowerA, outcome.PowerD, outcome.Chance, days, river);
            if (rec.End <= rec.Start)
            {
                rec.End = world.Date.AddDays(days);
            }

            // The cards take the losses now, so the report shows «было → стало» per card (19 §10.4); the daily reconcile
            // would otherwise lay them on the cards only after the report was written.
            for (int k = 0; k < 2; k++)
            {
                BattleSide s = k == 0 ? a : d;
                for (int i = 0; i < s.Armies.Count; i++)
                {
                    ArmyUnits.Reconcile(world, rules, s.Armies[i]);
                }
            }

            AfterMen(world, rec.A);
            AfterMen(world, rec.D);
            report.Dice = rec;
            IReadOnlyList<BattleReport> all = world.Wars.Log.Battles;
            rec.ReportIndex = all.Count - 1;
            LogDice(world, rec);
            return report;
        }

        // A lost commander or noble leaves his place in the army.
        private static void LeaveCommand(World world, BattleSide side, CharacterId who)
        {
            for (int i = 0; i < side.Armies.Count; i++)
            {
                if (!world.Armies.Contains(side.Armies[i]))
                {
                    continue;
                }

                ref ArmyRow a = ref world.Armies.Get(side.Armies[i]);
                if (a.Commander == who)
                {
                    a.Commander = CharacterId.None;
                }

                for (int k = 0; k < 3; k++)
                {
                    if (a.GetNoble(k) == who)
                    {
                        a.SetNoble(k, CharacterId.None);
                    }
                }
            }
        }

        private static void AfterMen(World world, DiceSideRecord side)
        {
            for (int i = 0; i < side.Units.Count; i++)
            {
                DiceUnitRecord u = side.Units[i];
                if (u.Id > 0)
                {
                    int k = ArmyUnits.IndexOfId(world, u.Id);
                    u.After = k >= 0 ? world.Wars.Units[k].Men : 0;
                }
            }
        }

        /// <summary>Writes the rounds, the cards and the fates of a battle record into the war journal (19 §11.3).</summary>
        public static void LogDice(World world, DiceRecord rec)
        {
            if (world is null || rec is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rec));
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.DiceCards, rec.War, rec.County, rec.A.Lead, rec.D.Lead, Fx.FromInt(rec.BattleId)));
            for (int i = 0; i < rec.Rounds.Count; i++)
            {
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.DiceRound, rec.War, rec.County, rec.A.Lead, rec.D.Lead, Fx.FromInt(rec.Rounds[i].N)));
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.DiceFate, rec.War, rec.County, rec.A.Lead, rec.D.Lead, Fx.FromInt(rec.Fates.Count)));
        }

        /// <summary>
        /// Attack-stream modifiers of the advantages (16 §2.2.1, §2.2.3): a raid caught pillaging or packing loses
        /// <see cref="AttackRules.ScatterPenalty"/>; a river block attacked by raiders coming by water gains <see cref="AttackRules.BlockAdvantage"/>.
        /// </summary>
        public static void AttackModifiers(World world, WarRules rules, WarId war, CountyId county, BattleSide attacker, BattleSide defender, bool river, ref int attackerAdvantage, ref int defenderAdvantage)
        {
            if (world is null || rules is null || attacker is null || defender is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            // Outside a war (a raid met by an interceptor) the walls of the county help the side whose realm holds it.
            if (war.IsNone && world.Counties.Contains(county))
            {
                CharacterId h = WarQueries.CountyHolder(world, county);
                CharacterId top = h.IsNone ? CharacterId.None : WarQueries.TopLiege(world, h);
                if (!top.IsNone && !defender.Lead.IsNone && WarQueries.TopLiege(world, defender.Lead) == top)
                {
                    defenderAdvantage += rules.FortAdvantagePerLevel * WarQueries.FortLevel(world, rules, county);
                }
            }

            // «Перевес в битве» from a Весть (play/sim-life battle_edge, e.g. «Ударить сейчас» at Ashdown): the owner is the
            // top liege of the side's lead; the edge is consumed by the battle that used it.
            attackerAdvantage += EdgeOf(world, attacker);
            defenderAdvantage += EdgeOf(world, defender);

            WarExtState e = world.Wars.Ext;
            if (e.Raids.Count == 0)
            {
                return;
            }

            if (Scattered(world, attacker))
            {
                attackerAdvantage -= rules.Attacks.ScatterPenalty;
            }

            if (Scattered(world, defender))
            {
                defenderAdvantage -= rules.Attacks.ScatterPenalty;
            }

            if (river && Rivers.IsBlockingSide(world, defender))
            {
                defenderAdvantage += rules.Attacks.BlockAdvantage;
            }
        }

        /// <summary>Active battle edge of the side's top liege (0 when none; 17 §6.2 battle_edge).</summary>
        public static int EdgeOf(World world, BattleSide side)
        {
            if (world is null || side is null || side.Lead.IsNone || world.Events.Edges.Count == 0)
            {
                return 0;
            }

            CharacterId top = WarQueries.TopLiege(world, side.Lead);
            return world.Events.BattleEdge(top, world.Date);
        }

        /// <summary>Consumes the battle edges of both sides' top lieges once a battle is over.</summary>
        public static void ConsumeEdges(World world, BattleSide a, BattleSide b)
        {
            if (world is null || world.Events.Edges.Count == 0)
            {
                return;
            }

            if (a != null && !a.Lead.IsNone)
            {
                world.Events.ConsumeBattleEdge(WarQueries.TopLiege(world, a.Lead));
            }

            if (b != null && !b.Lead.IsNone)
            {
                world.Events.ConsumeBattleEdge(WarQueries.TopLiege(world, b.Lead));
            }
        }

        /// <summary>True when an army of the side crossed a river into the county today.</summary>
        public static bool RiverCrossing(World world, BattleSide side)
        {
            if (world is null || side is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(side));
            }

            bool river = false;
            for (int i = 0; i < side.Armies.Count; i++)
            {
                ref ArmyRow r = ref world.Armies.Get(side.Armies[i]);
                river |= r.StepRiver && r.ArrivedOn == world.Date;
            }

            return river;
        }

        /// <summary>The side that arrived last attacks (ties: the first side).</summary>
        public static bool SecondAttacks(World world, BattleSide first, BattleSide second)
        {
            if (world is null || first is null || second is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(first));
            }

            return LastArrival(world, second) > LastArrival(world, first);
        }

        // True when a raid army of the side is pillaging or packing (caught «рассеяны по округе»).
        private static bool Scattered(World world, BattleSide side)
        {
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < side.Armies.Count; i++)
            {
                int r = e.RaidIndex(side.Armies[i]);
                if (r >= 0 && (e.Raids[r].Phase == RaidPhase.Pillaging || e.Raids[r].Phase == RaidPhase.Packing))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>[ИГРА] Winner losses are at most this share of the loser's losses (play/fix).</summary>
        public static readonly Fx WinnerLossCapOfLoser = Fx.One;

        /// <summary>
        /// Applies the outcome of a battle (05 §14.6): casualties with pursuit (<paramref name="extraLoserLoss"/> added to the
        /// loser's share, e.g. a retreat in the melee), destroyed remnants, fates of knights and commanders, war score (when
        /// <paramref name="war"/> is a war), prestige, the beaten raid's baggage (16 §2.2.1), the loser's retreat. Logs and
        /// returns the report.
        /// </summary>
        public static BattleReport Resolve(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, BattleSide a, BattleSide d, WarSide attackerSide, int aAdv, int dAdv, Fx pa, Fx pd, Fx chance, bool attackerWon, int days, bool river, ref Rng rng, List<CharacterId> deaths, Fx extraLoserLoss)
            => Resolve(world, balance, rules, war, county, a, d, attackerSide, aAdv, dAdv, pa, pd, chance, attackerWon, days, river, ref rng, deaths, extraLoserLoss, false);

        /// <summary>
        /// <see cref="Resolve(World, BalanceTables, WarRules, WarId, CountyId, BattleSide, BattleSide, WarSide, int, int, Fx, Fx, Fx, bool, int, bool, ref Rng, List{CharacterId}, Fx)"/>;
        /// <paramref name="capWinner"/>: the winner loses at most <see cref="WinnerLossCapOfLoser"/> of the loser's losses (battles by
        /// phases, where the player reads the numbers; play/fix).
        /// </summary>
        public static BattleReport Resolve(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, BattleSide a, BattleSide d, WarSide attackerSide, int aAdv, int dAdv, Fx pa, Fx pd, Fx chance, bool attackerWon, int days, bool river, ref Rng rng, List<CharacterId> deaths, Fx extraLoserLoss, bool capWinner)
        {
            if (world is null || balance is null || rules is null || a is null || d is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            ConsumeEdges(world, a, d);
            WarSide defenderSide = WarQueries.Opposite(attackerSide);
            BattleSide winner = attackerWon ? a : d;
            BattleSide loser = attackerWon ? d : a;

            Fx loserShare = WarMath.LoserLossShare(
                rules,
                rng.NextFx(rules.LoserLossesMin, rules.LoserLossesMax),
                WarMath.PursuitPoints(rules, winner.Units, false),
                WarMath.PursuitPoints(rules, loser.Units, true));
            Fx winnerShare = rng.NextFx(rules.WinnerLossesMin, rules.WinnerLossesMax);
            if (extraLoserLoss > Fx.Zero)
            {
                // «Отступить» в Сече: no pursuit losses, the extra share now; the winner pays half its usual price.
                loserShare = Fx.Min(Fx.One, rules.LoserLossesMin + extraLoserLoss);
                winnerShare = winnerShare * Fx.Half;
            }

            // The winner cannot lose more men than the beaten side brought to the field ([ИГРА]: a host crushing a
            // remnant does not bleed 8–20 % of itself).
            winnerShare = Fx.Min(winnerShare, Fx.FromRatio(loser.Men, Math.Max(1, winner.Men)));
            int loserLosses = Casualties(world, rules, loser, loserShare, true);

            // [ИГРА] play/fix: in a battle by phases the winner never bleeds more than WinnerLossCapOfLoser of what the beaten
            // side lost (a large host that wins does not lose 2–3 times the men of the routed band).
            if (capWinner)
            {
                winnerShare = Fx.Min(winnerShare, Fx.FromRatio(loserLosses, Math.Max(1, winner.Men)) * WinnerLossCapOfLoser);
            }

            int winnerLosses = Casualties(world, rules, winner, winnerShare, true);
            loserLosses += DestroyRemnants(world, rules, loser, winner.Men - winnerLosses);

            // Fates of knights and commanders.
            Fates(world, rules, ref rng, winner, true, deaths, war, winner.Lead);
            Fates(world, rules, ref rng, loser, false, deaths, war, winner.Lead);

            return Conclude(world, balance, rules, war, county, a, d, attackerSide, attackerWon, winnerLosses, loserLosses, aAdv, dAdv, pa, pd, chance, days, river);
        }

        // Score, prestige, busy days, the loser's retreat, the siege, the levy sync, the report.
        private static BattleReport Conclude(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, BattleSide a, BattleSide d, WarSide attackerSide, bool attackerWon, int winnerLosses, int loserLosses, int aAdv, int dAdv, Fx pa, Fx pd, Fx chance, int days, bool river)
        {
            WarSide defenderSide = WarQueries.Opposite(attackerSide);
            BattleSide winner = attackerWon ? a : d;
            BattleSide loser = attackerWon ? d : a;
            // War score and prestige.
            WarSide winnerSide = attackerWon ? attackerSide : defenderSide;
            Fx score = Fx.Zero;
            if (!war.IsNone && world.Wars.Wars.Contains(war))
            {
                ref WarRow w = ref world.Wars.Wars.Get(war);
                int loserStrength = winnerSide == WarSide.Attacker ? w.DefenderStrength : w.AttackerStrength;
                score = WarMath.BattleScore(rules, loserLosses, loserStrength);
                if (winnerSide == WarSide.Attacker)
                {
                    w.AttackerBattleScore += score;
                }
                else
                {
                    w.DefenderBattleScore += score;
                }
            }

            Fx prestige = WarMath.VictoryPrestige(rules, loserLosses);
            if (WarQueries.IsLiving(world, winner.Lead))
            {
                world.EnsureRuler(winner.Lead).Prestige += prestige;
            }

            // Busy for the battle's days; the loser retreats, emptied armies vanish; a beaten raid loses its baggage.
            GameDate until = world.Date.AddDays(days);
            for (int i = 0; i < winner.Armies.Count; i++)
            {
                if (!world.Armies.Contains(winner.Armies[i]))
                {
                    continue;
                }

                ref ArmyRow r = ref world.Armies.Get(winner.Armies[i]);
                r.BusyUntil = until;
                r.ReplanDue = true;
            }

            WarExt.Of(world, balance, rules).OnBattleLost(world, loser, winner.Lead, war);
            var pf = new Pathfinder();
            for (int i = 0; i < loser.Armies.Count; i++)
            {
                ArmyId id = loser.Armies[i];
                if (!world.Armies.Contains(id))
                {
                    continue;
                }

                ref ArmyRow r = ref world.Armies.Get(id);
                if (r.Men <= 0)
                {
                    Mobilization.Disband(world, id);
                    continue;
                }

                CountyId refuge = world.Wars.Ext.IsRaidArmy(id) ? WarExt.Of(world, balance, rules).RaidRefuge(world, id) : Refuge(world, rules, pf, r.Owner, county);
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

            for (int i = 0; i < a.Owners.Count; i++)
            {
                Mobilization.SyncRaisedLevy(world, a.Owners[i]);
            }

            for (int i = 0; i < d.Owners.Count; i++)
            {
                Mobilization.SyncRaisedLevy(world, d.Owners[i]);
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
            if (!world.Wars.Ext.IsCompanyArmy(army) && !(world.Wars.Ext.Attack.Host.Formed && world.Wars.Ext.Attack.Host.Army == army))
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
                else if (roll < rules.CommanderDeathLoss + rules.CommanderCaptureLoss && WarQueries.IsLiving(world, captor) && (war.IsNone || world.Wars.Wars.Contains(war)))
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

            // A captive of a raid (16 §2.2.2 «Полон») has no war and no war-score value.
            Fx score = Fx.Zero;
            if (!war.IsNone)
            {
                ref WarRow w = ref world.Wars.Wars.Get(war);
                if (prisoner == w.Attacker || prisoner == w.Defender)
                {
                    score = rules.ScoreCaptureRuler;
                }
                else if (WarDiplomacy.IsHeir(world, w.Attacker, prisoner) || WarDiplomacy.IsHeir(world, w.Defender, prisoner))
                {
                    score = rules.ScoreCaptureHeir;
                }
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
