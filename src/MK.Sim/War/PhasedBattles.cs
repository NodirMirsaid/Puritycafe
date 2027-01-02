using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// «Ратный стол» (22 §4, §11.2; the days are those of 19 §5.7): a battle of a player's army (by «Карты в бою», command 62)
    /// is played in three Круги over its days — «Сшибка» (3 days), «Сеча» (3–9 days, longer when even), «Перелом» (2 days); a
    /// Стычка by <c>skirmish.round_days</c>. The player sets his line (command 65) and gives a Наказ a round (command 66; the
    /// old command 40 hands the round to the commander); nothing is rolled before the day of the round, and then both
    /// commanders answer on the same rules (22 §5). A round without a Наказ of the player is his commander's. The outcome is
    /// applied on the day a side breaks or the last round is played. Other battles are fought at once by
    /// <see cref="LineAftermath.ResolveInstant"/>.
    /// </summary>
    public sealed partial class WarExt
    {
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
            if (_sa.Men > 0 && _sd.Men > 0 && GoesToTable(world, _rules, war, county, _sa, _sd))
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

            if (GoesToTable(world, _rules, WarId.None, county, raiders, others))
            {
                bool othersAttack = Battles.SecondAttacks(world, raiders, others);
                StartPhased(world, WarId.None, r.Army, county, othersAttack ? others : raiders, othersAttack ? raiders : others, othersAttack ? WarSide.Defender : WarSide.Attacker);
                return;
            }

            Battles.AddKnights(world, _rules, raiders);
            Battles.AddKnights(world, _rules, others);
            Battles.FightSides(world, Bal, _rules, WarId.None, county, raiders, others, deaths);
        }


        // 19 §5.1 (22 §4.1): a player's battle goes to the table by his «Карты в бою»: «Крупные» — both sides ≥ 1 000 men, or
        // the ruler, the heir or a kinsman in the army, or a great battle; «Все мои»; «Никогда». The forecast of the player asks
        // the same (23 §4.1 п. 12): the строй by default stands only at the table.
        internal static bool GoesToTable(World world, WarRules rules, WarId war, CountyId county, BattleSide a, BattleSide b)
        {
            bool big = a.Men >= rules.Attacks.BigMen && b.Men >= rules.Attacks.BigMen;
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

                    bigNeeded |= mode == "big";
                }
            }

            if (!bigNeeded || rules.Attacks.Great.Count == 0)
            {
                return false;
            }

            // A great battle (19 §5.11) — needs the people of both sides.
            var aa = new BattleSide();
            var bb = new BattleSide();
            Copy(world, a, aa);
            Copy(world, b, bb);
            Battles.AddKnights(world, rules, aa);
            Battles.AddKnights(world, rules, bb);
            return LineWorld.IsGreat(world, rules, war, county, aa, bb);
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

        private LineRules Line => LineWorld.RulesOf(_rules);

        /// <summary>
        /// The day round <paramref name="round"/> of a battle on the table is played (22 §4.13): Сшибка, Сеча and Перелом end
        /// as on the map (19 §5.7); the rounds of a Стычка take the days of <c>skirmish.round_days</c>.
        /// </summary>
        public GameDate RoundDay(in PhasedBattleRow b, int round)
        {
            if (b.Line.Columns == 1)
            {
                int days = 0;
                for (int r = 0; r <= Math.Min(round, LineRules.RoundCount - 1); r++)
                {
                    days += Line.SkirmishRoundDays[r];
                }

                return b.Started.AddDays(days);
            }

            if (round >= LineRules.RoundCount - 1)
            {
                return new GameDate(b.EndDay);
            }

            return round == 0 ? b.Started.AddDays(Atk.ClashDays) : b.Started.AddDays(Atk.ClashDays + b.MeleeDays);
        }

        // The battle starts: both commanders set their lines and the side of the player takes his строй (23 §4.1), the days come from the forecast at D0, the armies are held
        // until the end. A player who may set his own line (the step of the table) is waited for until the day of Сшибка.
        private void StartPhased(World world, WarId war, ArmyId raidArmy, CountyId county, BattleSide attacker, BattleSide defender, WarSide attackerSide)
        {
            AttackState s = world.Wars.Ext.Attack;
            LineRules line = Line;
            var att = new BattleSide();
            var def = new BattleSide();
            Copy(world, attacker, att);
            Copy(world, defender, def);
            Battles.AddKnights(world, _rules, att);
            Battles.AddKnights(world, _rules, def);
            bool river = Battles.RiverCrossing(world, att);
            int id = s.NextBattleId++;
            LineSetup setup = LineWorld.Build(world, _rules, war, county, att, def, DiceKey.Phased(world.Seed, id), id, river);
            var row = new PhasedBattleRow
            {
                Id = id,
                War = war,
                RaidArmy = raidArmy,
                County = county,
                AttackerSide = attackerSide,
                Started = world.Date,
                Setup = setup,
                Line = LineFormations.Effective(world, setup, true).State,
                River = river,
                Step = (byte)s.StepOf(line),
                Master = setup.Master < 0 ? PhasedBattleRow.NoMaster : (byte)setup.Master,
                Order = LineOrder.None,
            };
            Fx p0 = LineOdds.Chance(line, row.Line).Value;
            row.P0 = p0;
            if (setup.Skirmish)
            {
                row.MeleeDays = 0;
                row.EndDay = RoundDay(row, LineRules.RoundCount - 1).Days;
            }
            else
            {
                row.MeleeDays = LineAftermath.MeleeDays(Atk, p0);
                row.EndDay = world.Date.AddDays(Atk.ClashDays + row.MeleeDays + Atk.PursuitDays).Days;
            }

            row.Phase = BattlePhase.Clash;
            row.PhaseEnds = RoundDay(row, 0);
            LineBattleRecord rec = world.Wars.Log.Live(id);
            LineAftermath.Header(world, setup, rec, world.Date);
            rec.Chance = p0;
            rec.End = new GameDate(row.EndDay);
            if (row.Master == PhasedBattleRow.NoMaster || row.Step < line.DeployStep)
            {
                AcceptLine(world, ref row);
            }

            GameDate hold = new GameDate(row.EndDay).AddDays(1);
            for (int k = 0; k < 2; k++)
            {
                BattleSide side = k == 0 ? att : def;
                for (int i = 0; i < side.Armies.Count; i++)
                {
                    s.BattleArmies.Add(new BattleArmyRow(id, side.Armies[i], k == 0 ? WarSide.Attacker : WarSide.Defender));
                    ref ArmyRow a = ref world.Armies.Get(side.Armies[i]);
                    a.BusyUntil = hold;
                    a.NextCounty = CountyId.None;
                    a.StepDays = Fx.Zero;
                    a.StepProgress = Fx.Zero;
                }
            }

            s.Battles.Add(row);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattleStarted, war, county, att.Lead, def.Lead, Fx.FromInt(id)));
        }

        // The lines stand: the hands are dealt (if the step of the table has opened the Приёмы), the cards of the armies
        // learn their places, the battle waits for the Наказы of Сшибка.
        private void AcceptLine(World world, ref PhasedBattleRow b)
        {
            b.Line = LineBattle.DealAt(Line, b.Line, DiceKey.Phased(world.Seed, b.Id), b.Step);
            b.Deployed = true;
            MirrorLine(world, b, false);
        }

        // The one writer of ArmyUnitRow.Col and EnteredRound (22 §11.1): the truth is the state of the line.
        private static void MirrorLine(World world, in PhasedBattleRow b, bool clear)
        {
            List<ArmyUnitRow> units = world.Wars.Units;
            for (int side = 0; side < 2; side++)
            {
                LineCard[] cards = b.Line.Sides[side].Cards;
                for (int i = 0; i < cards.Length; i++)
                {
                    int k = cards[i].Id > 0 ? ArmyUnits.IndexOfId(world, cards[i].Id) : -1;
                    if (k < 0)
                    {
                        continue;
                    }

                    ArmyUnitRow u = units[k];
                    u.Col = clear ? ArmyUnitRow.NoPlace : b.Line.Col[side][i];
                    u.EnteredRound = clear ? ArmyUnitRow.NoPlace : b.Line.Entered[side][i];
                    units[k] = u;
                }
            }
        }

        /// <summary>
        /// The battles of the table, once a day: a round whose day has come is played with the Наказ of the player (his
        /// commander's when he gave none) and of the enemy commander; a decided battle is applied.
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
                if (!SidesStand(world, b.Id))
                {
                    // A side has left the field (peace was made, its army is gone): nothing is decided and nothing is
                    // applied; the armies are free from today and the log says so — the table must not end in silence.
                    BreakUp(world, b);
                    i = RemoveBattle(world, b, i);
                    continue;
                }

                if (world.Date < b.PhaseEnds && !b.Line.Decided)
                {
                    continue;
                }

                int guard = 0;
                while (!b.Line.Decided && world.Date >= b.PhaseEnds && guard++ <= LineRules.RoundCount)
                {
                    PlayRound(world, ref b);
                }

                if (b.Line.Decided)
                {
                    Finish(world, b, deaths);
                    i = RemoveBattle(world, b, i);
                    continue;
                }

                s.Battles[i] = b;
            }
        }

        // Plays the round whose day has come.
        private void PlayRound(World world, ref PhasedBattleRow b)
        {
            LineRules line = Line;
            LineBattleRecord rec = world.Wars.Log.Live(b.Id);
            if (!b.Deployed)
            {
                AcceptLine(world, ref b);
                rec.Notes.Add("До дня Сшибки приказа о строе не было: бились, как стояли.");
            }

            DiceKey key = DiceKey.Phased(world.Seed, b.Id);
            LineOrder a = OrderOf(line, b, LineState.Attacker, key, rec, out bool autoA);
            LineOrder d = OrderOf(line, b, LineState.Defender, key, rec, out bool autoD);
            var round = new LineRoundRecord { WithParts = true };
            LineRound.Apply(line, b.Line, a, d, new LineDice(key), round);
            rec.Rounds.Add(round);
            rec.AutoA.Add(autoA);
            rec.AutoD.Add(autoD);
            AfterRound(world, ref b);
        }

        // The Наказ of a side for the round to be played: the one the player gave if it still can be carried out, else
        // the commander's.
        private static LineOrder OrderOf(LineRules line, in PhasedBattleRow b, int side, in DiceKey key, LineBattleRecord rec, out bool auto)
        {
            auto = true;
            if (side == b.Master && b.Given)
            {
                if (line.Opens(b.Step, b.Order.Kind) && LineRound.Check(line, b.Line, side, b.Order) == LineRefusal.None)
                {
                    auto = false;
                    return b.Order;
                }

                rec.Notes.Add("Круг " + (b.Line.Round + 1) + ": ваш Наказ выполнить уже нельзя — Колонны бились без Наказа.");
                auto = false;
                return LineOrder.None;
            }

            return LinePolicy.Choose(line, b.Line, side, key, side == b.Master, b.Step);
        }

        // The next round opens with its day, or the decided battle is applied today.
        private void AfterRound(World world, ref PhasedBattleRow b)
        {
            b.Given = false;
            b.Order = LineOrder.None;
            b.Phase = (BattlePhase)Math.Min(2, b.Line.Round);
            MirrorLine(world, b, false);
            Fx p = LineOdds.Chance(Line, b.Line).Value;
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattlePhase, b.War, b.County, b.Setup.A.Source.Lead, b.Setup.D.Source.Lead, p));
            if (b.Line.Decided)
            {
                b.PhaseEnds = world.Date;
                return;
            }

            GameDate next = RoundDay(b, b.Line.Round);
            b.PhaseEnds = next < world.Date ? world.Date : next;
        }

        /// <summary>A battle on the table ends with nothing decided: the event of the log and the end of its live record.</summary>
        internal static void BreakUp(World world, in PhasedBattleRow b)
        {
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattleOff, b.War, b.County, b.Setup.A.Source.Lead, b.Setup.D.Source.Lead, Fx.FromInt(b.Id)));
            world.Wars.Log.EndLine(b.Id);
        }

        private int RemoveBattle(World world, in PhasedBattleRow b, int index)
        {
            AttackState s = world.Wars.Ext.Attack;
            MirrorLine(world, b, true);
            s.Battles.RemoveAt(index);
            for (int k = s.BattleArmies.Count - 1; k >= 0; k--)
            {
                if (s.BattleArmies[k].Battle == b.Id)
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

        // Both sides of the armies held by the battle, as they stand now.
        private void Sides(World world, int id, BattleSide a, BattleSide d)
        {
            a.Clear();
            d.Clear();
            AttackState s = world.Wars.Ext.Attack;
            for (int k = 0; k < s.BattleArmies.Count; k++)
            {
                BattleArmyRow r = s.BattleArmies[k];
                if (r.Battle != id || !world.Armies.Contains(r.Army) || world.Armies.Get(r.Army).Men <= 0)
                {
                    continue;
                }

                Battles.AddArmy(world, r.Side == WarSide.Attacker ? a : d, r.Army);
            }

            Battles.AddKnights(world, _rules, a);
            Battles.AddKnights(world, _rules, d);
        }

        private bool SidesStand(World world, int id)
        {
            Sides(world, id, _sa, _sd);
            return _sa.Men > 0 && _sd.Men > 0;
        }

        // Applies the decided battle (22 §4.10; 19 §5.8).
        private void Finish(World world, in PhasedBattleRow b, List<CharacterId> deaths)
        {
            var a = new BattleSide();
            var d = new BattleSide();
            Sides(world, b.Id, a, d);
            LineBattleRecord rec = world.Wars.Log.Live(b.Id);
            LineOutcome o = LineAftermath.Finish(b.Setup, b.Line, rec);
            o.Days = 1;
            rec.End = world.Date;
            WarId war = b.War.IsNone || world.Wars.Wars.Contains(b.War) ? b.War : WarId.None;
            Battles.Resolve(world, Bal, _rules, war, b.County, a, d, b.AttackerSide, o, b.River, deaths);
            world.Wars.Log.EndLine(b.Id);
        }

        /// <summary>
        /// The chance of the attacker of a battle on the table as its columns stand, without new Наказы (the one forecast,
        /// 22 §16 п. 3); −1 when the battle is gone. The state is only read.
        /// </summary>
        public Fx PhasedChance(World world, int id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(id);
            return i < 0 ? -Fx.One : LineOdds.Chance(Line, world.Wars.Ext.Attack.Battles[i].Line).Value;
        }

        /// <summary>
        /// «Как советует воевода»: both lines as they stand, that of the player's side as his commander advises it now
        /// (<see cref="LinePolicy.Advise"/>, 23 §4.1 п. 4); what <c>battle_deploy {auto: true}</c> would put. A new state; null when
        /// the battle is gone. Without a player on a side — the line of the record.
        /// </summary>
        public LineState? CommanderLine(World world, int id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(id);
            if (i < 0)
            {
                return null;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            return b.Master == PhasedBattleRow.NoMaster ? b.Line.Clone() : LinePolicy.Advise(Line, b.Line, b.Master);
        }

        /// <summary>
        /// The Наказ the commander of the player's side would give for the round to be played («Совет воеводы»; the same he
        /// gives when the player gives none). Null when the battle is gone, decided, waits for the line or has no player.
        /// </summary>
        public LineOrder? Advice(World world, int id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(id);
            if (i < 0)
            {
                return null;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            if (b.Line.Decided || !b.Deployed || b.Master == PhasedBattleRow.NoMaster)
            {
                return null;
            }

            return LinePolicy.Choose(Line, b.Line, b.Master, DiceKey.Phased(world.Seed, b.Id), true, b.Step);
        }

        /// <summary>
        /// True when side <paramref name="side"/> (0, 1) sees the cards of the enemy Запас («Весть», 22 §4.2 п. 4): the
        /// Воинское of its commander is above the enemy's by the edge of <c>battle.yaml</c>.
        /// </summary>
        public bool SeesReserve(in PhasedBattleRow b, int side)
        {
            LineSide[] sides = b.Line.Sides;
            return sides[side].Martial >= sides[1 - side].Martial + Line.ScoutingMartialEdge;
        }

        /// <summary>Side of <paramref name="who"/> in a battle on the table (owner of one of its armies); none otherwise.</summary>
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

        // The battle of a command and the side of its author in the line (0, 1); a refusal otherwise.
        private static string? BattleOf(World world, CharacterId author, int battleId, out int index, out int side)
        {
            side = -1;
            index = world.Wars.Ext.Attack.BattleIndex(battleId);
            if (index < 0)
            {
                return "no such battle";
            }

            WarSide ws = BattleSideOf(world, battleId, author);
            if (ws == WarSide.None)
            {
                return "the author does not fight in this battle";
            }

            side = ws == WarSide.Attacker ? LineState.Attacker : LineState.Defender;
            return world.Wars.Ext.Attack.Battles[index].Line.Decided ? "the battle is decided" : null;
        }

        // The line of a command on a copy of the state: the commander's, a Готовый строй or the player's hand; a refusal otherwise.
        private string? Arrange(in PhasedBattleRow b, int side, BattleDeployCommand cmd, out LineState placed)
        {
            LineRules line = Line;
            placed = b.Line.Clone();
            if (cmd.Auto)
            {
                placed = LinePolicy.Advise(line, b.Line, side);
                return null;
            }

            if (b.Step < line.DeployStep)
            {
                return "the battle step does not open the line";
            }

            if (cmd.Formation.Length > 0)
            {
                int f = line.FormationIndex(cmd.Formation);
                if (f < 0)
                {
                    return LineFormations.UnknownFormation;
                }

                string? no = LineFormations.Code(line.Formations[f], LineFormations.Fits(line, line.Formations[f], placed, side));
                if (no == null)
                {
                    LineFormations.Lay(line, line.Formations[f], placed, side);
                }

                return no;
            }

            var places = new byte[placed.Col[side].Length];
            string? r = LineFormations.Places(placed.Sides[side].Cards, cmd.Cols, cmd.Reserve, placed.Columns, places, "not a card of the author's side");
            if (r != null)
            {
                return r;
            }

            if (Array.IndexOf(places, ArmyUnitRow.NoPlace) >= 0)
            {
                return "not every card is placed";
            }

            Array.Copy(places, placed.Col[side], places.Length);
            return LineFormations.Code(LineRound.CheckDeploy(line, placed, side));
        }

        /// <summary>Validates <c>battle_deploy</c> (22 §11.2, 23 §7.2, command 65): null or the refusal.</summary>
        public string? CheckDeploy(World world, BattleDeployCommand cmd) => CheckDeploy(world, cmd, out _, out _, out _);

        private string? CheckDeploy(World world, BattleDeployCommand cmd, out int index, out int side, out LineState? placed)
        {
            if (world is null || cmd is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(cmd));
            }

            placed = null;
            string? r = BattleOf(world, cmd.Author, cmd.Battle, out index, out side);
            if (r != null)
            {
                return r;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[index];
            if (b.Deployed)
            {
                return "the battle does not await the line";
            }

            // A Стычка has one column: its line is not a строй and is not remembered (23 §4.1 п. 9).
            if (cmd.Remember && b.Line.Columns == 1)
            {
                return LineFormations.NoneInSkirmish;
            }

            r = Arrange(b, side, cmd, out LineState line);
            placed = line;
            return r;
        }

        /// <summary>
        /// Applies <c>battle_deploy</c>: the line of the author's side is written, the hands are dealt, Сшибка opens. «Запомнить
        /// строй» (23 §4.1 п. 5, 11) writes the line taken as the строй of the author's own armies on the side.
        /// </summary>
        public void ApplyDeploy(World world, BattleDeployCommand cmd)
        {
            if (CheckDeploy(world, cmd, out int i, out int side, out LineState? placed) != null)
            {
                return;
            }

            AttackState s = world.Wars.Ext.Attack;
            PhasedBattleRow b = s.Battles[i];
            b.Line = placed!;
            if (cmd.Remember)
            {
                Remember(world, b, side, cmd);
            }

            AcceptLine(world, ref b);
            s.Battles[i] = b;
        }

        private void Remember(World world, in PhasedBattleRow b, int side, BattleDeployCommand cmd)
        {
            byte number = ArmyRow.ManualFormation;
            Dictionary<int, byte>? places = null;
            if (cmd.Formation.Length > 0)
            {
                number = (byte)(Line.FormationIndex(cmd.Formation) + 1);
            }
            else
            {
                places = new Dictionary<int, byte>();
                LineCard[] cards = b.Line.Sides[side].Cards;
                for (int k = 0; k < cards.Length; k++)
                {
                    places[cards[k].Id] = b.Line.Col[side][k];
                }
            }

            List<BattleArmyRow> rows = world.Wars.Ext.Attack.BattleArmies;
            for (int k = 0; k < rows.Count; k++)
            {
                if (rows[k].Battle == b.Id && world.Armies.Contains(rows[k].Army) && world.Armies.Get(rows[k].Army).Owner == cmd.Author)
                {
                    LineFormations.Write(world, rows[k].Army, number, places);
                }
            }
        }

        /// <summary>
        /// Validates <c>battle_order</c> (22 §11.2, command 66): <paramref name="order"/> is <c>none</c>, <c>press</c>,
        /// <c>brace</c>, <c>unit</c>, <c>card</c>, <c>auto</c> or <c>retreat</c>; <paramref name="unit"/> is the id of a unit card,
        /// <paramref name="card"/> the id of a Приём. Null or the refusal; <paramref name="parsed"/> is the Наказ.
        /// </summary>
        public string? CheckOrder(World world, CharacterId author, int battleId, int round, string order, int col, int unit, string card, out LineOrder parsed)
        {
            if (world is null || order is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(order));
            }

            parsed = LineOrder.None;
            string? r = BattleOf(world, author, battleId, out int index, out int side);
            if (r != null)
            {
                return r;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[index];
            if (!b.Deployed)
            {
                return "the battle awaits the line";
            }

            if (b.Line.Round != round)
            {
                return "not the current round";
            }

            if (order == "auto")
            {
                return null;
            }

            LineRules line = Line;
            switch (order)
            {
                case "none":
                    break;
                case "retreat":
                    parsed = LineOrder.Retreat;
                    break;
                case "press":
                    parsed = LineOrder.Press(col);
                    break;
                case "brace":
                    parsed = LineOrder.Brace(col);
                    break;
                case "unit":
                    LineCard[] cards = b.Line.Sides[side].Cards;
                    int at = -1;
                    for (int i = 0; i < cards.Length; i++)
                    {
                        if (cards[i].Id == unit && unit > 0)
                        {
                            at = i;
                        }
                    }

                    if (at < 0)
                    {
                        return "not a card of the author's side";
                    }

                    parsed = LineOrder.Enter(at, col);
                    break;
                case "card":
                    int idx = line.CardIndex(card ?? string.Empty);
                    if (idx < 0)
                    {
                        return "unknown card";
                    }

                    parsed = LineOrder.Play(idx, col);
                    break;
                default:
                    return "unknown order";
            }

            if (!line.Opens(b.Step, parsed.Kind))
            {
                return "the battle step does not open this order";
            }

            return LineRound.Check(line, b.Line, side, parsed) switch
            {
                LineRefusal.None => null,
                LineRefusal.BattleOver => "the battle is decided",
                LineRefusal.NoColumn => "no such column",
                LineRefusal.NotInReserve => "the card is not in the reserve",
                LineRefusal.NoPressInSkirmish => "no press in a skirmish",
                LineRefusal.NotInHand => "the card is not in the hand",
                LineRefusal.WrongRound => "the card is not for this round",
                LineRefusal.WrongColumn => "the card does not fit this column",
                LineRefusal.TooEarly => "retreat only from «Сеча»",
                _ => "unknown card",
            };
        }

        /// <summary>
        /// Applies <c>battle_order</c>: the Наказ waits for the day of the round (<c>auto</c> hands the round back to the
        /// commander); «Отступить» ends the battle at once.
        /// </summary>
        public void ApplyOrder(World world, CharacterId author, int battleId, int round, string order, int col, int unit, string card)
        {
            if (CheckOrder(world, author, battleId, round, order, col, unit, card, out LineOrder parsed) != null)
            {
                return;
            }

            AttackState s = world.Wars.Ext.Attack;
            int i = s.BattleIndex(battleId);
            PhasedBattleRow b = s.Battles[i];
            int side = BattleSideOf(world, battleId, author) == WarSide.Attacker ? LineState.Attacker : LineState.Defender;
            if (parsed.Kind == LineOrderKind.Retreat)
            {
                LineBattleRecord rec = world.Wars.Log.Live(b.Id);
                var rr = new LineRoundRecord { WithParts = true };
                LineRound.Apply(Line, b.Line, side == LineState.Attacker ? parsed : LineOrder.None, side == LineState.Defender ? parsed : LineOrder.None, new LineDice(DiceKey.Phased(world.Seed, b.Id)), rr);
                rec.Rounds.Add(rr);
                rec.AutoA.Add(side != LineState.Attacker);
                rec.AutoD.Add(side != LineState.Defender);
                AfterRound(world, ref b);
            }
            else if (order == "auto")
            {
                b.Given = false;
                b.Order = LineOrder.None;
            }
            else
            {
                b.Master = (byte)side;
                b.Given = true;
                b.Order = parsed;
            }

            s.Battles[i] = b;
        }

        /// <summary>
        /// The old <c>battle_card</c> (command 40) in a battle of the line (22 §11.2): any form of it hands the round to the
        /// commander; <c>retreat</c> is «Отступить». Null or the refusal.
        /// </summary>
        public string? CheckCard(World world, CharacterId author, int battleId, int phase, string card)
        {
            if (world is null || card is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(card));
            }

            string? r = BattleOf(world, author, battleId, out int index, out _);
            if (r != null || card != "retreat")
            {
                return r;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[index];
            return CheckOrder(world, author, battleId, b.Line.Round, "retreat", -1, 0, string.Empty, out _);
        }

        /// <summary>Applies the old <c>battle_card</c>.</summary>
        public void PlayCard(World world, CharacterId author, int battleId, int phase, string card)
        {
            if (CheckCard(world, author, battleId, phase, card) != null)
            {
                return;
            }

            AttackState s = world.Wars.Ext.Attack;
            int i = s.BattleIndex(battleId);
            PhasedBattleRow b = s.Battles[i];
            if (card == "retreat")
            {
                ApplyOrder(world, author, battleId, b.Line.Round, "retreat", -1, 0, string.Empty);
                return;
            }

            b.Given = false;
            b.Order = LineOrder.None;
            s.Battles[i] = b;
        }
    }
}
