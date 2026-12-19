using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// «Ратный стол» (19 §5.7): a battle of a player's army (by «Карты в бою», command 62) is played in three rounds over its
    /// days — «Сшибка» (3 days), «Сеча» (3–9 days, longer when even), «Перелом» (2 days). A card (command 40) rolls its round
    /// at once, the commander answers on the same rules (19 §6); a round left unplayed is rolled by the commander at its
    /// end. The outcome is applied at the battle's end, or at the end of the round in which a side broke. Other battles are
    /// fought at once by <see cref="DiceBattle.ResolveInstant"/>.
    /// </summary>
    public sealed partial class WarExt
    {
        /// <summary>RNG stream of the hands of cards.</summary>
        public const ulong StreamHand = 0x7761722D68640009UL;

        /// <summary>Card code: no card played.</summary>
        public const sbyte NoCard = -1;

        /// <summary>Card code: «Отступить» (melee only: the battle ends now, lost, with <see cref="AttackRules.RetreatLosses"/>).</summary>
        public const sbyte RetreatCard = -2;

        /// <summary>Card code: «Довериться полководцу» — the commander chose the round's card.</summary>
        public const sbyte AutoCard = -3;

        private readonly BattleSide _sa = new BattleSide();
        private readonly BattleSide _sd = new BattleSide();

        /// <summary>
        /// A war battle at <paramref name="county"/>: by phases when a player fights without the autobattle, else at once.
        /// </summary>
        public void FightWar(World world, WarId war, CountyId county, List<CharacterId> deaths)
        {
            if (world is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deaths));
            }

            Battles.Gather(world, _rules, war, WarSide.Attacker, county, false, _sa);
            Battles.Gather(world, _rules, war, WarSide.Defender, county, false, _sd);
            if (_sa.Men > 0 && _sd.Men > 0 && ShouldPhase(world, war, county, _sa, _sd))
            {
                bool defAttacks = Battles.SecondAttacks(world, _sa, _sd);
                StartPhased(world, war, ArmyId.None, county, defAttacks ? _sd : _sa, defAttacks ? _sa : _sd, defAttacks ? WarSide.Defender : WarSide.Attacker);
                return;
            }

            Battles.Fight(world, Bal, _rules, war, county, deaths);
        }

        /// <summary>A raid met by an interceptor at <paramref name="county"/> (16 §2.2.1): by phases with a player, else at once.</summary>
        public void FightRaid(World world, int raid, CountyId county, List<CharacterId> deaths)
        {
            if (world is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deaths));
            }

            RaidRow r = world.Wars.Ext.Raids[raid];
            var raiders = new BattleSide();
            var others = new BattleSide();
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location != county || !Battles.CanFight(world, a))
                {
                    continue;
                }

                int k = world.Wars.Ext.RaidIndex(id);
                if (k >= 0 && world.Wars.Ext.Raids[k].Raider == r.Raider)
                {
                    Battles.AddArmy(world, raiders, id);
                }
                else if (AttackQueries.RaidHostile(world, r, a))
                {
                    Battles.AddArmy(world, others, id);
                }
            }

            if (raiders.Men <= 0 || others.Men <= 0)
            {
                return;
            }

            if (ShouldPhase(world, WarId.None, county, raiders, others))
            {
                bool othersAttack = Battles.SecondAttacks(world, raiders, others);
                StartPhased(world, WarId.None, r.Army, county, othersAttack ? others : raiders, othersAttack ? raiders : others, othersAttack ? WarSide.Defender : WarSide.Attacker);
                return;
            }

            Battles.AddKnights(world, _rules, raiders);
            Battles.AddKnights(world, _rules, others);
            Battles.FightSides(world, Bal, _rules, WarId.None, county, raiders, others, deaths);
        }


        // 19 §5.1: a player's battle goes to the table by his «Карты в бою»: «Крупные» — both sides ≥ 1 000 men, or the ruler,
        // the heir or a kinsman in the army, or a great battle; «Все мои»; «Никогда».
        private bool ShouldPhase(World world, WarId war, CountyId county, BattleSide a, BattleSide b)
        {
            bool big = a.Men >= Atk.BigMen && b.Men >= Atk.BigMen;
            bool any = false;
            bool bigNeeded = false;
            for (int k = 0; k < 2; k++)
            {
                BattleSide s = k == 0 ? a : b;
                for (int i = 0; i < s.Owners.Count; i++)
                {
                    CharacterId p = s.Owners[i];
                    if (!IsPlayer(world, p))
                    {
                        continue;
                    }

                    string mode = world.Wars.Ext.Attack.CardMode(p);
                    if (mode == "all" || (mode == "big" && (big || KinOnField(world, s, p))))
                    {
                        return true;
                    }

                    any |= mode == "big";
                    bigNeeded |= mode == "big";
                }
            }

            if (!any || !bigNeeded || Atk.Great.Count == 0)
            {
                return false;
            }

            // A great battle (19 §5.11) — needs the people of both sides.
            var aa = new BattleSide();
            var bb = new BattleSide();
            Copy(world, a, aa);
            Copy(world, b, bb);
            Battles.AddKnights(world, _rules, aa);
            Battles.AddKnights(world, _rules, bb);
            BattleSetup setup = DiceBuild.Build(world, _rules, war, county, aa, bb, WarSide.Defender, DiceKey.Phased(world.Seed, 0), 0, false);
            return setup.Great != null;
        }

        private static void Copy(World world, BattleSide from, BattleSide to)
        {
            to.Clear();
            for (int i = 0; i < from.Armies.Count; i++)
            {
                Battles.AddArmy(world, to, from.Armies[i]);
            }
        }

        // The ruler, his heir or a man of his house in an army of the player on this side.
        private static bool KinOnField(World world, BattleSide s, CharacterId player)
        {
            HouseId house = world.Characters.Contains(player) ? world.Characters.Get(player).House : HouseId.None;
            var carried = new List<CharacterId>();
            for (int i = 0; i < s.Armies.Count; i++)
            {
                if (!world.Armies.Contains(s.Armies[i]) || world.Armies.Get(s.Armies[i]).Owner != player)
                {
                    continue;
                }

                ArmyUnits.Carried(world, s.Armies[i], carried);
                ArmyRow a = world.Armies.Get(s.Armies[i]);
                if (a.Carries(player))
                {
                    return true;
                }

                for (int k = 0; k < carried.Count; k++)
                {
                    CharacterId c = carried[k];
                    if (c == player || (!house.IsNone && world.Characters.Contains(c) && world.Characters.Get(c).House == house))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // The day the round ends by the schedule of 19 §5.7.
        private static GameDate RoundEnds(AttackRules r, in PhasedBattleRow b, int round)
        {
            if (b.Dice.Round == 3 && round > 2)
            {
                return new GameDate(b.EndDay);
            }

            if (b.MeleeDays <= 0 || round >= 2 || (b.Started.AddDays(r.ClashDays).Days >= b.EndDay))
            {
                return new GameDate(b.EndDay);
            }

            return round == 0 ? b.Started.AddDays(r.ClashDays) : b.Started.AddDays(r.ClashDays + b.MeleeDays);
        }

        // The battle starts: the dice state, the days by the forecast at D0, the armies held until the end.
        private void StartPhased(World world, WarId war, ArmyId raidArmy, CountyId county, BattleSide attacker, BattleSide defender, WarSide attackerSide)
        {
            AttackState s = world.Wars.Ext.Attack;
            var row = new PhasedBattleRow
            {
                Id = s.NextBattleId++,
                War = war,
                RaidArmy = raidArmy,
                County = county,
                AttackerSide = attackerSide,
                Started = world.Date,
            };
            for (int p = 0; p < 3; p++)
            {
                row.SetCard(true, p, NoCard);
                row.SetCard(false, p, NoCard);
            }

            bool river = Battles.RiverCrossing(world, attacker);
            Battles.AddKnights(world, _rules, attacker);
            Battles.AddKnights(world, _rules, defender);
            BattleSetup setup = DiceBuild.Build(world, _rules, war, county, attacker, defender, WarQueries.Opposite(attackerSide), DiceKey.Phased(world.Seed, row.Id), row.Id, river);
            row.Dice = DiceBattle.Start(setup);
            Fx p0 = DiceBattle.Odds(setup, row.Dice, true, 0, NoCard);
            row.P0 = p0;
            int melee = DiceBattle.MeleeDays(Atk, p0);
            if (setup.Skirmish)
            {
                row.MeleeDays = 0;
                row.EndDay = world.Date.AddDays(Math.Max(1, melee / 2)).Days;
            }
            else
            {
                row.MeleeDays = melee;
                row.EndDay = world.Date.AddDays(Atk.ClashDays + melee + Atk.PursuitDays).Days;
            }

            row.Phase = (BattlePhase)Math.Min(2, (int)row.Dice.Round);
            row.PhaseEnds = RoundEnds(Atk, row, row.Dice.Round);
            row.HandRound = -1;
            OpenRound(setup, ref row);

            GameDate hold = new GameDate(row.EndDay).AddDays(1);
            for (int k = 0; k < 2; k++)
            {
                BattleSide side = k == 0 ? attacker : defender;
                for (int i = 0; i < side.Armies.Count; i++)
                {
                    s.BattleArmies.Add(new BattleArmyRow(row.Id, side.Armies[i], k == 0 ? WarSide.Attacker : WarSide.Defender));
                    ref ArmyRow a = ref world.Armies.Get(side.Armies[i]);
                    a.BusyUntil = hold;
                    a.NextCounty = CountyId.None;
                    a.StepDays = Fx.Zero;
                    a.StepProgress = Fx.Zero;
                }
            }

            s.Battles.Add(row);
            DiceRecord rec = world.Wars.Log.Dice(row.Id);
            DiceBuild.Header(world, setup, rec, world.Date);
            rec.Chance = p0;
            rec.End = new GameDate(row.EndDay);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattleStarted, war, county, attacker.Lead, defender.Lead, Fx.FromInt(row.Id)));
        }

        /// <summary>
        /// Daily step of the table (19 §5.7): a round left unplayed by its end is rolled by the commanders; a decided battle
        /// is applied on its day (the end, or the end of the round in which a side broke).
        /// </summary>
        public void PhasedDaily(World world, List<CharacterId> deaths)
        {
            if (world is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deaths));
            }

            AttackState s = world.Wars.Ext.Attack;
            for (int i = 0; i < s.Battles.Count; i++)
            {
                PhasedBattleRow b = s.Battles[i];
                if (world.Date < b.PhaseEnds)
                {
                    continue;
                }

                BattleSetup? setup = Setup(world, b);
                if (setup == null)
                {
                    world.Wars.Log.EndDice(b.Id);
                    i = RemoveBattle(world, b.Id, i);
                    continue;
                }

                int guard = 0;
                while (!b.Dice.Decided && world.Date >= b.PhaseEnds && guard++ < 4)
                {
                    Roll(world, setup, ref b, true, NoCard, true);
                }

                if (b.Dice.Decided && world.Date >= b.PhaseEnds)
                {
                    Finish(world, setup, b, deaths);
                    i = RemoveBattle(world, b.Id, i);
                    continue;
                }

                s.Battles[i] = b;
            }
        }

        private int RemoveBattle(World world, int id, int index)
        {
            AttackState s = world.Wars.Ext.Attack;
            s.Battles.RemoveAt(index);
            for (int k = s.BattleArmies.Count - 1; k >= 0; k--)
            {
                if (s.BattleArmies[k].Battle == id)
                {
                    ArmyId a = s.BattleArmies[k].Army;
                    if (world.Armies.Contains(a))
                    {
                        ref ArmyRow r = ref world.Armies.Get(a);
                        if (r.BusyUntil > world.Date && r.State != ArmyState.Retreating)
                        {
                            r.BusyUntil = world.Date;
                        }

                        r.ReplanDue = true;
                    }

                    s.BattleArmies.RemoveAt(k);
                }
            }

            return index - 1;
        }

        // Builds both sides from the armies held by the battle.
        private void Sides(World world, int id)
        {
            _sa.Clear();
            _sd.Clear();
            AttackState s = world.Wars.Ext.Attack;
            for (int k = 0; k < s.BattleArmies.Count; k++)
            {
                BattleArmyRow r = s.BattleArmies[k];
                if (r.Battle != id || !world.Armies.Contains(r.Army) || world.Armies.Get(r.Army).Men <= 0)
                {
                    continue;
                }

                Battles.AddArmy(world, r.Side == WarSide.Attacker ? _sa : _sd, r.Army);
            }

            Battles.AddKnights(world, _rules, _sa);
            Battles.AddKnights(world, _rules, _sd);
        }

        // The setup of a battle as the world stands (the sides of its held armies); null when a side is gone.
        private BattleSetup? Setup(World world, in PhasedBattleRow b)
        {
            Sides(world, b.Id);
            if (_sa.Men <= 0 || _sd.Men <= 0)
            {
                return null;
            }

            return DiceBuild.Build(world, _rules, b.War, b.County, _sa, _sd, WarQueries.Opposite(b.AttackerSide), DiceKey.Phased(world.Seed, b.Id), b.Id, b.River);
        }

        /// <summary>The setup of phased battle <paramref name="id"/> now (a read-only view: sides, chips, Дух, decks); null when unknown.</summary>
        public BattleSetup? SetupOf(World world, int id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(id);
            return i < 0 ? null : Setup(world, world.Wars.Ext.Attack.Battles[i]);
        }

        // Rolls the current round: `card` is the card of the side `attacker` (−1: its commander chooses); the other side's
        // commander answers (seeing the card only by scouting). `auto`: both chose by the commanders.
        private void Roll(World world, BattleSetup setup, ref PhasedBattleRow b, bool attacker, int card, bool auto)
        {
            int round = b.Dice.Round;
            int ca;
            int cd;
            bool autoMe = auto || card < 0;
            int mine = card;
            if (b.HandRound != round)
            {
                OpenRound(setup, ref b);
            }

            // The side picking first committed its card when the round opened (the other one scouts it, 19 §5.5); with
            // nobody scouting the attacker picks first, as in an instant battle.
            bool firstA = b.FirstSide != 2;
            int committed = b.FirstSide == 0 ? int.MinValue : b.FirstCard;
            if (autoMe)
            {
                if (firstA == attacker)
                {
                    mine = committed != int.MinValue ? committed : DiceBattle.Choose(setup, b.Dice, attacker, NoCard);
                }
                else
                {
                    int first = committed != int.MinValue ? committed : DiceBattle.Choose(setup, b.Dice, !attacker, NoCard);
                    mine = DiceBattle.Choose(setup, b.Dice, attacker, first);
                    ca = attacker ? mine : first;
                    cd = attacker ? first : mine;
                    RollAndLog(world, setup, ref b, attacker, autoMe, auto, ca, cd, round);
                    return;
                }
            }

            int other = firstA != attacker && committed != int.MinValue ? committed : DiceBattle.Choose(setup, b.Dice, !attacker, mine);
            ca = attacker ? mine : other;
            cd = attacker ? other : mine;
            RollAndLog(world, setup, ref b, attacker, autoMe, auto, ca, cd, round);
        }

        // Freezes both hands of the round now open and the card of the side that picks first when the other scouts it.
        private void OpenRound(BattleSetup setup, ref PhasedBattleRow b)
        {
            int round = b.Dice.Round;
            b.HandRound = (sbyte)round;
            Span<int> hand = stackalloc int[8];
            int n = DiceBattle.Hand(setup, round, true, b.Dice.LostUnit(true), hand);
            b.HandA = PhasedBattleRow.PackHand(hand.Slice(0, n));
            n = DiceBattle.Hand(setup, round, false, b.Dice.LostUnit(false), hand);
            b.HandD = PhasedBattleRow.PackHand(hand.Slice(0, n));
            b.FirstSide = 0;
            b.FirstCard = NoCard;
            if (b.Dice.Decided)
            {
                return;
            }

            if (DiceBattle.Scouts(setup, true))
            {
                b.FirstSide = 2;
                b.FirstCard = (sbyte)Math.Max(-1, DiceBattle.Choose(setup, b.Dice, false, NoCard));
            }
            else if (DiceBattle.Scouts(setup, false))
            {
                b.FirstSide = 1;
                b.FirstCard = (sbyte)Math.Max(-1, DiceBattle.Choose(setup, b.Dice, true, NoCard));
            }
        }

        private void RollAndLog(World world, BattleSetup setup, ref PhasedBattleRow b, bool attacker, bool autoMe, bool auto, int ca, int cd, int round)
        {
            DiceRoundRecord rec = DiceBattle.RollRound(setup, ref b.Dice, ca, cd);
            rec.AutoA = attacker ? autoMe : true;
            rec.AutoD = attacker ? true : autoMe;
            if (auto)
            {
                rec.AutoA = true;
                rec.AutoD = true;
            }

            world.Wars.Log.Dice(b.Id).Rounds.Add(rec);
            int r = Math.Min(2, round);
            b.SetCard(true, r, (sbyte)Math.Max(-1, Math.Min(127, ca)));
            b.SetCard(false, r, (sbyte)Math.Max(-1, Math.Min(127, cd)));
            Fx p = DiceBattle.Odds(setup, b.Dice, true, 0, NoCard);
            if (r == 0)
            {
                b.P0 = p;
            }
            else if (r == 1)
            {
                b.P1 = p;
            }
            else
            {
                b.P2 = p;
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattlePhase, b.War, b.County, setup.A.Source.Lead, setup.D.Source.Lead, p));
            AfterRoll(world, setup, ref b);
        }

        // The next round opens with its schedule (and its frozen hands), or the decided battle waits for its day.
        private void AfterRoll(World world, BattleSetup setup, ref PhasedBattleRow b)
        {
            OpenRound(setup, ref b);
            if (b.Dice.Decided)
            {
                int ended = b.Dice.EndedRound;
                GameDate day = b.Dice.Has(DiceFlags.RetreatA) || b.Dice.Has(DiceFlags.RetreatD) ? world.Date : RoundEnds(Atk, b, ended);
                b.PhaseEnds = day < world.Date ? world.Date : day;
                b.Phase = (BattlePhase)Math.Min(2, ended);
                return;
            }

            b.Phase = (BattlePhase)Math.Min(2, (int)b.Dice.Round);
            GameDate next = RoundEnds(Atk, b, b.Dice.Round);
            b.PhaseEnds = next < world.Date ? world.Date : next;
        }

        // Applies the decided battle (19 §5.8).
        private void Finish(World world, BattleSetup setup, in PhasedBattleRow b, List<CharacterId> deaths)
        {
            Span<int> ca = stackalloc int[3];
            Span<int> cd = stackalloc int[3];
            for (int r = 0; r < 3; r++)
            {
                ca[r] = b.Card(true, r);
                cd[r] = b.Card(false, r);
            }

            DiceRecord rec = world.Wars.Log.Dice(b.Id);
            DiceOutcome o = DiceBattle.Finish(setup, b.Dice, ca, cd, rec);
            o.Days = 1;
            rec.End = world.Date;
            WarId war = b.War.IsNone || world.Wars.Wars.Contains(b.War) ? b.War : WarId.None;
            Battles.Resolve(world, Bal, _rules, war, b.County, setup.A.Source, setup.D.Source, b.AttackerSide, o, b.River, deaths);
            world.Wars.Log.EndDice(b.Id);
        }

        /// <summary>
        /// The attacker's chance in phased battle <paramref name="id"/> now (19 §5.10: the same number as the table and the
        /// forecast); a negative value when the battle is unknown.
        /// </summary>
        public Fx PhasedChance(World world, int id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(id);
            if (i < 0)
            {
                return -Fx.One;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            BattleSetup? setup = Setup(world, b);
            return setup == null ? -Fx.One : DiceBattle.Odds(setup, b.Dice, true, 0, NoCard);
        }

        /// <summary>
        /// Read-only preview for the hand (19 §10.3): the chance of the side of <paramref name="attacker"/> to win the battle if
        /// it plays <paramref name="card"/> in the current round; a negative value when the battle is gone.
        /// </summary>
        public Fx CardPreview(World world, int battleId, bool attacker, sbyte card)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(battleId);
            if (i < 0)
            {
                return -Fx.One;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            BattleSetup? setup = Setup(world, b);
            if (setup == null)
            {
                return -Fx.One;
            }

            Fx p = DiceBattle.Odds(setup, b.Dice, attacker, 0, card);
            return attacker ? p : Fx.One - p;
        }

        /// <summary>
        /// The hand of a side in a round (19 §5.6): cards of its deck whose conditions hold, drawn by the dice key. Writes card
        /// indexes into <paramref name="into"/> (catalogue order); returns their number; 0 when the battle is unknown.
        /// </summary>
        public int Hand(World world, int battleId, int round, bool attacker, Span<int> into)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(battleId);
            if (i < 0)
            {
                return 0;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            if (b.HandRound == round)
            {
                return b.FrozenHand(attacker, into);
            }

            BattleSetup? setup = Setup(world, b);
            return setup == null ? 0 : DiceBattle.Hand(setup, round, attacker, b.Dice.LostUnit(attacker), into);
        }

        /// <summary>
        /// The card the enemy of <paramref name="attacker"/> committed for the current round because this side scouts it
        /// (19 §5.5): its index, or −1 when it is not known (nobody scouts, or the enemy scouts us instead).
        /// </summary>
        public static int KnownEnemyCard(in PhasedBattleRow b, bool attacker)
        {
            if (b.Dice.Decided || b.HandRound != b.Dice.Round)
            {
                return NoCard;
            }

            return b.FirstSide == (attacker ? 2 : 1) ? b.FirstCard : NoCard;
        }

        /// <summary>The side of <paramref name="who"/> in a battle (an owner of a held army); none when not fighting there.</summary>
        public static WarSide BattleSideOf(World world, int battleId, CharacterId who)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            List<BattleArmyRow> rows = world.Wars.Ext.Attack.BattleArmies;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Battle == battleId && world.Armies.Contains(rows[i].Army) && world.Armies.Get(rows[i].Army).Owner == who)
                {
                    return rows[i].Side;
                }
            }

            return WarSide.None;
        }

        /// <summary>
        /// Checks command 40 (19 §10.6): the author fights in the battle, it is not decided, <paramref name="phase"/> is the
        /// current round, the card is in the hand, or «hold_line», «auto», «retreat» (in «Сеча» and «Перелом»). Null when
        /// valid; an old card or an old battle is refused harmlessly (the commander plays the round).
        /// </summary>
        public string? CheckCard(World world, CharacterId author, int battleId, int phase, string card)
        {
            if (world is null || card is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(card));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(battleId);
            if (i < 0)
            {
                return "no such battle";
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            WarSide side = BattleSideOf(world, battleId, author);
            if (side == WarSide.None)
            {
                return "the author does not fight in this battle";
            }

            if (b.Dice.Decided)
            {
                return "the battle is decided";
            }

            if (b.Dice.Round != phase)
            {
                return "not the current round";
            }

            if (card == "auto")
            {
                return null;
            }

            if (card == "hold_line")
            {
                return Atk.CardIndex("hold_line") >= 0 ? null : "unknown card";
            }

            if (card == "retreat")
            {
                return phase >= 1 ? null : "retreat only from «Сеча»";
            }

            int idx = Atk.CardIndex(card);
            if (idx < 0)
            {
                return "unknown card";
            }

            Span<int> hand = stackalloc int[8];
            int n = Hand(world, battleId, phase, side == WarSide.Attacker, hand);
            for (int k = 0; k < n; k++)
            {
                if (hand[k] == idx)
                {
                    return null;
                }
            }

            return "the card is not in the hand";
        }

        /// <summary>Applies command 40 that passed <see cref="CheckCard"/>: the round is rolled now (19 §5.7).</summary>
        public void PlayCard(World world, CharacterId author, int battleId, int phase, string card)
        {
            if (world is null || card is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(card));
            }

            AttackState s = world.Wars.Ext.Attack;
            int i = s.BattleIndex(battleId);
            if (i < 0)
            {
                return;
            }

            PhasedBattleRow b = s.Battles[i];
            BattleSetup? setup = Setup(world, b);
            if (setup == null || b.Dice.Decided)
            {
                return;
            }

            bool attacker = BattleSideOf(world, battleId, author) == WarSide.Attacker;
            if (card == "retreat")
            {
                DiceRoundRecord rec = DiceBattle.Retreat(setup, ref b.Dice, attacker);
                world.Wars.Log.Dice(b.Id).Rounds.Add(rec);
                b.SetCard(attacker, Math.Min(2, phase), RetreatCard);
                AfterRoll(world, setup, ref b);
            }
            else
            {
                int code = card == "auto" ? NoCard : card == "hold_line" ? DiceBattle.HoldLine(setup) : Atk.CardIndex(card);
                Roll(world, setup, ref b, attacker, code, false);
            }

            s.Battles[i] = b;
        }
    }
}
