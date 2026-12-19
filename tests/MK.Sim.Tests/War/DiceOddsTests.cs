using System;
using MK.Core;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §5.9–5.10, §14 «DiceOddsTests»: the exact odds reproduce the calibration table (Дух 8 : 8, weights 1/2/1, no cards),
/// the weight of tactics and of Дух, rise with M and with Дух, and agree with a Monte-Carlo of the same rounds.
/// </summary>
public class DiceOddsTests
{
    private static readonly int[] Weights = { 1, 2, 1 };

    internal static double D(Fx f) => (double)f.Raw / Fx.OneRaw;

    private static double P(int m, int sa = 0, int sb = 0, int sc = 0, int ma = 8, int md = 8, bool hold = false)
    {
        Span<int> signs = stackalloc int[3] { sa, sb, sc };
        return D(DiceOdds.P(m, signs, ma, md, Weights, hold));
    }

    [Theory]
    [InlineData(-5, 17.3)]
    [InlineData(-2, 33.5)]
    [InlineData(0, 47.0)]
    [InlineData(2, 60.8)]
    [InlineData(3, 67.2)]
    [InlineData(5, 78.5)]
    [InlineData(8, 90.5)]
    [InlineData(10, 95.3)]
    public void CalibrationTable_5_9(int m, double expected)
    {
        Assert.InRange(P(m) * 100, expected - 0.5, expected + 0.5);
    }

    [Fact]
    public void Tactics_AndMorale_5_9()
    {
        Assert.InRange(P(0, sa: 1) * 100, 52.6, 53.6);           // благой знак в Сшибке
        Assert.InRange(P(0, 1, 1, 1) * 100, 72.0, 73.0);         // во всех кругах
        Assert.InRange(P(0, sa: -1) * 100, 40.3, 41.3);          // дурной знак в Сшибке
        Assert.InRange(P(10, ma: 10, md: 8) * 100, 94.0, 100.0); // sanity: both help
        Assert.InRange(P(0, ma: 10, md: 8) * 100, 58.6, 59.6);
        Assert.InRange(P(0, ma: 10, md: 6) * 100, 70.4, 71.4);
        Assert.InRange(P(0, ma: 8, md: 10) * 100, 34.3, 35.3);
    }

    [Fact]
    public void CardInOneRound_5_9()
    {
        // +2 only in «Сеча»: the rounds carry their own mods.
        var input = new OddsInput { Rounds = 3, MoraleA = 8, MoraleD = 8 };
        input.Set(0, default, default, 1);
        input.Set(1, new RoundSide { Mod = 2 }, default, 2);
        input.Set(2, default, default, 1);
        Assert.InRange(D(DiceOdds.P(input)) * 100, 53.9, 54.9);
        Assert.InRange(P(2) * 100, 60.3, 61.3); // +2 во всех кругах = M 2
    }

    [Fact]
    public void Odds_RiseWithM_AndWithMorale()
    {
        double last = -1;
        for (int m = -12; m <= 12; m++)
        {
            double p = P(m);
            Assert.True(p > last, "M " + m);
            last = p;
        }

        last = -1;
        for (int ma = 2; ma <= 12; ma++)
        {
            double p = P(0, ma: ma, md: 8);
            Assert.True(p >= last, "Дух " + ma);
            last = p;
        }

        // «Удержать место сечи»: a tie of Дух at the end goes to the attacker.
        Assert.True(P(0, hold: true) > P(0));
    }

    [Fact]
    public void ExactOdds_AgreeWithMonteCarlo()
    {
        foreach (int m in new[] { -4, 0, 3 })
        {
            int won = 0;
            const int n = 30000;
            for (int i = 0; i < n; i++)
            {
                DiceKey key = DiceKey.Sandbox(77, (ulong)((m + 10) * 1000003L + i));
                int a = 8;
                int d = 8;
                int winner = 0;
                for (int r = 0; r < 3 && winner == 0; r++)
                {
                    int da = Dice.D20(key, Dice.Slot(r, Dice.Main), 0);
                    int dd = Dice.D20(key, Dice.Slot(r, Dice.Main), 1);
                    RoundMath.Resolve(da, dd, new RoundSide { Mod = m }, default, Weights[r], out int la, out int ld);
                    a -= la;
                    d -= ld;
                    if (a <= 0 || d <= 0)
                    {
                        winner = RoundMath.ByBreak(a, d);
                    }
                }

                if (winner == 0)
                {
                    winner = RoundMath.ByMorale(a, d, false, false);
                }

                won += winner > 0 ? 1 : 0;
            }

            Assert.InRange((double)won / n, P(m) - 0.015, P(m) + 0.015);
        }
    }

    [Fact]
    public void Odds_AreCachedAndPure()
    {
        Fx a = DiceOdds.P(3, stackalloc int[3] { 1, 0, -1 }, 9, 7, Weights, false);
        Fx b = DiceOdds.P(3, stackalloc int[3] { 1, 0, -1 }, 9, 7, Weights, false);
        Assert.Equal(a, b);
        Assert.InRange(a, Fx.Zero, Fx.One);
    }
}
