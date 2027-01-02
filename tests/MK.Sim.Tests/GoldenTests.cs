using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Synthetic;

namespace MK.Sim.Tests;

/// <summary>
/// Scripted golden scenario (SIM-07, 07 §16.3): synthetic world, seed 42, 10 years from 867-01-01, a test-only
/// RNG system that touches every character monthly, and a fixed list of commands (applied and rejected).
/// </summary>
internal static class GoldenScenario
{
    internal const ulong Seed = 42;
    internal static readonly GameDate Start = GameDate.FromYmd(867, 1, 1);
    internal static readonly GameDate End = GameDate.FromYmd(877, 1, 1);

    internal static (Simulation Sim, SyntheticWorld S) Create(ulong seed = Seed)
    {
        SyntheticWorld s = SyntheticWorldBuilder.Build(seed, TestPaths.Balance);
        var sim = new Simulation(s.World, TestPaths.Balance) { CheckInvariantsEveryTick = true };
        sim.CharacterMonthly.Add(new StressNoiseSystem());
        return (sim, s);
    }

    /// <summary>Advances to <paramref name="end"/>, submitting the scripted commands on their days.</summary>
    internal static void RunScripted(Simulation sim, SyntheticWorld s, GameDate end, int batch = 1)
    {
        var script = new List<(GameDate Day, Func<Command> Make)>
        {
            (GameDate.FromYmd(868, 3, 10), () => new SetTaxLevelCommand(s.Kings[0], VassalContract.Treasury)),
            (GameDate.FromYmd(869, 6, 1), () => new SetTaxLevelCommand(s.Kings[0], VassalContract.Banners)), // cooldown → rejected
            (GameDate.FromYmd(870, 2, 15), () => new GrantTitleCommand(s.Dukes[0], s.DukeCounties[0][1], s.Courtiers[FirstChildIndex(s, s.Dukes[0])])),
            (GameDate.FromYmd(870, 2, 15), () => new SetTaxLevelCommand(s.Dukes[1], VassalContract.Banners)),
            (GameDate.FromYmd(871, 7, 4), () => new GrantTitleCommand(s.Counts[0], s.World.Characters.Get(s.Counts[0]).PrimaryTitle, s.Courtiers[0])), // primary → rejected
            (GameDate.FromYmd(873, 3, 11), () => new SetTaxLevelCommand(s.Kings[0], VassalContract.Balance)),
        };

        int next = 0;
        while (sim.World.Date < end)
        {
            while (next < script.Count && script[next].Day == sim.World.Date)
            {
                sim.Submit(script[next].Make());
                next++;
            }

            // Batch size must not skip a scripted day (a host would also stop at the player's input).
            int days = Math.Min(batch, end - sim.World.Date);
            if (next < script.Count && script[next].Day > sim.World.Date)
            {
                days = Math.Min(days, script[next].Day - sim.World.Date);
            }

            sim.AdvanceDays(days);
        }
    }

    private static int FirstChildIndex(SyntheticWorld s, CharacterId parent)
    {
        for (int i = 0; i < s.Courtiers.Count; i++)
        {
            if (s.World.Characters.Get(s.Courtiers[i]).Father == parent)
            {
                return i;
            }
        }

        throw new InvalidOperationException("no child");
    }

    /// <summary>Test-only monthly system: random walk of stress from a counter RNG keyed by (character, day).</summary>
    internal sealed class StressNoiseSystem : ICharacterMonthlySystem
    {
        private const ulong Stream = 0x5445_5354_5354_5253UL; // "TESTSTRS"

        public string Name => "test_stress_noise";

        public void Run(World world, CharacterId character, in TickContext ctx)
        {
            var rng = Rng.For(ctx.Seed, Stream, character.Packed, (ulong)ctx.Date.Days);
            ref CharacterRow c = ref world.Characters.Get(character);
            c.Stress = (short)Math.Clamp(c.Stress + rng.NextInt(-3, 4), 0, 300);
        }
    }
}

public class GoldenTests
{
    private static string GoldenFile => Path.Combine(TestPaths.GoldenDir, "synthetic_seed42_10y.txt");

    private static (List<KeyValuePair<int, ulong>> Years, ulong Final, string Journal) Run(int batch, ulong seed = GoldenScenario.Seed)
    {
        var (sim, s) = GoldenScenario.Create(seed);
        GoldenScenario.RunScripted(sim, s, GoldenScenario.End, batch);
        return (sim.YearHashes.ToList(), sim.World.ComputeHash(), sim.Journal.ToText());
    }

    [Fact]
    public void TwoRuns_SameSeed_SameHashes()
    {
        var a = Run(1);
        var b = Run(1);
        Assert.Equal(10, a.Years.Count);
        Assert.Equal(a.Years, b.Years);
        Assert.Equal(a.Final, b.Final);
        Assert.Equal(a.Journal, b.Journal);
    }

    [Fact]
    public void StepAndBatch_SameHashes()
    {
        var step = Run(1);
        var batch = Run(30);
        var big = Run(400);
        Assert.Equal(step.Years, batch.Years);
        Assert.Equal(step.Years, big.Years);
        Assert.Equal(step.Final, big.Final);
    }

    [Fact]
    public void DifferentSeed_DifferentHashes()
    {
        Assert.NotEqual(Run(30).Final, Run(30, 43).Final);
    }

    [Fact]
    public void MatchesPinnedGolden()
    {
        // Changing this file is allowed only together with an intended rule change (07 §16.3): regenerate by copying
        // the "actual" block from the failure message and explain the reason in the PR.
        var r = Run(30);
        string actual = Format(r.Years, r.Final);
        string expected = File.Exists(GoldenFile) ? File.ReadAllText(GoldenFile).Replace("\r\n", "\n") : "(missing)";
        Assert.True(expected == actual, "Golden hash mismatch.\n--- expected (" + GoldenFile + ")\n" + expected + "\n--- actual\n" + actual);
    }

    [Fact]
    public void Scenario_ExercisesEconomyAndCommands()
    {
        var (sim, s) = GoldenScenario.Create();
        GoldenScenario.RunScripted(sim, s, GoldenScenario.End, 30);
        Assert.Equal(4, sim.Journal.Entries.Count(e => e.Status == CommandStatus.Applied));
        Assert.Equal(2, sim.Journal.Entries.Count(e => e.Status == CommandStatus.Rejected));
        World w = sim.World;
        foreach (CharacterId k in s.Kings)
        {
            Assert.True(w.Rulers.Get(k).LastVassalIncome > Fx.Zero);
            Assert.True(w.Rulers.Get(k).Prestige > Fx.Zero);
        }

        int developed = 0;
        foreach (CountyId c in w.Counties)
        {
            Assert.Equal(100, w.Counties.Get(c).Control); // all recovered within 10 years
            developed += w.Counties.Get(c).DevelopmentProgress > Fx.Zero ? 1 : 0;
        }

        Assert.True(developed > 0);
    }

    private static string Format(List<KeyValuePair<int, ulong>> years, ulong final)
    {
        var sb = new StringBuilder();
        sb.Append("scenario: synthetic_default_seed_42\n");
        sb.Append("start: ").Append(GoldenScenario.Start).Append('\n');
        sb.Append("years: 10\n");
        sb.Append("commands: scripted (GoldenScenario.RunScripted)\n");
        sb.Append("expect_hash:\n");
        foreach (var kv in years)
        {
            sb.Append("  ").Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append(": 0x").Append(kv.Value.ToString("X16", CultureInfo.InvariantCulture)).Append('\n');
        }

        sb.Append("final: 0x").Append(final.ToString("X16", CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }
}
