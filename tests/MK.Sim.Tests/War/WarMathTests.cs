using MK.Core;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>Formula vectors of 05 §14 computed by hand (comments show the arithmetic).</summary>
public class WarMathTests
{
    private static WarRules R => WarWorld.Rules;

    private static void Near(double expected, Fx actual, double tolerance = 0.001)
        => Assert.True(System.Math.Abs(expected - double.Parse(actual.ToString(6), System.Globalization.CultureInfo.InvariantCulture)) <= tolerance, "expected " + expected + ", got " + actual.ToString(6));

    [Fact]
    public void Sqrt_KnownValues()
    {
        Assert.Equal(Fx.FromInt(2), WarMath.Sqrt(Fx.FromInt(4)));
        Near(1.414214, WarMath.Sqrt(Fx.FromInt(2)), 0.00001);
        Near(0.707107, WarMath.Sqrt(Fx.Half), 0.00001);
        Assert.Equal(Fx.Zero, WarMath.Sqrt(Fx.Zero));
    }

    [Fact]
    public void SiegeDays_SpecExample_Level2_2000Men_NoEngines_About64()
    {
        // 45 × 2 × √(1000 / 2000) × 1 × 1 = 90 × 0,707107 = 63,64 → «≈ 64 дня» (05 §14.7).
        Fx d = WarMath.SiegeDays(R, 2, 2000, false, 0);
        Near(63.6396, d, 0.01);
        Assert.Equal(64, d.CeilToInt());
    }

    [Fact]
    public void SiegeDays_EnginesMartialAndMinimumMen()
    {
        // Engines: × 0,75 → 47,73; martial 10: × 0,9 → 42,96.
        Near(47.7297, WarMath.SiegeDays(R, 2, 2000, true, 0), 0.01);
        Near(42.9567, WarMath.SiegeDays(R, 2, 2000, true, 10), 0.01);

        // 300 men count as 500: 45 × 1 × √2 = 63,64.
        Near(63.6396, WarMath.SiegeDays(R, 1, 300, false, 0), 0.01);

        // Level 1, 4000 men: 45 × √0,25 = 22,5.
        Near(22.5, WarMath.SiegeDays(R, 1, 4000, false, 0), 0.0001);
    }

    [Fact]
    public void BribeCost_Formula()
    {
        // 25 × 2 × 30 / 10 + 50 = 200.
        Assert.Equal(Fx.FromInt(200), WarMath.BribeCost(R, 2, 30));

        // 25 × 1 × 0 + 50 = 50.
        Assert.Equal(Fx.FromInt(50), WarMath.BribeCost(R, 1, 0));
    }

    [Fact]
    public void SupplyLimit_BaseDevelopmentTerrainAndWinter()
    {
        var plains = new CountyRow { Terrain = 0, Development = 10, Region = EconomicRegion.Europe };

        // (2000 + 10 × 60) × 1,0 = 2600 in June; × 0,5 in January (northern zone).
        Assert.Equal(Fx.FromInt(2600), WarMath.SupplyLimit(TestPaths.Balance, R, plains, 6));
        Assert.Equal(Fx.FromInt(1300), WarMath.SupplyLimit(TestPaths.Balance, R, plains, 1));
        Assert.Equal(Fx.FromInt(1300), WarMath.SupplyLimit(TestPaths.Balance, R, plains, 12));
        Assert.Equal(Fx.FromInt(2600), WarMath.SupplyLimit(TestPaths.Balance, R, plains, 3));

        // Hills (terrain.csv supply 0,8): 2000 × 0,8 = 1600; the Middle East has no winter.
        var hills = new CountyRow { Terrain = 2, Development = 0, Region = EconomicRegion.MiddleEast };
        Near(1600, WarMath.SupplyLimit(TestPaths.Balance, R, hills, 1));
    }

    [Fact]
    public void AttritionRate_TwoPercentPerStartedHalfOfExcess()
    {
        Fx limit = Fx.FromInt(2000);
        Assert.Equal(Fx.Zero, WarMath.AttritionRate(R, 2000, limit));

        // 2001: excess 0,0005 → 1 step → 2 %; 3000: excess 0,5 → 1 step; 3001 → 2 steps → 4 %; 6000: excess 2 → 4 steps → 8 %.
        Assert.Equal(Fx.FromRatio(2, 100), WarMath.AttritionRate(R, 2001, limit));
        Assert.Equal(Fx.FromRatio(2, 100), WarMath.AttritionRate(R, 3000, limit));
        Assert.Equal(Fx.FromRatio(4, 100), WarMath.AttritionRate(R, 3001, limit));
        Assert.Equal(Fx.FromRatio(8, 100), WarMath.AttritionRate(R, 6000, limit));
    }

    [Fact]
    public void Counters_Weighted_ByEnemyComposition()
    {
        int hc = UnitClass.Of(RegimentKind.HeavyCavalry);
        int sp = UnitClass.Of(RegimentKind.Spearmen);
        var allSpears = new int[UnitClass.Count];
        allSpears[sp] = 1000;
        var half = new int[UnitClass.Count];
        half[sp] = 500;
        half[UnitClass.Levy] = 500;

        // Heavy cavalry against spears: × 0,5 (05 §14.2); against half spears, half levy: 0,5 × 0,5 + 1 × 0,5 = 0,75.
        Assert.Equal(Fx.Half, WarMath.CounterFactor(R, hc, allSpears));
        Assert.Equal(Fx.FromRatio(3, 4), WarMath.CounterFactor(R, hc, half));

        // Spears against heavy cavalry: 1,5; nothing against an empty enemy: 1.
        var cav = new int[UnitClass.Count];
        cav[hc] = 100;
        Assert.Equal(Fx.FromRatio(3, 2), WarMath.CounterFactor(R, sp, cav));
        Assert.Equal(Fx.One, WarMath.CounterFactor(R, sp, new int[UnitClass.Count]));
    }

    [Fact]
    public void Power_LevyAndKnights()
    {
        var own = new int[UnitClass.Count];
        own[UnitClass.Levy] = 1000;
        var enemy = new int[UnitClass.Count];
        enemy[UnitClass.Levy] = 500;

        // 10 regiments × (10 + 10) / 2 × 1 = 100; knights with prowess 12 + 8: + 20 × 10 = 200 → 300.
        Assert.Equal(Fx.FromInt(100), WarMath.Power(R, own, enemy, 0));
        Assert.Equal(Fx.FromInt(300), WarMath.Power(R, own, enemy, 20));

        // 200 heavy cavalry against 1000 spears: 2 × (45 + 25) / 2 × 0,5 = 35.
        var hc = new int[UnitClass.Count];
        hc[UnitClass.Of(RegimentKind.HeavyCavalry)] = 200;
        var spears = new int[UnitClass.Count];
        spears[UnitClass.Of(RegimentKind.Spearmen)] = 1000;
        Assert.Equal(Fx.FromInt(35), WarMath.Power(R, hc, spears, 0));
    }

    [Fact]
    public void Advantage_RatioAndChance()
    {
        Assert.Equal(15, WarMath.CommanderAdvantage(R, 25, 3));
        Assert.Equal(-15, WarMath.CommanderAdvantage(R, 0, 20));
        Assert.Equal(4, WarMath.CommanderAdvantage(R, 10, 6));

        // 1 + 0,04 × 10 = 1,4; 1 + 0,04 × (−30) = −0,2 → floor 0,2.
        Near(1.4, WarMath.AdvantageMultiplier(R, 10));
        Near(0.2, WarMath.AdvantageMultiplier(R, -30));

        // R = 100 × 1,4 / (100 × 1) = 1,4.
        Near(1.4, WarMath.Ratio(R, Fx.FromInt(100), 10, Fx.FromInt(100), 0));

        // R²/(1+R²): R = 1 → 0,5; R = 2 → 0,8; R = 0,5 → 0,2.
        Assert.Equal(Fx.Half, WarMath.WinChance(Fx.One));
        Near(0.8, WarMath.WinChance(Fx.FromInt(2)), 0.00001);
        Near(0.2, WarMath.WinChance(Fx.Half), 0.00001);
        Assert.Equal(Fx.One, WarMath.WinChance(WarMath.Ratio(R, Fx.FromInt(10), 0, Fx.Zero, 0)));
    }

    [Fact]
    public void Forecast_Bands()
    {
        Assert.Equal(Forecast.SureVictory, WarMath.ForecastOf(Fx.FromRatio(80, 100)));
        Assert.Equal(Forecast.Victory, WarMath.ForecastOf(Fx.FromRatio(79, 100)));
        Assert.Equal(Forecast.Victory, WarMath.ForecastOf(Fx.FromRatio(60, 100)));
        Assert.Equal(Forecast.Even, WarMath.ForecastOf(Fx.FromRatio(59, 100)));
        Assert.Equal(Forecast.Even, WarMath.ForecastOf(Fx.FromRatio(40, 100)));
        Assert.Equal(Forecast.Defeat, WarMath.ForecastOf(Fx.FromRatio(39, 100)));
        Assert.Equal(Forecast.Defeat, WarMath.ForecastOf(Fx.FromRatio(20, 100)));
        Assert.Equal(Forecast.Rout, WarMath.ForecastOf(Fx.FromRatio(19, 100)));
    }

    [Fact]
    public void Casualties_PursuitMeleeAndPrestige()
    {
        // 30 % + 0,5 % × (100 − 0) / 10 = 35 %; screen 60 offsets: 30 % + 0,5 % × 4 = 32 %; cap 60 %.
        Near(0.35, WarMath.LoserLossShare(R, Fx.FromRatio(30, 100), Fx.FromInt(100), Fx.Zero));
        Near(0.32, WarMath.LoserLossShare(R, Fx.FromRatio(30, 100), Fx.FromInt(100), Fx.FromInt(60)));
        Near(0.6, WarMath.LoserLossShare(R, Fx.FromRatio(40, 100), Fx.FromInt(1000), Fx.Zero));

        // Melee: even battle 20 days, sure battle 1 day.
        Assert.Equal(20, WarMath.MeleeDays(R, Fx.Half));
        Assert.Equal(1, WarMath.MeleeDays(R, Fx.One));

        // Prestige: 10 + 0,02 × 1000 = 30; capped at 100; at least 10.
        Near(30, WarMath.VictoryPrestige(R, 1000));
        Assert.Equal(Fx.FromInt(100), WarMath.VictoryPrestige(R, 10000));
        Assert.Equal(Fx.FromInt(10), WarMath.VictoryPrestige(R, 0));
    }

    [Fact]
    public void WarScore_Parts()
    {
        // Battle: 100 / 1000 × 100 = 10; 500 / 1000 → 50 → cap 25.
        Assert.Equal(Fx.FromInt(10), WarMath.BattleScore(R, 100, 1000));
        Assert.Equal(Fx.FromInt(25), WarMath.BattleScore(R, 500, 1000));

        // Goal county: clamp(100 / N, 10, 40): N = 1 → 40, 4 → 25, 20 → 10.
        Assert.Equal(Fx.FromInt(40), WarMath.TargetCountyScore(R, 1));
        Assert.Equal(Fx.FromInt(25), WarMath.TargetCountyScore(R, 4));
        Assert.Equal(Fx.FromInt(10), WarMath.TargetCountyScore(R, 20));

        // Other county: 2 + 3 × development / 100.
        Assert.Equal(Fx.FromInt(2), WarMath.OtherCountyScore(R, 0));
        Assert.Equal(Fx.FromRatio(7, 2), WarMath.OtherCountyScore(R, 50));
        Assert.Equal(Fx.FromInt(5), WarMath.OtherCountyScore(R, 100));
    }

    [Fact]
    public void Ransom_11_7_6()
    {
        // 12 × МД12 10 × king 1,0 × ruler 1,0 = 120; duke heir: 12 × 10 × 0,5 × 0,5 = 30.
        Assert.Equal(Fx.FromInt(120), WarMath.Ransom(R, Fx.FromInt(10), TitleTier.Kingdom, R.RansomRuler));
        Assert.Equal(Fx.FromInt(30), WarMath.Ransom(R, Fx.FromInt(10), TitleTier.Duchy, R.RansomHeir));
        Assert.Equal(Fx.Zero, WarMath.Ransom(R, Fx.FromInt(-5), TitleTier.Kingdom, R.RansomRuler));
    }

    [Fact]
    public void Apportion_LargestRemainder_TiesByIndex()
    {
        var result = new int[3];
        WarMath.Apportion(10, new[] { 10, 10, 10 }, result);
        Assert.Equal(new[] { 4, 3, 3 }, result);

        WarMath.Apportion(7, new[] { 0, 5, 5 }, result);
        Assert.Equal(new[] { 0, 4, 3 }, result);

        var r2 = new int[2];
        WarMath.Apportion(30, new[] { 100, 200 }, r2);
        Assert.Equal(new[] { 10, 20 }, r2);
    }
}
