using System;
using System.Globalization;
using MK.Core;

namespace MK.Content.Dates
{
    /// <summary>
    /// Parser for the EDTF subset used by the historical data (12 §1.4.1, §2.0), plus a few
    /// spellings common in research notes.
    /// </summary>
    /// <remarks>
    /// Accepted forms (years 1..9999, Julian calendar, years may have 1-4 digits and are normalised to 4):
    /// <list type="table">
    /// <item><term><c>0849</c>, <c>849</c></term><description>year</description></item>
    /// <item><term><c>0871-04</c></term><description>month</description></item>
    /// <item><term><c>0899-10-26</c>, <c>867-03-21</c></term><description>day</description></item>
    /// <item><term><c>0847~</c>, <c>c.847</c>, <c>c. 847</c>, <c>ca. 847</c>, <c>circa 847</c></term><description>approximate year</description></item>
    /// <item><term><c>0849?</c></term><description>uncertain year</description></item>
    /// <item><term><c>0849%</c></term><description>approximate and uncertain year</description></item>
    /// <item><term><c>[0845..0848]</c></term><description>closed range (points may have month/day)</description></item>
    /// <item><term><c>866/867</c>, <c>0870/0871</c></term><description>one of the variants (12 §2.0); treated as a closed range</description></item>
    /// <item><term><c>[0866,0867]</c></term><description>EDTF "one of" set; treated as the range min..max</description></item>
    /// <item><term><c>08XX</c>, <c>086X</c></term><description>unspecified digits; range 0800..0899</description></item>
    /// <item><term><c>[..0871]</c>, <c>../0871</c></term><description>not later than</description></item>
    /// <item><term><c>[0871..]</c>, <c>0871/..</c></term><description>not earlier than</description></item>
    /// <item><term><c>XXXX</c></term><description>unknown</description></item>
    /// </list>
    /// Qualifiers are supported at year precision only; BCE dates and seasons are not supported.
    /// </remarks>
    public static class EdtfParser
    {
        /// <summary>Parses <paramref name="text"/>; returns false and an English error message on failure.</summary>
        public static bool TryParse(string? text, out EdtfDate? value, out string? error)
        {
            value = null;
            error = null;
            if (text == null)
            {
                error = "date is missing";
                return false;
            }

            string s = text.Trim();
            if (s.Length == 0)
            {
                error = "date is empty";
                return false;
            }

            if (s == "XXXX")
            {
                value = new EdtfDate(text, "XXXX", EdtfKind.Unknown, EdtfQualifier.None, null, null);
                return true;
            }

            // Circa prefixes used in research notes: c.848, c. 848, ca. 848, circa 848.
            string? circaRest = StripCirca(s);
            if (circaRest != null)
            {
                if (!TryParsePoint(circaRest, out EdtfPoint p, out error))
                {
                    return false;
                }

                if (p.Precision != EdtfPrecision.Year)
                {
                    error = "'c.' is supported with a year only";
                    return false;
                }

                value = new EdtfDate(text, p + "~", EdtfKind.Single, EdtfQualifier.Approximate, p, p);
                return true;
            }

            if (s[0] == '[')
            {
                return TryParseBracket(text, s, out value, out error);
            }

            int slash = s.IndexOf('/');
            if (slash >= 0)
            {
                return TryParseSlash(text, s, slash, out value, out error);
            }

            if (s.IndexOf('X') >= 0)
            {
                return TryParseUnspecified(text, s, out value, out error);
            }

            EdtfQualifier qualifier = EdtfQualifier.None;
            char last = s[s.Length - 1];
            if (last == '~' || last == '?' || last == '%')
            {
                qualifier = last == '~' ? EdtfQualifier.Approximate : (last == '?' ? EdtfQualifier.Uncertain : EdtfQualifier.ApproximateUncertain);
                s = s.Substring(0, s.Length - 1);
            }

            if (!TryParsePoint(s, out EdtfPoint point, out error))
            {
                return false;
            }

            if (qualifier != EdtfQualifier.None && point.Precision != EdtfPrecision.Year)
            {
                error = "qualifiers (~ ? %) are supported at year precision only; use a range instead";
                return false;
            }

            value = new EdtfDate(text, point + QualifierSuffix(qualifier), EdtfKind.Single, qualifier, point, point);
            return true;
        }

        /// <summary>Parses or throws <see cref="FormatException"/>.</summary>
        public static EdtfDate Parse(string text)
        {
            if (!TryParse(text, out EdtfDate? value, out string? error))
            {
                throw new FormatException("Invalid EDTF date '" + text + "': " + error);
            }

            return value!;
        }

        private static string QualifierSuffix(EdtfQualifier q)
        {
            switch (q)
            {
                case EdtfQualifier.Approximate:
                    return "~";
                case EdtfQualifier.Uncertain:
                    return "?";
                case EdtfQualifier.ApproximateUncertain:
                    return "%";
                default:
                    return string.Empty;
            }
        }

        private static string? StripCirca(string s)
        {
            string[] prefixes = { "circa ", "ca. ", "ca.", "c. ", "c." };
            foreach (string prefix in prefixes)
            {
                if (s.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return s.Substring(prefix.Length).Trim();
                }
            }

            return null;
        }

        private static bool TryParseBracket(string original, string s, out EdtfDate? value, out string? error)
        {
            value = null;
            if (s[s.Length - 1] != ']')
            {
                error = "missing closing ']'";
                return false;
            }

            string inner = s.Substring(1, s.Length - 2).Trim();
            int dots = inner.IndexOf("..", StringComparison.Ordinal);
            if (dots >= 0)
            {
                string left = inner.Substring(0, dots).Trim();
                string right = inner.Substring(dots + 2).Trim();
                return TryBuildRange(original, left, right, out value, out error);
            }

            string[] items = inner.Split(',');
            if (items.Length < 2)
            {
                error = "a set needs at least two comma-separated dates, a range needs '..'";
                return false;
            }

            EdtfPoint? min = null;
            EdtfPoint? max = null;
            string normalized = "[";
            for (int i = 0; i < items.Length; i++)
            {
                if (!TryParsePoint(items[i].Trim(), out EdtfPoint p, out error))
                {
                    return false;
                }

                if (min == null || p.First < min.Value.First)
                {
                    min = p;
                }

                if (max == null || p.Last > max.Value.Last)
                {
                    max = p;
                }

                normalized += (i > 0 ? "," : string.Empty) + p;
            }

            value = new EdtfDate(original, normalized + "]", EdtfKind.Range, EdtfQualifier.None, min, max);
            error = null;
            return true;
        }

        private static bool TryParseSlash(string original, string s, int slash, out EdtfDate? value, out string? error)
        {
            string left = s.Substring(0, slash).Trim();
            string right = s.Substring(slash + 1).Trim();
            if (left == "..")
            {
                left = string.Empty;
            }

            if (right == "..")
            {
                right = string.Empty;
            }

            if (left.Length != 0 && right.Length != 0)
            {
                // "866/867": variants (12 §2.0) or EDTF interval; both map to a closed range.
                value = null;
                if (!TryParsePoint(left, out EdtfPoint a, out error) || !TryParsePoint(right, out EdtfPoint b, out error))
                {
                    return false;
                }

                if (b.Last < a.First)
                {
                    error = "range end is before range start";
                    return false;
                }

                value = new EdtfDate(original, a + "/" + b, EdtfKind.Range, EdtfQualifier.None, a, b);
                return true;
            }

            return TryBuildRange(original, left, right, out value, out error);
        }

        private static bool TryBuildRange(string original, string left, string right, out EdtfDate? value, out string? error)
        {
            value = null;
            error = null;
            if (left.Length == 0 && right.Length == 0)
            {
                error = "range needs at least one bound";
                return false;
            }

            EdtfPoint? a = null;
            EdtfPoint? b = null;
            if (left.Length != 0)
            {
                if (!TryParsePoint(left, out EdtfPoint p, out error))
                {
                    return false;
                }

                a = p;
            }

            if (right.Length != 0)
            {
                if (!TryParsePoint(right, out EdtfPoint p, out error))
                {
                    return false;
                }

                b = p;
            }

            if (a != null && b != null)
            {
                if (b.Value.Last < a.Value.First)
                {
                    error = "range end is before range start";
                    return false;
                }

                value = new EdtfDate(original, "[" + a + ".." + b + "]", EdtfKind.Range, EdtfQualifier.None, a, b);
            }
            else if (a == null)
            {
                value = new EdtfDate(original, "[.." + b + "]", EdtfKind.OpenStart, EdtfQualifier.None, null, b);
            }
            else
            {
                value = new EdtfDate(original, "[" + a + "..]", EdtfKind.OpenEnd, EdtfQualifier.None, a, null);
            }

            return true;
        }

        private static bool TryParseUnspecified(string original, string s, out EdtfDate? value, out string? error)
        {
            value = null;
            error = null;
            if (s.Length != 4)
            {
                error = "unspecified digits (X) are supported in 4-digit years only, e.g. 08XX";
                return false;
            }

            int firstX = s.IndexOf('X');
            for (int i = 0; i < 4; i++)
            {
                char c = s[i];
                bool isX = c == 'X';
                if ((i < firstX && !char.IsDigit(c)) || (i >= firstX && !isX))
                {
                    error = "unspecified digits must be trailing X's, e.g. 086X or 08XX";
                    return false;
                }
            }

            int prefix = firstX == 0 ? 0 : int.Parse(s.Substring(0, firstX), NumberStyles.None, CultureInfo.InvariantCulture);
            int scale = 1;
            for (int i = firstX; i < 4; i++)
            {
                scale *= 10;
            }

            int lo = Math.Max(GameDate.MinYear, prefix * scale);
            int hi = (prefix * scale) + scale - 1;
            value = new EdtfDate(original, s, EdtfKind.Range, EdtfQualifier.None, new EdtfPoint(lo, 0, 0), new EdtfPoint(hi, 0, 0));
            return true;
        }

        private static bool TryParsePoint(string s, out EdtfPoint point, out string? error)
        {
            point = default;
            error = null;
            string[] parts = s.Split('-');
            if (parts.Length > 3 || parts[0].Length == 0)
            {
                error = "expected YYYY, YYYY-MM or YYYY-MM-DD, got '" + s + "'";
                return false;
            }

            if (!TryDigits(parts[0], 4, out int year) || !(parts.Length < 2 || TryDigits(parts[1], 2, out _)) || !(parts.Length < 3 || TryDigits(parts[2], 2, out _)))
            {
                error = "expected YYYY, YYYY-MM or YYYY-MM-DD, got '" + s + "'";
                return false;
            }

            int month = parts.Length >= 2 ? int.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture) : 0;
            int day = parts.Length >= 3 ? int.Parse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture) : 0;
            if (year < GameDate.MinYear || year > GameDate.MaxYear)
            {
                error = "year out of range 1..9999 in '" + s + "'";
                return false;
            }

            if (parts.Length >= 2 && (month < 1 || month > 12))
            {
                error = "month out of range in '" + s + "'";
                return false;
            }

            if (parts.Length == 3 && !GameDate.IsValid(year, month, day))
            {
                error = "no such day in the Julian calendar: '" + s + "'";
                return false;
            }

            point = new EdtfPoint(year, month, day);
            return true;
        }

        private static bool TryDigits(string s, int maxLength, out int value)
        {
            value = 0;
            if (s.Length == 0 || s.Length > maxLength)
            {
                return false;
            }

            foreach (char c in s)
            {
                if (c < '0' || c > '9')
                {
                    return false;
                }

                value = (value * 10) + (c - '0');
            }

            return true;
        }
    }
}
