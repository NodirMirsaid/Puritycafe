using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>Succession by the default law (05 §9.1 «Раздел», male preference); the other laws are in <see cref="SuccessionLawsTests"/>.</summary>
public class SuccessionTests
{
    private static int CountHeld(World w, CharacterId id) => w.Indexes.TitlesOf(w, id).Length;

    private static void AssertNoDeadHolders(World w)
    {
        foreach (TitleId t in w.Titles)
        {
            CharacterId h = w.Titles.Get(t).Holder;
            Assert.True(h.IsNone || w.Characters.Get(h).IsAlive, "title " + t + " kept a dead holder");
        }

        Assert.Empty(WorldInvariants.Check(w));
    }

    [Fact]
    public void TwoSons_PartitionTheRealm_EldestKeepsPrimaryAndCapital()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId elder = lw.Add("Этельхельм", false, GameDate.FromYmd(860, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId younger = lw.Add("Этельвольд", false, GameDate.FromYmd(862, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(858, 1, 1), lw.HouseA, lw.King, lw.Queen);
        var log = new LifeLog();

        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, log);

        Assert.Equal(elder, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(elder, lw.W.Titles.Get(lw.Counties[0]).Holder);
        Assert.Equal(lw.Kingdom, lw.W.Characters.Get(elder).PrimaryTitle);
        Assert.True(CountHeld(lw.W, younger) > 0, "the younger son receives a share");
        Assert.Equal(0, CountHeld(lw.W, daughter));
        Assert.Equal(elder, lw.W.Characters.Get(younger).Liege);
        Assert.Equal(5, log.Count(LifeEventKind.TitleTransfer));
        // Treasury split among the titled heirs (11 §8.3, BAL-051, Ceremonies.InheritTreasury): no income yet → equal shares.
        Assert.Equal(Fx.FromInt(50), lw.W.Rulers.Get(elder).Gold);
        Assert.Equal(Fx.FromInt(50), lw.W.Rulers.Get(younger).Gold);
        Assert.False(lw.W.Rulers.Contains(lw.King));
        Assert.Equal(elder, lw.W.Characters.Get(lw.Queen).Court);
        Assert.Equal(elder, lw.W.Characters.Get(daughter).Court);
        Assert.Equal(elder, lw.W.Dynasties.Get(lw.DynA).Head);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void WithEconomy_MainHeirTakesRealmSettingsAndPaysFuneral()
    {
        // Integration of DYN-01 with economy v1: 11 §6.6.6 funeral (kingdom: 2 × МД12) and §8.3 treasury split.
        LifeWorld lw = LifeWorld.Build();
        CharacterId elder = lw.Add("Этельхельм", false, GameDate.FromYmd(860, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId younger = lw.Add("Этельвольд", false, GameDate.FromYmd(862, 1, 1), lw.HouseA, lw.King, lw.Queen);
        lw.W.Rulers.Get(lw.King).Md12 = Fx.FromInt(10);

        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null, TestPaths.Balance);

        Assert.Equal(Fx.FromInt(10), lw.W.Rulers.Get(elder).Md12);
        Assert.Equal(Fx.FromInt(30), lw.W.Rulers.Get(elder).Gold);
        Assert.Equal(Fx.FromInt(50), lw.W.Rulers.Get(younger).Gold);
        Assert.True(lw.W.Rulers.Get(elder).Prestige > Fx.Zero);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void OnlyDaughters_Inherit_WhenThereAreNoSons()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(858, 1, 1), lw.HouseA, lw.King, lw.Queen);
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(daughter, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(5, CountHeld(lw.W, daughter));
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void ClericSon_IsSkipped_BrotherInherits()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId father = lw.Add("Этельвульф", false, GameDate.FromYmd(795, 1, 1), lw.HouseA);
        lw.W.SetParents(lw.King, father, CharacterId.None);
        CharacterId brother = lw.Add("Альфред", false, GameDate.FromYmd(849, 1, 1), lw.HouseA, father);
        CharacterId monk = lw.Add("Этельхельм", false, GameDate.FromYmd(860, 1, 1), lw.HouseA, lw.King, lw.Queen);
        lw.W.Characters.Get(monk).Flags |= CharacterFlags.Clergy;
        LifeRules.Kill(lw.W, father, GameDate.FromYmd(858, 1, 13), LifeEventKind.Death, null);

        Assert.Equal(new[] { brother }, Succession.Heirs(lw.W, lw.King));
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(brother, lw.W.Titles.Get(lw.Kingdom).Holder);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void GrandsonByEldestLine_BeforeSiblings()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId grandson = lw.Add("Этельред", false, GameDate.FromYmd(866, 1, 1), lw.HouseA, son);
        LifeRules.Kill(lw.W, son, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(new[] { grandson }, Succession.Heirs(lw.W, lw.King));
    }

    [Fact]
    public void NoHeirs_EscheatToLiege()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        lw.W.Characters.Get(count).Court = CharacterId.None;
        lw.Grant(lw.Counties[3], count);
        lw.W.SetLiege(count, lw.King);
        lw.W.Characters.Get(count).PrimaryTitle = lw.Counties[3];

        // House B has the queen: she is the nearest dynasty member, so remove her from the dynasty first.
        lw.W.Characters.Get(lw.Queen).House = HouseId.None;
        lw.W.Dynasties.Get(lw.DynB).MemberCountAlive = 1;
        lw.W.Houses.Get(lw.HouseB).Head = count;
        lw.W.Dynasties.Get(lw.DynB).Head = count;

        LifeRules.Kill(lw.W, count, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(lw.King, lw.W.Titles.Get(lw.Counties[3]).Holder);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void NoHeirs_NoLiege_TheOnlyVassalIsElected()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        lw.W.Characters.Get(count).Court = CharacterId.None;
        lw.Grant(lw.Counties[3], count);
        lw.W.SetLiege(count, lw.King);
        lw.W.Characters.Get(count).PrimaryTitle = lw.Counties[3];

        // The king is the only member of his dynasty: the great vassal is elected (fallback of DYN-02).
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(count, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(count, lw.W.Titles.Get(lw.Counties[0]).Holder);
        Assert.Equal(count, lw.W.Titles.Get(lw.Counties[3]).Holder);
        Assert.True(lw.W.Characters.Get(count).Liege.IsNone);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void DyingTwice_InSequence_KeepsInvariants()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId grandson = lw.Add("Этельред", false, GameDate.FromYmd(866, 1, 1), lw.HouseA, son);
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        LifeRules.Kill(lw.W, son, lw.W.Date.AddDays(1), LifeEventKind.Death, null);
        Assert.Equal(grandson, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(Fx.FromInt(100), lw.W.Rulers.Get(grandson).Gold);
        AssertNoDeadHolders(lw.W);
    }

    /// <summary>
    /// 05 §9.1 step 5: a junior heir who receives a second duchy of the primary's tier (step 3) also receives the
    /// counties de jure inside it; the counties of the primary duchy go to the heir with the fewest counties so far (L-13), the capital to the first.
    /// </summary>
    [Fact]
    public void DukeWithTwoDuchies_SecondDuchyCarriesItsCounties()
    {
        LifeWorld lw = LifeWorld.Build();
        World w = lw.W;
        var duchies = new List<TitleId>();
        var counties = new List<List<TitleId>>();
        for (int d = 0; d < 2; d++)
        {
            TitleId duchy = w.Titles.Create(new TitleRow { Tier = TitleTier.Duchy, DejureParent = lw.Kingdom });
            var inner = new List<TitleId>();
            for (int i = 0; i < 2; i++)
            {
                TitleId t = w.Titles.Create(new TitleRow { Tier = TitleTier.County, DejureParent = duchy });
                CountyId c = w.Counties.Create(new CountyRow { Title = t, Development = 5, Control = 100 });
                w.Titles.Get(t).Capital = c;
                inner.Add(t);
            }

            w.Titles.Get(duchy).Capital = w.Titles.Get(inner[0]).Capital;
            duchies.Add(duchy);
            counties.Add(inner);
        }

        CharacterId duke = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        w.Characters.Get(duke).Court = CharacterId.None;
        foreach (TitleId t in duchies)
        {
            lw.Grant(t, duke);
        }

        foreach (List<TitleId> inner in counties)
        {
            foreach (TitleId t in inner)
            {
                lw.Grant(t, duke);
            }
        }

        w.SetLiege(duke, lw.King);
        w.Characters.Get(duke).PrimaryTitle = duchies[0];
        w.Characters.Get(duke).Flags |= CharacterFlags.Ruler;
        w.EnsureRuler(duke);
        CharacterId elder = lw.Add("Беорнвульф", false, GameDate.FromYmd(850, 1, 1), lw.HouseB, duke);
        CharacterId younger = lw.Add("Беорнред", false, GameDate.FromYmd(852, 1, 1), lw.HouseB, duke);

        LifeRules.Kill(w, duke, w.Date, LifeEventKind.Death, null);

        Assert.Equal(elder, w.Titles.Get(duchies[0]).Holder);
        Assert.Equal(younger, w.Titles.Get(duchies[1]).Holder);
        Assert.Equal(elder, w.Titles.Get(counties[0][0]).Holder);
        Assert.Equal(elder, w.Titles.Get(counties[0][1]).Holder); // L-13: to the heir with the fewest counties
        Assert.Equal(younger, w.Titles.Get(counties[1][0]).Holder);
        Assert.Equal(younger, w.Titles.Get(counties[1][1]).Holder);
        Assert.Equal(lw.King, w.Characters.Get(elder).Liege);
        AssertNoDeadHolders(w);
    }

    /// <summary>A child heir takes the realm (no regency yet, 05 §9.6 is [1.0]); the widow and the court follow the child.</summary>
    [Fact]
    public void InfantSon_Inherits_CourtFollowsHim()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId baby = lw.Add("Этельред", false, GameDate.FromYmd(866, 11, 1), lw.HouseA, lw.King, lw.Queen);
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(baby, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(5, CountHeld(lw.W, baby));
        Assert.True(lw.W.Characters.Get(baby).Court.IsNone);
        Assert.Equal(baby, lw.W.Characters.Get(lw.Queen).Court);
        Assert.True(lw.W.Characters.Get(lw.Queen).PrimarySpouse.IsNone);
        AssertNoDeadHolders(lw.W);
    }

    /// <summary>Husband and wife die on the same day (Feb 29 of a leap year): both rows are closed, the heir takes everything.</summary>
    [Fact]
    public void SimultaneousDeaths_OnLeapDay_KeepInvariants()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(856, 2, 29), lw.HouseA, lw.King, lw.Queen);
        GameDate leap = GameDate.FromYmd(868, 2, 29);
        LifeRules.Kill(lw.W, lw.Queen, leap, LifeEventKind.Death, null);
        LifeRules.Kill(lw.W, lw.King, leap, LifeEventKind.Death, null);
        Assert.Equal(leap, lw.W.Characters.Get(lw.King).Death);
        Assert.Equal(leap, lw.W.Characters.Get(lw.Queen).Death);
        Assert.Equal(son, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(12, LifeRules.Age(lw.W.Characters.Get(son), leap));
        Assert.Equal(11, LifeRules.Age(lw.W.Characters.Get(son), GameDate.FromYmd(868, 2, 28)));
        AssertNoDeadHolders(lw.W);
    }
}
