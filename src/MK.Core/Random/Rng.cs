using System;

namespace MK.Core
{
    /// <summary>
    /// Counter-based random number generator (ADR-04, 07 §4.4, 08 SIM-03).
    /// Every value is a pure function <c>Hash(seed, stream, counter)</c>; there is no hidden global
    /// state, so results do not depend on how many other draws happened elsewhere in the tick.
    /// </summary>
    /// <remarks>
    /// <para><b>Algorithm.</b> A 64-bit key is derived from (seed, stream) with two rounds of the
    /// SplitMix64 finaliser; value number <c>counter</c> is the SplitMix64 output for state
    /// <c>key + (counter + 1) * γ</c> where γ = 0x9E3779B97F4A7C15. SplitMix64 passes BigCrush; distinct
    /// streams of the same seed get unrelated keys.</para>
    /// <para><b>Usage.</b> Derive one generator per decision: <c>Rng.For(seed, healthStream,
    /// character.Packed, day)</c> where <c>healthStream</c> is a fixed per-subsystem constant (a registry of stream constants comes with the first systems), then draw from it. The struct is a value type: copying it copies
    /// the cursor, so pass it by <c>ref</c> when a callee must advance the caller's cursor.</para>
    /// <para>All operations use integer arithmetic only and give identical results on CoreCLR, Mono
    /// and IL2CPP.</para>
    /// </remarks>
    public struct Rng
    {
        private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;
        private const ulong StreamSalt = 0xD1B5_4A32_D192_ED03UL;

        private readonly ulong _key;

        /// <summary>World seed.</summary>
        public ulong Seed { get; }

        /// <summary>Stream identifier (subsystem, entity, day... combined with <see cref="For(ulong, ulong, ulong, ulong, ulong)"/>).</summary>
        public ulong Stream { get; }

        /// <summary>Index of the next value to be drawn.</summary>
        public ulong Counter { get; private set; }

        /// <summary>Creates a generator positioned at <paramref name="counter"/>.</summary>
        public Rng(ulong seed, ulong stream, ulong counter = 0)
        {
            Seed = seed;
            Stream = stream;
            Counter = counter;
            _key = DeriveKey(seed, stream);
        }

        /// <summary>
        /// Generator for a stream composed from several keys (e.g. subsystem, entity, day, salt).
        /// Composition is order-sensitive and collision-resistant (hash chaining).
        /// </summary>
        public static Rng For(ulong seed, ulong stream, ulong a, ulong b = 0, ulong c = 0)
            => new Rng(seed, Combine(Combine(Combine(stream, a), b), c));

        /// <summary>Pure function: the <paramref name="counter"/>-th 64-bit value of (seed, stream).</summary>
        public static ulong At(ulong seed, ulong stream, ulong counter) => Output(DeriveKey(seed, stream), counter);

        /// <summary>Mixes two 64-bit keys into one stream id (order-sensitive).</summary>
        public static ulong Combine(ulong stream, ulong value) => Mix(unchecked(Mix(stream ^ StreamSalt) + value + Gamma));

        /// <summary>The SplitMix64 finaliser (bijective 64-bit mixer).</summary>
        public static ulong Mix(ulong z)
        {
            unchecked
            {
                z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
                return z ^ (z >> 31);
            }
        }

        private static ulong DeriveKey(ulong seed, ulong stream)
            => unchecked(Mix(Mix(seed + Gamma) ^ Mix(stream ^ StreamSalt)));

        private static ulong Output(ulong key, ulong counter) => Mix(unchecked(key + ((counter + 1) * Gamma)));

        /// <summary>Next uniformly distributed 64-bit value; advances the counter by one.</summary>
        public ulong NextU64()
        {
            ulong value = Output(_key, Counter);
            Counter = unchecked(Counter + 1);
            return value;
        }

        /// <summary>Next uniformly distributed 32-bit value (high half of <see cref="NextU64"/>).</summary>
        public uint NextU32() => (uint)(NextU64() >> 32);

        /// <summary>
        /// Uniform integer in [0, <paramref name="maxExclusive"/>) without modulo bias
        /// (Lemire's multiply-shift with rejection). Usually consumes one value, rarely more.
        /// </summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be positive");
            }

            return (int)NextBelow((uint)maxExclusive);
        }

        /// <summary>Uniform integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be greater than minInclusive");
            }

            uint range = unchecked((uint)(maxExclusive - minInclusive));
            return unchecked(minInclusive + (int)NextBelow(range));
        }

        /// <summary>Uniform fixed-point value in [0, 1) with 32 random fraction bits.</summary>
        public Fx NextFx01() => Fx.FromRaw((long)(NextU64() >> 32));

        /// <summary>Uniform fixed-point value in [<paramref name="min"/>, <paramref name="max"/>).</summary>
        public Fx NextFx(Fx min, Fx max)
        {
            if (max <= min)
            {
                throw new ArgumentOutOfRangeException(nameof(max), "max must be greater than min");
            }

            return min + ((max - min) * NextFx01());
        }

        /// <summary>
        /// True with probability <paramref name="probability"/> (clamped to [0, 1]); always consumes
        /// exactly one value so that call sequences stay aligned regardless of the probability.
        /// </summary>
        public bool Chance(Fx probability)
        {
            Fx roll = NextFx01();
            return roll < probability;
        }

        /// <summary>True with probability <paramref name="percent"/> / 100. Consumes exactly one value.</summary>
        public bool ChancePercent(int percent) => Chance(Fx.FromRatio(percent, 100));

        private uint NextBelow(uint range)
        {
            ulong m = (ulong)NextU32() * range;
            uint low = (uint)m;
            if (low < range)
            {
                uint threshold = unchecked(0u - range) % range;
                while (low < threshold)
                {
                    m = (ulong)NextU32() * range;
                    low = (uint)m;
                }
            }

            return (uint)(m >> 32);
        }
    }
}
