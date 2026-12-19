using System;
using System.Numerics;
using System.Text;

namespace MK.Core
{
    /// <summary>
    /// Integer helpers shared by <see cref="Fx"/> and <see cref="Fx16"/>.
    /// Everything here is pure integer arithmetic and therefore bit-exact on every platform.
    /// </summary>
    internal static class FixedMath
    {
        /// <summary>Full 64x64 -> 128 bit unsigned multiplication (portable, no intrinsics).</summary>
        public static void Mul64(ulong a, ulong b, out ulong hi, out ulong lo)
        {
            ulong aLo = (uint)a;
            ulong aHi = a >> 32;
            ulong bLo = (uint)b;
            ulong bHi = b >> 32;

            ulong ll = aLo * bLo;
            ulong lh = aLo * bHi;
            ulong hl = aHi * bLo;
            ulong hh = aHi * bHi;

            ulong mid = (ll >> 32) + (uint)lh + (uint)hl;
            lo = (mid << 32) | (uint)ll;
            hi = hh + (lh >> 32) + (hl >> 32) + (mid >> 32);
        }

        /// <summary>Magnitude of a signed value as unsigned; correct for <see cref="long.MinValue"/>.</summary>
        public static ulong Magnitude(long v) => v < 0 ? (ulong)(-(v + 1)) + 1UL : (ulong)v;

        /// <summary>
        /// Applies a sign to an unsigned magnitude. Returns false when the result does not fit in a long.
        /// On failure <paramref name="result"/> holds the truncated (wrapped) value.
        /// </summary>
        public static bool TryApplySign(ulong magnitude, bool negative, out long result)
        {
            if (negative)
            {
                result = unchecked((long)(0UL - magnitude));
                return magnitude <= 0x8000_0000_0000_0000UL;
            }

            result = unchecked((long)magnitude);
            return magnitude <= long.MaxValue;
        }

        /// <summary>
        /// Rounds a BigInteger quotient n / d to the nearest integer, ties away from zero.
        /// </summary>
        public static BigInteger DivRoundHalfAway(BigInteger n, BigInteger d)
        {
            if (d.IsZero)
            {
                throw new DivideByZeroException();
            }

            bool negative = (n.Sign < 0) ^ (d.Sign < 0);
            BigInteger an = BigInteger.Abs(n);
            BigInteger ad = BigInteger.Abs(d);
            BigInteger q = BigInteger.DivRem(an, ad, out BigInteger r);
            if (r * 2 >= ad)
            {
                q += 1;
            }

            return negative ? -q : q;
        }

        /// <summary>
        /// Parses a plain decimal string ("-12.345", "0.5", "7") into a raw fixed-point value with
        /// <paramref name="fractionBits"/> fraction bits. The decimal value is converted exactly and then
        /// rounded to the nearest representable value, ties away from zero.
        /// Accepted grammar: <c>[+-]? digits ('.' digits?)? | [+-]? '.' digits</c>. No exponent, no
        /// whitespace, no thousands separators, invariant culture ('.' as decimal separator).
        /// </summary>
        public static bool TryParseRaw(string? text, int fractionBits, out BigInteger raw, out string? error)
        {
            raw = BigInteger.Zero;
            error = null;
            if (text == null || text.Length == 0)
            {
                error = "empty string";
                return false;
            }

            int i = 0;
            bool negative = false;
            if (text[0] == '+' || text[0] == '-')
            {
                negative = text[0] == '-';
                i = 1;
            }

            BigInteger digits = BigInteger.Zero;
            int digitCount = 0;
            int fractionDigits = 0;
            bool seenPoint = false;
            for (; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9')
                {
                    digits = digits * 10 + (c - '0');
                    digitCount++;
                    if (seenPoint)
                    {
                        fractionDigits++;
                    }
                }
                else if (c == '.' && !seenPoint)
                {
                    seenPoint = true;
                }
                else
                {
                    error = "unexpected character '" + c + "' at position " + i;
                    return false;
                }
            }

            if (digitCount == 0)
            {
                error = "no digits";
                return false;
            }

            BigInteger numerator = digits << fractionBits;
            BigInteger denominator = BigInteger.Pow(10, fractionDigits);
            BigInteger value = DivRoundHalfAway(numerator, denominator);
            raw = negative ? -value : value;
            return true;
        }

        /// <summary>
        /// Formats a raw fixed-point value as a decimal string with at most <paramref name="decimals"/>
        /// fraction digits (rounded half away from zero, trailing zeros trimmed, invariant culture).
        /// </summary>
        public static string FormatRaw(long raw, int fractionBits, int decimals)
        {
            if (decimals < 0 || decimals > 40)
            {
                throw new ArgumentOutOfRangeException(nameof(decimals));
            }

            BigInteger scale = BigInteger.Pow(10, decimals);
            BigInteger scaled = DivRoundHalfAway(new BigInteger(raw) * scale, BigInteger.One << fractionBits);
            if (scaled.IsZero)
            {
                return "0";
            }

            bool negative = scaled.Sign < 0;
            BigInteger abs = BigInteger.Abs(scaled);
            BigInteger intPart = BigInteger.DivRem(abs, scale, out BigInteger fracPart);

            var sb = new StringBuilder();
            if (negative)
            {
                sb.Append('-');
            }

            sb.Append(intPart.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (decimals > 0 && !fracPart.IsZero)
            {
                string frac = fracPart.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(decimals, '0');
                sb.Append('.');
                sb.Append(frac.TrimEnd('0'));
            }

            return sb.ToString();
        }
    }
}
