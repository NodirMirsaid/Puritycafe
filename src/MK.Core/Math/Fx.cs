using System;
using System.Globalization;
using System.Numerics;

namespace MK.Core
{
    /// <summary>
    /// Signed Q32.32 fixed-point number backed by a <see cref="long"/> (ADR-04, 07 §4.2).
    /// Used for money, prestige, piety, percentages and every other simulation quantity that needs
    /// fractions. Range: [-2^31, 2^31 - 2^-32], resolution 2^-32 (≈ 2.33e-10).
    /// </summary>
    /// <remarks>
    /// <para><b>Rounding rule.</b> Every operation whose exact result is not representable
    /// (<c>*</c>, <c>/</c>, <see cref="FromRatio"/>, <see cref="Parse"/>, conversions from
    /// <see cref="Fx16"/> are exact) is rounded to the <b>nearest</b> representable value;
    /// exact ties (half an ulp) are rounded <b>away from zero</b>. The rule is symmetric:
    /// <c>(-a) * b == -(a * b)</c> and <c>(-a) / b == -(a / b)</c> for all non-overflowing inputs.
    /// Addition, subtraction, negation and multiplication/division by an integer divisor of 1 are exact.</para>
    /// <para><b>Overflow.</b> In builds with <c>DEBUG</c> or <c>MK_CHECKED</c> defined, any result
    /// outside the range throws <see cref="OverflowException"/>. In other builds the result is the
    /// two's-complement wrap of the 64-bit raw value (deterministic, but meaningless). Division by
    /// zero always throws <see cref="DivideByZeroException"/>.</para>
    /// <para>The type contains no floating point; <see cref="GetHashCode"/> depends only on the raw value.</para>
    /// </remarks>
    [Serializable]
    public readonly struct Fx : IEquatable<Fx>, IComparable<Fx>, IComparable
    {
        /// <summary>Number of fraction bits.</summary>
        public const int FractionBits = 32;

        /// <summary>Raw value of 1.0.</summary>
        public const long OneRaw = 1L << FractionBits;

        /// <summary>Number of decimal places used by <see cref="ToString()"/>; enough for an exact round trip.</summary>
        public const int RoundTripDecimals = 10;

        /// <summary>Underlying raw value: the number multiplied by 2^32.</summary>
        public readonly long Raw;

        private Fx(long raw)
        {
            Raw = raw;
        }

        /// <summary>0.</summary>
        public static readonly Fx Zero = new Fx(0);

        /// <summary>1.</summary>
        public static readonly Fx One = new Fx(OneRaw);

        /// <summary>-1.</summary>
        public static readonly Fx MinusOne = new Fx(-OneRaw);

        /// <summary>0.5.</summary>
        public static readonly Fx Half = new Fx(OneRaw / 2);

        /// <summary>100 (handy for percentages).</summary>
        public static readonly Fx Hundred = new Fx(100L * OneRaw);

        /// <summary>Smallest positive value, 2^-32.</summary>
        public static readonly Fx Epsilon = new Fx(1);

        /// <summary>Largest value, 2^31 - 2^-32.</summary>
        public static readonly Fx MaxValue = new Fx(long.MaxValue);

        /// <summary>Smallest value, -2^31.</summary>
        public static readonly Fx MinValue = new Fx(long.MinValue);

        /// <summary>Creates a value from its raw Q32.32 representation.</summary>
        public static Fx FromRaw(long raw) => new Fx(raw);

        /// <summary>Exact conversion from an integer.</summary>
        public static Fx FromInt(int value) => new Fx((long)value << FractionBits);

        /// <summary>Conversion from a 64-bit integer; overflow-checked in checked builds.</summary>
        public static Fx FromInt(long value)
        {
#if DEBUG || MK_CHECKED
            if (value < int.MinValue || value > int.MaxValue)
            {
                throw new OverflowException("Fx.FromInt: " + value.ToString(CultureInfo.InvariantCulture) + " is out of range");
            }
#endif
            return new Fx(unchecked(value << FractionBits));
        }

        /// <summary>
        /// <paramref name="numerator"/> / <paramref name="denominator"/> rounded to nearest, ties away
        /// from zero (e.g. <c>FromRatio(1, 3)</c>, <c>FromRatio(15, 100)</c> for 15 %).
        /// </summary>
        public static Fx FromRatio(long numerator, long denominator) => new Fx(DivRaw(numerator, denominator));

        /// <summary>Implicit, exact conversion from <see cref="int"/>.</summary>
        public static implicit operator Fx(int value) => FromInt(value);

        // ----------------------------------------------------------------- arithmetic

        /// <summary>Exact addition.</summary>
        public static Fx operator +(Fx a, Fx b)
        {
#if DEBUG || MK_CHECKED
            return new Fx(checked(a.Raw + b.Raw));
#else
            return new Fx(unchecked(a.Raw + b.Raw));
#endif
        }

        /// <summary>Exact subtraction.</summary>
        public static Fx operator -(Fx a, Fx b)
        {
#if DEBUG || MK_CHECKED
            return new Fx(checked(a.Raw - b.Raw));
#else
            return new Fx(unchecked(a.Raw - b.Raw));
#endif
        }

        /// <summary>Exact negation (<c>-MinValue</c> overflows).</summary>
        public static Fx operator -(Fx a)
        {
#if DEBUG || MK_CHECKED
            return new Fx(checked(-a.Raw));
#else
            return new Fx(unchecked(-a.Raw));
#endif
        }

        /// <summary>Identity.</summary>
        public static Fx operator +(Fx a) => a;

        /// <summary>Multiplication, rounded to nearest with ties away from zero.</summary>
        public static Fx operator *(Fx a, Fx b) => new Fx(MulRaw(a.Raw, b.Raw));

        /// <summary>Exact multiplication by an integer.</summary>
        public static Fx operator *(Fx a, int b)
        {
#if DEBUG || MK_CHECKED
            return new Fx(checked(a.Raw * b));
#else
            return new Fx(unchecked(a.Raw * b));
#endif
        }

        /// <summary>Exact multiplication by an integer.</summary>
        public static Fx operator *(int a, Fx b) => b * a;

        /// <summary>Division, rounded to nearest with ties away from zero. Throws on division by zero.</summary>
        public static Fx operator /(Fx a, Fx b) => new Fx(DivRaw(a.Raw, b.Raw));

        /// <summary>Division by an integer, rounded to nearest with ties away from zero.</summary>
        public static Fx operator /(Fx a, int b) => new Fx(DivIntRaw(a.Raw, b));

        /// <summary>
        /// Remainder with the sign of the dividend (like C# <c>%</c> on integers); exact.
        /// </summary>
        public static Fx operator %(Fx a, Fx b)
        {
            if (b.Raw == 0)
            {
                throw new DivideByZeroException();
            }

            if (b.Raw == -1)
            {
                return Zero;
            }

            return new Fx(a.Raw % b.Raw);
        }

        // ----------------------------------------------------------------- comparison

        /// <inheritdoc cref="IComparable{T}.CompareTo"/>
        public int CompareTo(Fx other) => Raw.CompareTo(other.Raw);

        /// <inheritdoc/>
        public int CompareTo(object? obj)
        {
            if (obj is null)
            {
                return 1;
            }

            if (obj is Fx other)
            {
                return CompareTo(other);
            }

            throw new ArgumentException("Object must be of type Fx", nameof(obj));
        }

        /// <inheritdoc/>
        public bool Equals(Fx other) => Raw == other.Raw;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is Fx other && Equals(other);

        /// <summary>Deterministic hash code derived from the raw value only.</summary>
        public override int GetHashCode() => unchecked((int)Raw ^ (int)(Raw >> 32));

#pragma warning disable CS1591 // operators are self-explanatory
        public static bool operator ==(Fx a, Fx b) => a.Raw == b.Raw;
        public static bool operator !=(Fx a, Fx b) => a.Raw != b.Raw;
        public static bool operator <(Fx a, Fx b) => a.Raw < b.Raw;
        public static bool operator >(Fx a, Fx b) => a.Raw > b.Raw;
        public static bool operator <=(Fx a, Fx b) => a.Raw <= b.Raw;
        public static bool operator >=(Fx a, Fx b) => a.Raw >= b.Raw;
#pragma warning restore CS1591

        // ----------------------------------------------------------------- helpers

        /// <summary>Smaller of two values.</summary>
        public static Fx Min(Fx a, Fx b) => a.Raw <= b.Raw ? a : b;

        /// <summary>Larger of two values.</summary>
        public static Fx Max(Fx a, Fx b) => a.Raw >= b.Raw ? a : b;

        /// <summary>Clamps <paramref name="value"/> to [<paramref name="min"/>, <paramref name="max"/>].</summary>
        /// <exception cref="ArgumentException">When <paramref name="min"/> &gt; <paramref name="max"/>.</exception>
        public static Fx Clamp(Fx value, Fx min, Fx max)
        {
            if (min.Raw > max.Raw)
            {
                throw new ArgumentException("Fx.Clamp: min > max");
            }

            if (value.Raw < min.Raw)
            {
                return min;
            }

            return value.Raw > max.Raw ? max : value;
        }

        /// <summary>Absolute value (<c>Abs(MinValue)</c> overflows).</summary>
        public static Fx Abs(Fx a) => a.Raw < 0 ? -a : a;

        /// <summary>-1, 0 or 1.</summary>
        public static int Sign(Fx a) => a.Raw < 0 ? -1 : (a.Raw > 0 ? 1 : 0);

        /// <summary>
        /// Integer power by repeated squaring (exponent bits from least significant). Every
        /// intermediate multiplication is rounded with the standard rule, so the result can differ
        /// from the mathematically exact power by a few ulps. Negative exponents return
        /// <c>1 / x^|n|</c>. <c>Pow(x, 0) == 1</c> for every x, including 0.
        /// </summary>
        public static Fx Pow(Fx x, int exponent)
        {
            if (exponent < 0)
            {
                // -(int.MinValue) overflows; split one factor off first.
                Fx positive = exponent == int.MinValue ? Pow(x, int.MaxValue) * x : Pow(x, -exponent);
                return One / positive;
            }

            Fx result = One;
            Fx power = x;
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

        /// <summary>Largest integer ≤ value. Always representable: the result lies in [-2^31, 2^31 - 1].</summary>
        public int FloorToInt() => ToInt32(Raw >> FractionBits);

        /// <summary>
        /// Smallest integer ≥ value. Values above <c>2^31 - 1</c> (i.e. in (2^31 - 1, 2^31)) have no
        /// <see cref="int"/> result: checked builds (<c>DEBUG</c>/<c>MK_CHECKED</c>) throw
        /// <see cref="OverflowException"/>, other builds wrap deterministically to <see cref="int.MinValue"/>.
        /// </summary>
        public int CeilToInt() => ToInt32((Raw >> FractionBits) + ((Raw & (OneRaw - 1)) != 0 ? 1 : 0));

        /// <summary>Integer part, truncated toward zero. Always representable.</summary>
        public int TruncateToInt() => ToInt32(Raw >= 0 ? (long)(Raw >> FractionBits) : -(long)(FixedMath.Magnitude(Raw) >> FractionBits));

        /// <summary>
        /// Nearest integer, ties away from zero. Values ≥ <c>2^31 - 0.5</c> round to <c>2^31</c>, which has
        /// no <see cref="int"/> result: checked builds (<c>DEBUG</c>/<c>MK_CHECKED</c>) throw
        /// <see cref="OverflowException"/>, other builds wrap deterministically to <see cref="int.MinValue"/>.
        /// </summary>
        public int RoundToInt()
        {
            ulong mag = FixedMath.Magnitude(Raw);
            long rounded = (long)((mag + (ulong)(OneRaw / 2)) >> FractionBits);
            return ToInt32(Raw < 0 ? -rounded : rounded);
        }

        /// <summary>Narrowing used by the integer conversions: checked under DEBUG/MK_CHECKED, wrapping otherwise.</summary>
        private static int ToInt32(long value)
        {
#if DEBUG || MK_CHECKED
            if (value < int.MinValue || value > int.MaxValue)
            {
                throw new OverflowException("Fx: integer result " + value.ToString(CultureInfo.InvariantCulture) + " does not fit in Int32");
            }
#endif
            return unchecked((int)value);
        }

        /// <summary>Largest whole value ≤ this value, as <see cref="Fx"/>.</summary>
        public Fx Floor() => new Fx(Raw & ~(OneRaw - 1));

        /// <summary>Fractional part in [0, 1): <c>x - Floor(x)</c>.</summary>
        public Fx Frac() => new Fx(Raw & (OneRaw - 1));

        /// <summary>Exact conversion to the narrower <see cref="Fx16"/>, rounded to nearest (ties away from zero).</summary>
        public Fx16 ToFx16() => Fx16.FromFx(this);

        // ----------------------------------------------------------------- parsing / formatting

        /// <summary>
        /// Parses a decimal string such as <c>"12.5"</c>, <c>"-0.0001"</c>, <c>"7"</c> (invariant culture,
        /// no exponent, no whitespace). The exact decimal value is rounded to the nearest representable
        /// value, ties away from zero. Intended for data files: never parse via <c>double</c>.
        /// </summary>
        /// <exception cref="FormatException">Malformed input.</exception>
        /// <exception cref="OverflowException">Value out of range.</exception>
        public static Fx Parse(string text)
        {
            if (!FixedMath.TryParseRaw(text, FractionBits, out BigInteger raw, out string? error))
            {
                throw new FormatException("Fx.Parse: '" + text + "': " + error);
            }

            if (raw < long.MinValue || raw > long.MaxValue)
            {
                throw new OverflowException("Fx.Parse: '" + text + "' is out of range");
            }

            return new Fx((long)raw);
        }

        /// <summary>Non-throwing variant of <see cref="Parse"/>.</summary>
        public static bool TryParse(string? text, out Fx value)
        {
            value = Zero;
            if (!FixedMath.TryParseRaw(text, FractionBits, out BigInteger raw, out _))
            {
                return false;
            }

            if (raw < long.MinValue || raw > long.MaxValue)
            {
                return false;
            }

            value = new Fx((long)raw);
            return true;
        }

        /// <summary>
        /// Decimal representation with up to 10 fraction digits (trailing zeros trimmed, invariant culture).
        /// 10 digits are enough for <c>Parse(x.ToString()) == x</c> for every value.
        /// </summary>
        public override string ToString() => FixedMath.FormatRaw(Raw, FractionBits, RoundTripDecimals);

        /// <summary>Decimal representation rounded (ties away from zero) to at most <paramref name="decimals"/> digits.</summary>
        public string ToString(int decimals) => FixedMath.FormatRaw(Raw, FractionBits, decimals);

        // ----------------------------------------------------------------- raw kernels

        /// <summary>Raw Q32.32 multiplication with the documented rounding rule.</summary>
        internal static long MulRaw(long a, long b)
        {
            bool negative = (a < 0) ^ (b < 0);
            FixedMath.Mul64(FixedMath.Magnitude(a), FixedMath.Magnitude(b), out ulong hi, out ulong lo);

            // Add half an ulp (2^31) before dropping the 32 low bits: round half away from zero on magnitudes.
            ulong lo2 = unchecked(lo + 0x8000_0000UL);
            if (lo2 < lo)
            {
                hi++;
            }

            bool fits = (hi >> 32) == 0;
            ulong magnitude = (hi << 32) | (lo2 >> 32);
            fits &= FixedMath.TryApplySign(magnitude, negative, out long result);
#if DEBUG || MK_CHECKED
            if (!fits)
            {
                throw new OverflowException("Fx multiplication overflow");
            }
#endif
            return result;
        }

        /// <summary>
        /// Raw Q32.32 division: round(a * 2^32 / b) with ties away from zero.
        /// Also used by <see cref="FromRatio"/> (a and b as plain integers give the same formula).
        /// </summary>
        internal static long DivRaw(long a, long b)
        {
            if (b == 0)
            {
                throw new DivideByZeroException("Fx division by zero");
            }

            bool negative = (a < 0) ^ (b < 0);
            ulong n = FixedMath.Magnitude(a);
            ulong d = FixedMath.Magnitude(b);

            ulong qHi = n / d;
            ulong r = n % d;
            bool fits = (qHi >> 32) == 0;

            // Long division for the 32 fraction bits of the quotient: (r * 2^32) / d.
            ulong qLo;
            if ((r >> 32) == 0)
            {
                ulong shifted = r << 32;
                qLo = shifted / d;
                r = shifted % d;
            }
            else
            {
                qLo = 0;
                for (int i = 0; i < 32; i++)
                {
                    bool carry = (r >> 63) != 0;
                    r <<= 1;
                    qLo <<= 1;
                    if (carry || r >= d)
                    {
                        r = unchecked(r - d);
                        qLo |= 1;
                    }
                }
            }

            ulong magnitude = (qHi << 32) | qLo;

            // Round to nearest, ties away from zero: remainder >= d / 2  <=>  r >= d - r.
            if (r >= d - r)
            {
                if (magnitude == ulong.MaxValue)
                {
                    fits = false;
                }

                magnitude = unchecked(magnitude + 1);
            }

            fits &= FixedMath.TryApplySign(magnitude, negative, out long result);
#if DEBUG || MK_CHECKED
            if (!fits)
            {
                throw new OverflowException("Fx division overflow");
            }
#endif
            return result;
        }

        private static long DivIntRaw(long a, int b)
        {
            if (b == 0)
            {
                throw new DivideByZeroException("Fx division by zero");
            }

            bool negative = (a < 0) ^ (b < 0);
            ulong n = FixedMath.Magnitude(a);
            ulong d = FixedMath.Magnitude(b);
            ulong q = n / d;
            ulong r = n % d;
            if (r >= d - r)
            {
                q++;
            }

            bool fits = FixedMath.TryApplySign(q, negative, out long result);
#if DEBUG || MK_CHECKED
            if (!fits)
            {
                throw new OverflowException("Fx division overflow");
            }
#endif
            return result;
        }
    }
}
