using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.Synthetic;

namespace MK.Sim.Tests;

/// <summary>Regression tests of the s3/econ review (docs/dev/s3-econ.md, section «Ревью»).</summary>
public class EconomyReviewTests
{
    private static BalanceTables B => TestPaths.Balance;

    private static readonly GameDate Start = GameDate.FromYmd(1066, 9, 1);

    private static (World W, CharacterId Ruler, List<CountyId> Counties) Realm(int counties, TitleTier top, bool player)
    {
        var w = new World(1, Start);
        CharacterId r = w.CreateCharacter(new CharacterRow { Stewardship = 5 });
        if (player)
        {
            w.Characters.Get(r).Flags |= CharacterFlags.Player;
        }

        w.EnsureRuler(r);
        if (top > TitleTier.County)
        {
            TitleId primary = w.CreateTitle(new TitleRow { Tier = top, Holder = r });
            w.Characters.Get(r).PrimaryTitle = primary;
        }

        var list = new List<CountyId>();
        for (int i = 0; i < counties; i++)
        {
            TitleId t = w.CreateTitle(new TitleRow { Tier = TitleTier.County, Holder = r });
            CountyId c = w.Counties.Create(new CountyRow { Title = t, Development = (byte)(10 + (5 * i)), Control = 100 });
            HoldingKind[] kinds = { HoldingKind.Castle, HoldingKind.Town, HoldingKind.Temple };
            for (int k = 0; k < kinds.Length; k++)
            {
                w.Counties.Get(c).SetHolding(k, w.Holdings.Create(new HoldingRow { County = c, Kind = kinds[k], Level = 1 }));
            }

            if (top == TitleTier.County && i == 0)
            {
                // County-tier primary title without TitleRow.Capital (as in synthetic worlds).
                w.Characters.Get(r).PrimaryTitle = t;
            }

            list.Add(c);
        }

        return (w, r, list);
    }

    private static Simulation Sim(World w)
    {
        var sim = new Simulation(w, B);
        sim.CountyYearly.Clear();
        return sim;
    }

    private static void NextPulse(Simulation sim)
    {
        GameDate d = sim.World.Date;
        sim.AdvanceTo(GameDate.FromYmd(d.Month == 12 ? d.Year + 1 : d.Year, d.Month == 12 ? 1 : d.Month + 1, 1));
    }

    [Fact]
    public void AiAtTheDebtLimit_DisbandsOneRegimentPerMonth()
    {
        // 11 §8.1 «Предел»: «автороспуск … дружины по полку в месяц» — the economy and the AI budget must not both disband.
        var (w, r, _) = Realm(1, TitleTier.County, player: false);
        ref RulerRow row = ref w.Rulers.Get(r);
        row.Gold = Fx.FromInt(-10000);
        row.Spearmen = 1;
        row.HeavyCavalry = 1;
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(DebtStage.Limit, w.Rulers.Get(r).DebtStage);
        Assert.Equal(1, w.Rulers.Get(r).TotalRegiments);
    }

    [Fact]
    public void AiTenure_GivesAwayThePoorestCountyButNotOneWithAPaidProject()
    {
        // Domain limit of a king with stewardship 5: 3 + 1 = 4; five counties → one excess.
        var (w, r, cs) = Realm(5, TitleTier.Kingdom, player: false);
        HoldingId town = w.Counties.Get(cs[0]).GetHolding(1);
        w.Rulers.Get(r).Construction0 = new ConstructionSlot { Holding = town, Building = HoldingRow.PackBuilding(B.BuildingIndex("market"), 1), MonthsLeft = 10, Monthly = Fx.FromInt(1) };
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(CountyTenure.Direct, w.Counties.Get(cs[0]).Tenure); // poorest, but its project is paid for
        Assert.Equal(CountyTenure.Abstract, w.Counties.Get(cs[1]).Tenure); // next poorest
        Assert.True(w.Rulers.Get(r).Construction0.IsActive);

        NextPulse(sim);
        Assert.Equal(CountyTenure.Abstract, w.Counties.Get(cs[1]).Tenure);
        Assert.True(sim.Economy.TryGetLedger(r, out RealmLedger l));
        Assert.Equal(l.DomainLimit, l.DomainCounties);
    }

    [Fact]
    public void AiTenure_TakesBackTheRichestAbstractCountyUnderTheLimit()
    {
        var (w, r, cs) = Realm(4, TitleTier.Kingdom, player: false);
        w.Counties.Get(cs[2]).Tenure = CountyTenure.Abstract;
        w.Counties.Get(cs[3]).Tenure = CountyTenure.Abstract;
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(CountyTenure.Direct, w.Counties.Get(cs[3]).Tenure);
        Assert.Equal(CountyTenure.Abstract, w.Counties.Get(cs[2]).Tenure);
    }

    [Fact]
    public void AiTenure_NeverGivesAwayTheCountOwnPrimaryCounty()
    {
        // A count over the domain limit (3) whose primary county title has no TitleRow.Capital.
        var (w, r, cs) = Realm(4, TitleTier.County, player: false);
        w.Counties.Get(cs[0]).Development = 0; // the primary county is the poorest
        var sim = Sim(w);
        NextPulse(sim);
        Assert.Equal(CountyTenure.Direct, w.Counties.Get(cs[0]).Tenure);
        Assert.Equal(CountyTenure.Abstract, w.Counties.Get(cs[1]).Tenure);
        Assert.Equal(cs[0], RealmSetup.CapitalOf(w, r));
    }

    [Fact]
    public void GrantTitle_EndsTheAbstractTenureEvenWithoutATitleCapital()
    {
        SyntheticWorld s = SyntheticWorldBuilder.Build(42, TestPaths.Balance);
        var sim = new Simulation(s.World, TestPaths.Balance);
        World w = sim.World;
        CharacterId duke = s.Dukes[0];
        TitleId county = s.DukeCounties[0][1];
        Assert.True(w.Titles.Get(county).Capital.IsNone); // synthetic county titles carry no capital
        CountyId cid = CountyId.None;
        foreach (CountyId c in w.Counties)
        {
            if (w.Counties.Get(c).Title == county)
            {
                cid = c;
            }
        }

        w.Counties.Get(cid).Tenure = CountyTenure.Abstract;
        CharacterId child = w.Indexes.ChildrenOf(w, duke)[0];
        sim.Submit(new GrantTitleCommand(duke, county, child));
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[^1].Status);
        Assert.Equal(CountyTenure.Direct, w.Counties.Get(cid).Tenure);
    }
}
