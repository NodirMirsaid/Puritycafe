using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>One side of one round as the rules of 19 §5.4 see it: the Надбавка, the sign and the card's effect on the damage.</summary>
    public struct RoundSide
    {
        /// <summary>Надбавка with the card.</summary>
        public int Mod;

        /// <summary>Sign −1…+1 (the worse or the better of two dice).</summary>
        public int Sign;

        /// <summary>Extra damage to the enemy when this side wins the round (two_divisions, arrow_rain).</summary>
        public int DmgBonus;

        /// <summary>Extra damage to self when this side loses the round (feigned_flight, sortie).</summary>
        public int SelfOnLoss;

        /// <summary>Own damage when losing the round is lower by this much, never below 1 (hold_line).</summary>
        public int LossReduce;
    }

    /// <summary>Damage of one round (19 §5.4) given the kept dice.</summary>
    public static class RoundMath
    {
        /// <summary>
        /// Resolves a round: the winner takes <c>weight × (1 + ⌊|разница| / 5⌋)</c> (+2 on a natural 20 «Слава», + the card bonus);
        /// a tie costs both 1; a natural 1 («Смятение») costs its side 1 more. Returns +1 when the attacker won, −1 the
        /// defender, 0 a tie.
        /// </summary>
        public static int Resolve(int dieA, int dieD, in RoundSide a, in RoundSide d, int weight, out int lossA, out int lossD)
        {
            int diff = (dieA + a.Mod) - (dieD + d.Mod);
            lossA = 0;
            lossD = 0;
            int winner;
            if (diff > 0)
            {
                int dmg = (weight * (1 + (diff / 5))) + (dieA == 20 ? 2 : 0) + a.DmgBonus;
                lossD = Math.Max(1, dmg - d.LossReduce) + d.SelfOnLoss;
                winner = 1;
            }
            else if (diff < 0)
            {
                int dmg = (weight * (1 + (-diff / 5))) + (dieD == 20 ? 2 : 0) + d.DmgBonus;
                lossA = Math.Max(1, dmg - a.LossReduce) + a.SelfOnLoss;
                winner = -1;
            }
            else
            {
                lossA = 1;
                lossD = 1;
                winner = 0;
            }

            if (dieA == 1)
            {
                lossA++;
            }

            if (dieD == 1)
            {
                lossD++;
            }

            return winner;
        }

        /// <summary>
        /// Winner at the end of the battle by morale: the higher wins; a tie goes to the defender unless only the attacker holds
        /// the field («Удержать место сечи»). +1 attacker, −1 defender.
        /// </summary>
        public static int ByMorale(int moraleA, int moraleD, bool holdA, bool holdD)
        {
            if (moraleA != moraleD)
            {
                return moraleA > moraleD ? 1 : -1;
            }

            return holdA && !holdD ? 1 : -1;
        }

        /// <summary>Winner when a line breaks (morale ≤ 0): the lower morale loses; a tie goes to the defender.</summary>
        public static int ByBreak(int moraleA, int moraleD) => moraleA > moraleD ? 1 : -1;
    }

    /// <summary>Input of the exact odds (19 §5.10): up to three rounds with their sides and weights, the starting morale.</summary>
    public struct OddsInput : IEquatable<OddsInput>
    {
        /// <summary>Number of rounds (1 — a skirmish, 3 — a battle; 2 — the last two of a battle in progress).</summary>
        public int Rounds;

        /// <summary>Attacker side of round 0.</summary>
        public RoundSide A0;

        /// <summary>Attacker side of round 1.</summary>
        public RoundSide A1;

        /// <summary>Attacker side of round 2.</summary>
        public RoundSide A2;

        /// <summary>Defender side of round 0.</summary>
        public RoundSide D0;

        /// <summary>Defender side of round 1.</summary>
        public RoundSide D1;

        /// <summary>Defender side of round 2.</summary>
        public RoundSide D2;

        /// <summary>Weights of the rounds.</summary>
        public int W0;

        /// <summary>Weight of round 1.</summary>
        public int W1;

        /// <summary>Weight of round 2.</summary>
        public int W2;

        /// <summary>Attacker's morale now.</summary>
        public int MoraleA;

        /// <summary>Defender's morale now.</summary>
        public int MoraleD;

        /// <summary>The attacker holds the field (a tie at the end is his).</summary>
        public bool HoldA;

        /// <summary>The defender holds the field.</summary>
        public bool HoldD;

        /// <summary>Attacker side of round <paramref name="r"/>.</summary>
        public readonly RoundSide A(int r) => r == 0 ? A0 : r == 1 ? A1 : A2;

        /// <summary>Defender side of round <paramref name="r"/>.</summary>
        public readonly RoundSide D(int r) => r == 0 ? D0 : r == 1 ? D1 : D2;

        /// <summary>Weight of round <paramref name="r"/>.</summary>
        public readonly int W(int r) => r == 0 ? W0 : r == 1 ? W1 : W2;

        /// <summary>Sets a round.</summary>
        public void Set(int r, in RoundSide a, in RoundSide d, int weight)
        {
            if (r == 0)
            {
                A0 = a;
                D0 = d;
                W0 = weight;
            }
            else if (r == 1)
            {
                A1 = a;
                D1 = d;
                W1 = weight;
            }
            else
            {
                A2 = a;
                D2 = d;
                W2 = weight;
            }
        }

        /// <summary>Packed key of the input (for the cache).</summary>
        public readonly (ulong, ulong, ulong) Key()
        {
            ulong k0 = Pack(A0) | (Pack(D0) << 32);
            ulong k1 = Pack(A1) | (Pack(D1) << 32);
            ulong k2 = Pack(A2) | (Pack(D2) << 32);
            ulong tail = (ulong)(uint)(Rounds & 3) | ((ulong)(uint)(W0 & 7) << 2) | ((ulong)(uint)(W1 & 7) << 5) | ((ulong)(uint)(W2 & 7) << 8)
                | ((ulong)(uint)(MoraleA & 31) << 11) | ((ulong)(uint)(MoraleD & 31) << 16) | ((HoldA ? 1UL : 0) << 21) | ((HoldD ? 1UL : 0) << 22);
            return (k0 ^ (tail << 40) ^ (k2 >> 1), k1, k2 ^ tail);
        }

        /// <inheritdoc/>
        public readonly bool Equals(OddsInput o) => Rounds == o.Rounds && W0 == o.W0 && W1 == o.W1 && W2 == o.W2 && MoraleA == o.MoraleA && MoraleD == o.MoraleD
            && HoldA == o.HoldA && HoldD == o.HoldD && Same(A0, o.A0) && Same(A1, o.A1) && Same(A2, o.A2) && Same(D0, o.D0) && Same(D1, o.D1) && Same(D2, o.D2);

        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is OddsInput o && Equals(o);

        /// <inheritdoc/>
        public override readonly int GetHashCode()
        {
            (ulong a, ulong b, ulong c) = Key();
            ulong h = Rng.Mix(a ^ Rng.Mix(b ^ Rng.Mix(c)));
            return (int)(h ^ (h >> 32));
        }

        private static bool Same(in RoundSide x, in RoundSide y) => x.Mod == y.Mod && x.Sign == y.Sign && x.DmgBonus == y.DmgBonus && x.SelfOnLoss == y.SelfOnLoss && x.LossReduce == y.LossReduce;

        private static ulong Pack(in RoundSide s) => (ulong)(byte)(sbyte)Math.Max(-127, Math.Min(127, s.Mod)) | ((ulong)(byte)(sbyte)s.Sign << 8)
            | ((ulong)(s.DmgBonus & 15) << 16) | ((ulong)(s.SelfOnLoss & 15) << 20) | ((ulong)(s.LossReduce & 15) << 24);
    }

    /// <summary>
    /// The one forecast of the game (19 §5.10): the exact probability that the attacker wins, by enumeration of the dice
    /// (400 weighted pairs per round, 1/400 each), morale states up to 13×13 and integer weights in <c>long</c> (the
    /// denominator 160 000³ ≈ 4·10¹⁵). A lazy cache by input; not part of the world hash.
    /// </summary>
    public static class DiceOdds
    {
        private const long PerRound = 160000;
        private const int MaxMorale = 16;

        private static readonly object Gate = new object();
        private static readonly Dictionary<OddsInput, Fx> Cache = new Dictionary<OddsInput, Fx>();

        /// <summary>Number of cached inputs.</summary>
        public static int CacheCount
        {
            get
            {
                lock (Gate)
                {
                    return Cache.Count;
                }
            }
        }

        /// <summary>
        /// The attacker's chance with the same Надбавка difference <paramref name="m"/> in every round, the signs of the
        /// attacker per round (the defender none), the morale and the round weights (19 §5.9 calibration form).
        /// </summary>
        public static Fx P(int m, ReadOnlySpan<int> signs, int moraleA, int moraleD, ReadOnlySpan<int> weights, bool holdField)
        {
            var input = new OddsInput { Rounds = weights.Length, MoraleA = moraleA, MoraleD = moraleD, HoldA = holdField };
            for (int r = 0; r < weights.Length; r++)
            {
                input.Set(r, new RoundSide { Mod = m, Sign = r < signs.Length ? signs[r] : 0 }, default, weights[r]);
            }

            return P(input);
        }

        /// <summary>The attacker's exact chance for <paramref name="input"/> (cached).</summary>
        public static Fx P(in OddsInput input)
        {
            lock (Gate)
            {
                if (Cache.TryGetValue(input, out Fx hit))
                {
                    return hit;
                }
            }

            Fx p = Compute(input);
            lock (Gate)
            {
                if (Cache.Count > 200000)
                {
                    Cache.Clear();
                }

                Cache[input] = p;
            }

            return p;
        }

        /// <summary>The attacker's exact chance without the cache.</summary>
        public static Fx Compute(in OddsInput input)
        {
            Numerator(input, out long win, out long total);
            return total <= 0 ? Fx.Half : Fx.FromRatio(win, total);
        }

        /// <summary>
        /// Expected (losses of the defender − losses of the attacker) in one round, in 1/160 000 units (the AI choice of 19 §6).
        /// </summary>
        public static long ExpectedSwing(in RoundSide a, in RoundSide d, int weight)
        {
            long sum = 0;
            for (int va = 1; va <= 20; va++)
            {
                int wa = Dice.Weight400(va, a.Sign);
                for (int vd = 1; vd <= 20; vd++)
                {
                    int wd = Dice.Weight400(vd, d.Sign);
                    RoundMath.Resolve(va, vd, a, d, weight, out int la, out int ld);
                    sum += (long)wa * wd * (ld - la);
                }
            }

            return sum;
        }

        /// <summary>Probability (×160 000) that the attacker wins one round outright.</summary>
        public static long RoundWin(in RoundSide a, in RoundSide d)
        {
            long sum = 0;
            for (int va = 1; va <= 20; va++)
            {
                int wa = Dice.Weight400(va, a.Sign);
                for (int vd = 1; vd <= 20; vd++)
                {
                    if (va + a.Mod > vd + d.Mod)
                    {
                        sum += (long)wa * Dice.Weight400(vd, d.Sign);
                    }
                }
            }

            return sum;
        }

        private static void Numerator(in OddsInput input, out long win, out long total)
        {
            int rounds = Math.Max(1, Math.Min(3, input.Rounds));
            long denom = 1;
            for (int r = 0; r < 3; r++)
            {
                denom *= PerRound;
            }

            total = denom;
            win = 0;
            int ma0 = Math.Max(0, Math.Min(MaxMorale - 1, input.MoraleA));
            int md0 = Math.Max(0, Math.Min(MaxMorale - 1, input.MoraleD));
            if (ma0 <= 0 || md0 <= 0)
            {
                win = RoundMath.ByBreak(ma0, md0) > 0 ? denom : 0;
                return;
            }

            Span<long> cur = stackalloc long[MaxMorale * MaxMorale];
            Span<long> next = stackalloc long[MaxMorale * MaxMorale];
            Span<int> outA = stackalloc int[64];
            Span<int> outD = stackalloc int[64];
            Span<long> outW = stackalloc long[64];
            cur.Clear();
            cur[(ma0 * MaxMorale) + md0] = 1;
            long scale = denom;
            for (int r = 0; r < rounds; r++)
            {
                scale /= PerRound;
                int n = Outcomes(input.A(r), input.D(r), input.W(r), outA, outD, outW);
                next.Clear();
                for (int s = 0; s < cur.Length; s++)
                {
                    long w = cur[s];
                    if (w == 0)
                    {
                        continue;
                    }

                    int ma = s / MaxMorale;
                    int md = s % MaxMorale;
                    for (int k = 0; k < n; k++)
                    {
                        int na = ma - outA[k];
                        int nd = md - outD[k];
                        long ww = w * outW[k];
                        if (na <= 0 || nd <= 0)
                        {
                            if (RoundMath.ByBreak(na, nd) > 0)
                            {
                                win += ww * scale;
                            }

                            continue;
                        }

                        next[(na * MaxMorale) + nd] += ww;
                    }
                }

                Span<long> t = cur;
                cur = next;
                next = t;
            }

            for (int s = 0; s < cur.Length; s++)
            {
                if (cur[s] != 0 && RoundMath.ByMorale(s / MaxMorale, s % MaxMorale, input.HoldA, input.HoldD) > 0)
                {
                    win += cur[s] * scale;
                }
            }
        }

        // Distinct (lossA, lossD) outcomes of one round with their weights out of 160 000.
        private static int Outcomes(in RoundSide a, in RoundSide d, int weight, Span<int> outA, Span<int> outD, Span<long> outW)
        {
            int n = 0;
            for (int va = 1; va <= 20; va++)
            {
                int wa = Dice.Weight400(va, a.Sign);
                for (int vd = 1; vd <= 20; vd++)
                {
                    long w = (long)wa * Dice.Weight400(vd, d.Sign);
                    RoundMath.Resolve(va, vd, a, d, weight, out int la, out int ld);
                    la = Math.Min(la, MaxMorale);
                    ld = Math.Min(ld, MaxMorale);
                    int k = 0;
                    while (k < n && (outA[k] != la || outD[k] != ld))
                    {
                        k++;
                    }

                    if (k == n)
                    {
                        if (n == outA.Length)
                        {
                            throw new InvalidOperationException("too many round outcomes");
                        }

                        outA[n] = la;
                        outD[n] = ld;
                        outW[n] = 0;
                        n++;
                    }

                    outW[k] += w;
                }
            }

            return n;
        }
    }
}
