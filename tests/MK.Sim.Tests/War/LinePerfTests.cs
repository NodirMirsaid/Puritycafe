using System;
using System.Diagnostics;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 22 §17 (пакет 2): the price of the one forecast and of a battle «без стола» in the world — the whole call, with the
/// setup built from the armies. The budget of the forecast is 500 µs; the instant battle is measured and printed (its 40 µs
/// was an estimate). The assertions stand at ten times the budget: the machine of the tests is shared.
/// </summary>
public class LinePerfTests
{
    private static double Micro(Stopwatch sw, int n) => sw.Elapsed.TotalMilliseconds * 1000.0 / n;

    [Fact]
    public void Forecast_And_InstantBattle_StayWithinTenTimesTheirBudget()
    {
        var x = WarWorld.Build();
        WarRules r = WarWorld.Rules;
        WarId war = x.DeclareDeJure();
        ArmyId mine = x.Army(x.A, x.A2, 700, 200, x.A);
        x.Army(x.A, x.A2, 600);
        x.Army(x.A, x.A2, 500);
        x.Army(x.B, x.A2, 500, 0, x.B);
        x.Army(x.B, x.A2, 400);
        x.Army(x.B, x.A2, 300);
        x.W.Armies.Get(mine).SetNoble(0, x.Knight);
        var att = new BattleSide();
        var def = new BattleSide();
        Battles.Gather(x.W, r, war, WarSide.Attacker, x.A2, true, att);
        Battles.Gather(x.W, r, war, WarSide.Defender, x.A2, true, def);

        // A battle of three columns, not a Стычка: the forecast of one column costs a tenth of this.
        LineSetup shape = LineWorld.Build(x.W, r, war, x.A2, att, def, DiceKey.Sandbox(1, 1), -1, false);
        Assert.False(shape.Skirmish);
        Assert.Equal(LineRules.MaxColumns, shape.State.Columns);
        Fx sink = Fx.Zero;
        for (int i = 0; i < 200; i++)
        {
            sink += WarForecasts.Line(x.W, r, war, x.A2, att, def, WarSide.Defender).Chance;
            sink += LineAftermath.ResolveInstant(x.W, LineWorld.Build(x.W, r, war, x.A2, att, def, DiceKey.Sandbox(5, (ulong)i), -1, false), new LineBattleRecord()).LoserShare;
        }

        // The forecast as the AI asks it: every call a new pair of armies (the men differ, so no stored answer helps).
        const int nForecast = 300;
        var sw = new Stopwatch();
        for (int i = 0; i < nForecast; i++)
        {
            x.W.Armies.Get(mine).LevyMen = 400 + (i * 7);
            x.W.Armies.Get(mine).RecountMen();
            Battles.Gather(x.W, r, war, WarSide.Attacker, x.A2, true, att);
            sw.Start();
            sink += WarForecasts.Line(x.W, r, war, x.A2, att, def, WarSide.Defender).Chance;
            sw.Stop();
        }

        double forecast = Micro(sw, nForecast);

        const int nBattles = 1000;
        sw.Reset();
        for (int i = 0; i < nBattles; i++)
        {
            DiceKey key = DiceKey.Sandbox(11, (ulong)i);
            sw.Start();
            LineSetup s = LineWorld.Build(x.W, r, war, x.A2, att, def, key, -1, false);
            LineOutcome o = LineAftermath.ResolveInstant(x.W, s, new LineBattleRecord());
            sw.Stop();
            sink += o.LoserShare;
        }

        double instant = Micro(sw, nBattles);
        Assert.True(sink != Fx.FromInt(-1));
        Console.WriteLine("perf: forecast (Build + Deploy + LineOdds) " + forecast.ToString("F1") + " µs, instant battle (Build + ResolveInstant) " + instant.ToString("F1") + " µs");
        Assert.True(forecast <= 5000, "the forecast took " + forecast.ToString("F1") + " µs (budget 500)");
        Assert.True(instant <= 5000, "the instant battle took " + instant.ToString("F1") + " µs (measured, no budget yet)");
    }
}
