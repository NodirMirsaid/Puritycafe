using System;
using System.Diagnostics;
using MK.Core;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// R6, 19 §14 budgets: the exact odds ≤ 50 µs and an instant battle ≤ 20 µs after warm-up. CI machines are slow and noisy,
/// so the asserts allow ten times the budget (a regression by an order of magnitude still fails); the measured times are
/// written to the test output for the dev notes.
/// </summary>
[Trait("Category", "Perf")]
public class DicePerfTests
{
    private static readonly int[] Weights = { 1, 2, 1 };

    private static double Micro(Stopwatch sw, int n) => sw.Elapsed.TotalMilliseconds * 1000.0 / n;

    [Fact]
    public void Odds_And_ResolveInstant_StayWithinTenTimesTheirBudget()
    {
        Span<int> signs = stackalloc int[3] { 1, 0, -1 };
        Fx sink = Fx.Zero;
        for (int i = 0; i < 200; i++)
        {
            sink += DiceOdds.P(i % 9 - 4, signs, 9, 7, Weights, (i & 1) == 0);
        }

        const int nOdds = 2000;
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < nOdds; i++)
        {
            sink += DiceOdds.P(i % 9 - 4, signs, 6 + (i % 6), 6 + (i % 5), Weights, (i & 1) == 0);
        }

        sw.Stop();
        double odds = Micro(sw, nOdds);

        var t = new DiceTable();
        t.Unit(true, "u.fyrd", 1000).Unit(true, "u.thegns", 200).Unit(false, "u.crew", 900).Unit(false, "u.retinue", 120);
        BattleSetup s = t.Done();
        for (int i = 0; i < 100; i++)
        {
            DiceTable.Rekey(s, 7, (ulong)i);
            DiceBattle.ResolveInstant(s, new DiceRecord());
        }

        const int nBattles = 1000;
        sw.Restart();
        for (int i = 0; i < nBattles; i++)
        {
            DiceTable.Rekey(s, 11, (ulong)i);
            DiceBattle.ResolveInstant(s, new DiceRecord());
        }

        sw.Stop();
        double instant = Micro(sw, nBattles);

        Assert.True(sink != Fx.FromInt(-1));
        Assert.True(odds <= 500, "DiceOdds.P took " + odds.ToString("F1") + " µs (budget 50)");
        Assert.True(instant <= 200, "ResolveInstant took " + instant.ToString("F1") + " µs (budget 20)");
        Console.WriteLine("perf: DiceOdds.P " + odds.ToString("F2") + " µs, ResolveInstant " + instant.ToString("F2") + " µs");
    }
}
