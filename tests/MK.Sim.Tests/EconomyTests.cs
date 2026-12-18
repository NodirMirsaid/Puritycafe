using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.Synthetic;

namespace MK.Sim.Tests;

/// <summary>ECO-03: county/domain income, vassal shares, expenses and treasury accumulation.</summary>
public class EconomyTests
{
    private static BalanceTables B => TestPaths.Balance;

    /// <summary>Ruler with <paramref name="counties"/> identical plains counties (castle + town + temple, development 10, full control).</summary>
    private static (World W, CharacterId Ruler) Realm(int counties, int stewardship, TitleTier top, GameDate? date = null)
    {
        var w = new World(1, date ?? GameDate.FromYmd(1066, 9, 1));
        CharacterId r = w.CreateCharacter(new CharacterRow { Stewardship = (byte)stewardship });
        w.EnsureRuler(r);
        if (top > TitleTier.County)
        {
            w.CreateTitle(new TitleRow { Tier = top, Holder = r });
        }

        for (int i = 0; i < counties; i++)
        {
            AddCounty(w, r, 10);
        }

        return (w, r);
    }

    private static CountyId AddCounty(World w, CharacterId holder, int development, params HoldingKind[] kinds)
    {
        TitleId t = w.CreateTitle(new TitleRow { Tier = TitleTier.County, Holder = holder });
        CountyId c = w.Counties.Create(new CountyRow { Title = t, Development = (byte)development, Control = 100 });
        if (kinds.Length == 0)
        {
            kinds = new[] { HoldingKind.Castle, HoldingKind.Town, HoldingKind.Temple };
        }

        for (int i = 0; i < kinds.Length; i++)
        {
            w.Counties.Get(c).SetHolding(i, w.Holdings.Create(new HoldingRow { County = c, Kind = kinds[i], Level = 1 }));
        }

        return c;
    }

    private static RealmLedger Ledger(World w, CharacterId r)
    {
        var eco = new EconomySystem(B);
        eco.Compute(w, w.Date);
        Assert.True(eco.TryGetLedger(r, out RealmLedger l));
        return l;
    }

    private static void Near(string expected, Fx actual)
    {
        Fx e = Fx.Parse(expected);
        Assert.True(Fx.Abs(actual - e) <= Fx.FromRatio(1, 10_000), $"expected {expected}, actual {actual}");
    }

    [Fact]
    public void HoldingTax_Formula()
    {
        var w = new World(1, GameDate.FromYmd(1066, 1, 1));
        var county = new CountyRow { Terrain = (byte)B.TerrainIndex("hills"), Development = 30 };
        var town = new HoldingRow { Kind = HoldingKind.Town };
        town.SetBuilding(0, HoldingRow.PackBuilding(B.BuildingIndex("market"), 2));
        town.SetBuilding(1, HoldingRow.PackBuilding(B.BuildingIndex("farms"), 1));
        // 1.0 × 0.9 × 1.30 × (1 + 0.08) + 0.40 + 0.15
        Near("1.8136", EconomyMath.HoldingTax(B, town, county));

        var temple = new HoldingRow { Kind = HoldingKind.Temple };
        temple.SetBuilding(0, HoldingRow.PackBuilding(B.BuildingIndex("church"), 1));
        Near("0.5148", EconomyMath.HoldingTax(B, temple, county)); // 0.4 × 0.9 × 1.3 × 1.1

        var castle = new HoldingRow { Kind = HoldingKind.Castle };
        castle.SetBuilding(0, HoldingRow.PackBuilding(B.BuildingIndex("roads"), 3)); // no tax effect
        Near("0.702", EconomyMath.HoldingTax(B, castle, county));
        Assert.Equal(Fx.Zero, EconomyMath.HoldingTax(B, new HoldingRow(), county));
    }

    [Fact]
    public void Control_ScalesCountyIncome()
    {
        var (w, r) = Realm(1, 0, TitleTier.County);
        CountyId c = w.Counties.IdAt(0);
        Fx full = EconomyMath.CountyIncome(w, B, c);
        w.Counties.Get(c).Control = 25;
        Assert.Equal(full * Fx.FromRatio(1, 4), EconomyMath.CountyIncome(w, B, c));
    }

    [Theory]
    [InlineData(0, TitleTier.County, 3)]
    [InlineData(19, TitleTier.County, 4)]
    [InlineData(80, TitleTier.Duchy, 8)]
    [InlineData(80, TitleTier.Kingdom, 9)]
    [InlineData(80, TitleTier.Empire, 10)]
    [InlineData(30, TitleTier.Empire, 8)]
    public void DomainLimit(int stewardship, TitleTier tier, int expected)
        => Assert.Equal(expected, EconomyMath.DomainLimit(B.Economy, stewardship, tier));

    [Fact]
    public void DomainOverLimit_IsPenalised()
    {
        var (w3, r3) = Realm(3, 0, TitleTier.Duchy);
        var (w5, r5) = Realm(5, 0, TitleTier.Duchy);
        RealmLedger l3 = Ledger(w3, r3), l5 = Ledger(w5, r5);
        Assert.Equal(3, l5.DomainLimit);
        Near("0.7", l5.DomainLimitMultiplier); // 1 − 0.15 × 2
        Assert.True(Fx.Abs((l3.DomainRaw / 3 * 5 * Fx.Parse("0.7")) - l5.DomainIncome) <= Fx.FromRatio(1, 1_000_000));

        var (w20, r20) = Realm(20, 0, TitleTier.Duchy);
        Near("0.25", Ledger(w20, r20).DomainLimitMultiplier); // floor
    }

    [Fact]
    public void VassalShares_FlowUpThroughThreeLevels()
    {
        var w = new World(1, GameDate.FromYmd(1066, 9, 1));
        CharacterId king = w.CreateCharacter(new CharacterRow());
        CharacterId duke = w.CreateCharacter(new CharacterRow { Liege = king });
        CharacterId count = w.CreateCharacter(new CharacterRow { Liege = duke });
        w.CreateTitle(new TitleRow { Tier = TitleTier.Kingdom, Holder = king });
        w.CreateTitle(new TitleRow { Tier = TitleTier.Duchy, Holder = duke });
        AddCounty(w, king, 10);
        AddCounty(w, duke, 10);
        AddCounty(w, count, 10);
        w.EnsureRuler(king).TaxLevel = VassalContract.Treasury; // 30 %
        w.EnsureRuler(duke).TaxLevel = VassalContract.Banners; // 10 %

        var eco = new EconomySystem(B);
        eco.Compute(w, w.Date);
        eco.TryGetLedger(king, out RealmLedger lk);
        eco.TryGetLedger(duke, out RealmLedger ld);
        eco.TryGetLedger(count, out RealmLedger lc);

        Near("2.2", lc.Gross); // 2.0 × 1.10
        Near("0.22", lc.PaidToLiege); // 10 % (duke's contract)
        Assert.Equal(lc.PaidToLiege, ld.VassalIncome);
        Assert.Equal(ld.DomainIncome + ld.VassalIncome, ld.Gross);
        Near("0.726", ld.PaidToLiege); // 30 % of 2.42 (king's contract)
        Assert.Equal(ld.PaidToLiege, lk.VassalIncome);
        Assert.Equal(Fx.Zero, lk.PaidToLiege);
    }

    [Fact]
    public void HoldingOwner_ReceivesItsTax()
    {
        var w = new World(1, GameDate.FromYmd(1066, 9, 1));
        CharacterId count = w.CreateCharacter(new CharacterRow());
        CharacterId bishop = w.CreateCharacter(new CharacterRow { Liege = count });
        CountyId c = AddCounty(w, count, 0);
        HoldingId temple = w.Counties.Get(c).Holding2;
        w.Holdings.Get(temple).Owner = bishop;
        w.EnsureRuler(bishop);

        var eco = new EconomySystem(B);
        eco.Compute(w, w.Date);
        eco.TryGetLedger(bishop, out RealmLedger lb);
        eco.TryGetLedger(count, out RealmLedger lc);
        Near("0.4", lb.DomainRaw);
        Near("0.2", lb.PietyGain);
        Near("1.6", lc.DomainRaw);
        Assert.Equal(Fx.Zero, lc.PietyGain);
        Assert.Equal(1, lc.DomainCounties);
        Assert.Equal(0, lb.DomainCounties);
        Near("0.08", lb.PaidToLiege); // landless vassal still pays 20 % of its income
    }

    [Fact]
    public void Expenses_UsePriceIndexAndGovernment()
    {
        var (w, r) = Realm(1, 0, TitleTier.County, GameDate.FromYmd(867, 1, 1));
        ref RulerRow rr = ref w.Rulers.Get(r);
        rr.Spearmen = 2; // 1.2
        rr.HeavyCavalry = 1; // 1.8
        rr.RaisedLevy = 1000;
        Near("3.0", Ledger(w, r).RetinueUpkeep); // index 1.00 in 867
        Near("2.0", Ledger(w, r).LevyUpkeep);

        w.Rulers.Get(r).Government = (byte)B.GovernmentIndex("tribal");
        Near("2.1", Ledger(w, r).RetinueUpkeep); // × 0.7

        w.Date = GameDate.FromYmd(1300, 1, 1);
        Near("3.15", Ledger(w, r).RetinueUpkeep); // 3.0 × 1.5 × 0.7
        Near("3.0", Ledger(w, r).LevyUpkeep);
    }

    [Fact]
    public void Court_ScalesWithPompAndRank()
    {
        var (w, r) = Realm(2, 0, TitleTier.Kingdom);
        RealmLedger l = Ledger(w, r);
        Assert.Equal(l.Gross * Fx.Parse("0.05") * Fx.Parse("1.5"), l.CourtUpkeep);
        Near("3.5", l.PrestigeGain); // king 2 + proper 0.5 × rank 3
        w.Rulers.Get(r).Court = CourtPomp.Splendid;
        RealmLedger s = Ledger(w, r);
        Assert.Equal(l.Gross * Fx.Parse("0.10") * Fx.Parse("1.5"), s.CourtUpkeep);
        Near("6.5", s.PrestigeGain); // 2 + 1.5 × 3

        var (wl, landless) = Realm(0, 0, TitleTier.County);
        RealmLedger ll = Ledger(wl, landless);
        Assert.Equal(Fx.Zero, ll.CourtUpkeep);
        Assert.Equal(Fx.Zero, ll.PrestigeGain);
    }

    [Fact]
    public void Treasury_AccumulatesMonthlyThroughTheTick()
    {
        var (w, r) = Realm(2, 7, TitleTier.County, GameDate.FromYmd(1066, 9, 1));
        w.Rulers.Get(r).Gold = Fx.FromInt(40);
        w.Rulers.Get(r).Spearmen = 1;
        w.Characters.Get(r).Flags |= CharacterFlags.Player; // no budget AI: the treasury only moves with the pulse
        RealmLedger l = Ledger(w, r);
        var sim = new Simulation(w, B);
        sim.CountyYearly.Clear(); // keep development fixed so every month is identical

        sim.AdvanceTo(GameDate.FromYmd(1066, 9, 30));
        Assert.Equal(Fx.FromInt(40), w.Rulers.Get(r).Gold); // no pulse yet
        sim.AdvanceTo(GameDate.FromYmd(1066, 10, 1));
        Assert.Equal(Fx.FromInt(40) + l.Net, w.Rulers.Get(r).Gold);
        Assert.Equal(l.Net, w.Rulers.Get(r).LastBalance);
        sim.AdvanceTo(GameDate.FromYmd(1067, 9, 1));
        Assert.Equal(Fx.FromInt(40) + (l.Net * 12), w.Rulers.Get(r).Gold);
        Assert.Equal(l.PrestigeGain * 12, w.Rulers.Get(r).Prestige);
        Assert.Equal(l.PietyGain * 12, w.Rulers.Get(r).Piety);
    }

    [Fact]
    public void Economy_IsIndependentOfRulerSlotOrder()
    {
        // Same realm built in two different creation orders: identical ledgers.
        static (World, CharacterId, CharacterId) Build(bool vassalFirst)
        {
            var w = new World(1, GameDate.FromYmd(1066, 9, 1));
            CharacterId a = w.CreateCharacter(new CharacterRow { Stewardship = 3 });
            CharacterId b = w.CreateCharacter(new CharacterRow { Stewardship = 9 });
            CharacterId liege = vassalFirst ? b : a, vassal = vassalFirst ? a : b;
            w.SetLiege(vassal, liege);
            w.Characters.Get(liege).Stewardship = 9;
            w.Characters.Get(vassal).Stewardship = 3;
            w.CreateTitle(new TitleRow { Tier = TitleTier.Duchy, Holder = liege });
            AddCounty(w, liege, 20);
            AddCounty(w, vassal, 15);
            return (w, liege, vassal);
        }

        var (w1, l1, v1) = Build(false);
        var (w2, l2, v2) = Build(true);
        RealmLedger a1 = Ledger(w1, l1), a2 = Ledger(w2, l2);
        Assert.Equal(a1.Gross, a2.Gross);
        Assert.Equal(Ledger(w1, v1).PaidToLiege, Ledger(w2, v2).PaidToLiege);
    }

    [Fact]
    public void ControlGrowth_And_DevelopmentGrowth()
    {
        var w = SyntheticWorldBuilder.Build(3, B).World;
        CountyId c = w.Counties.IdAt(0);
        w.Counties.Get(c).Control = 50;
        w.Counties.Get(c).Development = 10;
        w.Counties.Get(c).DevelopmentProgress = Fx.Zero;
        var sim = new Simulation(w, B);
        sim.AdvanceTo(GameDate.FromYmd(877, 1, 1)); // 10 years
        Assert.Equal(100, w.Counties.Get(c).Control);
        Assert.True(w.Counties.Get(c).Development > 10 || w.Counties.Get(c).DevelopmentProgress > Fx.Zero);

        // One yearly step by hand: plains/capital-free county, base 0.10 × era 0.8 × (1 − 10/45): the era 1 limit 45 caps the
        // plains limit 85 (13 §6.1, play/sim-build).
        var w2 = new World(1, GameDate.FromYmd(867, 6, 1));
        CharacterId holder = w2.CreateCharacter(new CharacterRow());
        CountyId c2 = AddCounty(w2, holder, 10);
        w2.Characters.Get(holder).PrimaryTitle = w2.CreateTitle(new TitleRow { Tier = TitleTier.Duchy, Holder = holder });
        new DevelopmentGrowthSystem().Run(w2, c2, new TickContext(w2.Date, 1, B));
        Near("0.0622222", w2.Counties.Get(c2).DevelopmentProgress);
        Assert.Equal(10, w2.Counties.Get(c2).Development);
    }
}
