using MK.Core;
using MK.Sim.Life;

namespace MK.Sim.Tests.Life;

/// <summary>balance/demography.yaml: spec values (05 §5.6, 12 §1.4–1.5) and loader strictness.</summary>
public class DemographyTablesTests
{
    private static DemographyTables T => TestPaths.Demography;

    [Theory]
    [InlineData(0, 40)]
    [InlineData(2, 40)]
    [InlineData(3, 5)]
    [InlineData(15, 5)]
    [InlineData(16, 8)]
    [InlineData(39, 8)]
    [InlineData(40, 15)]
    [InlineData(49, 15)]
    [InlineData(50, 30)]
    [InlineData(60, 60)]
    [InlineData(70, 120)]
    [InlineData(80, 250)]
    [InlineData(105, 250)]
    public void AnnualMortality_MatchesSpecBands(int age, int perMille)
        => Assert.Equal(Fx.FromRatio(perMille, 1000), T.AnnualMortality(age));

    [Fact]
    public void HealthMultiplier_IsBasePowerOfPivotMinusHealth()
    {
        Assert.Equal(Fx.One, T.HealthMultiplier(Fx16.FromInt(5)));
        Assert.Equal(Fx.FromRatio(9, 4), T.HealthMultiplier(Fx16.FromInt(3)));
        Fx h7 = T.HealthMultiplier(Fx16.FromInt(7));
        Assert.InRange(h7.Raw, Fx.FromRatio(4444, 10000).Raw, Fx.FromRatio(4445, 10000).Raw);

        // Between whole values the multiplier is monotone.
        Assert.True(T.HealthMultiplier(Fx16.FromRatio(11, 2)) < Fx.One);
        Assert.True(T.HealthMultiplier(Fx16.FromRatio(11, 2)) > h7);
    }

    [Fact]
    public void MonthlyDeathChance_IsAnnualOverTwelve_AndCapped()
    {
        Assert.Equal(Fx.FromRatio(8, 1000) / 12, T.MonthlyDeathChance(30, Fx16.FromInt(5)));
        Assert.Equal(Fx.One, T.MonthlyDeathChance(90, Fx16.FromInt(-20)));
    }

    [Fact]
    public void LifeExpectancyAt25_IsInSpecCorridor()
    {
        // 05 §5.6 sanity: an adult of health 5 at 25 lives on average to about 60.
        Fx alive = Fx.One;
        Fx expected = Fx.Zero;
        for (int age = 25; age < 120; age++)
        {
            Fx q = T.AnnualMortality(age);
            alive *= Fx.One - q;
            expected += alive;
        }

        int e = 25 + expected.FloorToInt();
        Assert.InRange(e, 58, 64);
    }

    [Fact]
    public void ConceptionChance_FollowsSpecFormula()
    {
        Assert.Equal(Fx.FromRatio(25, 1000), T.MonthlyConceptionChance(25, 50, 50));
        Assert.Equal(Fx.FromRatio(25, 1000) * 2, T.MonthlyConceptionChance(25, 100, 50));
        Assert.Equal(Fx.FromRatio(25, 1000) * Fx.FromRatio(2, 5), T.MonthlyConceptionChance(41, 50, 50));
        Assert.Equal(Fx.Zero, T.MonthlyConceptionChance(15, 50, 50));
        Assert.Equal(Fx.Zero, T.MonthlyConceptionChance(46, 50, 50));
    }

    [Fact]
    public void OtherSpecValues()
    {
        Assert.Equal(105, T.MalePer100Female);
        Assert.Equal(280, T.PregnancyDays);
        Assert.Equal(12, T.CooldownMonths);
        Assert.Equal(16, T.MarriageMinAge);
        Assert.Equal((14, 48, 15), (T.HistMotherMinAge, T.HistMotherMaxAge, T.HistFatherMinAge));
        Assert.Equal((20, 18, 35), (T.InferredAgeMale, T.InferredAgeFemale, T.InferredAgeBishop));
        Assert.Equal((60, 30, 10), (T.NameAncestorPercent, T.NameLeitPercent, T.NamePoolPercent));
        Assert.Equal(new[] { 3, 2, 1 }, T.NameBandWeights);
        Assert.Equal(100, T.NameAttestedSlackYears);
        Assert.True(T.MatchIncludeHistorical);
        Assert.Equal((18, 35, 6), (T.TimePersonMinAge, T.TimePersonMaxAge, T.TimePersonCourtMaxAdults)); // 09 §C.0.3
        Assert.True(T.PopulationHardCap < WorldInvariants.MaxLivingCharacters); // 07 §16.2 INV-POP
    }

    [Fact]
    public void Loader_RejectsUnknownKeys_AndWrongSchema()
    {
        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, DemographyLoader.FileName));
        Assert.Throws<DemographyLoadException>(() => DemographyLoader.Parse(yaml + "\nsurprise: 1\n", "x.yaml"));
        Assert.Throws<DemographyLoadException>(() => DemographyLoader.Parse(yaml.Replace("mk.balance.demography/2", "mk.balance.demography/9"), "x.yaml"));
    }

    /// <summary>12 §1.5.5: in game, marriage from 16 for both; the loader refuses a lower marriage age.</summary>
    [Fact]
    public void Loader_RejectsMarriageBelow16()
    {
        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, DemographyLoader.FileName));
        string low = yaml.Replace("  min_age: 16                           # 12 §1.5.5", "  min_age: 15                           # 12 §1.5.5", StringComparison.Ordinal);
        Assert.NotEqual(yaml, low);
        Assert.Throws<DemographyLoadException>(() => DemographyLoader.Parse(low, "x.yaml"));
    }
}
