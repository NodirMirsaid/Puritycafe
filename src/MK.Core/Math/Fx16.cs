using System;
using System.Numerics;

namespace MK.Core
{
    /// <summary>
    /// Signed Q16.16 fixed-point number backed by an <see cref="int"/> (ADR-04). Called <c>Fx32</c> in
    /// 07 §4.2/§5.2 (by storage size) and <c>Fx16</c> in 08 SIM-02 (by fraction bits); this code uses
    /// <c>Fx16</c>. Intended for compact bulk fields: health, stat blocks, scheme progress, war score.
    /// Range: [-32768, 32768 - 2^-16], resolution 2^-16 (≈ 1.53e-5).
    /// </summary>
    /// <remarks>
    /// Rounding and overflow rules are identical to <see cref="Fx"/>: nearest, ties away from zero;
    /// overflow throws in <c>DEBUG</c>/<c>MK_CHECKED</c> builds and wraps otherwise.
    /// Conversion to <see cref="Fx"/> is exact; conversion from <see cref="Fx"/> rounds.
    /// </remarks>
    [Serializable]
    public readonly struct Fx16 : IEquatable<Fx16>, IComparable<Fx16>, IComparable
    {
        /// <summary>Number of fraction bits.</summary>
        public const int FractionBits = 16;

        /// <summary>Raw value of 1.0.</summary>
        public const int OneRaw = 1 << FractionBits;

        /// <summary>Number of decimal places used by <see cref="ToString()"/>; enough for an exact round trip.</summary>
        public const int RoundTripDecimals = 5;

        /// <summary>Underlying raw value: the number multiplied by 2^16.</summary>
        public readonly int Raw;

        private Fx16(int raw)
        {
            Raw = raw;
        }

        /// <summary>0.</summary>
        public static readonly Fx16 Zero = new Fx16(0);

        /// <summary>1.</summary>
        public static readonly Fx16 One = new Fx16(OneRaw);

        /// <summary>0.5.</summary>
        public static readonly Fx16 Half = new Fx16(OneRaw / 2);

        /// <summary>Smallest positive value, 2^-16.</summary>
        public static readonly Fx16 Epsilon = new Fx16(1);

        /// <summary>Largest value.</summary>
        public static readonly Fx16 MaxValue = new Fx16(int.MaxValue);

        /// <summary>Smallest value, -32768.</summary>
        public static readonly Fx16 MinValue = new Fx16(int.MinValue);

        /// <summary>Creates a value from its raw Q16.16 representation.</summary>
        public static Fx16 FromRaw(int raw) => new Fx16(raw);

        /// <summary>Conversion from an integer in [-32768, 32767]; overflow-checked in checked builds.</summary>
        public static Fx16 FromInt(int value) => new Fx16(Narrow((long)value << FractionBits, "FromInt"));

        /// <summary>numerator / denominator, rounded to nearest, ties away from zero.</summary>
        public static Fx16 FromRatio(int numerator, int denominator) => new Fx16(DivRaw(numerator, denominator));

        /// <summary>Rounded conversion from <see cref="Fx"/>.</summary>
        public static Fx16 FromFx(Fx value)
        {
            const int shift = Fx.FractionBits - FractionBits;
            ulong mag = FixedMath.Magnitude(value.Raw);
            ulong rounded = (mag + (1UL << (shift - 1))) >> shift;
            bool fits = FixedMath.TryApplySign(rounded, value.Raw < 0, out long wide);
            return new Fx16(Narrow(wide, "FromFx", fits));
        }

        /// <summary>Exact widening conversion to <see cref="Fx"/>.</summary>
        public Fx ToFx() => Fx.FromRaw((long)Raw << (Fx.FractionBits - FractionBits));

        /// <summary>Exact widening conversion to <see cref="Fx"/>.</summary>
        public static implicit operator Fx(Fx16 value) => value.ToFx();

#pragma warning disable CS1591 // operators are self-explanatory
        public static Fx16 operator +(Fx16 a, Fx16 b) => new Fx16(Narrow((long)a.Raw + b.Raw, "+"));
        public static Fx16 operator -(Fx16 a, Fx16 b) => new Fx16(Narrow((long)a.Raw - b.Raw, "-"));
        public static Fx16 operator -(Fx16 a) => new Fx16(Narrow(-(long)a.Raw, "negate"));
        public static Fx16 operator +(Fx16 a) => a;
        public static Fx16 operator *(Fx16 a, Fx16 b) => new Fx16(MulRaw(a.Raw, b.Raw));
        public static Fx16 operator *(Fx16 a, int b) => new Fx16(Narrow((long)a.Raw * b, "*"));
        public static Fx16 operator /(Fx16 a, Fx16 b) => new Fx16(DivRaw(a.Raw, b.Raw));

        public static bool operator ==(Fx16 a, Fx16 b) => a.Raw == b.Raw;
        public static bool operator !=(Fx16 a, Fx16 b) => a.Raw != b.Raw;
        public static bool operator <(Fx16 a, Fx16 b) => a.Raw < b.Raw;
        public static bool operator >(Fx16 a, Fx16 b) => a.Raw > b.Raw;
        public static bool operator <=(Fx16 a, Fx16 b) => a.Raw <= b.Raw;
        public static bool operator >=(Fx16 a, Fx16 b) => a.Raw >= b.Raw;
#pragma warning restore CS1591

        /// <summary>Division by an integer, rounded to nearest with ties away from zero.</summary>
        public static Fx16 operator /(Fx16 a, int b)
        {
            if (b == 0)
            {
                throw new DivideByZeroException("Fx16 division by zero");
            }

            long n = Math.Abs((long)a.Raw);
            long d = Math.Abs((long)b);
            long q = n / d;
            long r = n % d;
            if (r >= d - r)
            {
                q++;
            }

            return new Fx16(Narrow(((a.Raw < 0) ^ (b < 0)) ? -q : q, "/"));
        }

        /// <inheritdoc cref="IComparable{T}.CompareTo"/>
        public int CompareTo(Fx16 other) => Raw.CompareTo(other.Raw);

        /// <inheritdoc/>
        public int CompareTo(object? obj)
        {
            if (obj is null)
            {
                return 1;
            }

            if (obj is Fx16 other)
            {
                return CompareTo(other);
            }

            throw new ArgumentException("Object must be of type Fx16", nameof(obj));
        }

        /// <inheritdoc/>
        public bool Equals(Fx16 other) => Raw == other.Raw;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is Fx16 other && Equals(other);

        /// <summary>Deterministic hash code (the raw value).</summary>
        public override int GetHashCode() => Raw;

        /// <summary>Smaller of two values.</summary>
        public static Fx16 Min(Fx16 a, Fx16 b) => a.Raw <= b.Raw ? a : b;

        /// <summary>Larger of two values.</summary>
        public static Fx16 Max(Fx16 a, Fx16 b) => a.Raw >= b.Raw ? a : b;

        /// <summary>Clamps value to [min, max].</summary>
        public static Fx16 Clamp(Fx16 value, Fx16 min, Fx16 max)
        {
            if (min.Raw > max.Raw)
            {
                throw new ArgumentException("Fx16.Clamp: min > max");
            }

            if (value.Raw < min.Raw)
            {
                return min;
            }

            return value.Raw > max.Raw ? max : value;
        }

        /// <summary>Absolute value (<c>Abs(MinValue)</c> overflows).</summary>
        public static Fx16 Abs(Fx16 a) => a.Raw < 0 ? -a : a;

        /// <summary>-1, 0 or 1.</summary>
        public static int Sign(Fx16 a) => a.Raw < 0 ? -1 : (a.Raw > 0 ? 1 : 0);

        /// <summary>Integer power by repeated squaring; same algorithm and rounding as <see cref="Fx.Pow"/>.</summary>
        public static Fx16 Pow(Fx16 x, int exponent)
        {
            if (exponent < 0)
            {
                Fx16 positive = exponent == int.MinValue ? Pow(x, int.MaxValue) * x : Pow(x, -exponent);
                return One / positive;
            }

            Fx16 result = One;
            Fx16 power = x;
            int e = exponent;
            while (e != 0)
            {
                if ((e & 1) != 0)
                {
                    result *= power;
                }

                e >>= 1;
                if (e != 0)
                {
                    power *= power;
                }
            }

            return result;
        }

        /// <summary>Largest integer ≤ value.</summary>
        public int FloorToInt() => Raw >> FractionBits;

        /// <summary>Nearest integer, ties away from zero.</summary>
        public int RoundToInt()
        {
            long mag = Math.Abs((long)Raw);
            long rounded = (mag + (OneRaw / 2)) >> FractionBits;
            return (int)(Raw < 0 ? -rounded : rounded);
        }

        /// <summary>Parses a decimal string; same grammar and rounding as <see cref="Fx.Parse"/>.</summary>
        public static Fx16 Parse(string text)
        {
            if (!FixedMath.TryParseRaw(text, FractionBits, out BigInteger raw, out string? error))
            {
                throw new FormatException("Fx16.Parse: '" + text + "': " + error);
            }

            if (raw < int.MinValue || raw > int.MaxValue)
            {
                throw new OverflowException("Fx16.Parse: '" + text + "' is out of range");
            }

            return new Fx16((int)raw);
        }

        /// <summary>Non-throwing variant of <see cref="Parse"/>.</summary>
        public static bool TryParse(string? text, out Fx16 value)
        {
            value = Zero;
            if (!FixedMath.TryParseRaw(text, FractionBits, out BigInteger raw, out _) || raw < int.MinValue || raw > int.MaxValue)
            {
                return false;
            }

            value = new Fx16((int)raw);
            return true;
        }

        /// <summary>Decimal representation with up to 5 fraction digits (exact round trip).</summary>
        public override string ToString() => FixedMath.FormatRaw(Raw, FractionBits, RoundTripDecimals);

        /// <summary>Decimal representation rounded to at most <paramref name="decimals"/> digits.</summary>
        public string ToString(int decimals) => FixedMath.FormatRaw(Raw, FractionBits, decimals);

        internal static int MulRaw(int a, int b)
        {
            long product = (long)a * b;
            long mag = product < 0 ? -product : product; // |product| <= 2^62, no overflow
            long rounded = (mag + (1L << (FractionBits - 1))) >> FractionBits;
            return Narrow(product < 0 ? -rounded : rounded, "*");
        }

        internal static int DivRaw(int a, int b)
        {
            if (b == 0)
            {
                throw new DivideByZeroException("Fx16 division by zero");
            }

            long n = Math.Abs((long)a) << FractionBits;
            long d = Math.Abs((long)b);
            long q = n / d;
            long r = n % d;
            if (r >= d - r)
            {
                q++;
            }

            return Narrow(((a < 0) ^ (b < 0)) ? -q : q, "/");
        }

        private static int Narrow(long value, string op, bool fits = true)
        {
#if DEBUG || MK_CHECKED
            if (!fits || value < int.MinValue || value > int.MaxValue)
            {
                throw new OverflowException("Fx16 overflow in " + op);
            }
#endif
            return unchecked((int)value);
        }
    }
}
