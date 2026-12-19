using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §5.10, §14 «ForecastParityTests»: one forecast for the whole game — the AI (<see cref="ArmyAi.Forecast"/>), the army
/// sheet and the enemies list (<see cref="WarForecasts.Battle"/>) give the same number for one pair; it is the exact odds of
/// the setup the battle itself would be fought on.
/// </summary>
public class ForecastParityTests
{
    private static WarRules R => WarWorld.Rules;

    [Fact]
    public void Ai_Sheet_AndDiceForecast_AreOneNumber()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        ArmyId mine = x.Army(x.A, x.A1, 1400);
        ArmyId theirs = x.Army(x.B, x.A2, 1000);
        x.W.Armies.Get(mine).SetNoble(0, x.Knight);
        var ai = new ArmyAi(TestPaths.Balance, R);

        Fx byAi = ai.Forecast(x.W, war, WarSide.Attacker, x.A1, x.A2);
        BattleForecastView sheet = WarForecasts.Battle(x.W, TestPaths.Balance, mine, theirs)!.Value;
        Assert.NotNull(sheet.Dice);
        Assert.Equal(byAi, sheet.Chance);
        Assert.Equal(sheet.Dice!.Chance, sheet.Chance);

        // The band: a bad sign in «Сшибка» below, +3 and a good sign above (19 §5.10).
        Assert.True(sheet.Dice.ChanceLo <= sheet.Chance && sheet.Chance <= sheet.Dice.ChanceHi);

        // The number is the exact odds of the setup at the start of the battle.
        BattleSetup s = sheet.Dice.Setup;
        Assert.Equal(sheet.Chance, DiceBattle.Odds(s, DiceBattle.Start(s), true, 0, -1));
    }
}
