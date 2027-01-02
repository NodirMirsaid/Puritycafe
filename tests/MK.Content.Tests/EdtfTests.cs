using MK.Content.Dates;
using MK.Core;

namespace MK.Content.Tests;

public class EdtfTests
{
    [Theory]
    // text, normalized, kind, default game date (or "-"), rule, earliest, latest
    [InlineData("0899-10-26", "0899-10-26", EdtfKind.Single, "0899-10-26", DateRule.Exact, "0899-10-26", "0899-10-26")]
    [InlineData("867-03-21", "0867-03-21", EdtfKind.Single, "0867-03-21", DateRule.Exact, "0867-03-21", "0867-03-21")]
    [InlineData("0888", "0888", EdtfKind.Single, "0888-07-01", DateRule.YearMid, "0888-01-01", "0888-12-31")]
    [InlineData("849", "0849", EdtfKind.Single, "0849-07-01", DateRule.YearMid, "0849-01-01", "0849-12-31")]
    [InlineData("0871-01", "0871-01", EdtfKind.Single, "0871-01-15", DateRule.MonthMid, "0871-01-01", "0871-01-31")]
    [InlineData("0868-02", "0868-02", EdtfKind.Single, "0868-02-15", DateRule.MonthMid, "0868-02-01", "0868-02-29")]
    [InlineData("0847~", "0847~", EdtfKind.Single, "0847-07-01", DateRule.ApproxYear, "0847-01-01", "0847-12-31")]
    [InlineData("c.848", "0848~", EdtfKind.Single, "0848-07-01", DateRule.ApproxYear, "0848-01-01", "0848-12-31")]
    [InlineData("c. 848", "0848~", EdtfKind.Single, "0848-07-01", DateRule.ApproxYear, "0848-01-01", "0848-12-31")]
    [InlineData("ca. 848", "0848~", EdtfKind.Single, "0848-07-01", DateRule.ApproxYear, "0848-01-01", "0848-12-31")]
    [InlineData("circa 848", "0848~", EdtfKind.Single, "0848-07-01", DateRule.ApproxYear, "0848-01-01", "0848-12-31")]
    [InlineData("0849?", "0849?", EdtfKind.Single, "0849-07-01", DateRule.UncertainYear, "0849-01-01", "0849-12-31")]
    [InlineData("0849%", "0849%", EdtfKind.Single, "0849-07-01", DateRule.ApproxYear, "0849-01-01", "0849-12-31")]
    [InlineData("[0845..0848]", "[0845..0848]", EdtfKind.Range, "0846-07-01", DateRule.IntervalMid, "0845-01-01", "0848-12-31")]
    [InlineData("[0845..0849]", "[0845..0849]", EdtfKind.Range, "0847-07-01", DateRule.IntervalMid, "0845-01-01", "0849-12-31")]
    [InlineData("[0871-01-08..0871-04-23]", "[0871-01-08..0871-04-23]", EdtfKind.Range, "0871-03-01", DateRule.IntervalMid, "0871-01-08", "0871-04-23")]
    [InlineData("866/867", "0866/0867", EdtfKind.Range, "0866-07-01", DateRule.IntervalMid, "0866-01-01", "0867-12-31")]
    [InlineData("0870/0871", "0870/0871", EdtfKind.Range, "0870-07-01", DateRule.IntervalMid, "0870-01-01", "0871-12-31")]
    [InlineData("902/903", "0902/0903", EdtfKind.Range, "0902-07-01", DateRule.IntervalMid, "0902-01-01", "0903-12-31")]
    [InlineData("[0866,0867]", "[0866,0867]", EdtfKind.Range, "0866-07-01", DateRule.IntervalMid, "0866-01-01", "0867-12-31")]
    [InlineData("[0870,0866,0868]", "[0870,0866,0868]", EdtfKind.Range, "0868-07-01", DateRule.IntervalMid, "0866-01-01", "0870-12-31")]
    [InlineData("08XX", "08XX", EdtfKind.Range, "0849-07-01", DateRule.IntervalMid, "0800-01-01", "0899-12-31")]
    [InlineData("086X", "086X", EdtfKind.Range, "0864-07-01", DateRule.IntervalMid, "0860-01-01", "0869-12-31")]
    [InlineData("[..0871]", "[..0871]", EdtfKind.OpenStart, "-", DateRule.Inferred, "-", "0871-12-31")]
    [InlineData("../0871", "[..0871]", EdtfKind.OpenStart, "-", DateRule.Inferred, "-", "0871-12-31")]
    [InlineData("[0871..]", "[0871..]", EdtfKind.OpenEnd, "-", DateRule.Inferred, "0871-01-01", "-")]
    [InlineData("0871/..", "[0871..]", EdtfKind.OpenEnd, "-", DateRule.Inferred, "0871-01-01", "-")]
    [InlineData("XXXX", "XXXX", EdtfKind.Unknown, "-", DateRule.Inferred, "-", "-")]
    [InlineData(" 0888 ", "0888", EdtfKind.Single, "0888-07-01", DateRule.YearMid, "0888-01-01", "0888-12-31")]
    public void Parse_And_DefaultGameDate(string text, string normalized, EdtfKind kind, string game, DateRule rule, string earliest, string latest)
    {
        EdtfDate d = EdtfParser.Parse(text);
        Assert.Equal(normalized, d.Normalized);
        Assert.Equal(kind, d.Kind);
        Assert.Equal(rule, d.DefaultRule);
        Assert.Equal(game == "-" ? null : GameDate.Parse(game), d.DefaultGameDate);
        Assert.Equal(earliest == "-" ? null : GameDate.Parse(earliest), d.Earliest);
        Assert.Equal(latest == "-" ? null : GameDate.Parse(latest), d.Latest);
        Assert.Equal(game == "-", d.RequiresInference);
        if (d.DefaultGameDate != null)
        {
            Assert.True(d.Contains(d.DefaultGameDate.Value)); // VAL-C26 holds for every default
        }

        // Normalization is a fixed point: parsing the normalized form gives the same value.
        Assert.Equal(d, EdtfParser.Parse(d.Normalized));
        Assert.Equal(d.DefaultGameDate, EdtfParser.Parse(d.Normalized).DefaultGameDate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("0871-13")]
    [InlineData("0871-02-30")]
    [InlineData("0867-02-29")]
    [InlineData("0000")]
    [InlineData("10000")]
    [InlineData("-0100")]
    [InlineData("0871-04-23~")]
    [InlineData("0871-04?")]
    [InlineData("[0848..0845]")]
    [InlineData("0848/0845")]
    [InlineData("[..]")]
    [InlineData("[0845")]
    [InlineData("[0845]")]
    [InlineData("8X5X")]
    [InlineData("08X")]
    [InlineData("c.0871-04")]
    [InlineData("0871-4-1-1")]
    public void Parse_RejectsInvalid(string text)
    {
        Assert.False(EdtfParser.TryParse(text, out EdtfDate? d, out string? error));
        Assert.Null(d);
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Throws<FormatException>(() => EdtfParser.Parse(text));
    }

    [Fact]
    public void Parse_Null_IsRejected()
    {
        Assert.False(EdtfParser.TryParse(null, out _, out _));
    }

    [Fact]
    public void Ninth_Century_LeapYears_AreJulian()
    {
        // 900 is a leap year in the Julian calendar (not in the Gregorian one).
        Assert.True(EdtfParser.TryParse("0900-02-29", out EdtfDate? d, out _));
        Assert.Equal(GameDate.FromYmd(900, 2, 29), d!.DefaultGameDate);
    }

    [Fact]
    public void Conversion_IsDeterministic_ForSameInput()
    {
        string[] inputs = { "0847~", "[0845..0848]", "866/867", "0899-10-26", "08XX", "0871-01" };
        foreach (string s in inputs)
        {
            Assert.Equal(EdtfParser.Parse(s).DefaultGameDate, EdtfParser.Parse(s).DefaultGameDate);
            Assert.Equal(EdtfParser.Parse(s).GetHashCode(), EdtfParser.Parse(s).GetHashCode());
        }
    }

    [Fact]
    public void Contains_RespectsBounds()
    {
        EdtfDate notAfter = EdtfParser.Parse("[..0871]");
        Assert.True(notAfter.Contains(GameDate.FromYmd(850, 1, 1)));
        Assert.True(notAfter.Contains(GameDate.FromYmd(871, 12, 31)));
        Assert.False(notAfter.Contains(GameDate.FromYmd(872, 1, 1)));
        EdtfDate notBefore = EdtfParser.Parse("[0871..]");
        Assert.False(notBefore.Contains(GameDate.FromYmd(870, 12, 31)));
        Assert.True(EdtfParser.Parse("XXXX").Contains(GameDate.FromYmd(1, 1, 1)));
        Assert.False(EdtfParser.Parse("0871").Contains(GameDate.FromYmd(872, 1, 1)));
    }

    [Fact]
    public void Qualifier_And_Precision_AreReported()
    {
        EdtfDate d = EdtfParser.Parse("0847~");
        Assert.Equal(EdtfQualifier.Approximate, d.Qualifier);
        Assert.Equal(EdtfPrecision.Year, d.Start!.Value.Precision);
        Assert.Equal(EdtfQualifier.Uncertain, EdtfParser.Parse("0849?").Qualifier);
        Assert.Equal(EdtfQualifier.ApproximateUncertain, EdtfParser.Parse("0849%").Qualifier);
        Assert.Equal(EdtfPrecision.Month, EdtfParser.Parse("0871-01").Start!.Value.Precision);
        Assert.True(EdtfParser.Parse("0899-10-26").IsExactDay);
        Assert.False(EdtfParser.Parse("0899").IsExactDay);
        Assert.Equal("0847~", d.ToString());
        Assert.Equal("c.847", EdtfParser.Parse("c.847").Original);
        Assert.Equal("0899-10", new EdtfPoint(899, 10, 0).ToString());
    }
}
