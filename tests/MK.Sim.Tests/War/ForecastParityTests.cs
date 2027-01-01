using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 22 §16 п. 3, §17 «ForecastParityTests»: one forecast for the whole game — the AI (<see cref="ArmyAi.Forecast"/>), the march
/// button and the army sheet (<see cref="WarForecasts.Battle"/>) and the head of the table give the same number for one
/// pair: one call of <see cref="LineOdds.Chance(LineRules, LineState)"/> on the lines the commanders would set.
/// </summary>
public class ForecastParityTests
{
    private static WarRules R => WarWorld.Rules;

    [Fact]
    public void Ai_Sheet_AndTheHeadOfTheTable_AreOneNumber()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        ArmyId mine = x.Army(x.A, x.A1, 1400);
        ArmyId theirs = x.Army(x.B, x.A2, 1000);
        x.W.Armies.Get(mine).SetNoble(0, x.Knight);
        var ai = new ArmyAi(TestPaths.Balance, R);

        Fx byAi = ai.Forecast(x.W, war, WarSide.Attacker, x.A1, x.A2);
        BattleForecastView sheet = WarForecasts.Battle(x.W, TestPaths.Balance, mine, theirs)!.Value;
        Assert.NotNull(sheet.Line);
        Assert.Equal(byAi, sheet.Chance);
        Assert.Equal(sheet.Line!.Chance, sheet.Chance);
        Assert.InRange(sheet.Chance, Fx.Zero, Fx.One);

        // The number is the chance of the lines the battle itself would start with.
        LineSetup s = sheet.Line.Setup;
        Assert.Equal(sheet.Chance, LineOdds.Chance(R.Line!, LinePolicy.Deploy(R.Line!, s.State)).Value);
        Assert.Equal(sheet.Chance, LineOdds.Chance(R.Line!, sheet.Line.Deployed).Value);

        // The forecast spends no dice and changes nothing that is hashed.
        ulong before = x.W.ComputeHash();
        _ = WarForecasts.Battle(x.W, TestPaths.Balance, mine, theirs);
        _ = ai.Forecast(x.W, war, WarSide.Attacker, x.A1, x.A2);
        Assert.Equal(before, x.W.ComputeHash());
    }

    // The head of the table: the chance of a battle that has just begun is the forecast of the same meeting a moment before.
    [Fact]
    public void TheBattleThatBegins_StartsWithTheForecast()
    {
        var x = WarWorld.Build();
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        x.W.Wars.Ext.Attack.SetCardMode(x.A, "all");
        WarId war = x.DeclareDeJure();
        ArmyId theirs = x.Army(x.B, x.A2, 1000);
        ArmyId mine = x.Army(x.A, x.A2, 1400);
        x.W.Armies.Get(mine).ArrivedOn = x.W.Date.AddDays(1);
        x.W.Date = x.W.Date.AddDays(1);
        BattleForecastView sheet = WarForecasts.Battle(x.W, TestPaths.Balance, mine, theirs)!.Value;
        WarExt ext = WarExt.Of(x.W, TestPaths.Balance, R);
        ext.FightWar(x.W, war, x.A2, new System.Collections.Generic.List<CharacterId>());
        PhasedBattleRow row = Assert.Single(x.W.Wars.Ext.Attack.Battles);
        Assert.Equal(sheet.Chance, row.P0);
        Assert.Equal(row.P0, ext.PhasedChance(x.W, row.Id));
    }
}
