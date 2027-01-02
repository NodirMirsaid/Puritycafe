using System;
using System.Globalization;

namespace MK.Core
{
    /// <summary>
    /// Game calendar date: number of days since 1 January of year 1 in the proleptic Julian
    /// calendar (07 §5.2: <c>Date</c> = i32 days from 1 Jan 1 AD, Julian). Day 0 is 0001-01-01.
    /// <c>default(GameDate)</c> is therefore 0001-01-01; use <see cref="Nullable{T}"/> for "no date".
    /// </summary>
    /// <remarks>
    /// Julian rule: every year divisible by 4 is a leap year (including 900, 1100, 1300...).
    /// Supported years: 1..9999. Year boundaries are 1 January (sources with other year starts are
    /// normalised on import, 12 §1.4.1).
    /// </remarks>
    [Serializable]
    public readonly struct GameDate : IEquatable<GameDate>, IComparable<GameDate>, IComparable
    {
        /// <summary>Smallest supported year.</summary>
        public const int MinYear = 1;

        /// <summary>Largest supported year.</summary>
        public const int MaxYear = 9999;

        private const int DaysPer4Years = 365 * 4 + 1;

        private static readonly int[] CumulativeDays = { 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334, 365 };

        /// <summary>Days since 0001-01-01 (Julian).</summary>
        public readonly int Days;

        /// <summary>Creates a date from a raw day number.</summary>
        public GameDate(int days)
        {
            if (days < 0 || days > MaxDays)
            {
                throw new ArgumentOutOfRangeException(nameof(days), "GameDate day number out of range: " + days.ToString(CultureInfo.InvariantCulture));
            }

            Days = days;
        }

        /// <summary>Last supported day number (9999-12-31).</summary>
        public static int MaxDays => DaysBeforeYear(MaxYear + 1) - 1;

        /// <summary>Whether <paramref name="year"/> is a Julian leap year.</summary>
        public static bool IsLeapYear(int year) => year % 4 == 0;

        /// <summary>Number of days in a month of a given year.</summary>
        public static int DaysInMonth(int year, int month)
        {
            if (month < 1 || month > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(month));
            }

            int days = CumulativeDays[month] - CumulativeDays[month - 1];
            return month == 2 && IsLeapYear(year) ? days + 1 : days;
        }

        /// <summary>Whether (year, month, day) is a valid Julian date in the supported range.</summary>
        public static bool IsValid(int year, int month, int day)
            => year >= MinYear && year <= MaxYear && month >= 1 && month <= 12 && day >= 1 && day <= DaysInMonth(year, month);

        /// <summary>Creates a date from Julian year, month (1-12) and day (1-31).</summary>
        public static GameDate FromYmd(int year, int month, int day)
        {
            if (!IsValid(year, month, day))
            {
                throw new ArgumentOutOfRangeException(nameof(day), "Invalid Julian date " + Format(year, month, day));
            }

            int dayOfYear = CumulativeDays[month - 1] + day - 1 + (month > 2 && IsLeapYear(year) ? 1 : 0);
            return new GameDate(DaysBeforeYear(year) + dayOfYear);
        }

        /// <summary>1 January of <paramref name="year"/>.</summary>
        public static GameDate StartOfYear(int year) => FromYmd(year, 1, 1);

        /// <summary>31 December of <paramref name="year"/>.</summary>
        public static GameDate EndOfYear(int year) => FromYmd(year, 12, 31);

        /// <summary>Number of days from 0001-01-01 to 1 January of <paramref name="year"/>.</summary>
        public static int DaysBeforeYear(int year)
        {
            int y = year - 1;
            return (y * 365) + (y / 4);
        }

        /// <summary>Decomposes the date into Julian year, month and day.</summary>
        public void Deconstruct(out int year, out int month, out int day)
        {
            int cycle = Days / DaysPer4Years;
            int rem = Days % DaysPer4Years;
            int yearInCycle = rem / 365;
            if (yearInCycle > 3)
            {
                yearInCycle = 3; // last day of the leap year (day 365 of year 4)
            }

            year = (cycle * 4) + yearInCycle + 1;
            int dayOfYear = rem - (yearInCycle * 365);
            bool leap = IsLeapYear(year);
            month = 1;
            while (month < 12)
            {
                int next = CumulativeDays[month] + (month >= 2 && leap ? 1 : 0);
                if (dayOfYear < next)
                {
                    break;
                }

                month++;
            }

            int monthStart = CumulativeDays[month - 1] + (month > 2 && leap ? 1 : 0);
            day = dayOfYear - monthStart + 1;
        }

        /// <summary>Julian year.</summary>
        public int Year
        {
            get
            {
                Deconstruct(out int y, out _, out _);
                return y;
            }
        }

        /// <summary>Month 1-12.</summary>
        public int Month
        {
            get
            {
                Deconstruct(out _, out int m, out _);
                return m;
            }
        }

        /// <summary>Day of month 1-31.</summary>
        public int Day
        {
            get
            {
                Deconstruct(out _, out _, out int d);
                return d;
            }
        }

        /// <summary>Zero-based day of the year (0 = 1 January).</summary>
        public int DayOfYear => Days - DaysBeforeYear(Year);

        /// <summary>Date shifted by a number of days.</summary>
        public GameDate AddDays(int days) => new GameDate(checked(Days + days));

        /// <summary>
        /// Same month/day <paramref name="years"/> later; 29 February maps to 28 February in non-leap years.
        /// </summary>
        public GameDate AddYears(int years)
        {
            Deconstruct(out int y, out int m, out int d);
            int ny = checked(y + years);
            if (m == 2 && d == 29 && !IsLeapYear(ny))
            {
                d = 28;
            }

            return FromYmd(ny, m, d);
        }

        /// <summary>Same day of the month <paramref name="months"/> later; a day the month does not have maps to its last day.</summary>
        public GameDate AddMonths(int months)
        {
            Deconstruct(out int y, out int m, out int d);
            int index = checked((y * 12) + (m - 1) + months);
            int ny = index / 12;
            int nm = (index % 12) + 1;
            return FromYmd(ny, nm, Math.Min(d, DaysInMonth(ny, nm)));
        }

        /// <summary>Whole years between birth and this date (age on this date).</summary>
        public int YearsSince(GameDate birth)
        {
            Deconstruct(out int y, out int m, out int d);
            birth.Deconstruct(out int by, out int bm, out int bd);
            int years = y - by;
            if (m < bm || (m == bm && d < bd))
            {
                years--;
            }

            return years;
        }

        /// <summary>Parses <c>Y-MM-DD</c> with a 1-4 digit year, e.g. <c>0867-01-01</c> or <c>867-1-1</c>.</summary>
        public static bool TryParse(string? text, out GameDate date)
        {
            date = default;
            if (text == null)
            {
                return false;
            }

            string[] parts = text.Split('-');
            if (parts.Length != 3)
            {
                return false;
            }

            if (!TryParseNumber(parts[0], 4, out int y) || !TryParseNumber(parts[1], 2, out int m) || !TryParseNumber(parts[2], 2, out int d))
            {
                return false;
            }

            if (!IsValid(y, m, d))
            {
                return false;
            }

            date = FromYmd(y, m, d);
            return true;
        }

        /// <summary>Parses <c>Y-MM-DD</c>; throws <see cref="FormatException"/> on failure.</summary>
        public static GameDate Parse(string text)
        {
            if (!TryParse(text, out GameDate date))
            {
                throw new FormatException("Invalid game date '" + text + "' (expected YYYY-MM-DD, Julian)");
            }

            return date;
        }

        private static bool TryParseNumber(string s, int maxDigits, out int value)
        {
            value = 0;
            if (s.Length == 0 || s.Length > maxDigits)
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

        private static string Format(int y, int m, int d)
            => y.ToString("D4", CultureInfo.InvariantCulture) + "-" + m.ToString("D2", CultureInfo.InvariantCulture) + "-" + d.ToString("D2", CultureInfo.InvariantCulture);

        /// <summary>ISO-like <c>YYYY-MM-DD</c> (Julian).</summary>
        public override string ToString()
        {
            Deconstruct(out int y, out int m, out int d);
            return Format(y, m, d);
        }

        /// <inheritdoc/>
        public bool Equals(GameDate other) => Days == other.Days;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is GameDate other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => Days;

        /// <inheritdoc cref="IComparable{T}.CompareTo"/>
        public int CompareTo(GameDate other) => Days.CompareTo(other.Days);

        /// <inheritdoc/>
        public int CompareTo(object? obj) => obj is GameDate other ? CompareTo(other) : 1;

#pragma warning disable CS1591
        public static bool operator ==(GameDate a, GameDate b) => a.Days == b.Days;
        public static bool operator !=(GameDate a, GameDate b) => a.Days != b.Days;
        public static bool operator <(GameDate a, GameDate b) => a.Days < b.Days;
        public static bool operator >(GameDate a, GameDate b) => a.Days > b.Days;
        public static bool operator <=(GameDate a, GameDate b) => a.Days <= b.Days;
        public static bool operator >=(GameDate a, GameDate b) => a.Days >= b.Days;
        public static int operator -(GameDate a, GameDate b) => a.Days - b.Days;
#pragma warning restore CS1591
    }
}
