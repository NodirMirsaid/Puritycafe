using System;
using System.Globalization;
using MK.Core;

namespace MK.Content.Dates
{
    /// <summary>Precision of an EDTF point.</summary>
    public enum EdtfPrecision
    {
        /// <summary>Only the year is known (or a range of years for unspecified digits).</summary>
        Year,

        /// <summary>Year and month.</summary>
        Month,

        /// <summary>Full date.</summary>
        Day,
    }

    /// <summary>EDTF qualifier of a single date (only supported at year precision).</summary>
    public enum EdtfQualifier
    {
        /// <summary>No qualifier.</summary>
        None,

        /// <summary><c>~</c>: approximate ("около", "c.").</summary>
        Approximate,

        /// <summary><c>?</c>: uncertain ("вероятно").</summary>
        Uncertain,

        /// <summary><c>%</c>: approximate and uncertain.</summary>
        ApproximateUncertain,
    }

    /// <summary>Shape of an EDTF value.</summary>
    public enum EdtfKind
    {
        /// <summary>One date at some precision: <c>0849</c>, <c>0847~</c>, <c>0871-04</c>, <c>0899-10-26</c>.</summary>
        Single,

        /// <summary>Closed range: <c>[0845..0848]</c>, <c>0866/0867</c>, <c>[0866,0867]</c>, <c>08XX</c>.</summary>
        Range,

        /// <summary>Only an upper bound: <c>[..0871]</c> ("не позже").</summary>
        OpenStart,

        /// <summary>Only a lower bound: <c>[0871..]</c> ("не раньше").</summary>
        OpenEnd,

        /// <summary>Completely unknown: <c>XXXX</c>.</summary>
        Unknown,
    }

    /// <summary>
    /// How the game date was (or must be) derived from the EDTF value (12 §1.4.1). Serialised in YAML
    /// as snake_case (<c>approx_year</c>, <c>tradition_day</c>...).
    /// </summary>
    public enum DateRule
    {
        /// <summary>Exact day: used as is.</summary>
        Exact,

        /// <summary>Month known: 15th of the month (MK addition; 12 §1.4.1 does not cover month precision).</summary>
        MonthMid,

        /// <summary>Year known: 1 July.</summary>
        YearMid,

        /// <summary><c>~</c>/<c>%</c> year: 1 July of the stated year.</summary>
        ApproxYear,

        /// <summary><c>?</c> year: 1 July of the stated year (UI says "вероятно").</summary>
        UncertainYear,

        /// <summary>Range: year-precision bounds give 1 July of floor((first year + last year) / 2); bounds with month or day give the middle day floor((earliest + latest) / 2).</summary>
        IntervalMid,

        /// <summary>Open bound or unknown: inferred by the rules of 12 §1.4.3 from context; game date given explicitly.</summary>
        Inferred,

        /// <summary>Day taken from a later tradition (e.g. 23 April for Æthelred I); game date given explicitly.</summary>
        TraditionDay,

        /// <summary>Historian's explicit choice inside the EDTF bounds; game date given explicitly.</summary>
        Manual,
    }

    /// <summary>A date point of an EDTF value (year, optional month and day).</summary>
    public readonly struct EdtfPoint : IEquatable<EdtfPoint>
    {
        /// <summary>Creates a point; month/day 0 mean "not specified".</summary>
        public EdtfPoint(int year, int month, int day)
        {
            Year = year;
            Month = month;
            Day = day;
        }

        /// <summary>Julian year.</summary>
        public int Year { get; }

        /// <summary>Month 1-12, or 0 when not specified.</summary>
        public int Month { get; }

        /// <summary>Day 1-31, or 0 when not specified.</summary>
        public int Day { get; }

        /// <summary>Precision implied by the specified components.</summary>
        public EdtfPrecision Precision => Day != 0 ? EdtfPrecision.Day : (Month != 0 ? EdtfPrecision.Month : EdtfPrecision.Year);

        /// <summary>First day covered by the point.</summary>
        public GameDate First => GameDate.FromYmd(Year, Month == 0 ? 1 : Month, Day == 0 ? 1 : Day);

        /// <summary>Last day covered by the point.</summary>
        public GameDate Last
        {
            get
            {
                int m = Month == 0 ? 12 : Month;
                int d = Day == 0 ? GameDate.DaysInMonth(Year, m) : Day;
                return GameDate.FromYmd(Year, m, d);
            }
        }

        /// <summary>Canonical EDTF text: <c>0849</c>, <c>0871-04</c>, <c>0899-10-26</c>.</summary>
        public override string ToString()
        {
            string s = Year.ToString("D4", CultureInfo.InvariantCulture);
            if (Month != 0)
            {
                s += "-" + Month.ToString("D2", CultureInfo.InvariantCulture);
            }

            if (Day != 0)
            {
                s += "-" + Day.ToString("D2", CultureInfo.InvariantCulture);
            }

            return s;
        }

        /// <inheritdoc/>
        public bool Equals(EdtfPoint other) => Year == other.Year && Month == other.Month && Day == other.Day;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is EdtfPoint other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => (Year * 400) + (Month * 32) + Day;
    }

    /// <summary>
    /// A parsed EDTF-like date (12 §1.4.1) with its deterministic conversion to a game date (12 §1.4.2).
    /// Create with <see cref="EdtfParser"/>. Immutable.
    /// </summary>
    public sealed class EdtfDate : IEquatable<EdtfDate>
    {
        internal EdtfDate(string original, string normalized, EdtfKind kind, EdtfQualifier qualifier, EdtfPoint? start, EdtfPoint? end)
        {
            Original = original;
            Normalized = normalized;
            Kind = kind;
            Qualifier = qualifier;
            Start = start;
            End = end;
        }

        /// <summary>Text as written in the data file.</summary>
        public string Original { get; }

        /// <summary>Canonical spelling (4-digit years, spec bracket notation for open bounds).</summary>
        public string Normalized { get; }

        /// <summary>Shape of the value.</summary>
        public EdtfKind Kind { get; }

        /// <summary>Qualifier (single dates only).</summary>
        public EdtfQualifier Qualifier { get; }

        /// <summary>First point (null for <see cref="EdtfKind.OpenStart"/> and <see cref="EdtfKind.Unknown"/>).</summary>
        public EdtfPoint? Start { get; }

        /// <summary>Last point (equals <see cref="Start"/> for single dates; null when open or unknown).</summary>
        public EdtfPoint? End { get; }

        /// <summary>Earliest day the value can denote, or null when unbounded below.</summary>
        public GameDate? Earliest => Start?.First;

        /// <summary>Latest day the value can denote, or null when unbounded above.</summary>
        public GameDate? Latest => End?.Last;

        /// <summary>True for an exact day without qualifier.</summary>
        public bool IsExactDay => Kind == EdtfKind.Single && Qualifier == EdtfQualifier.None && Start!.Value.Precision == EdtfPrecision.Day;

        /// <summary>
        /// True when no game date can be derived without context (open bounds, <c>XXXX</c>):
        /// the inference rules of 12 §1.4.3 need roles, children and the start date.
        /// </summary>
        public bool RequiresInference => Kind == EdtfKind.OpenStart || Kind == EdtfKind.OpenEnd || Kind == EdtfKind.Unknown;

        /// <summary>The rule applied by <see cref="DefaultGameDate"/>.</summary>
        public DateRule DefaultRule
        {
            get
            {
                switch (Kind)
                {
                    case EdtfKind.Single:
                        switch (Qualifier)
                        {
                            case EdtfQualifier.Approximate:
                            case EdtfQualifier.ApproximateUncertain:
                                return DateRule.ApproxYear;
                            case EdtfQualifier.Uncertain:
                                return DateRule.UncertainYear;
                        }

                        switch (Start!.Value.Precision)
                        {
                            case EdtfPrecision.Day:
                                return DateRule.Exact;
                            case EdtfPrecision.Month:
                                return DateRule.MonthMid;
                            default:
                                return DateRule.YearMid;
                        }

                    case EdtfKind.Range:
                        return DateRule.IntervalMid;
                    default:
                        return DateRule.Inferred;
                }
            }
        }

        /// <summary>
        /// Context-free game date (12 §1.4.1 table), or null when <see cref="RequiresInference"/>:
        /// exact day → that day; month → 15th; year (with or without <c>~ ? %</c>) → 1 July;
        /// range of years → 1 July of floor((first year + last year) / 2); range with month/day bounds →
        /// the middle day floor((first day + last day) / 2) (MK addition, keeps VAL-C26 true).
        /// </summary>
        public GameDate? DefaultGameDate
        {
            get
            {
                switch (Kind)
                {
                    case EdtfKind.Single:
                        EdtfPoint p = Start!.Value;
                        switch (p.Precision)
                        {
                            case EdtfPrecision.Day:
                                return GameDate.FromYmd(p.Year, p.Month, p.Day);
                            case EdtfPrecision.Month:
                                return GameDate.FromYmd(p.Year, p.Month, 15);
                            default:
                                return GameDate.FromYmd(p.Year, 7, 1);
                        }

                    case EdtfKind.Range:
                        if (Start!.Value.Precision == EdtfPrecision.Year && End!.Value.Precision == EdtfPrecision.Year)
                        {
                            int mid = (Start.Value.Year + End.Value.Year) / 2; // years are positive: '/' floors
                            return GameDate.FromYmd(mid, 7, 1);
                        }

                        // Finer bounds (MK rule): the middle day, so the result stays inside the range.
                        return new GameDate((Start.Value.First.Days + End!.Value.Last.Days) / 2);
                    default:
                        return null;
                }
            }
        }

        /// <summary>True when <paramref name="date"/> lies inside the EDTF bounds (VAL-C26).</summary>
        public bool Contains(GameDate date)
        {
            if (Kind == EdtfKind.Unknown)
            {
                return true;
            }

            GameDate? lo = Earliest;
            GameDate? hi = Latest;
            return (lo == null || date >= lo.Value) && (hi == null || date <= hi.Value);
        }

        /// <inheritdoc/>
        public bool Equals(EdtfDate? other) => other != null && other.Normalized == Normalized;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as EdtfDate);

        /// <inheritdoc/>
        public override int GetHashCode() => unchecked((int)MK.Core.Hashing.Fnv1a64.Hash(Normalized));

        /// <summary>The normalized text.</summary>
        public override string ToString() => Normalized;
    }
}
