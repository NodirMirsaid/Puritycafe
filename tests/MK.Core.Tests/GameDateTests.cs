using System.Globalization;

namespace MK.Core.Tests;

public class GameDateTests
{
    /// <summary>Reference: .NET JulianCalendar (supported from Julian 0001-01-03 = DateTime.MinValue).</summary>
    private static int ReferenceDays(int y, int m, int d)
    {
        var julian = new JulianCalendar();
        DateTime dt = julian.ToDateTime(y, m, d, 0, 0, 0, 0);
        return (int)(dt - DateTime.MinValue).TotalDays + 2;
    }

    [Fact]
    public void Epoch_IsDayZero()
    {
        Assert.Equal(0, GameDate.FromYmd(1, 1, 1).Days);
        Assert.Equal("0001-01-01", default(GameDate).ToString());
        Assert.Equal(GameDate.FromYmd(1, 1, 3).Days, ReferenceDays(1, 1, 3));
    }

    [Theory]
    [InlineData(867, 1, 1)]
    [InlineData(1066, 9, 1)]
    [InlineData(1066, 10, 14)]
    [InlineData(899, 10, 26)]
    [InlineData(871, 4, 23)]
    [InlineData(868, 2, 29)]
    [InlineData(900, 2, 29)]
    [InlineData(1453, 5, 29)]
    [InlineData(1, 12, 31)]
    [InlineData(4, 12, 31)]
    [InlineData(9000, 12, 31)]
    public void FromYmd_MatchesJulianCalendar_AndRoundTrips(int y, int m, int d)
    {
        GameDate date = GameDate.FromYmd(y, m, d);
        Assert.Equal(ReferenceDays(y, m, d), date.Days);
        date.Deconstruct(out int yy, out int mm, out int dd);
        Assert.Equal((y, m, d), (yy, mm, dd));
        Assert.Equal(y, date.Year);
        Assert.Equal(m, date.Month);
        Assert.Equal(d, date.Day);
    }

    [Fact]
    public void EveryDay_From800To1500_MatchesReferenceAndRoundTrips()
    {
        var julian = new JulianCalendar();
        int expectedDays = GameDate.FromYmd(800, 1, 1).Days;
        for (int y = 800; y <= 1500; y++)
        {
            for (int m = 1; m <= 12; m++)
            {
                int dim = julian.GetDaysInMonth(y, m);
                Assert.Equal(dim, GameDate.DaysInMonth(y, m));
                for (int d = 1; d <= dim; d++)
                {
                    GameDate date = GameDate.FromYmd(y, m, d);
                    Assert.Equal(expectedDays, date.Days);
                    date.Deconstruct(out int yy, out int mm, out int dd);
                    if (yy != y || mm != m || dd != d)
                    {
                        Assert.Fail($"{y}-{m}-{d} decomposed as {yy}-{mm}-{dd}");
                    }

                    expectedDays++;
                }
            }
        }
    }

    [Theory]
    [InlineData(900, true)]
    [InlineData(1100, true)]
    [InlineData(1066, false)]
    [InlineData(868, true)]
    public void LeapYears_FollowJulianRule(int year, bool leap)
    {
        Assert.Equal(leap, GameDate.IsLeapYear(year));
    }

    [Theory]
    [InlineData(867, 2, 29)]
    [InlineData(867, 13, 1)]
    [InlineData(867, 0, 1)]
    [InlineData(867, 4, 31)]
    [InlineData(0, 1, 1)]
    [InlineData(10000, 1, 1)]
    public void Invalid_Throw(int y, int m, int d)
    {
        Assert.False(GameDate.IsValid(y, m, d));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => GameDate.FromYmd(y, m, d));
    }

    [Theory]
    [InlineData("0867-01-01", 867, 1, 1)]
    [InlineData("867-1-1", 867, 1, 1)]
    [InlineData("1066-09-01", 1066, 9, 1)]
    public void Parse_Valid(string text, int y, int m, int d)
    {
        Assert.Equal(GameDate.FromYmd(y, m, d), GameDate.Parse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0867")]
    [InlineData("0867-02-30")]
    [InlineData("0867-1a-01")]
    [InlineData("10000-01-01")]
    [InlineData("-867-01-01")]
    public void Parse_Invalid(string text)
    {
        Assert.False(GameDate.TryParse(text, out _));
        Assert.Throws<FormatException>(() => GameDate.Parse(text));
    }

    [Fact]
    public void Arithmetic()
    {
        GameDate start = GameDate.FromYmd(867, 1, 1);
        Assert.Equal(GameDate.FromYmd(867, 12, 31), start.AddDays(364));
        Assert.Equal(365, GameDate.FromYmd(868, 1, 1) - start);
        Assert.Equal(366, GameDate.FromYmd(869, 1, 1) - GameDate.FromYmd(868, 1, 1));
        Assert.Equal(GameDate.FromYmd(869, 2, 28), GameDate.FromYmd(868, 2, 29).AddYears(1));
        Assert.Equal(0, start.DayOfYear);
        Assert.Equal(181, GameDate.FromYmd(867, 7, 1).DayOfYear);
        Assert.Equal(17, start.YearsSince(GameDate.FromYmd(849, 7, 1)));
        Assert.Equal(18, start.YearsSince(GameDate.FromYmd(849, 1, 1)));
        Assert.True(start < start.AddDays(1));
        Assert.Equal(GameDate.StartOfYear(867), start);
        Assert.Equal(GameDate.FromYmd(867, 12, 31), GameDate.EndOfYear(867));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameDate(-1));
        Assert.Equal(1, start.CompareTo(null));
    }
}
