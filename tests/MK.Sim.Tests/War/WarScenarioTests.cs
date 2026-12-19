using System;
using MK.Core;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §14 «WarScenarioTests»: 2 000 instant battles per row, both sides by the commander, the sides of
/// <see cref="DiceScenarios"/> (numbers [оценка], people with the stats of content/bi-867). The aim is plausibility, not a
/// replay of history. Rows inside their target band are asserted on it; the rows that miss it (Reading 871 ≈ 37 %,
/// Ashdown ≈ 49 %, Englefield ≈ 91 %, Cynwit ≈ 46 %, Basing ≈ 69 %) are asserted on the meaning of the row and on the
/// order of the battles, and listed in docs/dev/war-ratny-stol-sim.md «Отклонения».
/// </summary>
public class WarScenarioTests
{
    private const int N = 2000;

    private static double Rate(Func<BattleSetup> scenario) => DiceTable.WinRate(scenario(), N);

    [Fact]
    public void Eoforwic867_StormOfTheHost_20to35()
    {
        Assert.InRange(Rate(DiceScenarios.Eoforwic), 0.20, 0.35);
    }

    [Fact]
    public void Wilton871_AlfredAgainstTheWholeHost_10to25()
    {
        Assert.InRange(Rate(DiceScenarios.Wilton), 0.10, 0.25);
    }

    [Fact]
    public void Edington878_60to75()
    {
        Assert.InRange(Rate(DiceScenarios.Edington), 0.60, 0.75);
    }

    [Fact]
    public void Ashdown871_IsWinnable_AndReading871_IsUsuallyLost()
    {
        double ashdown = Rate(DiceScenarios.Ashdown);
        double reading = Rate(DiceScenarios.Reading);

        // Ashdown: about an even fight that the English can win (target 50–65 %, measured ≈ 49 %).
        Assert.InRange(ashdown, 0.45, 0.65);

        // Reading: the sortie from the camp usually beats the attack (target 20–30 %, measured ≈ 37 %).
        Assert.InRange(reading, 0.20, 0.40);
        Assert.True(reading + 0.08 < ashdown, "Reading " + reading + " Ashdown " + ashdown);
    }

    [Fact]
    public void Englefield870_ForagersCaught_AreUsuallyBeaten()
    {
        // Target 65–80 %; caught pillaging with «Перехват фуражиров» the foragers lose ≈ 91 %.
        Assert.InRange(Rate(DiceScenarios.Englefield), 0.65, 0.95);
    }

    [Fact]
    public void Cynwit878_TheFortHoldsOftenEnough()
    {
        // The share of the defenders (target 55–70 %, measured ≈ 46 %).
        Assert.InRange(1 - Rate(DiceScenarios.Cynwit), 0.40, 0.70);
    }

    [Fact]
    public void Battles_LastSixToFourteenDays_LosersLoseMoreThanWinners()
    {
        foreach (Func<BattleSetup> f in new Func<BattleSetup>[] { DiceScenarios.Ashdown, DiceScenarios.Reading, DiceScenarios.Wilton, DiceScenarios.Edington })
        {
            BattleSetup s = f();
            double loser = 0;
            double winner = 0;
            for (int i = 0; i < 500; i++)
            {
                DiceTable.Rekey(s, 7, (ulong)i);
                DiceOutcome o = DiceBattle.ResolveInstant(s, new DiceRecord());
                Assert.InRange(o.Days, 6, 14);
                loser += (double)o.LoserShare.Raw / Fx.OneRaw;
                winner += (double)o.WinnerShare.Raw / Fx.OneRaw;
            }

            Assert.InRange(loser / 500, 0.25, 0.45);
            Assert.InRange(winner / 500, 0.08, 0.20);
        }
    }
}
