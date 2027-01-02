using System.Globalization;
using System.Text;
using MK.Core;
using MK.Sim.Life;
using MK.Sim.Loading;

namespace MK.Sim.Tests;

/// <summary>
/// Golden test "bi-867, seed 42, 10 years" (SIM-07, 07 §16.3): the day-0 world from content/bi-867 with the
/// balance tables of balance/ and the life cycle in the default «Летопись» mode (DYN-01, the same run as
/// <c>mk-sim --scenario bi-867</c>), no commands, hashed every 1 January. Any change of content, balance, loader or
/// rules changes the hashes; update the golden file only together with the intended change (docs/dev/README.md,
/// "Golden-тесты"): run with MK_UPDATE_GOLDEN=1 or copy the "actual" block from the failure message.
/// </summary>
public class Bi867GoldenTests
{
    internal const ulong Seed = 42;
    internal const int Years = 10;

    private static string GoldenFile => Path.Combine(TestPaths.GoldenDir, "bi867_seed42_10y.txt");

    internal static (List<KeyValuePair<int, ulong>> Years, ulong Day0, ulong Final, Simulation Sim) Run(ulong seed = Seed, int batch = 30, bool checkInvariants = false, int years = Years)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        ulong day0 = lw.World.ComputeHash();
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life)) { CheckInvariantsEveryTick = checkInvariants };
        GameDate end = GameDate.FromYmd(lw.World.Date.Year + years, 1, 1);
        while (sim.World.Date < end)
        {
            sim.AdvanceDays(Math.Min(batch, end - sim.World.Date));
        }

        return (sim.YearHashes.ToList(), day0, sim.World.ComputeHash(), sim);
    }

    internal static string Format(List<KeyValuePair<int, ulong>> years, ulong day0, ulong final)
    {
        var sb = new StringBuilder();
        sb.Append("scenario: bi-867\n");
        sb.Append("seed: ").Append(Seed.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("start: 0867-01-01\n");
        sb.Append("years: ").Append(Years.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("commands: none\n");
        sb.Append("day0: 0x").Append(day0.ToString("X16", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("expect_hash:\n");
        foreach (var kv in years)
        {
            sb.Append("  ").Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append(": 0x").Append(kv.Value.ToString("X16", CultureInfo.InvariantCulture)).Append('\n');
        }

        sb.Append("final: 0x").Append(final.ToString("X16", CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }

    [Fact]
    public void MatchesPinnedGolden()
    {
        var r = Run();
        string actual = Format(r.Years, r.Day0, r.Final);
        if (Environment.GetEnvironmentVariable("MK_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(GoldenFile, actual);
            return;
        }

        string expected = File.Exists(GoldenFile) ? File.ReadAllText(GoldenFile).Replace("\r\n", "\n") : "(missing)";
        Assert.True(
            expected == actual,
            "bi-867 golden hash mismatch. If the change is intended, run `MK_UPDATE_GOLDEN=1 dotnet test --filter Bi867GoldenTests` "
            + "and explain the reason in the PR (07 §16.3).\n--- expected (" + GoldenFile + ")\n" + expected + "\n--- actual\n" + actual);
    }

    [Fact]
    public void TwoRuns_SameSeed_SameHashes_StepEqualsBatch()
    {
        var step = Run(batch: 1);
        var batch = Run(batch: 400);
        Assert.Equal(Years, step.Years.Count);
        Assert.Equal(step.Years, batch.Years);
        Assert.Equal(step.Final, batch.Final);
    }

    [Fact]
    public void TenYears_KeepInvariants_AndTreasuriesMove()
    {
        var r = Run(checkInvariants: true);
        World w = r.Sim.World;
        Assert.Equal(GameDate.FromYmd(877, 1, 1), w.Date);
        int positive = 0;
        foreach (var id in w.Rulers)
        {
            positive += w.Rulers.Get(id).Gold > Fx.Zero ? 1 : 0;
        }

        Assert.True(positive > 10, "most rulers should end with gold, got " + positive);
    }
}
