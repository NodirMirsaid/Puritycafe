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
        /// Resolves a battle between two gathered sides «без стола» (22 §5.3): the side that came last attacks; the lines of
        /// both commanders, their Наказы and the dice are those of the table, played at once.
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
            DiceKey key = DiceKey.InstantOf(world.Seed, war.IsNone ? RaidKey(world, a, d) : war.Packed, county.Packed, world.Date.Days);
            LineSetup setup = LineWorld.Build(world, rules, war, county, a, d, key, -1, river);
            if (setup.A.Side.Cards.Length == 0 || setup.D.Side.Cards.Length == 0)
            {
                return null;
            }

            LineOutcome o = LineAftermath.ResolveInstant(world, setup, new LineBattleRecord());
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
        /// Applies the outcome of a battle of the line (22 §4.10, 19 §5.8): the men lost by card, the fates, the banner and
        /// «Слава», then the score, the prestige, the retreat and the report (the same as ever). <paramref name="a"/> and
        /// <paramref name="d"/> are the sides as they stand now; the cards and the people are those of the outcome's setup.
        /// </summary>
        public static BattleReport Resolve(World world, BalanceTables balance, WarRules rules, WarId war, CountyId county, BattleSide a, BattleSide d, WarSide attackerSide, LineOutcome outcome, bool river, List<CharacterId> deaths)
        {
            if (world is null || balance is null || rules is null || a is null || d is null || outcome is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            ConsumeEdges(world, a, d);
            bool attackerWon = outcome.AttackerWon;
            int w = attackerWon ? LineState.Attacker : LineState.Defender;
            BattleSide winner = attackerWon ? a : d;
            BattleSide loser = attackerWon ? d : a;
            LineSetup setup = outcome.Setup;
            int winnerMen = winner.Men;
            LineAftermathRules after = LineWorld.RulesOf(rules).Aftermath;

            // The beaten side cannot lose more men than the winner brought ([ИГРА]: «Числом» of the line stops at +5, so a
            // band may hold the field against a host — it does not cut the host down).
            int loserCap = (int)Math.Min(int.MaxValue, (long)winnerMen * after.LoserLossCapOfWinnerPct / 100);
            LineBattleRecord rec = outcome.Record;
            LineSideRecord lostRec = attackerWon ? rec.D : rec.A;
            LineSideRecord wonRec = attackerWon ? rec.A : rec.D;
            MenNow(world, setup.Of(1 - w), lostRec);
            MenNow(world, setup.Of(w), wonRec);
            int loserLosses = CardLosses(world, rules, setup.Of(1 - w), outcome.Men[1 - w], loserCap, lostRec);

            // The winner never bleeds more than the beaten side lost ([ИГРА]: a host crushing a remnant does not lose 8–20 %
            // of itself).
            int cap = (Fx.FromInt(loserLosses) * WinnerLossCapOfLoser).FloorToInt();
            int winnerLosses = CardLosses(world, rules, setup.Of(w), outcome.Men[w], cap, wonRec);
            loserLosses += DestroyRemnants(world, rules, loser, winnerMen - winnerLosses);
            Scattered(world, setup.Of(1 - w), lostRec);

            for (int i = 0; i < rec.Fates.Count; i++)
            {
                LineFateRecord f = rec.Fates[i];
                if (f.Fate == LineFate.Ok || !WarQueries.IsLiving(world, f.Who) || deaths.Contains(f.Who))
                {
                    continue;
                }

                BattleSide own = f.Attacker ? a : d;
                BattleSide foe = f.Attacker ? d : a;
                if (f.Fate == LineFate.Dead)
                {
                    LeaveCommand(world, own, f.Who);
                    Queue(deaths, f.Who);
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.FellInBattle, war, county, f.Who, foe.Lead, Fx.One));
                }
                else if (f.Fate == LineFate.Captured && WarQueries.IsLiving(world, foe.Lead) && (war.IsNone || world.Wars.Wars.Contains(war)))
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
                world.EnsureRuler(winner.Lead).Prestige += Fx.FromInt(after.BannerPrestige);
            }

            for (int k = 0; k < 2; k++)
            {
                BattleSide s = k == 0 ? a : d;
                if (outcome.Glory[k] > 0 && WarQueries.IsLiving(world, s.Lead))
                {
                    world.EnsureRuler(s.Lead).Prestige += Fx.FromInt(after.GloryPrestige * outcome.Glory[k]);
                }
            }

            int days = Math.Max(1, outcome.Days);
            Fx pa = Fx.FromInt(LineBuild.Shown(LineBuild.ArmyPower(setup.A.Side)));
            Fx pd = Fx.FromInt(LineBuild.Shown(LineBuild.ArmyPower(setup.D.Side)));
            BattleReport report = Conclude(world, balance, rules, war, county, a, d, attackerSide, attackerWon, winnerLosses, loserLosses, setup.A.MoraleStart, setup.D.MoraleStart, pa, pd, outcome.Chance, days, river);
            if (rec.End <= rec.Start)
            {
                rec.End = world.Date.AddDays(days);
            }

            // The counters and the cards agree already (the losses went by card); the reconcile folds what is left.
            for (int k = 0; k < 2; k++)
            {
                BattleSide s = k == 0 ? a : d;
                for (int i = 0; i < s.Armies.Count; i++)
                {
                    ArmyUnits.Reconcile(world, rules, s.Armies[i]);
                }
            }

            report.Line = rec;
            IReadOnlyList<BattleReport> all = world.Wars.Log.Battles;
            rec.ReportIndex = all.Count - 1;
            LogLine(world, rec);
            return report;
        }

        /// <summary>
        /// A side loses the men of its cards (22 §4.10 п. 4): each card its own, the counters of its army with it, at most
        /// <paramref name="cap"/> men in all (the cards give up in proportion). A class counter standing in for cards loses
        /// from itself. Returns the men lost; <paramref name="record"/> gets them by card.
        /// </summary>
        public static int CardLosses(World world, WarRules rules, LineSetupSide side, int[] lostByCard, int cap, LineSideRecord? record = null)
        {
            if (world is null || rules is null || side is null || lostByCard is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(side));
            }

            LineCard[] cards = side.Side.Cards;
            long asked = 0;
            for (int i = 0; i < cards.Length && i < lostByCard.Length; i++)
            {
                asked += Math.Max(0, lostByCard[i]);
            }

            if (asked <= 0 || cap <= 0)
            {
                return 0;
            }

            int total = 0;
            Span<int> loss = stackalloc int[UnitClass.Count];
            Span<int> units = stackalloc int[UnitClass.Count];
            BattleSide src = side.Source;
            for (int k = 0; k < src.Armies.Count; k++)
            {
                ArmyId army = src.Armies[k];
                if (!world.Armies.Contains(army))
                {
                    continue;
                }

                loss.Clear();
                ref ArmyRow a = ref world.Armies.Get(army);
                UnitsOf(a, units);
                for (int i = 0; i < cards.Length && i < lostByCard.Length; i++)
                {
                    if (side.CardArmy[i] != army || lostByCard[i] <= 0)
                    {
                        continue;
                    }

                    int want = asked > cap ? (int)((long)lostByCard[i] * cap / asked) : lostByCard[i];
                    if (cards[i].Id > 0)
                    {
                        int lost = ArmyUnits.Lose(world, army, cards[i].Id, want, out int pool);
                        lost = Math.Min(lost, units[pool] - loss[pool]);
                        loss[pool] += Math.Max(0, lost);
                        Took(record, i, lost);
                    }
                    else
                    {
                        int c = Math.Max(0, Math.Min(UnitClass.Count - 1, side.CardClass[i]));
                        int lost = Math.Max(0, Math.Min(want, units[c] - loss[c]));
                        loss[c] += lost;
                        Took(record, i, lost);
                    }
                }

                int lostHere = 0;
                for (int c = 0; c < UnitClass.Count; c++)
                {
                    lostHere += loss[c];
                }

                if (lostHere == 0)
                {
                    continue;
                }

                a.LevyMen -= loss[UnitClass.Levy];
                for (int c = 0; c < UnitClass.Count - 1; c++)
                {
                    a.SetRegimentMen((RegimentKind)c, a.GetRegimentMen((RegimentKind)c) - loss[c + 1]);
                }

                a.RecountMen();
                if (!world.Wars.Ext.IsCompanyArmy(army) && !(world.Wars.Ext.Attack.Host.Formed && world.Wars.Ext.Attack.Host.Army == army))
                {
                    RecordLosses(world, rules, a.Owner, loss, true);
                }

                ArmyUnits.DropEmpty(world, army);
                total += lostHere;
            }

            return total;
        }

        // The men of the cards as the battle ends: hunger and sickness have taken theirs since the first day, and those are
        // not the losses of the battle.
        private static void MenNow(World world, LineSetupSide side, LineSideRecord record)
        {
            Span<int> units = stackalloc int[UnitClass.Count];
            for (int i = 0; i < record.Units.Count && i < side.Side.Cards.Length; i++)
            {
                LineUnitRecord u = record.Units[i];
                int men = 0;
                if (u.Id > 0)
                {
                    int k = ArmyUnits.IndexOfId(world, u.Id);
                    men = k >= 0 ? world.Wars.Units[k].Men : 0;
                }
                else if (world.Armies.Contains(side.CardArmy[i]))
                {
                    UnitsOf(world.Armies.Get(side.CardArmy[i]), units);
                    men = Math.Min(u.Before, units[Math.Max(0, Math.Min(UnitClass.Count - 1, side.CardClass[i]))]);
                }

                u.Lost = 0;
                u.After = men;
            }
        }

        private static void Took(LineSideRecord? record, int card, int lost)
        {
            if (record != null && card < record.Units.Count && lost > 0)
            {
                LineUnitRecord u = record.Units[card];
                lost = Math.Min(lost, u.After);
                u.Lost += lost;
                u.After -= lost;
            }
        }

        // An army cut down to a remnant is scattered: nobody of its cards is left.
        private static void Scattered(World world, LineSetupSide side, LineSideRecord record)
        {
            for (int i = 0; i < record.Units.Count && i < side.Side.Cards.Length; i++)
            {
                if (!world.Armies.Contains(side.CardArmy[i]) || world.Armies.Get(side.CardArmy[i]).Men <= 0)
                {
                    Took(record, i, record.Units[i].After);
                }
            }
        }

        /// <summary>The events of the journal of a finished battle (19 §11.3): the cards, each round, the fates.</summary>
        public static void LogLine(World world, LineBattleRecord rec)
        {
            if (world is null || rec is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rec));
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.DiceCards, rec.War, rec.County, rec.A.Lead, rec.D.Lead, Fx.FromInt(rec.BattleId)));
            for (int i = 0; i < rec.Rounds.Count; i++)
            {
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.DiceRound, rec.War, rec.County, rec.A.Lead, rec.D.Lead, Fx.FromInt(rec.Rounds[i].Round)));
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.DiceFate, rec.War, rec.County, rec.A.Lead, rec.D.Lead, Fx.FromInt(rec.Fates.Count)));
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

        /// <summary>[ИГРА] Winner losses are at most this share of the loser's losses (play/fix).</summary>
        public static readonly Fx WinnerLossCapOfLoser = Fx.One;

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
