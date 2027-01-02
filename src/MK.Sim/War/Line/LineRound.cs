using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>Why a Наказ cannot be given (22 §4.7–4.8).</summary>
    public enum LineRefusal
    {
        /// <summary>It can.</summary>
        None = 0,

        /// <summary>The battle is over.</summary>
        BattleOver = 1,

        /// <summary>No such column.</summary>
        NoColumn = 2,

        /// <summary>The card is not in the Запас.</summary>
        NotInReserve = 3,

        /// <summary>A Стычка has nothing to press on.</summary>
        NoPressInSkirmish = 4,

        /// <summary>The Приём is not in the hand (or already played).</summary>
        NotInHand = 5,

        /// <summary>The Приём is not played in this round.</summary>
        WrongRound = 6,

        /// <summary>The column does not fit the condition of the Приём.</summary>
        WrongColumn = 7,

        /// <summary>The Приём belongs to a later release or its template is not played on the table yet.</summary>
        NotInRelease = 8,

        /// <summary>«Отступить» is allowed from the second round.</summary>
        TooEarly = 9,
    }

    /// <summary>Why a line cannot stand (22 §4.2 п. 1).</summary>
    public enum LineDeployRefusal
    {
        /// <summary>It can.</summary>
        None = 0,

        /// <summary>A card stands in a column the battle does not have.</summary>
        NoColumn = 1,

        /// <summary>A column has no card.</summary>
        EmptyColumn = 2,

        /// <summary>Too many cards in the Запас.</summary>
        ReserveCards = 3,

        /// <summary>The Запас holds too much of the Мощь of the army.</summary>
        ReservePower = 4,
    }

    /// <summary>
    /// The dice of a battle of the line (22 §11.3): the die of column k of round r is slot <c>r × 16 + 9 + k</c>, the second
    /// die of a sign <c>r × 16 + 12 + k</c>, side 0 (the die is shared). A die is a pure function of the key, so the order
    /// of the rolls never matters. Tests may give the faces themselves.
    /// </summary>
    public readonly struct LineDice
    {
        /// <summary>Slot index of the die of the left column in a round.</summary>
        public const int ColumnDie = 9;

        /// <summary>Slot index of the second die of the left column in a round.</summary>
        public const int SecondDie = 12;

        private readonly DiceKey _key;
        private readonly int[]? _faces;

        /// <summary>The dice of a key (<see cref="DiceKey.Sandbox"/> in the sandbox).</summary>
        public LineDice(DiceKey key)
        {
            _key = key;
            _faces = null;
        }

        private LineDice(int[] faces)
        {
            _key = default;
            _faces = faces;
        }

        /// <summary>The key (meaningless for <see cref="Fixed"/> dice).</summary>
        public DiceKey Key => _key;

        /// <summary>
        /// Given faces, for tests and worked examples: index <c>round × 6 + column</c> for the first die and
        /// <c>round × 6 + 3 + column</c> for the second die of a sign (column 0…2 left to right; the only column of a Стычка
        /// is the centre, 1). A missing face is an error.
        /// </summary>
        public static LineDice Fixed(params int[] faces) => new LineDice(faces ?? throw new ArgumentNullException(nameof(faces)));

        /// <summary>The die of table column <paramref name="slotColumn"/> (0…2) in <paramref name="round"/>.</summary>
        public int Roll(int round, int slotColumn, bool second)
        {
            if (_faces != null)
            {
                int i = (round * 6) + (second ? 3 : 0) + slotColumn;
                if (i >= _faces.Length || _faces[i] < 1 || _faces[i] > LineBuild.DieFaces)
                {
                    throw new InvalidOperationException("no face is given for round " + round + ", column " + slotColumn + (second ? ", second die" : string.Empty));
                }

                return _faces[i];
            }

            return Dice.D20(_key, Dice.Slot(round, (second ? SecondDie : ColumnDie) + slotColumn), 0);
        }
    }

    /// <summary>One roll of a column as it went (22 §4.4–4.6): for the page, the report and the tests. Not a part of the state.</summary>
    public sealed class LineRoll
    {
        /// <summary>Column.</summary>
        public int Col { get; set; }

        /// <summary>Difference of the Надбавки, the attacker's minus the defender's.</summary>
        public int Margin { get; set; }

        /// <summary>«Надо» of the attacker.</summary>
        public int Need { get; set; }

        /// <summary>Мощь of the two columns at the roll, as shown (filled with the lines of the Надбавки).</summary>
        public int[] Power { get; } = new int[2];

        /// <summary>Sign for the attacker: −1, 0, +1.</summary>
        public int Sign { get; set; }

        /// <summary>First die.</summary>
        public int First { get; set; }

        /// <summary>Second die (0 without a sign).</summary>
        public int Second { get; set; }

        /// <summary>The die that counts, as the attacker sees it.</summary>
        public int Kept { get; set; }

        /// <summary>The side that won the roll.</summary>
        public int Winner { get; set; }

        /// <summary>«Сверх нужного» of the winner.</summary>
        public int Over { get; set; }

        /// <summary>The rung by the die.</summary>
        public int RungRolled { get; set; }

        /// <summary>The rung after «Упереться», a Стойка or a risk.</summary>
        public int Rung { get; set; }

        /// <summary>Дух the loser lost.</summary>
        public int Loss { get; set; }

        /// <summary>20 — «Слава» of the attacker, 1 — his «Смятение»; 0 otherwise. For the defender it is the other way round.</summary>
        public int Natural { get; set; }

        /// <summary>The loser's column got «Дрогнула».</summary>
        public bool ShakenSet { get; set; }

        /// <summary>«Стойкие» took the mark instead.</summary>
        public bool SteadySpent { get; set; }

        /// <summary>The winner's column lost its «Дрогнула».</summary>
        public bool ShakenCleared { get; set; }

        /// <summary>Дух the winner gained from his Приём.</summary>
        public int Gain { get; set; }

        /// <summary>The lines of the Надбавки (empty unless asked for).</summary>
        public List<LinePart> Parts { get; } = new List<LinePart>();
    }

    /// <summary>A round as it went. Not a part of the state.</summary>
    public sealed class LineRoundRecord
    {
        /// <summary>Round.</summary>
        public int Round { get; set; }

        /// <summary>The Наказы: the attacker's, the defender's.</summary>
        public LineOrder[] Orders { get; } = new LineOrder[2];

        /// <summary>Дух before the round.</summary>
        public int[] MoraleBefore { get; } = new int[2];

        /// <summary>Дух after the round.</summary>
        public int[] MoraleAfter { get; } = new int[2];

        /// <summary>The rolls, left to right (none when a side retreated).</summary>
        public List<LineRoll> Rolls { get; } = new List<LineRoll>();

        /// <summary>When true, <see cref="LineRound.Apply"/> also fills the lines of the Надбавки of every roll.</summary>
        public bool WithParts { get; set; }
    }

    /// <summary>
    /// The round of a battle of the line (22 §4.3–4.11): pure functions «state + the Наказы of both sides + dice → new
    /// state». Nothing here reads or writes the world.
    /// </summary>
    public static class LineRound
    {
        /// <summary>
        /// The outcome of a die for the attacker (22 §4.4): a 20 always wins, a 1 always fails, otherwise
        /// <c>d ≥ Надо</c>. <paramref name="over"/> is «сверх нужного» of the winner, at least 1.
        /// </summary>
        public static bool Wins(int need, int die, out int over)
        {
            bool win = die == LineBuild.DieFaces || (die >= need && die != 1);
            over = Math.Max(1, win ? die - need + 1 : need - die);
            return win;
        }

        /// <summary>The column of the table whose dice column <paramref name="col"/> rolls: the centre for the only column of a Стычка.</summary>
        public static int SlotColumn(LineState state, int col)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            return state.Columns == 1 ? 1 : col;
        }

        /// <summary>Checks the line of <paramref name="side"/> (22 §4.2 п. 1).</summary>
        public static LineDeployRefusal CheckDeploy(LineRules rules, LineState state, int side)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            LineCard[] cards = state.Sides[side].Cards;
            byte[] col = state.Col[side];
            int seen = 0;
            int reserve = 0;
            long reservePower = 0;
            long power = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                power += cards[i].Power;
                if (col[i] == LineState.ReserveCol)
                {
                    reserve++;
                    reservePower += cards[i].Power;
                }
                else if (col[i] < state.Columns)
                {
                    seen |= 1 << col[i];
                }
                else
                {
                    return LineDeployRefusal.NoColumn;
                }
            }

            if (seen != (1 << state.Columns) - 1)
            {
                return LineDeployRefusal.EmptyColumn;
            }

            if (reserve > rules.ReserveMaxCards)
            {
                return LineDeployRefusal.ReserveCards;
            }

            return reservePower * 100 > power * rules.ReserveMaxPowerPct ? LineDeployRefusal.ReservePower : LineDeployRefusal.None;
        }

        /// <summary>True when <paramref name="side"/> may be dealt Приём <paramref name="card"/> (22 §4.8 «Условие»).</summary>
        public static bool CanHold(LineRules rules, LineState state, int side, LineCardDef card)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (card is null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            if (!Playable(rules, card) || (card.Side >= 0 && card.Side != side))
            {
                return false;
            }

            LineSide s = state.Sides[side];
            switch (card.Army)
            {
                case LineArmyNeed.Suit:
                    if (!AnyCard(s, card.ArmyMask, 0, null))
                    {
                        return false;
                    }

                    break;
                case LineArmyNeed.Trait:
                    if (!AnyCard(s, 0, card.ArmyMask, null))
                    {
                        return false;
                    }

                    break;
                case LineArmyNeed.Grant:
                    if (!AnyCard(s, 0, 0, card.Id))
                    {
                        return false;
                    }

                    break;
                case LineArmyNeed.Ruler:
                    if (!s.HasRuler)
                    {
                        return false;
                    }

                    break;
                case LineArmyNeed.Bishop:
                    if (!s.Bishop)
                    {
                        return false;
                    }

                    break;
                default:
                    break;
            }

            switch (card.Where)
            {
                case LineWhere.Ruler:
                    return s.HasRuler;
                case LineWhere.Leader:
                    for (int i = 0; i < s.Cards.Length; i++)
                    {
                        if (s.Cards[i].LeaderSkill > 0)
                        {
                            return true;
                        }
                    }

                    return false;
                case LineWhere.Suit:
                    return AnyCard(s, card.WhereMask, 0, null);
                case LineWhere.Trait:
                    return AnyCard(s, 0, card.WhereMask, null);
                case LineWhere.Tile:
                    for (int c = 0; c < state.Columns; c++)
                    {
                        if ((card.WhereMask & (1u << state.Tiles[c])) != 0)
                        {
                            return true;
                        }
                    }

                    return false;
                default:
                    return true;
            }
        }

        /// <summary>
        /// Deals the hands once, before the first round (22 §4.8): of the Приёмы whose conditions hold, up to the size of the
        /// hand by a seeded shuffle (slot <see cref="Dice.Hand"/> of round 0, the side as the side). Returns a new state.
        /// </summary>
        public static LineState Deal(LineRules rules, LineState state, in DiceKey key)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            LineState s = state.Clone();
            var pool = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                pool.Clear();
                for (int i = 0; i < rules.Cards.Count; i++)
                {
                    if (CanHold(rules, s, side, rules.Cards[i]))
                    {
                        pool.Add(i);
                    }
                }

                Rng rng = key.For(Dice.Slot(0, Dice.Hand), side);
                for (int i = pool.Count - 1; i > 0; i--)
                {
                    int j = rng.NextInt(i + 1);
                    int t = pool[i];
                    pool[i] = pool[j];
                    pool[j] = t;
                }

                int size = Math.Min(LineState.HandSlots, s.Sides[side].Martial >= rules.HandHighMartial ? rules.HandSizeHighMartial : rules.HandSize);
                for (int slot = 0; slot < LineState.HandSlots; slot++)
                {
                    s.Hand[side][slot] = slot < size && slot < pool.Count ? pool[slot] : -1;
                }

                s.HandUsed[side] = 0;
            }

            return s;
        }

        /// <summary>Checks a Наказ of <paramref name="side"/> for the round to be played (22 §4.7–4.8).</summary>
        public static LineRefusal Check(LineRules rules, LineState state, int side, in LineOrder order)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (state.Decided || state.Round >= LineRules.RoundCount)
            {
                return LineRefusal.BattleOver;
            }

            bool colOk = order.Col >= 0 && order.Col < state.Columns;
            switch (order.Kind)
            {
                case LineOrderKind.None:
                    return LineRefusal.None;
                case LineOrderKind.Retreat:
                    return state.Round >= rules.RetreatFromRound ? LineRefusal.None : LineRefusal.TooEarly;
                case LineOrderKind.Unit:
                    if (!colOk)
                    {
                        return LineRefusal.NoColumn;
                    }

                    return order.Unit >= 0 && order.Unit < state.Col[side].Length && state.Col[side][order.Unit] == LineState.ReserveCol
                        ? LineRefusal.None
                        : LineRefusal.NotInReserve;
                case LineOrderKind.Press:
                    return state.Columns == 1 ? LineRefusal.NoPressInSkirmish : colOk ? LineRefusal.None : LineRefusal.NoColumn;
                case LineOrderKind.Brace:
                    return colOk ? LineRefusal.None : LineRefusal.NoColumn;
                case LineOrderKind.Card:
                    if (order.Card < 0 || order.Card >= rules.Cards.Count || state.HandSlot(side, order.Card) < 0)
                    {
                        return LineRefusal.NotInHand;
                    }

                    LineCardDef def = rules.Cards[order.Card];
                    if (!Playable(rules, def))
                    {
                        return LineRefusal.NotInRelease;
                    }

                    if (!def.InRound(state.Round))
                    {
                        return LineRefusal.WrongRound;
                    }

                    if (def.Where == LineWhere.None || def.Has(LineCardFlags.AllColumns))
                    {
                        return LineRefusal.None;
                    }

                    if (!colOk)
                    {
                        return LineRefusal.NoColumn;
                    }

                    return Fits(rules, state, side, def, order.Col) ? LineRefusal.None : LineRefusal.WrongColumn;
                default:
                    return LineRefusal.NoColumn;
            }
        }

        /// <summary>
        /// Adds to <paramref name="orders"/> every Наказ <paramref name="side"/> may give now (22 §4.7), in the order of the
        /// commander's tie-break (22 §5.2): none, «Упереться», «Навалиться», a card of the Запас, a Приём; columns left to
        /// right. «Отступить» is added last and only when asked for. The enemy's Запас and hand are not read.
        /// </summary>
        public static void LegalOrders(LineRules rules, LineState state, int side, List<LineOrder> orders, bool withRetreat = false)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (orders is null)
            {
                throw new ArgumentNullException(nameof(orders));
            }

            if (state.Decided || state.Round >= LineRules.RoundCount)
            {
                return;
            }

            orders.Add(LineOrder.None);
            for (int c = 0; c < state.Columns; c++)
            {
                orders.Add(LineOrder.Brace(c));
            }

            for (int c = 0; state.Columns > 1 && c < state.Columns; c++)
            {
                orders.Add(LineOrder.Press(c));
            }

            byte[] col = state.Col[side];
            for (int i = 0; i < col.Length; i++)
            {
                for (int c = 0; col[i] == LineState.ReserveCol && c < state.Columns; c++)
                {
                    orders.Add(LineOrder.Enter(i, c));
                }
            }

            for (int slot = 0; slot < LineState.HandSlots; slot++)
            {
                int card = state.Hand[side][slot];
                if (card < 0 || card >= rules.Cards.Count || (state.HandUsed[side] & (1 << slot)) != 0)
                {
                    continue;
                }

                LineCardDef def = rules.Cards[card];
                if (!Playable(rules, def) || !def.InRound(state.Round))
                {
                    continue;
                }

                if (def.Where == LineWhere.None || def.Has(LineCardFlags.AllColumns))
                {
                    orders.Add(LineOrder.Play(card));
                    continue;
                }

                for (int c = 0; c < state.Columns; c++)
                {
                    if (Fits(rules, state, side, def, c))
                    {
                        orders.Add(LineOrder.Play(card, c));
                    }
                }
            }

            if (withRetreat && state.Round >= rules.RetreatFromRound)
            {
                orders.Add(LineOrder.Retreat);
            }
        }

        /// <summary>
        /// Plays the round (22 §4.3): the Наказы are revealed, the cards of the Запас enter, the columns roll left to right,
        /// the Дух falls, the marks are set and cleared, the end is checked. Returns a new state; the given one is not
        /// touched. Throws <see cref="InvalidOperationException"/> for a Наказ that <see cref="Check"/> refuses.
        /// </summary>
        public static LineState Play(LineRules rules, LineState state, in LineOrder attacker, in LineOrder defender, in LineDice dice, LineRoundRecord? record = null)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            LineState next = state.Clone();
            Apply(rules, next, attacker, defender, dice, record);
            return next;
        }

        /// <summary>The same as <see cref="Play"/>, but changes <paramref name="state"/> itself: for long runs of battles on a private copy.</summary>
        public static void Apply(LineRules rules, LineState state, in LineOrder attacker, in LineOrder defender, in LineDice dice, LineRoundRecord? record = null)
        {
            Require(rules, state, LineState.Attacker, attacker);
            Require(rules, state, LineState.Defender, defender);
            int round = state.Round;
            if (record != null)
            {
                record.Round = round;
                record.Orders[0] = attacker;
                record.Orders[1] = defender;
                record.MoraleBefore[0] = state.Morale[0];
                record.MoraleBefore[1] = state.Morale[1];
                record.Rolls.Clear();
            }

            if (attacker.Kind == LineOrderKind.Retreat || defender.Kind == LineOrderKind.Retreat)
            {
                // Whoever leaves the field loses it; if both leave, the field stays with the defence.
                state.Flags |= LineFlags.Decided | LineFlags.Retreated;
                state.Winner = attacker.Kind == LineOrderKind.Retreat ? LineState.Defender : LineState.Attacker;
                Close(state, record);
                return;
            }

            Enter(state, LineState.Attacker, attacker);
            Enter(state, LineState.Defender, defender);
            Instant(rules, state, LineState.Attacker, attacker);
            Instant(rules, state, LineState.Defender, defender);
            int lead = 0;
            for (int col = 0; col < state.Columns; col++)
            {
                LineRoll? roll = record == null ? null : new LineRoll { Col = col };
                int margin = LineBuild.Margin(rules, state, col, attacker, defender, record != null && record.WithParts ? roll!.Parts : null);
                int need = LineBuild.Need(rules, margin);
                int sign = LineBuild.Sign(rules, state, col, attacker, defender);
                int slot = SlotColumn(state, col);
                int first = dice.Roll(round, slot, false);
                int second = sign == 0 ? 0 : dice.Roll(round, slot, true);
                int kept = sign == 0 ? first : sign > 0 ? Math.Max(first, second) : Math.Min(first, second);

                bool win = Wins(need, kept, out int over);
                int winner = win ? LineState.Attacker : LineState.Defender;
                int loser = 1 - winner;
                LineOrder mine = win ? attacker : defender;
                LineOrder theirs = win ? defender : attacker;
                int rolled = rules.RungOf(over);
                int rungIndex = Math.Max(0, Math.Min(rules.TopRung, rolled - Soften(rules, theirs, col) + Harshen(rules, theirs, col)));
                LineRungDef rung = rules.Rungs[rungIndex];
                int loss = rung.Morale + (kept == LineBuild.DieFaces ? rules.Nat20Extra : kept == 1 ? rules.Nat1Extra : 0);
                state.Morale[loser] -= loss;
                state.LostMorale[loser] += loss;
                state.Won[(winner * LineRules.MaxColumns) + col]++;
                lead += win ? 1 : -1;
                if (kept == LineBuild.DieFaces || kept == 1)
                {
                    state.Glory[kept == LineBuild.DieFaces ? LineState.Attacker : LineState.Defender]++;
                }

                int bit = 1 << col;
                bool set = false;
                bool spent = false;
                if (rung.Shaken && (state.Shaken[loser] & bit) == 0)
                {
                    int main = LineBuild.MainCard(state, loser, col);
                    if (main >= 0 && state.Sides[loser].Cards[main].Has(LineTrait.Steady) && (state.SteadyUsed[loser] & bit) == 0)
                    {
                        state.SteadyUsed[loser] |= (byte)bit;
                        spent = true;
                    }
                    else
                    {
                        state.Shaken[loser] |= (byte)bit;
                        set = true;
                    }
                }

                if (rung.LeaderFateBadSign)
                {
                    state.Routed[loser] |= (byte)bit;
                }

                bool cleared = (state.Shaken[winner] & bit) != 0;
                state.Shaken[winner] &= (byte)~bit;

                // A Приём with fate_on_1: an own natural 1 (for the defence — the attacker's 20) sends the leader to his fate.
                if (kept == 1 && HasFlag(rules, attacker, col, LineCardFlags.FateOn1))
                {
                    state.Fated[LineState.Attacker] |= (byte)bit;
                }

                if (kept == LineBuild.DieFaces && HasFlag(rules, defender, col, LineCardFlags.FateOn1))
                {
                    state.Fated[LineState.Defender] |= (byte)bit;
                }

                int gain = 0;
                if (mine.Kind == LineOrderKind.Card && Targets(rules, mine, col) && rules.Cards[mine.Card].MoraleOnWin != 0)
                {
                    gain = Raise(state, winner, rules.Cards[mine.Card].MoraleOnWin);
                }

                if (roll != null)
                {
                    if (record!.WithParts)
                    {
                        roll.Power[LineState.Attacker] = LineBuild.Shown(LineBuild.ColumnPower(state, LineState.Attacker, col));
                        roll.Power[LineState.Defender] = LineBuild.Shown(LineBuild.ColumnPower(state, LineState.Defender, col));
                    }

                    roll.Margin = margin;
                    roll.Need = need;
                    roll.Sign = sign;
                    roll.First = first;
                    roll.Second = second;
                    roll.Kept = kept;
                    roll.Winner = winner;
                    roll.Over = over;
                    roll.RungRolled = rolled;
                    roll.Rung = rungIndex;
                    roll.Loss = loss;
                    roll.Natural = kept == LineBuild.DieFaces || kept == 1 ? kept : 0;
                    roll.ShakenSet = set;
                    roll.SteadySpent = spent;
                    roll.ShakenCleared = cleared;
                    roll.Gain = gain;
                    record.Rolls.Add(roll);
                }
            }

            state.Round = round + 1;
            if (lead != 0)
            {
                state.LostRounds[lead < 0 ? LineState.Attacker : LineState.Defender]++;
            }

            int ma = state.Morale[LineState.Attacker];
            int md = state.Morale[LineState.Defender];
            if (ma <= 0 || md <= 0)
            {
                // A line is broken; if both are, the lower loses, and an equal count leaves the field to the defence.
                state.Flags |= LineFlags.Decided | LineFlags.Broken;
                state.Winner = ma > md ? LineState.Attacker : LineState.Defender;
            }
            else if (state.Round >= LineRules.RoundCount)
            {
                state.Flags |= LineFlags.Decided;
                state.Winner = ma > md || (ma == md && TieToAttacker(state.Flags)) ? LineState.Attacker : LineState.Defender;
            }

            Close(state, record);
        }

        /// <summary>True when an equal Дух after the last round is the attacker's: only he played a Приём with <c>wins_tie</c>.</summary>
        public static bool TieToAttacker(LineFlags flags) => (flags & LineFlags.WinsTieAttacker) != 0 && (flags & LineFlags.WinsTieDefender) == 0;

        /// <summary>True when column <paramref name="col"/> fits the condition <c>where</c> of a Приём for <paramref name="side"/>.</summary>
        public static bool Fits(LineRules rules, LineState state, int side, LineCardDef card, int col)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (card is null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            if (col < 0 || col >= state.Columns)
            {
                return false;
            }

            LineCard[] cards = state.Sides[side].Cards;
            byte[] cols = state.Col[side];
            if (card.Template == LineTemplate.Volley)
            {
                // «Залп» needs shooters in the column.
                bool shooters = false;
                for (int i = 0; i < cards.Length; i++)
                {
                    shooters |= cols[i] == col && cards[i].Has(LineTrait.Volley);
                }

                if (!shooters)
                {
                    return false;
                }
            }

            int main = LineBuild.MainCard(state, side, col);
            switch (card.Where)
            {
                case LineWhere.Any:
                    return true;
                case LineWhere.Ruler:
                    for (int i = 0; i < cards.Length; i++)
                    {
                        if (cols[i] == col && cards[i].Ruler)
                        {
                            return true;
                        }
                    }

                    return false;
                case LineWhere.Leader:
                    for (int i = 0; i < cards.Length; i++)
                    {
                        if (cols[i] == col && cards[i].LeaderSkill > 0)
                        {
                            return true;
                        }
                    }

                    return false;
                case LineWhere.Suit:
                    return main >= 0 && (card.WhereMask & (1u << cards[main].Suit)) != 0;
                case LineWhere.Trait:
                    return main >= 0 && (card.WhereMask & (uint)cards[main].Traits) != 0;
                case LineWhere.Tile:
                    return (card.WhereMask & (1u << state.Tiles[col])) != 0;
                default:
                    return false;
            }
        }

        // «Ввести отряд»: the card stands in the column to the end of the battle and takes the «Дрогнула» off it.
        internal static void Enter(LineState state, int side, in LineOrder order)
        {
            if (order.Kind != LineOrderKind.Unit)
            {
                return;
            }

            state.Col[side][order.Unit] = (byte)order.Col;
            state.Entered[side][order.Unit] = (byte)state.Round;
            state.Shaken[side] &= (byte)~(1 << order.Col);
        }

        private static void Require(LineRules rules, LineState state, int side, in LineOrder order)
        {
            LineRefusal refusal = Check(rules, state, side, order);
            if (refusal != LineRefusal.None)
            {
                throw new InvalidOperationException("the order of side " + side + " (" + order.Kind + ") is refused: " + refusal);
            }
        }

        // What a Приём does at once: it leaves the hand; a Сбор, a Погоня, the Дух of the card.
        internal static void Instant(LineRules rules, LineState state, int side, in LineOrder order)
        {
            if (order.Kind != LineOrderKind.Card)
            {
                return;
            }

            LineCardDef def = rules.Cards[order.Card];
            state.HandUsed[side] |= (byte)(1 << state.HandSlot(side, order.Card));
            if (def.Template == LineTemplate.Rally)
            {
                Raise(state, side, def.Value);
                state.Shaken[side] = 0;
            }
            else if (def.Template == LineTemplate.Chase)
            {
                state.Chase[side] += def.Value;
            }

            if (def.MoraleNow != 0)
            {
                Raise(state, side, def.MoraleNow);
            }

            if (def.Has(LineCardFlags.WinsTie))
            {
                state.Flags |= side == LineState.Attacker ? LineFlags.WinsTieAttacker : LineFlags.WinsTieDefender;
            }
        }

        // Дух up, not above the start; returns what was really gained.
        private static int Raise(LineState state, int side, int value)
        {
            int before = state.Morale[side];
            int after = Math.Max(before, Math.Min(state.MoraleStart[side], before + value));
            state.Morale[side] = after;
            return after - before;
        }

        private static void Close(LineState state, LineRoundRecord? record)
        {
            if (record != null)
            {
                record.MoraleAfter[0] = state.Morale[0];
                record.MoraleAfter[1] = state.Morale[1];
            }
        }

        private static bool Playable(LineRules rules, LineCardDef def)
            => def.Release <= rules.Release && def.Template != LineTemplate.Duel && def.Template != LineTemplate.Escape;

        private static bool Targets(LineRules rules, in LineOrder order, int col)
            => order.Kind == LineOrderKind.Card && (order.Col == col || rules.Cards[order.Card].Has(LineCardFlags.AllColumns));

        private static bool HasFlag(LineRules rules, in LineOrder order, int col, LineCardFlags flag)
            => Targets(rules, order, col) && rules.Cards[order.Card].Has(flag);

        // How many rungs softer the loser's Наказ makes his loss in this column.
        internal static int Soften(LineRules rules, in LineOrder loser, int col)
        {
            if (loser.Kind == LineOrderKind.Brace)
            {
                return loser.Col == col ? rules.BraceSoften : 0;
            }

            return Targets(rules, loser, col) && rules.Cards[loser.Card].Template == LineTemplate.Guard ? rules.Cards[loser.Card].Value : 0;
        }

        internal static int Harshen(LineRules rules, in LineOrder loser, int col) => HasFlag(rules, loser, col, LineCardFlags.Risk) ? 1 : 0;

        private static bool AnyCard(LineSide side, uint suits, uint traits, string? grant)
        {
            for (int i = 0; i < side.Cards.Length; i++)
            {
                LineCard c = side.Cards[i];
                if ((suits != 0 && (suits & (1u << c.Suit)) != 0) || (traits != 0 && (traits & (uint)c.Traits) != 0)
                    || (grant != null && Array.IndexOf(c.Grants, grant) >= 0))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
