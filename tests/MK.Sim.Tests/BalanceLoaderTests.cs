using MK.Core;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Tests;

/// <summary>ECO-01: balance/* tables load strictly and carry the numbers of 11 §19, §4.1, §4.3.</summary>
public class BalanceLoaderTests
{
    private static string Read(string name) => File.ReadAllText(Path.Combine(TestPaths.BalanceDir, name));

    [Fact]
    public void RepositoryTables_Load()
    {
        BalanceTables b = TestPaths.Balance;
        Assert.Equal(5, b.Holdings.Count);
        Assert.Equal(10, b.Terrains.Count);
        Assert.Equal("plains", b.Terrain(0).Id); // default CountyRow.Terrain
        Assert.Equal("feudal", b.Government(0).Id); // default RulerRow.Government
        Assert.True(b.Buildings.Count >= 6);
    }

    [Fact]
    public void Numbers_MatchSpecAppendix()
    {
        BalanceTables b = TestPaths.Balance;
        Assert.Equal(Fx.Parse("0.6"), b.Holding(HoldingKind.Castle).Tax);
        Assert.Equal(Fx.Parse("1.0"), b.Holding(HoldingKind.Town).Tax);
        Assert.Equal(Fx.Parse("0.4"), b.Holding(HoldingKind.Temple).Tax);
        Assert.Equal(Fx.Parse("0.3"), b.Holding(HoldingKind.Hillfort).Tax);
        Assert.Equal(Fx.Parse("0.2"), b.Holding(HoldingKind.Camp).Tax);
        Assert.Equal(300, b.Holding(HoldingKind.Castle).Levy);
        Assert.Equal(Fx.Parse("1.25"), b.Terrain(b.TerrainIndex("floodplain")).Tax);
        Assert.Equal(30, b.Terrain(b.TerrainIndex("desert")).DevelopmentLimit);

        EconomyConstants e = b.Economy;
        Assert.Equal(Fx.Parse("0.01"), e.DevelopmentTaxPerPoint);
        Assert.Equal(Fx.Parse("0.002"), e.LevyUpkeepPerMan);
        Assert.Equal(Fx.Parse("0.20"), b.Government(0).VassalTax[(int)VassalContract.Balance]);
        Assert.Equal(Fx.Parse("0.30"), b.Government(0).VassalTax[(int)VassalContract.Treasury]);
        Assert.Equal(Fx.Parse("0.10"), b.Government(0).VassalTax[(int)VassalContract.Banners]);
        Assert.Equal(Fx.Parse("1.8"), e.RetinueUpkeep[(int)RegimentKind.HeavyCavalry]);
        Assert.Equal(Fx.Parse("0.05"), e.CourtRate[(int)CourtPomp.Proper]);
        Assert.Equal(Fx.Parse("1.5"), e.CourtRankMultiplier[(int)TitleTier.Kingdom]);
        Assert.Equal(Fx.Zero, e.CourtRankMultiplier[(int)TitleTier.None]);
    }

    [Theory]
    [InlineData(867, "1")]
    [InlineData(999, "1")]
    [InlineData(1000, "1")]
    [InlineData(1005, "1.05")]
    [InlineData(1066, "1.1")]
    [InlineData(1200, "1.35")]
    [InlineData(1300, "1.5")]
    [InlineData(1347, "1.5")] // 11 §4.7 (R-07): the plague step starts in 1348
    [InlineData(1348, "1.5")] // ramp of 2 years: 1.5 → 1.6 → 1.7
    [InlineData(1349, "1.6")]
    [InlineData(1350, "1.7")]
    [InlineData(1405, "1.65")]
    [InlineData(1453, "1.6")]
    public void PriceIndex_FollowsSteps(int year, string expected)
    {
        Fx actual = TestPaths.Balance.Economy.PriceIndexAt(year);
        Assert.True(Fx.Abs(actual - Fx.Parse(expected)) <= Fx.FromRatio(1, 1_000_000), $"{year}: {actual}");
    }

    [Fact]
    public void EraGrowth_Lookup()
    {
        EconomyConstants e = TestPaths.Balance.Economy;
        Assert.Equal(Fx.Parse("0.8"), e.EraGrowthAt(867));
        Assert.Equal(Fx.Parse("1.4"), e.EraGrowthAt(1066));
        Assert.Equal(Fx.Zero, e.EraGrowthAt(1348));
    }

    [Fact]
    public void UnknownYamlKey_IsRejectedWithLine()
    {
        string yaml = Read("economy.yaml").Replace("  development_tax_per_point: 0.01", "  development_tax_per_point: 0.01\n  typo_key: 1");
        var ex = Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseEconomy(yaml, "economy.yaml"));
        Assert.Contains("taxes.typo_key", ex.Message);
        Assert.StartsWith("economy.yaml:", ex.Message);
    }

    [Fact]
    public void MissingYamlKey_IsRejected()
    {
        string yaml = Read("economy.yaml").Replace("  levy_upkeep_per_man: 0.002", string.Empty);
        var ex = Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseEconomy(yaml, "economy.yaml"));
        Assert.Contains("expenses.levy_upkeep_per_man", ex.Message);
    }

    [Fact]
    public void FloatingPointSyntax_IsRejected()
    {
        string yaml = Read("economy.yaml").Replace("levy_upkeep_per_man: 0.002", "levy_upkeep_per_man: 2e-3");
        Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseEconomy(yaml, "economy.yaml"));
    }

    [Fact]
    public void CsvRowWithoutOwner_IsRejected()
    {
        string csv = Read("holdings.csv").Replace("castle,0.6,300,4,0,economy_designer", "castle,0.6,300,4,0,");
        var ex = Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseHoldings(csv, "holdings.csv"));
        Assert.Contains("owner", ex.Message);
    }

    [Fact]
    public void CsvOutOfOrderIndex_IsRejected()
    {
        string csv = Read("terrain.csv").Replace("1,floodplain", "7,floodplain");
        Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseTerrains(csv, "terrain.csv"));
    }

    [Fact]
    public void CsvUnknownColumn_IsRejected()
    {
        string csv = Read("governments.csv").Replace("retinue_gold_mult,owner", "retinue_gold_mult,owner_typo");
        Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseGovernments(csv, "governments.csv"));
    }

    [Fact]
    public void FractionAboveOne_IsRejected()
    {
        string csv = Read("governments.csv").Replace("0,feudal,0.30", "0,feudal,1.30");
        Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseGovernments(csv, "governments.csv"));
    }

    [Fact]
    public void EveryCsvRowHasOwnerAndSource()
    {
        foreach (string f in Directory.GetFiles(TestPaths.BalanceDir, "*.csv"))
        {
            string[] lines = File.ReadAllLines(f).Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#')).ToArray();
            string[] header = lines[0].Split(',');
            int owner = Array.IndexOf(header, "owner");
            int source = Array.IndexOf(header, "source");
            Assert.True(owner >= 0 && source >= 0, f);
            foreach (string l in lines.Skip(1))
            {
                string[] cells = l.Split(',');
                Assert.False(string.IsNullOrWhiteSpace(cells[owner]), f + ": " + l);
                Assert.False(string.IsNullOrWhiteSpace(cells[source]), f + ": " + l);
            }
        }
    }
}
