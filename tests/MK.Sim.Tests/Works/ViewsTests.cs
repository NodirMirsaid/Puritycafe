using System.Linq;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.Works;

namespace MK.Sim.Tests.Works;

/// <summary>MK.Sim.Views (17 §5, read-only, outside the world hash): alerts, advice, quotes, sheets.</summary>
public class ViewsTests
{
    private static readonly AdviceCatalog Catalog = AdviceCatalog.Load(TestPaths.BalanceDir);

    [Fact]
    public void AdviceCatalog_LoadsEveryRule_AndRejectsUnknownOnes()
    {
        Assert.True(Catalog.Entries.Count >= 15);
        Assert.All(Catalog.Entries, e => Assert.Contains(e.Rule, Advice.Rules));
        Assert.Contains(Catalog.Entries, e => e.Id == "A-01");
        Assert.ThrowsAny<System.Exception>(() => AdviceCatalog.Parse(
            "schema: mk.views.advice/1\nadvice:\n  - {id: X-1, rule: no_such_rule, class: first, screen: S1, text: \"x\"}\n", "t.yaml"));
    }

    [Fact]
    public void Views_DoNotChangeTheWorldHash()
    {
        var x = ConstructionTests.Load();
        ulong before = x.W.ComputeHash();
        var state = new ViewState();
        Alerts.For(x.W, TestPaths.Balance, x.King, state);
        Advice.For(x.W, TestPaths.Balance, x.King, state, Catalog);
        Sheets.County(x.W, TestPaths.Balance, x.King, x.Winchester);
        Sheets.Treasury(x.W, TestPaths.Balance, x.Sim, x.King);
        Sheets.Council(x.W, TestPaths.Balance, x.King);
        foreach (HoldingId h in x.W.Holdings)
        {
            Sheets.Holding(x.W, TestPaths.Balance, x.King, h);
        }

        Assert.Equal(before, x.W.ComputeHash());
    }

    [Fact]
    public void Advice_A01_WhenPaused_IsHiddenByDismiss_AndCapsAtThree()
    {
        var x = ConstructionTests.Load();
        var state = new ViewState { Paused = true };
        var list = Advice.For(x.W, TestPaths.Balance, x.King, state, Catalog);
        Assert.InRange(list.Count, 1, Advice.MaxShown);
        Assert.Contains(list, a => a.Id == "A-01");
        AdviceView a01 = list.First(a => a.Id == "A-01");
        Assert.DoesNotContain("{", a01.TextRu);

        state.Dismiss("A-01", x.W.Date);
        Assert.DoesNotContain(Advice.For(x.W, TestPaths.Balance, x.King, state, Catalog), a => a.Id == "A-01");
        Assert.Single(state.Dismissed());
    }

    [Fact]
    public void Advice_A04_TreasurerIdle_DisappearsOnceTheTaskIsSet()
    {
        var x = ConstructionTests.Load();
        var state = new ViewState { Paused = false };
        state.MarkDone("A-01");
        state.MarkDone("A-02");
        state.MarkDone("A-03");
        Assert.Contains(Advice.For(x.W, TestPaths.Balance, x.King, state, Catalog), a => a.Id == "A-04");
        x.Sim.Submit(new SetCouncilTaskCommand(x.King, CouncilSeatKind.Treasurer, CouncilTask.Develop, x.Winchester));
        x.Sim.Tick();
        Assert.DoesNotContain(Advice.For(x.W, TestPaths.Balance, x.King, state, Catalog), a => a.Id == "A-04");
    }

    [Fact]
    public void Alerts_AreSortedAndCapped_AndSeeStalledProjects()
    {
        var x = ConstructionTests.Load();
        HoldingId town = x.W.Holdings.Count > 0 ? FirstDomainTown(x) : HoldingId.None;
        TestProjects.Add(x.W, town, HoldingRow.PackBuilding(TestPaths.Balance.BuildingIndex("market"), 1), 5, Fx.FromInt(100000));
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(10);
        x.Sim.AdvanceTo(GameDate.FromYmd(867, 2, 2));
        var alerts = Alerts.For(x.W, TestPaths.Balance, x.King, new ViewState());
        Assert.InRange(alerts.Count, 1, 5);
        Assert.Contains(alerts, a => a.Code == "stalled");
        Assert.All(alerts, a => Assert.False(string.IsNullOrEmpty(a.TextRu)));
    }

    private static HoldingId FirstDomainTown(ConstructionTests.Wessex x)
    {
        foreach (HoldingId h in x.W.Holdings)
        {
            if (x.W.Holdings.Get(h).Kind == HoldingKind.Town && MK.Sim.Economy.EconomyMath.IsDomainHolding(x.W, x.King, h))
            {
                return h;
            }
        }

        return HoldingId.None;
    }

    [Fact]
    public void BuildQuote_GivesPriceDepositAndPayback_OrARussianRefusal()
    {
        var x = ConstructionTests.Load();
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(1000);
        HoldingId town = FirstDomainTown(x);
        BuildQuoteView q = Forecasts.BuildQuote(x.W, TestPaths.Balance, x.King, town, TestPaths.Balance.BuildingIndex("market"));
        Assert.True(q.Allowed, q.Refusal);
        Assert.True(q.Price > 0 && q.Deposit > 0 && q.Deposit < q.Price && q.Months > 0);
        Assert.False(string.IsNullOrEmpty(q.NameRu));
        Assert.NotEmpty(q.EffectsRu);

        x.W.Rulers.Get(x.King).Gold = Fx.Zero;
        BuildQuoteView poor = Forecasts.BuildQuote(x.W, TestPaths.Balance, x.King, town, TestPaths.Balance.BuildingIndex("market"));
        Assert.False(poor.Allowed);
        Assert.Equal("NoGold", poor.Refusal);
        Assert.False(string.IsNullOrEmpty(poor.RefusalRu));
    }

    [Fact]
    public void Sheets_County_Treasury_Council()
    {
        var x = ConstructionTests.Load();
        Assert.Equal(string.Empty, Sheets.County(x.W, TestPaths.Balance, x.King, x.Winchester).NameRu);
        ViewNames.Attach(x.Loaded);
        CountyView c = Sheets.County(x.W, TestPaths.Balance, x.King, x.Winchester);
        Assert.False(string.IsNullOrEmpty(c.NameRu));
        Assert.False(string.IsNullOrEmpty(c.HolderRu));
        Assert.Equal(3, c.Holdings.Count);
        Assert.Equal(45, c.DevelopmentLimit);
        Assert.Contains(c.Holdings, h => h.Burh || h.U != "0");

        x.Sim.AdvanceTo(GameDate.FromYmd(867, 2, 2));
        TreasuryView t = Sheets.Treasury(x.W, TestPaths.Balance, x.Sim, x.King);
        Assert.InRange(t.Income.Count, 1, 2);
        Assert.InRange(t.Income.Count + t.Expenses.Count, 1, 5);
        Assert.Equal(3, t.QueueSize);
        Assert.NotNull(t.BestInvestment);

        CouncilView v = Sheets.Council(x.W, TestPaths.Balance, x.King);
        Assert.Equal(5, v.Seats.Count);
        Assert.Contains(v.Seats, s => s.Seat == "treasurer" && s.Member != 0);
    }

    [Fact]
    public void BurhForecast_ShowsTheSliderEffect()
    {
        var x = ConstructionTests.Load();
        HoldingId town = FirstDomainTown(x);
        foreach (HoldingId h in x.W.Holdings)
        {
            if (x.W.Holdings.Get(h).BurhHides == 2400)
            {
                town = h;
            }
        }

        BurhView full = Forecasts.Burh(x.W, TestPaths.Balance, town, 2400);
        BurhView half = Forecasts.Burh(x.W, TestPaths.Balance, town, 1200);
        Assert.Equal(2400, full.HidesListed);
        Assert.True(full.Garrison >= half.Garrison);
        Assert.True(full.FieldLevyAfter <= half.FieldLevyAfter);
    }

    /// <summary>
    /// play/fix (AC-P-22): on bi-867 with the clock running, «Совет» is never empty over the first three years, even when the
    /// player dismisses every advice it shows; standing opportunities come back after their <c>dismiss_months</c>.
    /// </summary>
    [Fact]
    public void Advice_IsNeverEmpty_WhileTheClockRuns_EvenWhenDismissed()
    {
        MK.Sim.Loading.LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, TestPaths.Balance, new MK.Sim.Life.LifeSettings(TestPaths.Demography, new MK.Sim.Life.LifeOptions(), lw.Life));
        World w = sim.World;
        CharacterId player = MK.Sim.War.WarQueries.TopLiege(w, MK.Sim.War.WarQueries.CountyHolder(w, MK.Sim.War.Rivers.Resolve(w, "cty.winchester")));
        var state = new ViewState { Paused = false };
        int samples = 0, empty = 0;
        for (int d = 0; d < 365 * 3; d += 15)
        {
            sim.AdvanceTo(GameDate.FromYmd(867, 1, 1).AddDays(d + 1));
            var list = Advice.For(w, TestPaths.Balance, player, state, Catalog);
            samples++;
            empty += list.Count == 0 ? 1 : 0;
            if (list.Count > 0 && d % 60 == 0)
            {
                state.DismissUntil(list[0].Id, w.Date.AddDays(Catalog.DismissDays(list[0].Id)));
            }
        }

        Assert.Equal(0, empty);
        Assert.True(samples > 50);
        Assert.Equal(90, Catalog.DismissDays("O-08"));
        Assert.Equal(Catalog.DismissYears * 365, Catalog.DismissDays("A-01"));
    }

    /// <summary>
    /// 24 §4.1, §4.6: «Казначей без дела» does not cover the building. Refused once, it stays away for half a year, and the advice
    /// to build («Лучшее вложение» or «Копим на…») is shown, above every other opportunity.
    /// </summary>
    [Fact]
    public void Advice_BuildIsNotBlockedByTreasurer()
    {
        Assert.Equal(180, Catalog.DismissDays("A-04"));
        Assert.Equal(new[] { "O-01", "O-06" }, Catalog.Entries.Where(e => e.Class == AdviceClass.Opportunity).Take(2).Select(e => e.Id));
        Assert.Equal((2, 2), (Catalog.ArmyAfterIncome, Catalog.MinHomeGain));

        MK.Sim.Loading.LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, TestPaths.Balance, new MK.Sim.Life.LifeSettings(TestPaths.Demography, new MK.Sim.Life.LifeOptions(), lw.Life));
        World w = sim.World;
        CharacterId player = MK.Sim.War.WarQueries.TopLiege(w, MK.Sim.War.WarQueries.CountyHolder(w, MK.Sim.War.Rivers.Resolve(w, "cty.winchester")));
        MK.Sim.Life.PlayerControl.SetPlayer(w, player);
        MK.Sim.Works.Council.AutoAppoint(w, TestPaths.Balance, player, false);
        CouncilSeat idle = w.Rulers.Get(player).Treasurer;
        idle.Task = CouncilTask.None;
        w.Rulers.Get(player).SetSeat(CouncilSeatKind.Treasurer, idle);
        var state = new ViewState { Paused = false };
        state.MarkDone("A-01");
        state.MarkDone("A-02");
        state.MarkDone("A-03");
        int shown = 0, samples = 0, refused = 0;
        for (int d = 0; d < 180; d += 15)
        {
            sim.AdvanceTo(GameDate.FromYmd(867, 1, 1).AddDays(d + 1));
            List<AdviceView> list = Advice.For(w, TestPaths.Balance, player, state, Catalog);
            if (list.Exists(a => a.Id == "A-04"))
            {
                refused++;
                state.DismissUntil("A-04", w.Date.AddDays(Catalog.DismissDays("A-04")));
                list = Advice.For(w, TestPaths.Balance, player, state, Catalog);
            }

            samples++;
            int build = list.FindIndex(a => a.Id is "O-01" or "O-06");
            shown += build >= 0 ? 1 : 0;
            Assert.DoesNotContain(list.Take(Math.Max(0, build)), a => a.Priority == (int)AdviceClass.Opportunity);
        }

        Assert.Equal(1, refused);
        Assert.Equal(samples, shown);
    }

    /// <summary>24 §4.3: «Для войска» is counted, not written by hand: the field and the levy; a building that gives the Колонны nothing says nothing.</summary>
    [Fact]
    public void ArmyRu_IsWhatTheRulesCount()
    {
        MK.Sim.Loading.LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        World w = lw.World;
        BalanceTables b = TestPaths.Balance;
        int fields = 0, levies = 0, silent = 0;
        foreach (HoldingId h in w.Holdings)
        {
            for (int line = 0; line < b.Buildings.Count; line++)
            {
                for (int level = 1; level <= 2; level++)
                {
                    string? army = Forecasts.ArmyRu(w, b, h, line, level);
                    bool levy = army != null && army.Contains("Ополчение края +", StringComparison.Ordinal);
                    int has = MK.Sim.Works.Construction.LevelOf(w.Holdings.Get(h), line);
                    Fx more = (b.Works.Level(line, level)?.LevyPct ?? Fx.Zero) - (has > 0 ? b.Works.Level(line, has)?.LevyPct ?? Fx.Zero : Fx.Zero);
                    Assert.Equal(more > Fx.Zero, levy);
                    levies += levy ? 1 : 0;
                    fields += army != null && army.Contains("врагу тесно", StringComparison.Ordinal) ? 1 : 0;
                    silent += army == null ? 1 : 0;
                }
            }
        }

        Assert.True(fields > 0 && levies > 0 && silent > 0);
    }
}
