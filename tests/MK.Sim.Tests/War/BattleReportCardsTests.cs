using MK.Core;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §10.4 «было → стало»: the unit cards of a battle take its losses before the report is written. They used to keep their
/// men until the next daily reconcile, so the result scroll showed «400 → 400» next to «потери 15 %».
/// </summary>
public class BattleReportCardsTests
{
    [Fact]
    public void LoserCards_ShowTheLosses()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        World w = sim.World;
        sim.AdvanceTo(GameDate.FromYmd(869, 1, 1));
        int checkedReports = 0;
        foreach (BattleReport rep in w.Wars.Log.Battles)
        {
            if (rep.Dice == null)
            {
                continue;
            }

            DiceSideRecord loser = rep.AttackerWon ? rep.Dice.D : rep.Dice.A;
            int loss = rep.AttackerWon ? rep.DefenderLosses : rep.AttackerLosses;
            var cards = loser.Units.FindAll(u => u.Id > 0);
            if (cards.Count == 0 || loss <= 0)
            {
                continue;
            }

            checkedReports++;
            Assert.All(cards, u => Assert.True(u.After <= u.Before, "a card grew in a lost battle"));
            Assert.Contains(cards, u => u.After < u.Before);
        }

        Assert.True(checkedReports > 0, "no lost battle with unit cards by 869");
    }
}
