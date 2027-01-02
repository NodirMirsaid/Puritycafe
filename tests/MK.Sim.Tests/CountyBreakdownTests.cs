using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests;

/// <summary>«Вам по графству» (20 §3.3): <see cref="EconomySystem.CountyBreakdown"/> is pure and its sums are the ledger's lines.</summary>
public class CountyBreakdownTests
{
    // Fixed-point products are truncated county by county: a few units of the last binary place, never a hundredth of gold.
    private static readonly Fx Tolerance = Fx.FromRatio(1, 100000);

    [Fact]
    public void CountyBreakdown_SumsMatchLedger()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        CheckAllRulers(sim.World);
        for (int month = 0; month < 24; month++)
        {
            GameDate next = GameDate.FromYmd(sim.World.Date.Year + (sim.World.Date.Month / 12), (sim.World.Date.Month % 12) + 1, 1);
            sim.AdvanceDays(next - sim.World.Date);
        }

        Assert.Equal(869, sim.World.Date.Year);
        CheckAllRulers(sim.World);

        // The rows kept from the pulse itself add up to the ledger of that pulse.
        foreach (CharacterId r in sim.World.Rulers)
        {
            if (sim.Economy.TryGetLedger(r, out RealmLedger l))
            {
                var rows = new List<CountyIncomeRow>();
                sim.Economy.CountiesOf(r, rows);
                CheckSums(rows, l);
            }
        }
    }

    [Fact]
    public void Preview_DoesNotTouchTheWorld()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        World w = lw.World;
        ulong before = w.ComputeHash();
        foreach (CharacterId r in w.Rulers)
        {
            EconomySystem.CountyBreakdown(w, TestPaths.Balance, r);
        }

        Assert.Equal(before, w.ComputeHash());
    }

    private static void CheckAllRulers(World w)
    {
        ulong before = w.ComputeHash();
        var economy = new EconomySystem(TestPaths.Balance);
        economy.Preview(w, w.Date);
        int landed = 0;
        foreach (CharacterId r in w.Rulers)
        {
            List<CountyIncomeRow> rows = EconomySystem.CountyBreakdown(w, TestPaths.Balance, r);
            if (!economy.TryGetLedger(r, out RealmLedger l))
            {
                Assert.Empty(rows);
                continue;
            }

            landed += rows.Count > 0 ? 1 : 0;
            Assert.All(rows, x => Assert.Equal(r, x.Ruler));
            Assert.Equal(l.DomainCounties, rows.Count(x => x.Kind == CountyIncomeKind.Direct));
            Assert.Equal(l.AbstractCounties, rows.Count(x => x.Kind == CountyIncomeKind.Abstract));
            Assert.All(rows.Where(x => x.Kind == CountyIncomeKind.Direct), x => Assert.True(WarQueries.CountyHolder(w, x.County) == r && w.Counties.Get(x.County).Tenure == CountyTenure.Direct));
            CheckSums(rows, l);
        }

        Assert.True(landed > 10, "landed rulers: " + landed);
        Assert.Equal(before, w.ComputeHash());
    }

    private static void CheckSums(List<CountyIncomeRow> rows, in RealmLedger l)
    {
        Fx own = Fx.Zero, shared = Fx.Zero, raw = Fx.Zero;
        foreach (CountyIncomeRow x in rows)
        {
            if (x.Kind == CountyIncomeKind.Abstract)
            {
                shared += x.Take;
            }
            else
            {
                own += x.Take;
                raw += x.Raw;
            }
        }

        Assert.Equal(l.DomainRaw, raw);
        Assert.True(Fx.Abs(own - l.DomainIncome) <= Tolerance, own + " vs " + l.DomainIncome);
        Assert.True(Fx.Abs(shared - l.AbstractIncome) <= Tolerance, shared + " vs " + l.AbstractIncome);
    }
}
