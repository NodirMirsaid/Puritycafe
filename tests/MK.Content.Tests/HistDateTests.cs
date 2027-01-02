using MK.Content.Dates;
using MK.Core;

namespace MK.Content.Tests;

public class HistDateTests
{
    private static (HistDate Date, List<KeyValuePair<string, string>> Problems) Resolve(string edtf, string? game = null, DateRule? rule = null, bool? assumption = null)
    {
        var problems = new List<KeyValuePair<string, string>>();
        HistDate d = HistDate.Resolve(EdtfParser.Parse(edtf), game == null ? null : GameDate.Parse(game), rule, assumption, problems);
        return (d, problems);
    }

    [Fact]
    public void Defaults_FollowEdtfRule()
    {
        var (d, p) = Resolve("0847~");
        Assert.Empty(p);
        Assert.Equal(GameDate.FromYmd(847, 7, 1), d.Game);
        Assert.Equal(DateRule.ApproxYear, d.Rule);
        Assert.True(d.IsAssumption);

        (d, p) = Resolve("0899-10-26");
        Assert.Empty(p);
        Assert.Equal(DateRule.Exact, d.Rule);
        Assert.False(d.IsAssumption);
    }

    [Fact]
    public void TraditionDay_WithExplicitGameDate_IsAccepted()
    {
        var (d, p) = Resolve("0871", "0871-04-23", DateRule.TraditionDay, true);
        Assert.Empty(p);
        Assert.Equal(GameDate.FromYmd(871, 4, 23), d.Game);
        Assert.Equal(DateRule.TraditionDay, d.Rule);
    }

    [Fact]
    public void ExplicitGameDate_WithoutRule_BecomesManual()
    {
        var (d, p) = Resolve("0871", "0871-04-23");
        Assert.Empty(p);
        Assert.Equal(DateRule.Manual, d.Rule);
        var (same, _) = Resolve("0871", "0871-07-01");
        Assert.Equal(DateRule.YearMid, same.Rule);
    }

    [Fact]
    public void GameDateOutsideEdtf_IsValC26()
    {
        var (_, p) = Resolve("0871", "0872-01-01", DateRule.Manual);
        Assert.Contains(p, x => x.Key == "VAL-C26");
    }

    [Fact]
    public void DerivedRule_WithoutAssumption_IsValC16()
    {
        var (_, p) = Resolve("0849", assumption: false);
        Assert.Contains(p, x => x.Key == "VAL-C16");
        (_, p) = Resolve("0849-03-01", assumption: false);
        Assert.Empty(p);
    }

    [Fact]
    public void MismatchedAutomaticRule_IsReported()
    {
        var (_, p) = Resolve("0849", rule: DateRule.Exact);
        Assert.Contains(p, x => x.Key == "LOAD-011");
        (_, p) = Resolve("0849", "0849-03-01", DateRule.YearMid);
        Assert.Contains(p, x => x.Key == "LOAD-011");
    }

    [Fact]
    public void ManualRules_RequireGameDate()
    {
        var (d, p) = Resolve("XXXX", rule: DateRule.Inferred);
        Assert.Contains(p, x => x.Key == "LOAD-011");
        Assert.Null(d.Game);
        (d, p) = Resolve("XXXX");
        Assert.Empty(p);
        Assert.Null(d.Game);
        Assert.Equal(DateRule.Inferred, d.Rule);
        (d, p) = Resolve("[..0871]", "0841-07-01", DateRule.Inferred);
        Assert.Empty(p);
        Assert.Equal(GameDate.FromYmd(841, 7, 1), d.Game);
    }

    [Theory]
    [InlineData(DateRule.Exact, "exact")]
    [InlineData(DateRule.MonthMid, "month_mid")]
    [InlineData(DateRule.YearMid, "year_mid")]
    [InlineData(DateRule.ApproxYear, "approx_year")]
    [InlineData(DateRule.UncertainYear, "uncertain_year")]
    [InlineData(DateRule.IntervalMid, "interval_mid")]
    [InlineData(DateRule.Inferred, "inferred")]
    [InlineData(DateRule.TraditionDay, "tradition_day")]
    [InlineData(DateRule.Manual, "manual")]
    public void RuleNames_RoundTrip(DateRule rule, string name)
    {
        Assert.Equal(name, HistDate.Name(rule));
        Assert.True(HistDate.TryParseRule(name, out DateRule parsed));
        Assert.Equal(rule, parsed);
    }

    [Fact]
    public void UnknownRuleName_IsRejected()
    {
        Assert.False(HistDate.TryParseRule("approx", out _));
        Assert.Equal("0847~ → 0847-07-01 (approx_year)", HistDate.FromEdtf(EdtfParser.Parse("0847~")).ToString());
    }
}
