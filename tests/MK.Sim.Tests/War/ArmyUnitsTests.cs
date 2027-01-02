using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>19 §4.1, §14 «ArmyUnitsTests»: the army as a deck of cards; the class counters are the arrived cards.</summary>
public class ArmyUnitsTests
{
    private static WarRules R => WarWorld.Rules;

    private static int Kind(string id) => R.Catalog.IndexOf(id);

    private static int SumArrived(World w, ArmyId army, int pool)
    {
        int n = 0;
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            n += u.Army == army && u.Arrived && (pool < 0 || u.Pool == pool) ? u.Men : 0;
        }

        return n;
    }

    private static void AssertCache(World w, ArmyId army)
    {
        ArmyRow a = w.Armies.Get(army);
        Assert.Equal(a.LevyMen, SumArrived(w, army, UnitClass.Levy));
        for (int k = 0; k < UnitClass.Count - 1; k++)
        {
            Assert.Equal(a.GetRegimentMen((RegimentKind)k), SumArrived(w, army, UnitClass.Of((RegimentKind)k)));
        }

        Assert.Equal(a.LevyMen + a.MenAtArms, a.Men);
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            Assert.True(u.Men >= 0);
        }
    }

    private static ArmyId Empty(WarWorld x)
    {
        ArmyId id = x.Army(x.A, x.A1, 0);
        return id;
    }

    [Fact]
    public void Catalog_IsLoaded_WithTheKindsOfTheSpec()
    {
        Assert.True(R.Catalog.Enabled);
        foreach (string id in new[] { "u.hired", "u.thegns", "u.fyrd", "u.landfyrd", "u.church", "u.town", "u.bow", "u.retinue", "u.crew", "u.n_bow", "u.band", "u.settlers" })
        {
            Assert.True(Kind(id) >= 0, id);
        }

        // No cavalry in Britain before 1000 (19 §4.2).
        UnitKindDef horse = R.Catalog.Kinds[Kind("u.horse")];
        Assert.False(horse.AvailableIn(871));
        Assert.True(horse.AvailableIn(1066));
        Assert.Equal(90, R.Catalog.Kinds[Kind("u.thegns")].ServeDays);
        Assert.Equal(60, R.Catalog.Kinds[Kind("u.fyrd")].ServeDays);
        Assert.Equal(30, R.Catalog.Kinds[Kind("u.landfyrd")].ServeDays);
        Assert.Equal(0, R.Catalog.Kinds[Kind("u.hired")].ServeDays);
    }

    [Fact]
    public void ArrivedCards_AreTheCounters_PendingOnesAreNot()
    {
        var x = WarWorld.Build();
        ArmyId army = Empty(x);
        ArmyUnits.Add(x.W, R, army, Kind("u.fyrd"), UnitClass.Levy, 300, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);
        ArmyUnits.Add(x.W, R, army, Kind("u.thegns"), UnitClass.Levy, 50, x.A2, CharacterId.None, x.W.Date.AddDays(10), UnitFlags.None);
        ArmyUnits.Add(x.W, R, army, Kind("u.hired"), UnitClass.Of(RegimentKind.Spearmen), 100, x.A1, x.A, x.W.Date, UnitFlags.None);
        Assert.Equal(300, x.W.Armies.Get(army).LevyMen);
        Assert.Equal(100, x.W.Armies.Get(army).Spearmen);
        Assert.Equal(50, ArmyUnits.PendingMen(x.W, army, -1));
        AssertCache(x.W, army);

        x.W.Date = x.W.Date.AddDays(10);
        ArmyUnits.Daily(x.W, R);
        Assert.Equal(350, x.W.Armies.Get(army).LevyMen);
        Assert.Equal(0, ArmyUnits.PendingMen(x.W, army, -1));
        AssertCache(x.W, army);
    }

    [Fact]
    public void Losses_AreExact_ByMenTimesLossMultiplier_NoNegatives()
    {
        var x = WarWorld.Build();
        ArmyId army = Empty(x);
        ArmyUnits.Add(x.W, R, army, Kind("u.thegns"), UnitClass.Levy, 100, x.A1, CharacterId.None, x.W.Date, UnitFlags.None); // ×0,8
        ArmyUnits.Add(x.W, R, army, Kind("u.fyrd"), UnitClass.Levy, 400, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);   // ×1,0
        ArmyUnits.Add(x.W, R, army, Kind("u.landfyrd"), UnitClass.Levy, 7, x.A2, CharacterId.None, x.W.Date, UnitFlags.None); // ×1,3

        // Some code of the war core edits the counters (a battle loss of 101): the cards follow, the sum is exact.
        ref ArmyRow a = ref x.W.Armies.Get(army);
        a.LevyMen -= 101;
        a.RecountMen();
        ArmyUnits.Reconcile(x.W, R, army);
        AssertCache(x.W, army);
        Assert.Equal(406, SumArrived(x.W, army, -1));

        // Weights 80 : 400 : 9,1 → thegns lose less per man than the fyrd.
        int thegns = 0;
        int fyrd = 0;
        foreach (ArmyUnitRow u in x.W.Wars.Units)
        {
            thegns += u.Kind == Kind("u.thegns") ? u.Men : 0;
            fyrd += u.Kind == Kind("u.fyrd") ? u.Men : 0;
        }

        Assert.True(100 - thegns < (400 - fyrd) / 4 + 2);

        // A loss larger than the cards empties them and never goes below zero.
        int lost = ArmyUnits.ApplyLosses(x.W, R, army, -1, 10_000);
        Assert.Equal(406, lost);
        Assert.Equal(0, ArmyUnits.Count(x.W, army));
    }

    [Fact]
    public void Gains_GoToTheLargestCard_OrToACombinedCard()
    {
        var x = WarWorld.Build();
        ArmyId army = Empty(x);
        ArmyUnits.Add(x.W, R, army, Kind("u.fyrd"), UnitClass.Levy, 200, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);
        ref ArmyRow a = ref x.W.Armies.Get(army);
        a.LevyMen += 40;
        a.SetRegimentMen(RegimentKind.Archers, 60);
        a.RecountMen();
        ArmyUnits.Reconcile(x.W, R, army);
        AssertCache(x.W, army);
        Assert.Equal(2, ArmyUnits.Count(x.W, army));
    }

    [Fact]
    public void MergeAndSplit_KeepTheMen()
    {
        var x = WarWorld.Build();
        ArmyId a = Empty(x);
        ArmyId b = Empty(x);
        ArmyUnits.Add(x.W, R, a, Kind("u.fyrd"), UnitClass.Levy, 200, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);
        ArmyUnits.Add(x.W, R, b, Kind("u.fyrd"), UnitClass.Levy, 150, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);
        int t = ArmyUnits.Add(x.W, R, b, Kind("u.thegns"), UnitClass.Levy, 30, x.A2, CharacterId.None, x.W.Date, UnitFlags.None);
        Mobilization.MergeInto(x.W, R, a, b);
        Assert.False(x.W.Armies.Contains(b));
        Assert.Equal(380, x.W.Armies.Get(a).Men);
        Assert.Equal(2, ArmyUnits.Count(x.W, a)); // equal cards (kind, shire, leader) folded
        AssertCache(x.W, a);

        ArmyId c = ArmyUnits.Split(x.W, R, a, new[] { t }, x.Knight, ArmyFlags.None);
        Assert.Equal(350, x.W.Armies.Get(a).Men);
        Assert.Equal(30, x.W.Armies.Get(c).Men);
        Assert.Equal(x.A1, x.W.Armies.Get(c).Location);
        Assert.Equal(x.Knight, x.W.Armies.Get(c).Commander);
        AssertCache(x.W, a);
        AssertCache(x.W, c);
    }

    [Fact]
    public void AtMostTwelveCards_TheSmallestFoldIntoACombinedCard()
    {
        var x = WarWorld.Build();
        ArmyId army = Empty(x);
        for (int i = 0; i < 15; i++)
        {
            ArmyUnits.Add(x.W, R, army, Kind("u.fyrd"), UnitClass.Levy, 10 + i, i % 2 == 0 ? x.A1 : x.A2, CharacterId.None, x.W.Date, UnitFlags.None);
        }

        Assert.Equal(R.Catalog.MaxCards, ArmyUnits.Count(x.W, army));
        Assert.Equal(15 * 10 + (14 * 15 / 2), x.W.Armies.Get(army).Men);
        AssertCache(x.W, army);
    }

    [Fact]
    public void OverdueFyrd_GoesHome_ATenthAMonth()
    {
        var x = WarWorld.Build();
        ArmyId army = Empty(x);
        ArmyUnits.Add(x.W, R, army, Kind("u.fyrd"), UnitClass.Levy, 100, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);
        ArmyUnits.Add(x.W, R, army, Kind("u.hired"), UnitClass.Of(RegimentKind.Spearmen), 100, x.A1, CharacterId.None, x.W.Date, UnitFlags.None);
        x.W.Date = x.W.Date.AddDays(61);
        ArmyUnits.Daily(x.W, R);
        Assert.Equal(10, ArmyUnits.Monthly(x.W, R));
        Assert.Equal(90, x.W.Armies.Get(army).LevyMen);
        Assert.Equal(100, x.W.Armies.Get(army).Spearmen); // the court serves for ever
        AssertCache(x.W, army);
    }

    [Fact]
    public void Cards_AreHashed()
    {
        var x = WarWorld.Build();
        ArmyId army = Empty(x);
        ulong before = x.W.ComputeHash();
        ArmyUnits.Add(x.W, R, army, Kind("u.fyrd"), UnitClass.Levy, 10, x.A1, CharacterId.None, x.W.Date.AddDays(5), UnitFlags.None);
        Assert.NotEqual(before, x.W.ComputeHash());
        ulong cards = x.W.ComputeHash();
        x.W.Armies.Get(army).SetNoble(0, x.Knight);
        Assert.NotEqual(cards, x.W.ComputeHash());
    }
}
