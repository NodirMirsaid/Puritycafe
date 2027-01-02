using MK.Core;
using MK.Sim.Balance;
using MK.Sim.Economy;
using Xunit;

namespace MK.Sim.Tests;

/// <summary>Gold sinks of s4/econ-sinks: mercenary hooks, Great work prices and surplus-feast rules.</summary>
public class EconSinksTests
{
    [Fact]
    public void MercenaryDemand_IsCapped()
    {
        MercenaryRules m = TestPaths.Balance.Economy.Mercenaries;
        Assert.Equal(Fx.One, EconomyMath.MercenaryDemand(m, 0));
        Assert.Equal(m.DemandMax, EconomyMath.MercenaryDemand(m, 1000));
    }

    [Fact]
    public void MercenaryHire_IsMonthsOfUpkeep_AndRenewalIsHalf()
    {
        BalanceTables b = TestPaths.Balance;
        Fx upkeep = Fx.FromInt(10);
        Assert.Equal(upkeep * b.Economy.Mercenaries.HireMonths, EconomyMath.MercenaryHireCost(b, upkeep));
        Assert.Equal(EconomyMath.MercenaryHireCost(b, upkeep) * b.Economy.Mercenaries.RenewalShare, EconomyMath.MercenaryRenewalCost(b, upkeep));
    }

    [Fact]
    public void GreatWork_PhasesPayTheWholeCost()
    {
        GreatWorkDef def = TestPaths.Balance.Economy.GreatWorks[0];
        Fx total = GreatWorks.MonthlyPayment(def, Fx.One) * def.PhaseMonths * def.Phases;
        Assert.True(Fx.Abs(total - def.Cost) < Fx.FromInt(1));
    }

    [Fact]
    public void SurplusFeast_ThresholdIsAboveReserve()
    {
        AiBudgetRules ai = TestPaths.Balance.Economy.AiBudget;
        Assert.True(ai.SurplusFeastAboveMd12 > ai.ReserveMd12);
        Assert.True(ai.SurplusFeastCooldownMonths * 30 < ai.FeastCooldownYears * 365);
    }
}
