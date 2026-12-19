using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// integ/war: gold moved by the war systems is applied to the treasury once (<see cref="Treasury"/>) and reported in the
/// next economy ledger (<see cref="RealmLedger.War"/>), never applied again by the pulse.
/// </summary>
public class WarLedgerTests
{
    private static WarRules R => WarWorld.Rules;

    private static WarExt Logic(WarWorld x) => WarExt.Of(x.W, TestPaths.Balance, R);

    [Fact]
    public void Danegeld_IsBookedOnce_AndShownInBothLedgers()
    {
        var x = WarWorld.Build();
        x.W.EnsureRuler(x.A).Gold = Fx.FromInt(500);
        x.W.EnsureRuler(x.A).Md12 = Fx.FromInt(10);
        x.W.EnsureRuler(x.B).Gold = Fx.FromInt(100);
        WarExt l = Logic(x);
        Fx cost = l.DanegeldCost(x.W, x.A, x.B);
        Assert.True(cost > Fx.Zero);

        l.PayDanegeld(x.W, x.A, x.B);
        Assert.Equal(Fx.FromInt(500) - cost, x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(Fx.FromInt(100) + cost, x.W.Rulers.Get(x.B).Gold);
        Assert.Equal(-cost, x.W.GoldFlows.Month(x.A).Danegeld);
        Assert.Equal(cost, x.W.GoldFlows.Month(x.B).Danegeld);
        Assert.Equal(1, x.W.GoldFlows.Count(GoldFlow.Danegeld));
        Assert.Equal(cost, x.W.GoldFlows.Paid(GoldFlow.Danegeld));

        // The pulse reports the flow and applies only its own net: the danegeld is not taken a second time.
        Fx goldA = x.W.Rulers.Get(x.A).Gold;
        var eco = new EconomySystem(TestPaths.Balance);
        eco.Compute(x.W, x.W.Date);
        Assert.True(eco.TryGetLedger(x.A, out RealmLedger la));
        Assert.Equal(-cost, la.War.Danegeld);
        Assert.Equal(la.Net + la.War.Net, la.NetWithWar);
        eco.Apply(x.W);
        Assert.Equal(goldA + la.Net, x.W.Rulers.Get(x.A).Gold);

        // The book starts a new month; world totals stay.
        Assert.Equal(Fx.Zero, x.W.GoldFlows.Month(x.A).Net);
        Assert.Equal(1, x.W.GoldFlows.Count(GoldFlow.Danegeld));
        eco.Compute(x.W, x.W.Date.AddDays(31));
        Assert.True(eco.TryGetLedger(x.A, out la));
        Assert.Equal(Fx.Zero, la.War.Net);
    }

    [Fact]
    public void MercenaryHire_IsBookedOnce_AndCountsInTheArmyShare()
    {
        var x = WarWorld.Build();
        WarExt.InitMarket(x.W, R, new List<WarbandDef>());
        WarExt l = Logic(x);
        x.W.EnsureRuler(x.A).Gold = Fx.FromInt(5000);
        WarbandDef def = x.W.Wars.Catalog.Defs[x.W.Wars.Ext.Companies[0].Def];
        Fx price = l.CompanyPrice(x.W, x.A, def);

        l.Hire(x.W, x.A, 0);
        Assert.Equal(Fx.FromInt(5000) - price, x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(-price, x.W.GoldFlows.Month(x.A).MercenaryHire);
        Assert.Equal(price, x.W.GoldFlows.Month(x.A).MercenarySpend);
        Assert.Equal(1, x.W.GoldFlows.Count(GoldFlow.MercenaryHire));

        var eco = new EconomySystem(TestPaths.Balance);
        eco.Compute(x.W, x.W.Date);
        Assert.True(eco.TryGetLedger(x.A, out RealmLedger la));
        var totals = default(RealmPeriodTotals);
        totals.Add(la, Fx.Zero, Fx.Zero);
        Assert.Equal(price, totals.Mercenaries);
        Assert.Equal(la.NetWithWar, totals.Net);
    }

    [Fact]
    public void Treasury_Transfer_MovesGoldOnce()
    {
        var x = WarWorld.Build();
        x.W.EnsureRuler(x.A).Gold = Fx.FromInt(50);
        x.W.EnsureRuler(x.B).Gold = Fx.Zero;
        Treasury.Transfer(x.W, x.A, x.B, GoldFlow.Ransom, Fx.FromInt(20));
        Assert.Equal(Fx.FromInt(30), x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(Fx.FromInt(20), x.W.Rulers.Get(x.B).Gold);
        Assert.Equal(1, x.W.GoldFlows.Count(GoldFlow.Ransom));
        Assert.Equal(Fx.FromInt(20), x.W.GoldFlows.Received(GoldFlow.Ransom));
        Assert.Equal(Fx.Zero, x.W.GoldFlows.Month(x.A).Net + x.W.GoldFlows.Month(x.B).Net);
    }
}
