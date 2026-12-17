using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests;

/// <summary>
/// Economy v1 (Sprint 3): expenses (11 §6.6), debt ladder (§8.1, §8.3), construction (§5, §6.7), AI budget (§12.2),
/// abstract holdings (05 §10.1, ADR-S3-01), ceremonies (§6.6.6), economic region (§4.6), corridors (§10.2–§10.4).
/// </summary>
public class EconomyV1Tests
{
    private static BalanceTables B => TestPaths.Balance;

    private static readonly GameDate Start = GameDate.FromYmd(1066, 9, 1);

    private static (World W, CharacterId Ruler) Realm(int counties, int stewardship, TitleTier top, bool player)
    {
        var w = new World(1, Start);
        CharacterId r = w.CreateCharacter(new CharacterRow { Stewardship = (byte)stewardship });
        if (player)
        {
            w.Characters.Get(r).Flags |= CharacterFlags.Player;
        }

        w.EnsureRuler(r);
        if (top > TitleTier.County)
        {
            w.CreateTitle(new TitleRow { Tier = top, Holder = r });
        }

        for (int i = 0; i < counties; i++)
        {
            AddCounty(w, r, 10 + i);
        }

        return (w, r);
    }

    private static CountyId AddCounty(World w, CharacterId holder, int development)
    {
        TitleId t = w.CreateTitle(new TitleRow { Tier = TitleTier.County, Holder = holder });
        CountyId c = w.Counties.Create(new CountyRow { Title = t, Development = (byte)development, Control = 100 });
        HoldingKind[] kinds = { HoldingKind.Castle, HoldingKind.Town, HoldingKind.Temple };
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

    private static Simulation Sim(World w)
    {
        var sim = new Simulation(w, B);
        sim.CountyYearly.Clear(); // development fixed: every month is identical
        return sim;
    }

    private static void NextPulse(Simulation sim)
    {
        GameDate d = sim.World.Date;
        sim.AdvanceTo(GameDate.FromYmd(d.Month == 12 ? d.Year + 1 : d.Year, d.Month == 12 ? 1 : d.Month + 1, 1));
    }

    // ---- Debt ladder (11 §8.1) ----

    [Theory]
    [InlineData(0, DebtStage.None)]
    [InlineData(-1, DebtStage.Empty)]
    [InlineData(-20, DebtStage.Empty)]
    [InlineData(-21, DebtStage.Debt)]
    [InlineData(-61, DebtStage.Insolvency)]
    [InlineData(-121, DebtStage.Limit)]
    public void DebtStage_FollowsThresholdsInMd12(int gold, DebtStage expected)
    {
        Assert.Equal(expected, EconomyMath.DebtStageOf(B.Economy, Fx.FromInt(gold), Fx.FromInt(10)));
    }

    [Fact]
    public void DebtScale_HasAGrossFloor()
    {
        Assert.Equal("3", EconomyMath.DebtScale(B.Economy, Fx.FromInt(-5), Fx.FromInt(30)).ToString(2)); // 0,10 × 30
        Assert.Equal(Fx.FromInt(7), EconomyMath.DebtScale(B.Economy, Fx.FromInt(7), Fx.FromInt(30)));
    }

    [Fact]
    public void Md12_IsAMovingAverageOfTheRecurringNet()
    {
        Assert.Equal(Fx.FromInt(1), EconomyMath.NextMd12(B.Economy, Fx.Zero, Fx.FromInt(12)));
        Assert.Equal(Fx.FromInt(12), EconomyMath.NextMd12(B.Economy, Fx.FromInt(12), Fx.FromInt(12)));
    }

    [Fact]
    public void ReachingTheLimit_CountsADefaultAndDisbandsTheMostExpensiveRegiment()
    {
        var (w, r) = Realm(1, 5, TitleTier.County, player: true);
        ref RulerRow row = ref w.Rulers.Get(r);
        row.Gold = Fx.FromInt(-10000);
        row.Spearmen = 1;
        row.HeavyCavalry = 1;
        var sim = Sim(w);

        NextPulse(sim);
        row = ref w.Rulers.Get(r);
        Assert.Equal(DebtStage.Limit, row.DebtStage);
        Assert.Equal(1, row.Defaults);
        Assert.Equal(GameDate.FromYmd(1066, 10, 1), row.LastDefaultOn);
        Assert.Equal(0, row.HeavyCavalry);
        Assert.Equal(1, row.Spearmen);

        NextPulse(sim);
        row = ref w.Rulers.Get(r);
        Assert.Equal(1, row.Defaults); // still the same default
        Assert.Equal(0, row.TotalRegiments);
    }

    // ---- Construction (11 §5, §6.7) ----

    [Fact]
    public void Construction_IsPaidMonthlyAndFinishes()
    {
        var (w, r) = Realm(1, 5, TitleTier.County, player: true);
        CountyId c = default;
        foreach (CountyId id in w.Counties)
        {
            c = id;
        }

        HoldingId town = w.Counties.Get(c).GetHolding(1);
        int market = B.BuildingIndex("market");
        w.Rulers.Get(r).Gold = Fx.FromInt(100);
        w.Rulers.Get(r).Construction0 = new ConstructionSlot { Holding = town, Building = HoldingRow.PackBuilding(market, 1), MonthsLeft = 2, Monthly = Fx.FromInt(3) };

        RealmLedger l = Ledger(w, r);
        Assert.Equal(Fx.FromInt(3), l.ConstructionSpend);
        Assert.Equal(l.Gross - l.PaidToLiege - l.RetinueUpkeep - l.LevyUpkeep - l.CourtUpkeep - l.ConstructionSpend, l.Net);

        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(1, w.Rulers.Get(r).Construction0.MonthsLeft);
        NextPulse(sim);
        Assert.False(w.Rulers.Get(r).Construction0.IsActive);
        ref HoldingRow h = ref w.Holdings.Get(town);
        bool found = false;
        for (int s = 0; s < HoldingRow.BuildingSlots; s++)
        {
            found |= h.GetBuilding(s) == HoldingRow.PackBuilding(market, 1);
        }

        Assert.True(found);
    }

    [Fact]
    public void Construction_PausesInDebt()
    {
        var (w, r) = Realm(1, 5, TitleTier.County, player: true);
        HoldingId town = default;
        foreach (CountyId id in w.Counties)
        {
            town = w.Counties.Get(id).GetHolding(1);
        }

        ref RulerRow row = ref w.Rulers.Get(r);
        row.Gold = Fx.FromInt(-5);
        row.DebtStage = DebtStage.Debt;
        row.Construction0 = new ConstructionSlot { Holding = town, Building = HoldingRow.PackBuilding(B.BuildingIndex("market"), 1), MonthsLeft = 2, Monthly = Fx.FromInt(3) };
        Assert.Equal(Fx.Zero, Ledger(w, r).ConstructionSpend);
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(2, w.Rulers.Get(r).Construction0.MonthsLeft);
    }

    [Fact]
    public void ConstructionCost_FollowsTheSpecFormula()
    {
        // 11 §5.2: 80 × Индекс цен 1,10 × рельеф (равнина 1,0) × max(0,6; (1 − 0,005 × 10)(1 − 0)) = 83,6.
        int plains = 0;
        Fx cost = EconomyMath.ConstructionCost(B, 1, Fx.Parse("1.1"), plains, 10, 0);
        Assert.Equal(Fx.Parse("83.6").ToString(2), cost.ToString(2));
        Assert.Equal(12, EconomyMath.ConstructionMonths(B.Economy, 1));
        Assert.Equal(36, EconomyMath.ConstructionMonths(B.Economy, 4));
    }

    // ---- AI budget (11 §12.2) ----

    [Fact]
    public void BudgetAi_ChoosesModestCourtInDebt()
    {
        var (w, r) = Realm(1, 5, TitleTier.County, player: false);
        w.Rulers.Get(r).Gold = Fx.FromInt(-50);
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(CourtPomp.Modest, w.Rulers.Get(r).Court);
        Assert.Equal(0, w.Rulers.Get(r).Construction0.MonthsLeft);
    }

    [Fact]
    public void BudgetAi_RichRealmBuildsHiresAndShowsSplendour()
    {
        var (w, r) = Realm(2, 5, TitleTier.Duchy, player: false);
        w.Rulers.Get(r).Gold = Fx.FromInt(100000);
        var sim = Sim(w);
        NextPulse(sim);
        ref RulerRow row = ref w.Rulers.Get(r);
        Assert.Equal(CourtPomp.Splendid, row.Court);
        Assert.True(row.Construction0.IsActive);
        Assert.True(row.TotalRegiments >= 1);
        Assert.True(sim.BudgetAi.HireSpend(r) > Fx.Zero);
    }

    [Fact]
    public void BudgetAi_NeverGoesBelowTheGovernmentMinimumCourt()
    {
        var (w, r) = Realm(1, 5, TitleTier.County, player: false);
        int chancery = B.GovernmentIndex("chancery");
        Assert.Equal(CourtPomp.Proper, B.Government(chancery).CourtMinimum);
        w.Rulers.Get(r).Government = (byte)chancery;
        w.Rulers.Get(r).Gold = Fx.FromInt(-50);
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(CourtPomp.Proper, w.Rulers.Get(r).Court);
    }

    [Fact]
    public void BudgetAi_LeavesThePlayerAlone()
    {
        var (w, r) = Realm(1, 5, TitleTier.County, player: true);
        w.Rulers.Get(r).Gold = Fx.FromInt(100000);
        CourtPomp before = w.Rulers.Get(r).Court;
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(before, w.Rulers.Get(r).Court);
        Assert.False(w.Rulers.Get(r).Construction0.IsActive);
        Assert.Equal(0, w.Rulers.Get(r).TotalRegiments);
    }

    // ---- Abstract holdings (05 §10.1, ADR-S3-01) ----

    [Fact]
    public void AbstractTenure_KeepsTheDomainAtTheLimitAndPaysTheVassalShare()
    {
        var (w, r) = Realm(8, 5, TitleTier.Kingdom, player: true);
        var all = new List<CountyId>();
        foreach (CountyId c in w.Counties)
        {
            all.Add(c);
        }

        RealmLedger before = Ledger(w, r);
        Assert.True(before.DomainCounties > before.DomainLimit);

        List<CountyId> moved = RealmSetup.AssignAbstractTenure(w, B, all);
        RealmLedger l = Ledger(w, r);
        Assert.Equal(8 - l.DomainLimit, moved.Count);
        Assert.Equal(l.DomainLimit, l.DomainCounties);
        Assert.Equal(moved.Count, l.AbstractCounties);
        Assert.Equal(EconomyMath.VassalShare(B, l.AbstractRaw, w.Rulers.Get(r)), l.AbstractIncome);
        Assert.True(l.AbstractIncome > Fx.Zero && l.AbstractIncome < l.AbstractRaw);

        // The richest counties stay in the domain: no abstract county earns more than a domain county.
        Fx minDirect = Fx.FromInt(1000000), maxAbstract = Fx.Zero;
        foreach (CountyId c in all)
        {
            Fx income = EconomyMath.CountyIncome(w, B, c);
            if (w.Counties.Get(c).Tenure == CountyTenure.Abstract)
            {
                maxAbstract = Fx.Max(maxAbstract, income);
            }
            else
            {
                minDirect = income < minDirect ? income : minDirect;
            }
        }

        Assert.True(maxAbstract <= minDirect);
    }

    [Fact]
    public void Bi867_NoRulerStartsOverTheDomainLimit()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        Assert.NotEmpty(lw.AbstractCounties);
        var eco = new EconomySystem(B);
        eco.Compute(lw.World, lw.World.Date);
        foreach (CharacterId id in lw.World.Rulers)
        {
            if (eco.TryGetLedger(id, out RealmLedger l) && l.DomainCounties > 0)
            {
                Assert.True(l.DomainCounties <= Math.Max(l.DomainLimit, 1), $"{lw.Name(id)}: {l.DomainCounties} > {l.DomainLimit}");
            }
        }

        foreach (CountyId c in lw.AbstractCounties)
        {
            Assert.Equal(CountyTenure.Abstract, lw.World.Counties.Get(c).Tenure);
        }
    }

    // ---- Ceremonies (11 §6.6.6) ----

    [Fact]
    public void Ceremonies_PriceAndRewardFollowTheSpec()
    {
        Fx md = Fx.FromInt(10);
        Assert.Equal(Fx.FromInt(60), Ceremonies.GoldCost(B, CeremonyKind.Coronation, TitleTier.Kingdom, md));
        Assert.Equal(Fx.FromInt(100), Ceremonies.GoldCost(B, CeremonyKind.Coronation, TitleTier.Empire, md));
        Assert.Equal(Fx.FromInt(100), Ceremonies.PietyCost(B, CeremonyKind.Coronation, TitleTier.Kingdom));
        Assert.Equal(Fx.FromInt(200), Ceremonies.PrestigeGain(B, CeremonyKind.Coronation, TitleTier.Kingdom));
        Assert.Equal(Fx.FromInt(10), Ceremonies.GoldCost(B, CeremonyKind.Funeral, TitleTier.County, md));
        Assert.Equal(Fx.FromInt(15), Ceremonies.GoldCost(B, CeremonyKind.Funeral, TitleTier.Duchy, md));
        Assert.Equal(Fx.FromInt(30), Ceremonies.GoldCost(B, CeremonyKind.Funeral, TitleTier.Empire, md));
        Assert.Equal(Fx.FromInt(150), Ceremonies.PrestigeGain(B, CeremonyKind.RoyalWedding, TitleTier.Kingdom));
        Assert.Equal(Fx.FromInt(15), Ceremonies.GoldCost(B, CeremonyKind.GreatFeast, TitleTier.Duchy, md));
    }

    [Fact]
    public void Ceremonies_AreRefusedAtTheDebtLimit()
    {
        var w = new World(1, Start);
        CharacterId heir = w.CreateCharacter(new CharacterRow());
        ref RulerRow r = ref w.EnsureRuler(heir);
        r.Md12 = Fx.FromInt(4);
        r.Gold = Fx.FromInt(10);
        Assert.True(Ceremonies.PayFuneral(w, B, heir, TitleTier.Kingdom, out Fx paid));
        Assert.Equal(Fx.FromInt(8), paid);
        Assert.Equal(Fx.FromInt(2), w.Rulers.Get(heir).Gold);

        w.Rulers.Get(heir).DebtStage = DebtStage.Limit;
        Assert.False(Ceremonies.Perform(w, B, heir, CeremonyKind.GreatFeast, TitleTier.Kingdom, out paid));
        Assert.Equal(Fx.Zero, paid);
        Assert.Equal(Fx.FromInt(2), w.Rulers.Get(heir).Gold);
    }

    [Fact]
    public void InheritTreasury_SplitsGoldOrDebtByIncome()
    {
        var w = new World(1, Start);
        CharacterId dead = w.CreateCharacter(new CharacterRow());
        CharacterId a = w.CreateCharacter(new CharacterRow());
        CharacterId b = w.CreateCharacter(new CharacterRow());
        w.EnsureRuler(dead).Gold = Fx.FromInt(-100);
        w.EnsureRuler(a).LastDomainIncome = Fx.FromInt(3);
        w.EnsureRuler(b).LastDomainIncome = Fx.FromInt(1);
        Ceremonies.InheritTreasury(w, dead, new[] { a, b });
        Assert.Equal(Fx.Zero, w.Rulers.Get(dead).Gold);
        Assert.Equal(Fx.FromInt(-75), w.Rulers.Get(a).Gold);
        Assert.Equal(Fx.FromInt(-25), w.Rulers.Get(b).Gold);
    }

    // ---- Economic region (11 §4.6, R-06) ----

    [Fact]
    public void EraGrowth_DependsOnTheEconomicRegion()
    {
        Assert.Equal(Fx.Parse("0.8"), B.Economy.EraGrowthAt(900, EconomicRegion.Europe));
        Assert.Equal(Fx.One, B.Economy.EraGrowthAt(900, EconomicRegion.MiddleEast));
        Assert.Equal(B.Economy.EraGrowthAt(1000, EconomicRegion.Europe), B.Economy.EraGrowthAt(1000));
        Assert.Equal(EconomicRegion.Europe, TestPaths.Start867.RegionFor("c_winchester"));
    }

    // ---- Corridors (11 §2.2, §10.2–§10.4) ----

    [Fact]
    public void Corridors_BenchRankIsTheSmallerOfTitleAndSize()
    {
        BalanceCorridors c = BalanceCorridors.LoadDirectory(TestPaths.BalanceDir);
        Assert.Equal(TitleTier.County, c.SizeClass(3));
        Assert.Equal(TitleTier.Duchy, c.SizeClass(10));
        Assert.Equal(TitleTier.Kingdom, c.SizeClass(13));
        Assert.Equal(TitleTier.Empire, c.SizeClass(46));
        Assert.Equal(TitleTier.Duchy, c.BenchRank(TitleTier.Kingdom, 10));
        Assert.Equal(TitleTier.County, c.BenchRank(TitleTier.County, 20));
        Assert.Equal(Fx.FromInt(5), c.IncomeAt(867, TitleTier.Duchy)!.Gross.Min);
        Assert.Equal(Fx.FromInt(8), c.IncomeAt(1100, TitleTier.Duchy)!.Gross.Min);
        Assert.Equal(Fx.FromInt(5), c.IncomeAt(800, TitleTier.Duchy)!.Gross.Min);
    }

    [Fact]
    public void BalanceCheck_FlagsSharesAgainstTheCorridors()
    {
        BalanceCorridors c = BalanceCorridors.LoadDirectory(TestPaths.BalanceDir);
        var t = new RealmPeriodTotals
        {
            Months = 12,
            Gross = Fx.FromInt(96),    // 8/mo: duke 867 corridor 5–11
            Domain = Fx.FromInt(62),   // 65 %
            Vassal = Fx.FromInt(34),   // 35 %: above 15–25 %
            Retinue = Fx.FromInt(29),  // 30 %
            Court = Fx.FromInt(5),     // 5 %
            Construction = Fx.FromInt(10), // 10 %: below 15–30 %
        };
        BalanceVerdict v = BalanceCheck.Evaluate(c, 867, TitleTier.Kingdom, 8, t, Fx.FromInt(100), Fx.FromInt(10));
        Assert.Equal(TitleTier.Duchy, v.BenchRank);
        Assert.Equal(Fx.FromInt(8), v.GrossMonthly);
        Assert.Equal(0, v.GrossFlag);
        Assert.Equal(0, v.DomainFlag);
        Assert.Equal(1, v.VassalFlag);
        Assert.Equal(0, v.ArmyFlag);
        Assert.Equal(0, v.CourtFlag);
        Assert.Equal(-1, v.ConstructionFlag);
        Assert.Equal(Fx.FromInt(10), v.TreasuryMd12);
        Assert.Equal(0, v.TreasuryFlag);
        Assert.Equal("high", BalanceCheck.FlagText(v.VassalFlag));
    }
}
