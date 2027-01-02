using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.War
{
    /// <summary>
    /// The end of a battle of the world (22 §4.10 п. 3, 19 §5.8 without a change of the formulas): the pursuit, the shares of
    /// the losses, the fates. Pure functions of the setup, the final state and the dice key; the numbers are those of
    /// <c>attacks.yaml → battle</c> and <c>battle.yaml → aftermath</c>.
    /// </summary>
    public static class LineAftermath
    {
        /// <summary>Round number of the dice thrown after the last round (the pursuit, the fates): slots <c>3 · 16 + k</c>.</summary>
        public const int EndRound = 3;

        /// <summary>Days of «Сеча» by the forecast (19 §5.7): the closer to even, the longer.</summary>
        public static int MeleeDays(AttackRules r, Fx p)
        {
            if (r is null)
            {
                throw new ArgumentNullException(nameof(r));
            }

            Fx even = Fx.One - (Fx.Abs(p - Fx.Half) * 2);
            return r.MeleeMinDays + (r.MeleeSpreadDays * Fx.Max(Fx.Zero, even)).FloorToInt();
        }

        /// <summary>Days a battle without the table takes on the map (22 §4.13: as before).</summary>
        public static int Days(AttackRules r, Fx p, bool skirmish)
        {
            int melee = MeleeDays(r, p);
            return skirmish ? Math.Max(1, melee / 2) : r.ClashDays + melee + r.PursuitDays;
        }

        /// <summary>Writes the head of a record: the place, the field, the sides as they stand in <paramref name="s"/>.</summary>
        public static void Header(World world, LineSetup s, LineBattleRecord record, GameDate start)
        {
            if (world is null || s is null || record is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : s is null ? nameof(s) : nameof(record));
            }

            record.BattleId = s.BattleId;
            record.War = s.War;
            record.Master = s.Master;
            record.County = s.County;
            record.Start = start;
            record.Skirmish = s.Skirmish;
            record.Columns = s.State.Columns;
            Array.Copy(s.State.Tiles, record.Tiles, LineRules.MaxColumns);
            record.Great = s.Great?.Id ?? string.Empty;
            record.GreatRu = s.Great?.NameRu ?? string.Empty;
            record.Terrain = s.Terrain;
            record.River = s.River;
            Snapshot(world, s, LineState.Attacker, record.A);
            Snapshot(world, s, LineState.Defender, record.D);
        }

        private static void Snapshot(World world, LineSetup s, int side, LineSideRecord r)
        {
            LineSetupSide me = s.Of(side);
            r.Lead = me.Source.Lead;
            r.Commander = me.Source.Commander;
            r.Martial = me.Source.Martial;
            r.Men = me.Men;
            r.Armies.Clear();
            r.Armies.AddRange(me.Source.Armies);
            r.Units.Clear();
            LineCard[] cards = me.Side.Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                CharacterId leader = CharacterId.None;
                for (int p = 0; p < me.People.Count; p++)
                {
                    if (me.People[p].Unit == i)
                    {
                        leader = me.People[p].Id;
                        break;
                    }
                }

                CharacterId owner = world.Armies.Contains(me.CardArmy[i]) ? world.Armies.Get(me.CardArmy[i]).Owner : CharacterId.None;
                r.Units.Add(new LineUnitRecord
                {
                    Id = cards[i].Id,
                    Kind = me.CardKind[i]?.Index ?? -1,
                    Class = me.CardClass[i],
                    Suit = cards[i].Suit,
                    Origin = me.CardOrigin[i],
                    Leader = leader,
                    Owner = owner,
                    OwnerKing = world.Characters.Contains(owner) && world.TopTier(owner) >= MK.Sim.State.TitleTier.Kingdom,
                    Power = LineBuild.Shown(cards[i].Power),
                    Before = cards[i].Men,
                    After = cards[i].Men,
                });
            }

            r.Nobles.Clear();
            for (int i = 0; i < me.People.Count; i++)
            {
                if (!me.People[i].Commander)
                {
                    r.Nobles.Add(me.People[i].Id);
                }
            }

            r.MoraleStart = me.MoraleStart;
            r.MoraleCapped = me.MoraleCapped;
            r.MoraleParts.Clear();
            r.MoraleParts.AddRange(me.MoraleParts);
            r.Raid = me.Raid;
            r.Host = me.Host;
        }

        /// <summary>
        /// The pursuit (19 §5.8): no pursuit after a retreat; else к20 + the riders of the winner + «Числом» of the whole armies
        /// + the Приёмы of the pursuit against the threshold (higher for men of the forest paths in or near a forest).
        /// </summary>
        public static LinePursuitRecord Pursuit(LineSetup s, LineState state)
        {
            if (s is null || state is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : nameof(state));
            }

            var rec = new LinePursuitRecord();
            if (!state.Decided)
            {
                return rec;
            }

            int winner = state.Winner;
            rec.ByAttacker = winner == LineState.Attacker;
            if ((state.Flags & LineFlags.Retreated) != 0)
            {
                rec.WhyNot = "Отступили без погони";
                return rec;
            }

            LineAftermathRules r = s.Line.Aftermath;
            LineSetupSide w = s.Of(winner);
            LineSetupSide l = s.Of(1 - winner);
            int mod = w.SharePct(r.HorseTrait) >= r.HorseSharePct ? r.HorseValue : 0;
            long pw = LineBuild.ArmyPower(w.Side);
            long pl = LineBuild.ArmyPower(l.Side);
            if (pw > pl)
            {
                mod += Math.Max(0, Math.Min(r.NumbersCap, LineBuild.Numbers(s.Line, pw, pl) / r.NumbersDivisor));
            }

            mod += state.Chase[winner];
            int threshold = s.Rules.Attacks.PursuitThreshold;
            if (l.SharePct(r.PathsTrait) >= r.PathsSharePct && (s.TerrainId == "forest" || s.ForestNear))
            {
                threshold += r.PathsThreshold;
            }

            rec.Rolled = true;
            rec.Roll = Dice.D20(s.Key, Dice.Slot(EndRound, Dice.Pursuit), rec.ByAttacker ? 0 : 1);
            rec.Mod = mod;
            rec.Threshold = threshold;
            rec.Ok = rec.Roll + mod >= threshold;
            return rec;
        }

        /// <summary>
        /// The fates of the people of both sides (19 §5.8). The ruler, his kin and a guarded commander roll with a Благой знак;
        /// any other leader of a column that was «Опрокинули» rolls with a Дурной знак (22 §4.6); a leader sent to his fate by a Приём
        /// (<c>fate_on_1</c>) throws one more die.
        /// </summary>
        public static void Fates(LineSetup s, LineState state, bool pursuitOk, List<LineFateRecord> into, out bool banner)
        {
            if (s is null || state is null || into is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : state is null ? nameof(state) : nameof(into));
            }

            banner = false;
            LineAftermathRules r = s.Line.Aftermath;
            for (int side = 0; side < 2; side++)
            {
                LineSetupSide me = s.Of(side);
                bool lost = state.Winner != side;
                for (int i = 0; i < me.People.Count; i++)
                {
                    LinePerson p = me.People[i];
                    var rec = new LineFateRecord { Who = p.Id, Attacker = side == LineState.Attacker };
                    int col = p.Unit >= 0 ? state.Col[side][p.Unit] : LineState.NotEntered;
                    bool leads = col < state.Columns && LineBuild.MainCard(state, side, col) == p.Unit;
                    int sign = p.Ruler || p.Kin || (p.Commander && me.Guards) ? 1 : 0;
                    // The Дурной знак of a routed column does not take the Благой знак from the ruler, his kin and a guarded
                    // commander: they stand among their household men «whatever the cards» (19 §5.8) — without it the
                    // leaders of the Great Army fell and were taken half as often again and its campaigns were called off
                    // twice as often (balance/CHANGELOG.md, 64 seeds).
                    if (leads && sign == 0 && (state.Routed[side] & (1 << col)) != 0)
                    {
                        sign = -1;
                        rec.Why = "Колонну опрокинули";
                    }

                    rec.Sign = sign;
                    DiceRoll roll = Dice.RollAt(s.Key, Dice.FateSlot(i, 0), Dice.FateSlot(i, 1), side, sign);
                    rec.Rolls.Add(roll.First);
                    if (roll.Second > 0)
                    {
                        rec.Rolls.Add(roll.Second);
                    }

                    int v = roll.Kept;
                    LineFate fate = LineFate.Ok;
                    if (lost)
                    {
                        if (v <= (s.Great != null ? r.LoserDeadGreat : r.LoserDead))
                        {
                            fate = LineFate.Dead;
                        }
                        else if (v <= (pursuitOk ? r.LoserCapturedPursued : r.LoserCaptured))
                        {
                            fate = LineFate.Captured;
                        }
                        else if (v <= r.LoserWounded)
                        {
                            fate = LineFate.Wounded;
                        }
                    }
                    else if (v <= r.WinnerRollsAgainOn)
                    {
                        int again = Dice.D20(s.Key, Dice.FateSlot(i, 2), side);
                        rec.Rolls.Add(again);
                        fate = again <= r.WinnerDead ? LineFate.Dead : LineFate.Wounded;
                    }

                    if (leads && (state.Fated[side] & (1 << col)) != 0)
                    {
                        int extra = Dice.D20(s.Key, Dice.FateSlot(i, 3), side);
                        rec.Rolls.Add(extra);
                        fate = Worse(fate, extra <= r.FatedWounded ? LineFate.Wounded : LineFate.Ok);
                        rec.Why = "Вёл Колонну сам";
                    }

                    if (lost && p.Card != null && p.Card.Type == "raven" && v <= r.BannerOn)
                    {
                        banner = true;
                    }

                    rec.Fate = fate;
                    into.Add(rec);
                }
            }
        }

        private static LineFate Worse(LineFate a, LineFate b) => (byte)a >= (byte)b ? a : b;

        /// <summary>
        /// Closes a decided battle: the pursuit, the losses by card (<see cref="LineLosses"/>), the fates. The record gets the
        /// end; the world is not touched (<see cref="Battles.Resolve"/> applies the outcome).
        /// </summary>
        public static LineOutcome Finish(LineSetup s, LineState state, LineBattleRecord record)
        {
            if (s is null || state is null || record is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : state is null ? nameof(state) : nameof(record));
            }

            if (!state.Decided)
            {
                throw new InvalidOperationException("the battle is not decided");
            }

            LinePursuitRecord pr = Pursuit(s, state);
            LineLosses losses = LineLosses.Count(s.Line, s.Rules.Attacks, state, pr.Ok);
            record.Fates.Clear();
            Fates(s, state, pr.Ok, record.Fates, out bool banner);
            int winner = state.Winner;
            record.Pursuit = pr;
            record.Winner = winner;
            record.Final = state;
            record.MoraleEnd[0] = state.Morale[0];
            record.MoraleEnd[1] = state.Morale[1];
            record.LoserShare = losses.Share[1 - winner];
            record.WinnerShare = losses.Share[winner];
            record.Banner = banner;
            record.Retreat = (state.Flags & LineFlags.Retreated) != 0;
            record.Broken = (state.Flags & LineFlags.Broken) != 0;
            for (int side = 0; side < 2; side++)
            {
                List<LineUnitRecord> units = side == 0 ? record.A.Units : record.D.Units;
                for (int i = 0; i < units.Count && i < state.Col[side].Length; i++)
                {
                    units[i].Col = state.Col[side][i];
                }
            }

            var o = new LineOutcome
            {
                AttackerWon = winner == LineState.Attacker,
                LoserShare = record.LoserShare,
                WinnerShare = record.WinnerShare,
                Men = losses.Men,
                Chance = record.Chance,
                Setup = s,
                Final = state,
                Record = record,
            };
            o.Glory[0] = state.Glory[0];
            o.Glory[1] = state.Glory[1];
            return o;
        }

        /// <summary>
        /// «Бой без стола» (22 §5.3): the lines of both commanders, the hands, the rounds with their orders, the end — the
        /// same functions the table calls round by round. The record gets the head, the rounds and the end.
        /// </summary>
        public static LineOutcome ResolveInstant(World world, LineSetup s, LineBattleRecord record)
        {
            if (world is null || s is null || record is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : s is null ? nameof(s) : nameof(record));
            }

            Header(world, s, record, world.Date);
            // 23 §4.1 п. 8: without the table the commander leads, but the army of the player stands as he told it.
            LineState opened = LineBattle.DealAt(s.Line, LineFormations.Effective(world, s, false).State, s.Key, -1);
            record.Chance = LineOdds.Chance(s.Line, opened).Value;
            LineState final = LineBattle.PlayOut(s.Line, opened, s.Key, s.Master, -1, record.Rounds);
            for (int i = 0; i < record.Rounds.Count; i++)
            {
                record.AutoA.Add(true);
                record.AutoD.Add(true);
            }

            LineOutcome o = Finish(s, final, record);
            o.Days = Days(s.Rules.Attacks, record.Chance, s.Skirmish);
            return o;
        }
    }
}
