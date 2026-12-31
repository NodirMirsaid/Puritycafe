using System;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>A chance as an exact fraction: <see cref="Win"/> of <see cref="Total"/> equally likely outcomes of the dice.</summary>
    public readonly struct LineChance : IEquatable<LineChance>
    {
        /// <summary>Creates a chance.</summary>
        public LineChance(ulong win, ulong total)
        {
            Win = win;
            Total = total == 0 ? 1 : total;
        }

        /// <summary>Outcomes in which the attacker takes the field.</summary>
        public ulong Win { get; }

        /// <summary>All outcomes.</summary>
        public ulong Total { get; }

        /// <summary>«N из 100» (half up).</summary>
        public int Percent => Scaled(100);

        /// <summary>The same out of 1000.</summary>
        public int PerMille => Scaled(1000);

        /// <summary>The chance as a fixed-point number 0…1.</summary>
        public Fx Value => Fx.FromRatio(Scaled(1000000), 1000000);

        /// <inheritdoc/>
        public bool Equals(LineChance other) => Win == other.Win && Total == other.Total;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is LineChance c && Equals(c);

        /// <inheritdoc/>
        public override int GetHashCode() => unchecked((int)Win ^ (int)(Win >> 32) ^ ((int)Total * 31));

        private int Scaled(int scale)
        {
            ulong w = Win;
            ulong t = Total;
            while (t > (1UL << 40))
            {
                w >>= 1;
                t >>= 1;
            }

            return (int)(((w * (ulong)scale) + (t / 2)) / t);
        }
    }

    /// <summary>
    /// All a forecast depends on (22 §9.1), and the key of its cache: the Дух of both sides, the rounds left, and per column
    /// the difference of the Надбавки without the marks, the marks and the signs of the rounds ahead.
    /// </summary>
    public sealed class LineOddsInput : IEquatable<LineOddsInput>
    {
        /// <summary>State bit: the attacker's column is «Дрогнула».</summary>
        public const int AttackerShaken = 1;

        /// <summary>State bit: the defender's column is «Дрогнула».</summary>
        public const int DefenderShaken = 2;

        /// <summary>State bit: the attacker's «Стойкие» are not spent in the column.</summary>
        public const int AttackerSteady = 4;

        /// <summary>State bit: the defender's «Стойкие» are not spent in the column.</summary>
        public const int DefenderSteady = 8;

        /// <summary>Columns: 1 or 3.</summary>
        public int Columns { get; set; } = LineRules.MaxColumns;

        /// <summary>The first round to be played (0…<see cref="LineRules.RoundCount"/>).</summary>
        public int FirstRound { get; set; }

        /// <summary>Дух of the attacker.</summary>
        public int MoraleAttacker { get; set; }

        /// <summary>Дух of the defender.</summary>
        public int MoraleDefender { get; set; }

        /// <summary>An equal Дух after the last round is the attacker's.</summary>
        public bool TieToAttacker { get; set; }

        /// <summary>Per column: the difference of the Надбавки, the attacker's minus the defender's, without «Дрогнула».</summary>
        public int[] Base { get; } = new int[LineRules.MaxColumns];

        /// <summary>Per column: the bits of the marks.</summary>
        public int[] State { get; } = new int[LineRules.MaxColumns];

        /// <summary>The sign of the attacker's die, index <c>column × rounds + round</c>.</summary>
        public int[] Signs { get; } = new int[LineRules.MaxColumns * LineRules.RoundCount];

        /// <inheritdoc/>
        public bool Equals(LineOddsInput? other)
        {
            if (other is null || Columns != other.Columns || FirstRound != other.FirstRound || MoraleAttacker != other.MoraleAttacker
                || MoraleDefender != other.MoraleDefender || TieToAttacker != other.TieToAttacker)
            {
                return false;
            }

            for (int i = 0; i < Base.Length; i++)
            {
                if (Base[i] != other.Base[i] || State[i] != other.State[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < Signs.Length; i++)
            {
                if (Signs[i] != other.Signs[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as LineOddsInput);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            unchecked
            {
                uint h = 2166136261;
                h = (h ^ (uint)Columns) * 16777619;
                h = (h ^ (uint)FirstRound) * 16777619;
                h = (h ^ (uint)MoraleAttacker) * 16777619;
                h = (h ^ (uint)MoraleDefender) * 16777619;
                h = (h ^ (TieToAttacker ? 1u : 0u)) * 16777619;
                for (int i = 0; i < Base.Length; i++)
                {
                    h = (h ^ (uint)Base[i]) * 16777619;
                    h = (h ^ (uint)State[i]) * 16777619;
                }

                for (int i = 0; i < Signs.Length; i++)
                {
                    h = (h ^ (uint)Signs[i]) * 16777619;
                }

                return (int)h;
            }
        }
    }

    /// <summary>
    /// The one forecast (22 §9.1): the chance of the attacker in the «уставный бой» — both sides stand as they stand, the
    /// cards of the Запас stand where the rule of the line would put them (without «Свежие силы»), no Наказы, no Приёмы.
    /// Exact: every outcome of the dice is counted in whole numbers, no trial battles. Spends no dice.
    /// </summary>
    public static class LineOdds
    {
        /// <summary>The highest Дух the forecast counts (the start is 6…10; the data may not go above this).</summary>
        public const int MaxMorale = 12;

        private const int Off = 12;                 // Дух −12…+12 inside a round
        private const int Width = (2 * Off) + 1;
        private const int Cells = Width * Width;
        private const int MaxStates = 4;            // states of a column a round can start in
        private const int MaxCombos = MaxStates * MaxStates * MaxStates;
        private const int MaxTaps = LineBuild.DieFaces;
        private const int CacheLimit = 8192;

        /// <summary>The chance of the attacker from <paramref name="state"/> on (22 §9.1). Cached by <see cref="LineOddsInput"/>.</summary>
        public static LineChance Chance(LineRules rules, LineState state)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (state.Decided)
            {
                return new LineChance(state.Winner == LineState.Attacker ? 1UL : 0UL, 1);
            }

            return Chance(rules, Statutory(rules, state));
        }

        /// <summary>The chance of the attacker for a prepared input, through the cache of <paramref name="rules"/>.</summary>
        public static LineChance Chance(LineRules rules, LineOddsInput input)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (input is null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            lock (rules.OddsCache)
            {
                if (rules.OddsCache.TryGetValue(input, out LineChance cached))
                {
                    return cached;
                }

                LineChance chance = Compute(rules, input);
                if (rules.OddsCache.Count >= CacheLimit)
                {
                    rules.OddsCache.Clear();
                }

                rules.OddsCache[input] = chance;
                return chance;
            }
        }

        /// <summary>
        /// The state of the «уставный бой»: the cards of the Запас of both sides are put into columns as step 3 of 22 §5.1
        /// would put them — by falling Мощь, each into the column where the price of the line Σ G(m) is best for its side;
        /// the defence first, then the attacker. No «Свежие силы», the marks stay. Returns <paramref name="state"/> itself
        /// when both reserves are empty.
        /// </summary>
        public static LineState Settle(LineRules rules, LineState state)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (state.ReserveCount(0) + state.ReserveCount(1) == 0)
            {
                return state;
            }

            LineState s = state.Clone();
            for (int turn = 0; turn < 2; turn++)
            {
                int side = turn == 0 ? LineState.Defender : LineState.Attacker;
                LineCard[] cards = s.Sides[side].Cards;
                byte[] col = s.Col[side];
                while (true)
                {
                    int pick = -1;
                    for (int i = 0; i < cards.Length; i++)
                    {
                        if (col[i] == LineState.ReserveCol && (pick < 0 || cards[i].Power > cards[pick].Power))
                        {
                            pick = i;
                        }
                    }

                    if (pick < 0)
                    {
                        break;
                    }

                    int bestCol = 0;
                    long best = long.MinValue;
                    for (int c = 0; c < s.Columns; c++)
                    {
                        col[pick] = (byte)c;
                        long worth = 0;
                        for (int k = 0; k < s.Columns; k++)
                        {
                            worth += LineBuild.Worth(rules, LineBuild.Margin(rules, s, k, LineOrder.None, LineOrder.None));
                        }

                        if (side == LineState.Defender)
                        {
                            worth = -worth;
                        }

                        if (worth > best)
                        {
                            best = worth;
                            bestCol = c;
                        }
                    }

                    col[pick] = (byte)bestCol;
                }
            }

            return s;
        }

        /// <summary>What the forecast of <paramref name="state"/> depends on (the Запас is settled by <see cref="Settle"/>).</summary>
        public static LineOddsInput Statutory(LineRules rules, LineState state)
        {
            LineState s = Settle(rules, state);
            if (s.Morale[0] > MaxMorale || s.Morale[1] > MaxMorale)
            {
                throw new ArgumentOutOfRangeException(nameof(state), "the forecast counts a Дух up to " + MaxMorale);
            }

            var input = new LineOddsInput
            {
                Columns = s.Columns,
                FirstRound = Math.Min(s.Round, LineRules.RoundCount),
                MoraleAttacker = s.Morale[0],
                MoraleDefender = s.Morale[1],
                TieToAttacker = LineRound.TieToAttacker(s.Flags),
            };
            for (int c = 0; c < s.Columns; c++)
            {
                bool shA = s.IsShaken(0, c);
                bool shD = s.IsShaken(1, c);
                int m = LineBuild.Margin(rules, s, c, LineOrder.None, LineOrder.None);
                input.Base[c] = m - (shA ? rules.Shaken : 0) + (shD ? rules.Shaken : 0);
                input.State[c] = (shA ? LineOddsInput.AttackerShaken : 0) | (shD ? LineOddsInput.DefenderShaken : 0)
                    | (SteadyLeft(s, 0, c) ? LineOddsInput.AttackerSteady : 0) | (SteadyLeft(s, 1, c) ? LineOddsInput.DefenderSteady : 0);
                for (int r = input.FirstRound; r < LineRules.RoundCount; r++)
                {
                    input.Signs[(c * LineRules.RoundCount) + r] = LineBuild.SignAt(rules, s, c, r, LineOrder.None, LineOrder.None);
                }
            }

            return input;
        }

        /// <summary>
        /// Counts the forecast (no cache). The state of the count is (Дух of the attacker, Дух of the defender, the marks of
        /// the columns); a round is counted column by column: every face of the die of a column (or every pair of faces under
        /// a sign) moves the mass by (loss of the attacker, loss of the defender, new marks). The end is checked after each
        /// round as in 22 §4.10.
        /// </summary>
        public static LineChance Compute(LineRules rules, LineOddsInput input)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (input is null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            int columns = input.Columns;
            if (columns < 1 || columns > LineRules.MaxColumns || input.MoraleAttacker > MaxMorale || input.MoraleDefender > MaxMorale)
            {
                throw new ArgumentOutOfRangeException(nameof(input));
            }

            lock (rules.OddsCache)
            {
                ulong[] src = rules.OddsBufferA ??= new ulong[MaxCombos * Cells];
                ulong[] dst = rules.OddsBufferB ??= new ulong[MaxCombos * Cells];

                // The states the columns are in at the start of the round, and where a roll may take them.
                Span<int> cur = stackalloc int[LineRules.MaxColumns * MaxStates];
                Span<int> curN = stackalloc int[LineRules.MaxColumns];
                Span<int> next = stackalloc int[LineRules.MaxColumns * MaxStates];
                Span<int> nextN = stackalloc int[LineRules.MaxColumns];
                Span<ulong> tapW = stackalloc ulong[MaxStates * MaxTaps];
                Span<int> tapA = stackalloc int[MaxStates * MaxTaps];
                Span<int> tapD = stackalloc int[MaxStates * MaxTaps];
                Span<int> tapNext = stackalloc int[MaxStates * MaxTaps];
                Span<int> tapN = stackalloc int[MaxStates];
                Span<int> outBase = stackalloc int[MaxTaps];
                Span<int> sizes = stackalloc int[LineRules.MaxColumns];

                int ma0 = Math.Max(-Off, input.MoraleAttacker);
                int md0 = Math.Max(-Off, input.MoraleDefender);
                int first = Math.Max(0, input.FirstRound);
                for (int c = 0; c < LineRules.MaxColumns; c++)
                {
                    curN[c] = 1;
                    cur[c * MaxStates] = c < columns ? Collapse(input.State[c], first - 1) : 0;
                    sizes[c] = 1;
                }

                Array.Clear(src, 0, Cells);
                src[((ma0 + Off) * Width) + md0 + Off] = 1;
                ulong win = 0;
                ulong lose = 0;
                ulong total = 1;
                int maLo = ma0;
                int maHi = ma0;
                int mdLo = md0;
                int mdHi = md0;
                int combos = 1;

                // A battle whose rounds are over, or a line already broken, is decided before any die.
                Resolve(src, combos, first >= LineRules.RoundCount, input.TieToAttacker, ref maLo, maHi, ref mdLo, mdHi, ref win, ref lose);

                for (int round = first; round < LineRules.RoundCount; round++)
                {
                    for (int c = 0; c < columns; c++)
                    {
                        int sign = input.Signs[(c * LineRules.RoundCount) + round];
                        ulong dn = sign == 0 ? (ulong)LineBuild.DieFaces : (ulong)(LineBuild.DieFaces * LineBuild.DieFaces);
                        int maxA = 0;
                        int maxD = 0;
                        nextN[c] = 0;
                        for (int i = 0; i < curN[c]; i++)
                        {
                            int code = cur[(c * MaxStates) + i];
                            bool shA = (code & LineOddsInput.AttackerShaken) != 0;
                            bool shD = (code & LineOddsInput.DefenderShaken) != 0;
                            int need = LineBuild.Need(rules, input.Base[c] + (shA ? rules.Shaken : 0) - (shD ? rules.Shaken : 0));
                            int n = 0;
                            for (int d = 1; d <= LineBuild.DieFaces; d++)
                            {
                                bool won = LineRound.Wins(need, d, out int over);
                                LineRungDef rung = rules.Rungs[rules.RungOf(over)];
                                int loss = rung.Morale + (d == LineBuild.DieFaces ? rules.Nat20Extra : d == 1 ? rules.Nat1Extra : 0);
                                int after = code;
                                if (won)
                                {
                                    after &= ~LineOddsInput.AttackerShaken;
                                    if (rung.Shaken && !shD)
                                    {
                                        after = (after & LineOddsInput.DefenderSteady) != 0 ? after & ~LineOddsInput.DefenderSteady : after | LineOddsInput.DefenderShaken;
                                    }
                                }
                                else
                                {
                                    after &= ~LineOddsInput.DefenderShaken;
                                    if (rung.Shaken && !shA)
                                    {
                                        after = (after & LineOddsInput.AttackerSteady) != 0 ? after & ~LineOddsInput.AttackerSteady : after | LineOddsInput.AttackerShaken;
                                    }
                                }

                                after = Collapse(after, round);
                                int ni = 0;
                                while (ni < nextN[c] && next[(c * MaxStates) + ni] != after)
                                {
                                    ni++;
                                }

                                if (ni == nextN[c])
                                {
                                    next[(c * MaxStates) + ni] = after;
                                    nextN[c]++;
                                }

                                int la = won ? 0 : loss;
                                int ld = won ? loss : 0;
                                ulong w = (ulong)Dice.Weight400(d, sign);
                                if (sign == 0)
                                {
                                    w = 1;
                                }

                                int t = 0;
                                int row = i * MaxTaps;
                                while (t < n && (tapA[row + t] != la || tapD[row + t] != ld || tapNext[row + t] != ni))
                                {
                                    t++;
                                }

                                if (t == n)
                                {
                                    tapA[row + t] = la;
                                    tapD[row + t] = ld;
                                    tapNext[row + t] = ni;
                                    tapW[row + t] = 0;
                                    n++;
                                }

                                tapW[row + t] += w;
                                maxA = Math.Max(maxA, la);
                                maxD = Math.Max(maxD, ld);
                            }

                            tapN[i] = n;
                        }

                        // Keep the whole count inside 64 bits: only a field with a sign in almost every roll gets here.
                        if (total > (ulong.MaxValue >> 2) / dn)
                        {
                            int used = combos * Cells;
                            for (int i = 0; i < used; i++)
                            {
                                src[i] >>= 10;
                            }

                            win >>= 10;
                            lose >>= 10;
                            total >>= 10;
                        }

                        int mul = 1;
                        for (int k = 0; k < c; k++)
                        {
                            mul *= sizes[k];
                        }

                        int inSize = curN[c];
                        int outSize = nextN[c];
                        int outCombos = combos / inSize * outSize;
                        Array.Clear(dst, 0, outCombos * Cells);
                        for (int combo = 0; combo < combos; combo++)
                        {
                            int lo = combo % mul;
                            int ic = (combo / mul) % inSize;
                            int hi = combo / (mul * inSize);
                            int row = ic * MaxTaps;
                            int n = tapN[ic];
                            for (int t = 0; t < n; t++)
                            {
                                outBase[t] = (lo + (mul * (tapNext[row + t] + (outSize * hi)))) * Cells;
                            }

                            int inBase = (combo * Cells) + Off;
                            for (int ma = maLo; ma <= maHi; ma++)
                            {
                                int line = inBase + ((ma + Off) * Width);
                                for (int md = mdLo; md <= mdHi; md++)
                                {
                                    ulong v = src[line + md];
                                    if (v == 0)
                                    {
                                        continue;
                                    }

                                    for (int t = 0; t < n; t++)
                                    {
                                        int na = Math.Max(-Off, ma - tapA[row + t]);
                                        int nd = Math.Max(-Off, md - tapD[row + t]);
                                        dst[outBase[t] + ((na + Off) * Width) + nd + Off] += v * tapW[row + t];
                                    }
                                }
                            }
                        }

                        ulong[] swap = src;
                        src = dst;
                        dst = swap;
                        sizes[c] = outSize;
                        combos = outCombos;
                        maLo = Math.Max(-Off, maLo - maxA);
                        mdLo = Math.Max(-Off, mdLo - maxD);
                        win *= dn;
                        lose *= dn;
                        total *= dn;
                    }

                    Resolve(src, combos, round == LineRules.RoundCount - 1, input.TieToAttacker, ref maLo, maHi, ref mdLo, mdHi, ref win, ref lose);
                    for (int c = 0; c < columns; c++)
                    {
                        curN[c] = nextN[c];
                        for (int i = 0; i < nextN[c]; i++)
                        {
                            cur[(c * MaxStates) + i] = next[(c * MaxStates) + i];
                        }
                    }
                }

                return new LineChance(win, win + lose);
            }
        }

        // The end of a round (22 §4.10): a broken line loses, of two broken lines the lower; after the last round the
        // higher Дух takes the field. Decided mass leaves the grid.
        private static void Resolve(ulong[] grid, int combos, bool last, bool tieToAttacker, ref int maLo, int maHi, ref int mdLo, int mdHi, ref ulong win, ref ulong lose)
        {
            for (int combo = 0; combo < combos; combo++)
            {
                int at = (combo * Cells) + Off;
                for (int ma = maLo; ma <= maHi; ma++)
                {
                    int line = at + ((ma + Off) * Width);
                    for (int md = mdLo; md <= mdHi; md++)
                    {
                        ulong v = grid[line + md];
                        if (v == 0)
                        {
                            continue;
                        }

                        if (ma <= 0 || md <= 0)
                        {
                            if (ma > md)
                            {
                                win += v;
                            }
                            else
                            {
                                lose += v;
                            }
                        }
                        else if (last)
                        {
                            if (ma > md || (ma == md && tieToAttacker))
                            {
                                win += v;
                            }
                            else
                            {
                                lose += v;
                            }
                        }
                        else
                        {
                            continue;
                        }

                        grid[line + md] = 0;
                    }
                }
            }

            maLo = Math.Max(maLo, 1);
            mdLo = Math.Max(mdLo, 1);
        }

        // What of the marks matters after round `round`: nothing after the last one; before the last one only «Дрогнула»
        // (a new mark set in the last round changes no roll); earlier — everything.
        private static int Collapse(int code, int round)
        {
            if (round >= LineRules.RoundCount - 1)
            {
                return 0;
            }

            return round == LineRules.RoundCount - 2 ? code & (LineOddsInput.AttackerShaken | LineOddsInput.DefenderShaken) : code;
        }

        private static bool SteadyLeft(LineState state, int side, int col)
        {
            int main = LineBuild.MainCard(state, side, col);
            return main >= 0 && state.Sides[side].Cards[main].Has(LineTrait.Steady) && !state.IsSteadyUsed(side, col);
        }
    }
}
