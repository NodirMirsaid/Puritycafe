using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>
    /// Воевода (22 §5): places the cards of a side and chooses its Наказ — for the AI, for the player by a button and in the
    /// battles without a table. One look ahead, whole numbers, no trial battles. He knows only what lies open: he never reads
    /// the enemy's Запас or hand and takes the enemy's Наказ for none. Every weight comes from <c>battle.yaml → commander</c>.
    /// </summary>
    public static class LinePolicy
    {
        /// <summary>Unit of <see cref="Price"/>: one Дух is 400 (the outcomes of a die with a sign) × 1000.</summary>
        public const long PriceUnit = 400L * Milli;

        private const int Milli = 1000;
        private const int WorthSpan = 40;
        private const int WorthRow = (2 * WorthSpan) + 1;

        // Lines the descent starts from (22 §5.1 step 4): by price, dealt in turn, dealt there and back.
        private const int Starts = 3;

        // ------------------------------------------------------------------ расстановка (22 §5.1)

        /// <summary>
        /// The lines of both sides before a battle (22 §4.2 п. 2): the defence stands against an «even» attacker, then the
        /// attacker answers the real line of the defence. Returns a new state; the places given in <paramref name="state"/> are
        /// not read.
        /// </summary>
        public static LineState Deploy(LineRules rules, LineState state)
        {
            LineState s = (state ?? throw new ArgumentNullException(nameof(state))).Clone();
            EvenLine(s, LineState.Attacker);
            Arrange(rules, s, LineState.Defender);
            Arrange(rules, s, LineState.Attacker);
            return s;
        }

        /// <summary>
        /// Places the cards of <paramref name="side"/> on <paramref name="state"/> against the enemy columns as they stand (22 §5.1
        /// steps 1–4): the reserve card, then three starting lines, each bettered by the first improving move or swap again and
        /// again, and the best of the three ends (of equal ones the earlier). No dice.
        /// </summary>
        public static void Arrange(LineRules rules, LineState state, int side)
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
            int[] order = ByPower(cards);
            int reserve = ReserveCard(rules, cards, order);
            int columns = state.Columns;

            // Nobody stands before he is placed: a card not yet in the line lies in the Запас.
            for (int i = 0; i < col.Length; i++)
            {
                col[i] = LineState.ReserveCol;
            }

            var line = new List<int>(cards.Length);
            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] != reserve)
                {
                    line.Add(order[i]);
                }
            }

            // The descent stops at the first hollow it meets, so it starts from three lines and the best end stands (22 §5.1 step 4).
            var worth = new long[columns];
            var best = new byte[line.Count];
            long bestWorth = long.MinValue;
            for (int start = 0; start < Starts && (start == 0 || line.Count > columns); start++)
            {
                if (start == 0)
                {
                    PlaceByWorth(rules, state, side, line, worth);
                }
                else
                {
                    PlaceInTurn(rules, state, side, line, start == Starts - 1, worth);
                }

                for (int pass = 0; pass < rules.CommanderImprovePasses && Improve(rules, state, side, line, worth); pass++)
                {
                }

                long sum = 0;
                for (int c = 0; c < columns; c++)
                {
                    sum += worth[c];
                }

                if (sum > bestWorth)
                {
                    bestWorth = sum;
                    for (int i = 0; i < best.Length; i++)
                    {
                        best[i] = col[line[i]];
                    }
                }
            }

            for (int i = 0; i < best.Length; i++)
            {
                col[line[i]] = best[i];
            }
        }

        /// <summary>
        /// «Совет воеводы» on the line (23 §4.1 п. 4): the player looks last, so his commander does too — he places the cards of
        /// <paramref name="side"/> against the enemy columns as they stand now, and leaves what stands when the one forecast
        /// (<see cref="LineOdds"/>) gives it no less. The advice is therefore never below the line on the table. Returns a new state;
        /// only the line of <paramref name="side"/> may differ. The commanders of a battle without the table do not look twice
        /// (<see cref="Deploy"/>).
        /// </summary>
        public static LineState Advise(LineRules rules, LineState standing, int side)
        {
            LineState s = (standing ?? throw new ArgumentNullException(nameof(standing))).Clone();
            Arrange(rules, s, side);
            if (LineRound.CheckDeploy(rules, standing, side) != LineDeployRefusal.None)
            {
                return s;
            }

            Fx own = LineOdds.Chance(rules, s).Value;
            Fx stands = LineOdds.Chance(rules, standing).Value;
            return (side == LineState.Attacker ? stands >= own : stands <= own) ? standing.Clone() : s;
        }

        /// <summary>
        /// The price of the line of <paramref name="side"/> (22 §5.1): Σ of <see cref="ColumnWorth"/>, in units of
        /// <see cref="LineBuild.Worth"/>.
        /// </summary>
        public static long LineWorth(LineRules rules, LineState state, int side)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            long sum = 0;
            for (int c = 0; c < state.Columns; c++)
            {
                sum += ColumnWorth(rules, state, side, c);
            }

            return sum;
        }

        /// <summary>
        /// What a side expects of an enemy it has not seen (22 §5.1 step 5): his cards dealt to the columns in turn by falling
        /// Мощь, nothing in the Запас.
        /// </summary>
        public static void EvenLine(LineState state, int side)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            int[] order = ByPower(state.Sides[side].Cards);
            for (int i = 0; i < order.Length; i++)
            {
                state.Col[side][order[i]] = (byte)(i % state.Columns);
            }
        }

        /// <summary>
        /// The card the commander would keep in the Запас of these cards (22 §5.1 step 1): its index, or −1 — nobody waits.
        /// The Готовые строи with <c>reserve: commander</c> take the same card (23 §4.2).
        /// </summary>
        public static int ReserveOf(LineRules rules, LineCard[] cards)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (cards is null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            return ReserveCard(rules, cards, ByPower(cards));
        }

        // ------------------------------------------------------------------ Наказ (22 §5.2)

        /// <summary>
        /// The Наказ of the commander of <paramref name="side"/> for the round to be played: the highest price, the earlier in
        /// the order of <see cref="LineRound.LegalOrders"/> of equal ones. A commander of low martial takes the second best with
        /// a chance (slot <see cref="Dice.Choice"/>), unless <paramref name="master"/> (the player's own commander).
        /// <paramref name="step"/> closes what the battle step has not opened yet (22 §8.2); −1 — everything is open.
        /// </summary>
        public static LineOrder Choose(LineRules rules, LineState state, int side, in DiceKey key, bool master = false, int step = -1)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var orders = new List<LineOrder>(32);
            Orders(rules, state, side, orders, step);
            LineOrder best = LineOrder.None;
            LineOrder second = LineOrder.None;
            long bestPrice = long.MinValue;
            long secondPrice = long.MinValue;
            for (int i = 0; i < orders.Count; i++)
            {
                long p = Price(rules, state, side, orders[i]);
                if (p > bestPrice)
                {
                    second = best;
                    secondPrice = bestPrice;
                    best = orders[i];
                    bestPrice = p;
                }
                else if (p > secondPrice)
                {
                    second = orders[i];
                    secondPrice = p;
                }
            }

            if (master || orders.Count < 2 || state.Sides[side].Martial >= rules.CommanderSecondBestBelowMartial)
            {
                return best;
            }

            Rng rng = key.For(Dice.Slot(state.Round, Dice.Choice), side);
            return rng.NextInt(100) < rules.CommanderSecondBestPct ? second : best;
        }

        /// <summary>The Наказы <paramref name="side"/> may give now at battle step <paramref name="step"/> (−1 — all), without «Отступить».</summary>
        public static void Orders(LineRules rules, LineState state, int side, List<LineOrder> orders, int step = -1)
        {
            if (orders is null)
            {
                throw new ArgumentNullException(nameof(orders));
            }

            LineRound.LegalOrders(rules, state, side, orders);
            if (step >= 0)
            {
                orders.RemoveAll(o => !rules.Opens(step, o.Kind));
            }
        }

        /// <summary>
        /// The price of a Наказ (22 §5.2) in units of 1/<see cref="PriceUnit"/> of a Дух: the expected lead in Дух in this round,
        /// plus the worth of the marks won and lost, less the price of a spent Приём or of an early entry. Exact over the faces
        /// of every column; the enemy's Наказ is taken for none.
        /// </summary>
        public static long Price(LineRules rules, LineState state, int side, in LineOrder order)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            int left = LineRules.RoundCount - 1 - state.Round;
            int foe = 1 - side;
            long mark = Weight(rules.CommanderStateValue) * left;
            LineState s = LineBuild.After(rules, state, side, order);
            LineOrder att = side == LineState.Attacker ? order : LineOrder.None;
            LineOrder def = side == LineState.Attacker ? LineOrder.None : order;

            // What the Наказ gives before the dice: Дух of a Сбор, own marks taken off.
            long price = (s.Morale[side] - state.Morale[side]) * PriceUnit;
            for (int c = 0; c < state.Columns; c++)
            {
                price += state.IsShaken(side, c) && !s.IsShaken(side, c) ? mark * 400 : 0;
            }

            LineCardDef? card = order.Kind == LineOrderKind.Card ? rules.Cards[order.Card] : null;
            for (int c = 0; c < s.Columns; c++)
            {
                int need = LineBuild.Need(rules, LineBuild.Margin(rules, s, c, att, def));
                int sign = LineBuild.Sign(rules, s, c, att, def);
                int soften = LineRound.Soften(rules, order, c) - LineRound.Harshen(rules, order, c);
                bool ourMark = s.IsShaken(side, c);
                bool foeMark = s.IsShaken(foe, c);
                bool ourSteady = Steady(s, side, c);
                bool foeSteady = Steady(s, foe, c);
                long onWin = card != null && card.MoraleOnWin != 0 && (order.Col == c || card.Has(LineCardFlags.AllColumns))
                    ? Math.Max(0, Math.Min(card.MoraleOnWin, s.MoraleStart[side] - s.Morale[side])) * (long)Milli
                    : 0;
                for (int d = 1; d <= LineBuild.DieFaces; d++)
                {
                    bool ours = LineRound.Wins(need, d, out int over) == (side == LineState.Attacker);
                    int rungIndex = rules.RungOf(over);
                    if (!ours)
                    {
                        rungIndex = Math.Max(0, Math.Min(rules.TopRung, rungIndex - soften));
                    }

                    LineRungDef rung = rules.Rungs[rungIndex];
                    long v = (rung.Morale + (d == LineBuild.DieFaces ? rules.Nat20Extra : d == 1 ? rules.Nat1Extra : 0)) * (long)Milli;
                    if (ours)
                    {
                        v += onWin + (ourMark ? mark : 0) + (rung.Shaken && !foeMark && !foeSteady ? mark : 0);
                    }
                    else
                    {
                        v += (foeMark ? mark : 0) + (rung.Shaken && !ourMark && !ourSteady ? mark : 0);
                    }

                    price += Dice.Weight400(d, sign) * (ours ? v : -v);
                }
            }

            if (card != null)
            {
                price -= Weight(rules.CommanderCardKeep) * left * 400;
            }
            else if (order.Kind == LineOrderKind.Unit)
            {
                price += Weight(rules.CommanderReserveLasting) * left * 400 * LastingGain(rules, state, side, order);
                price -= Weight(rules.CommanderReserveWait[state.Round]) * 400;
            }

            return price;
        }

        // ------------------------------------------------------------------ internals

        // How much the difference of the Надбавки of the column grows by the card itself, without «Свежие силы» and the mark.
        private static int LastingGain(LineRules rules, LineState state, int side, in LineOrder order)
        {
            int before = LineBuild.Margin(rules, state, order.Col, LineOrder.None, LineOrder.None);
            byte was = state.Col[side][order.Unit];
            state.Col[side][order.Unit] = (byte)order.Col;
            int after = LineBuild.Margin(rules, state, order.Col, LineOrder.None, LineOrder.None);
            state.Col[side][order.Unit] = was;
            return side == LineState.Attacker ? after - before : before - after;
        }

        private static long Weight(Fx w) => (w * Milli).RoundToInt();

        private static bool Steady(LineState s, int side, int col)
        {
            int main = LineBuild.MainCard(s, side, col);
            return main >= 0 && s.Sides[side].Cards[main].Has(LineTrait.Steady) && !s.IsSteadyUsed(side, col);
        }

        // The first start (22 §5.1 steps 2–3): the three strongest one to a column, every other where the price of the line is best.
        private static void PlaceByWorth(LineRules rules, LineState state, int side, List<int> line, long[] worth)
        {
            byte[] col = state.Col[side];
            for (int i = 0; i < line.Count && i < worth.Length; i++)
            {
                col[line[i]] = (byte)i;
            }

            for (int c = 0; c < worth.Length; c++)
            {
                worth[c] = ColumnWorth(rules, state, side, c);
            }

            for (int i = worth.Length; i < line.Count; i++)
            {
                int best = 0;
                long bestGain = long.MinValue;
                long bestWorth = 0;
                for (int c = 0; c < worth.Length; c++)
                {
                    col[line[i]] = (byte)c;
                    long w = ColumnWorth(rules, state, side, c);
                    if (w - worth[c] > bestGain)
                    {
                        bestGain = w - worth[c];
                        bestWorth = w;
                        best = c;
                    }
                }

                col[line[i]] = (byte)best;
                worth[best] = bestWorth;
            }
        }

        // The two other starts: the cards dealt in turn by falling Мощь — left to right every time, or there and back.
        private static void PlaceInTurn(LineRules rules, LineState state, int side, List<int> line, bool back, long[] worth)
        {
            int columns = worth.Length;
            for (int i = 0; i < line.Count; i++)
            {
                int c = i % columns;
                state.Col[side][line[i]] = (byte)(back && i / columns % 2 == 1 ? columns - 1 - c : c);
            }

            for (int c = 0; c < columns; c++)
            {
                worth[c] = ColumnWorth(rules, state, side, c);
            }
        }

        // Step 1: with many cards the weakest that is not of the Стрелки, has no leader and is still worth something waits in the
        // Запас. A leader does not wait: his Надбавка and his Приёмы work only in a column.
        private static int ReserveCard(LineRules rules, LineCard[] cards, int[] order)
        {
            if (cards.Length < rules.CommanderReserveMinCards || rules.ReserveMaxCards < 1)
            {
                return -1;
            }

            long total = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                total += cards[i].Power;
            }

            for (int i = order.Length - 1; i >= 0; i--)
            {
                LineCard c = cards[order[i]];
                if (!c.Has(LineTrait.Volley) && !c.Ruler && c.LeaderSkill == 0 && c.Power * 100 >= total * rules.CommanderReserveMinPowerPct)
                {
                    return c.Power * 100 <= total * rules.ReserveMaxPowerPct ? order[i] : -1;
                }
            }

            return -1;
        }

        // Step 4: the first move of a card or swap of two that makes the line better, in the order: column from, its card by falling
        // Мощь, column to; the move, then the swaps with the cards of that column by falling Мощь.
        private static bool Improve(LineRules rules, LineState state, int side, List<int> line, long[] worth)
        {
            byte[] col = state.Col[side];
            for (int from = 0; from < state.Columns; from++)
            {
                for (int i = 0; i < line.Count; i++)
                {
                    int x = line[i];
                    if (col[x] != from)
                    {
                        continue;
                    }

                    for (int to = 0; to < state.Columns; to++)
                    {
                        if (to == from)
                        {
                            continue;
                        }

                        if (Count(col, from) > 1 && Try(rules, state, side, x, -1, from, to, worth))
                        {
                            return true;
                        }

                        for (int k = 0; k < line.Count; k++)
                        {
                            if (col[line[k]] == to && Try(rules, state, side, x, line[k], from, to, worth))
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        // Card x goes from → to, card y (if any) the other way; kept only when the line is better.
        private static bool Try(LineRules rules, LineState state, int side, int x, int y, int from, int to, long[] worth)
        {
            byte[] col = state.Col[side];
            col[x] = (byte)to;
            if (y >= 0)
            {
                col[y] = (byte)from;
            }

            long a = ColumnWorth(rules, state, side, from);
            long b = ColumnWorth(rules, state, side, to);
            if (a + b > worth[from] + worth[to])
            {
                worth[from] = a;
                worth[to] = b;
                return true;
            }

            col[x] = (byte)from;
            if (y >= 0)
            {
                col[y] = (byte)to;
            }

            return false;
        }

        private static int Count(byte[] col, int c)
        {
            int n = 0;
            for (int i = 0; i < col.Length; i++)
            {
                n += col[i] == c ? 1 : 0;
            }

            return n;
        }

        /// <summary>
        /// The price of a column for <paramref name="side"/> (22 §5.1): G(m), averaged over the rounds still to be played. Where the
        /// tile or the work gives a sign in some of them (Брод, Берег, вешки), those rounds are counted by the die that is kept.
        /// </summary>
        internal static long ColumnWorth(LineRules rules, LineState state, int side, int col)
        {
            long[] table = rules.WorthCache ?? FillWorth(rules);
            int m = LineBuild.Margin(rules, state, col, LineOrder.None, LineOrder.None);
            int at = Math.Max(-WorthSpan, Math.Min(WorthSpan, m)) + WorthSpan;
            long w = table[WorthRow + at];
            int left = LineRules.RoundCount - state.Round;
            if (left > 0 && LineBuild.HasGroundSign(rules, state, col))
            {
                w = 0;
                for (int r = state.Round; r < LineRules.RoundCount; r++)
                {
                    w += table[((LineBuild.SignAt(rules, state, col, r, LineOrder.None, LineOrder.None) + 1) * WorthRow) + at];
                }

                w /= left;
            }

            return side == LineState.Attacker ? w : -w;
        }

        // Three rows: the price of every difference under a Дурной знак of the attacker, without a sign, under a Благой.
        private static long[] FillWorth(LineRules rules)
        {
            var table = new long[3 * WorthRow];
            for (int sign = -1; sign <= 1; sign++)
            {
                for (int m = -WorthSpan; m <= WorthSpan; m++)
                {
                    table[((sign + 1) * WorthRow) + m + WorthSpan] = LineBuild.Worth(rules, m, sign);
                }
            }

            rules.WorthCache = table;
            return table;
        }

        // Indexes of the cards by falling Мощь; of equal cards the earlier first.
        internal static int[] ByPower(LineCard[] cards)
        {
            var order = new int[cards.Length];
            for (int i = 0; i < order.Length; i++)
            {
                int at = i;
                while (at > 0 && cards[order[at - 1]].Power < cards[i].Power)
                {
                    order[at] = order[at - 1];
                    at--;
                }

                order[at] = i;
            }

            return order;
        }
    }

    /// <summary>
    /// A battle of the line from the lines to the end without a table (22 §5.3): the same placing, the same Наказы of the
    /// commanders, the same dice as at the table when every Наказ is left to the commander.
    /// </summary>
    public static class LineBattle
    {
        /// <summary>
        /// The state before the first round: the lines of both commanders (22 §5.1) and the hands dealt by the key. At a battle
        /// step that has no Приёмы yet neither side gets a hand.
        /// </summary>
        public static LineState Open(LineRules rules, LineState state, in DiceKey key, int step = -1)
            => DealAt(rules, LinePolicy.Deploy(rules, state), key, step);

        /// <summary>Deals the hands if the battle step has opened the Приёмы (22 §8.2).</summary>
        public static LineState DealAt(LineRules rules, LineState state, in DiceKey key, int step)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return step < 0 || rules.Opens(step, LineOrderKind.Card) ? LineRound.Deal(rules, state, key) : state;
        }

        /// <summary>
        /// Plays the battle out from <paramref name="state"/> with the commanders of both sides. <paramref name="masterSide"/> is the
        /// player's side (his commander always takes the best Наказ; −1 — nobody's). Returns the final state; the rounds go to
        /// <paramref name="records"/> when given.
        /// </summary>
        public static LineState PlayOut(LineRules rules, LineState state, in DiceKey key, int masterSide = -1, int step = -1, List<LineRoundRecord>? records = null)
        {
            LineState s = (state ?? throw new ArgumentNullException(nameof(state))).Clone();
            var dice = new LineDice(key);
            while (!s.Decided)
            {
                LineOrder a = LinePolicy.Choose(rules, s, LineState.Attacker, key, masterSide == LineState.Attacker, step);
                LineOrder d = LinePolicy.Choose(rules, s, LineState.Defender, key, masterSide == LineState.Defender, step);
                LineRoundRecord? rec = null;
                if (records != null)
                {
                    rec = new LineRoundRecord { WithParts = true };
                    records.Add(rec);
                }

                LineRound.Apply(rules, s, a, d, dice, rec);
            }

            return s;
        }

        /// <summary>«Бой без стола» (22 §5.3): <see cref="Open"/> and <see cref="PlayOut"/> in one call.</summary>
        public static LineState ResolveInstant(LineRules rules, LineState state, in DiceKey key, int masterSide = -1, List<LineRoundRecord>? records = null)
            => PlayOut(rules, Open(rules, state, key), key, masterSide, -1, records);
    }
}
