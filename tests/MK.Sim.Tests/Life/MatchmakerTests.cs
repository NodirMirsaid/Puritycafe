using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>The yearly matchmaker «Сваха» (DYN-04, 05 §15) and the population regulator (L-08).</summary>
public class MatchmakerTests
{
    private static DemographyTables Always() => LifeWorld.Tables(t => { LifeWorld.Immortal(t); t.FamilyMarriageChance = Fx.One; });

    private static Simulation Run(LifeWorld lw, DemographyTables t, LifeContent? content = null, int year = 868)
    {
        Simulation sim = lw.Sim(t, new LifeOptions { Mode = content == null ? HistoryMode.Off : HistoryMode.Chronicle }, content);
        sim.AdvanceTo(GameDate.FromYmd(year, 1, 2));
        return sim;
    }

    [Fact]
    public void RulersChild_IsMatched_NeverWithCloseKin()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        CharacterId sister = lw.Add("Этельсвит", true, GameDate.FromYmd(850, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        CharacterId stranger = lw.Add("Эалсвит", true, GameDate.FromYmd(845, 6, 1), lw.HouseB, historical: false);
        Simulation sim = Run(lw, Always());

        Assert.Equal(stranger, lw.W.Characters.Get(son).PrimarySpouse);
        Assert.Equal(son, lw.W.Characters.Get(stranger).PrimarySpouse);
        Assert.True(lw.W.Characters.Get(sister).PrimarySpouse.IsNone);
        Assert.Equal(1, sim.Life!.Log.Count(LifeEventKind.Marriage));
        Assert.Empty(WorldInvariants.Check(lw.W));
    }

    [Fact]
    public void Disabled_NoMarriages()
    {
        LifeWorld lw = LifeWorld.Build();
        lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: false);
        DemographyTables t = Always();
        t.MatchmakingEnabled = false;
        Simulation sim = Run(lw, t, null, 870);
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.Marriage));
    }

    /// <summary>05 §15.6: the AI matches the ruler's family; two adults outside any ruling family are not matched to each other.</summary>
    [Fact]
    public void OutsideRulingFamilies_NobodySeeks()
    {
        LifeWorld lw = LifeWorld.Build();
        HouseId house = lw.W.Houses.Create(new HouseRow { Dynasty = lw.W.Dynasties.Create(new DynastyRow()) });
        lw.Add("Беорн", false, GameDate.FromYmd(845, 1, 1), house, historical: false);
        lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: false);
        Simulation sim = Run(lw, Always(), null, 875);
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.Marriage));
    }

    /// <summary>A historical character the content still expects (a pending historical marriage) is never matched; a free one is.</summary>
    [Fact]
    public void HistoryBound_IsNotMatched_FreeHistoricalIs()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: true);
        CharacterId bound = lw.Add("Этельсвит", true, GameDate.FromYmd(849, 1, 1), lw.HouseB, historical: true);
        CharacterId free = lw.Add("Эалсвит", true, GameDate.FromYmd(845, 6, 1), lw.HouseB, historical: true);
        lw.W.Characters.Get(bound).ContentKey = Fnv1a64.Hash("test.bound");
        var content = new LifeContent { StartDate = lw.W.Date };
        content.Marriages.Add(new HistoricalMarriageEntry { Husband = Fnv1a64.Hash("test.other"), Wife = Fnv1a64.Hash("test.bound"), On = GameDate.FromYmd(880, 1, 1) });

        Run(lw, Always(), content);
        Assert.True(lw.W.Characters.Get(bound).PrimarySpouse.IsNone, "bound by a pending historical marriage");
        Assert.Equal(son, lw.W.Characters.Get(free).PrimarySpouse);
    }

    /// <summary>
    /// 05 §15.2 / §15.6: the AI matches the families of AI rulers only. The children of the player's ruler are the player's to
    /// marry (the «Сваха» screen): the AI neither seeks a spouse for them nor takes them as partners for its own family.
    /// </summary>
    [Fact]
    public void PlayersFamily_IsNeitherSeekerNorPartner()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(849, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        CharacterId bride = lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: false);

        // An AI count with an unmarried son of the daughter's age.
        HouseId countHouse = lw.W.Houses.Create(new HouseRow { Dynasty = lw.W.Dynasties.Create(new DynastyRow()) });
        CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(820, 1, 1), countHouse, historical: false);
        lw.W.Characters.Get(count).Court = CharacterId.None;
        lw.W.SetTitleHolder(lw.Counties[3], count);
        lw.W.SetLiege(count, lw.King);
        CharacterId countSon = lw.Add("Беорнвульф", false, GameDate.FromYmd(846, 1, 1), countHouse, count, CharacterId.None, historical: false);
        lw.W.Characters.Get(lw.King).Flags |= CharacterFlags.Player;
        lw.W.RebuildIndexes();

        DemographyTables t = Always();
        t.TimePersonEnabled = false;
        Run(lw, t);
        Assert.True(lw.W.Characters.Get(son).PrimarySpouse.IsNone, "the player's son is not matched by the AI");
        Assert.True(lw.W.Characters.Get(daughter).PrimarySpouse.IsNone, "the player's daughter is not taken by an AI family");
        Assert.Equal(bride, lw.W.Characters.Get(countSon).PrimarySpouse);
        Assert.Empty(WorldInvariants.Check(lw.W));
    }

    /// <summary>A widowed ruler remarries at the next yearly round; the marriage is journaled as a remarriage.</summary>
    [Fact]
    public void WidowedRuler_Remarries()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId bride = lw.Add("Эалсвит", true, GameDate.FromYmd(846, 6, 1), lw.HouseB, historical: false);
        LifeRules.Kill(lw.W, lw.Queen, lw.W.Date, LifeEventKind.Death, null);
        Assert.NotEqual(CharacterFlags.None, lw.W.Characters.Get(lw.King).Flags & CharacterFlags.Widowed);

        Simulation sim = Run(lw, Always());
        Assert.Equal(bride, lw.W.Characters.Get(lw.King).PrimarySpouse);
        Assert.Equal(CharacterFlags.None, lw.W.Characters.Get(lw.King).Flags & CharacterFlags.Widowed);
        LifeEvent e = sim.Life!.Log.Events.Single(x => x.Kind == LifeEventKind.Marriage);
        Assert.Equal(1, e.Detail);
    }

    /// <summary>Two landed rulers are not matched (they would keep two courts and have no common household).</summary>
    [Fact]
    public void TwoLandedRulers_AreNotMatched()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        CharacterId countess = lw.Add("Эалсвит", true, GameDate.FromYmd(846, 6, 1), lw.HouseB, historical: false);
        lw.W.Characters.Get(countess).Court = CharacterId.None;
        lw.W.SetTitleHolder(lw.Counties[3], countess);
        LifeRules.Kill(lw.W, lw.Queen, lw.W.Date, LifeEventKind.Death, null);
        DemographyTables t = Always();
        t.TimePersonEnabled = false;
        Run(lw, t);
        Assert.True(lw.W.Characters.Get(lw.King).PrimarySpouse.IsNone);
    }

    /// <summary>
    /// 09 §C.0.3: a ruler with nobody to marry gets a «человек времени» at his court — named from the culture pool, 18–35,
    /// no house — but only when the culture has a pool (names are never invented) and the court has fewer than 6 adults.
    /// </summary>
    [Fact]
    public void TimePerson_ArrivesForUnmatchedRuler_OnlyWithAPool()
    {
        LifeWorld none = LifeWorld.Build(married: false);
        LifeRules.Kill(none.W, none.Queen, none.W.Date, LifeEventKind.Death, null);
        Simulation noPool = Run(none, Always(), new LifeContent { StartDate = none.W.Date });
        Assert.Equal(0, noPool.Life!.Log.Count(LifeEventKind.TimePerson));
        Assert.True(none.W.Characters.Get(none.King).PrimarySpouse.IsNone);

        LifeWorld lw = LifeWorld.Build(married: false);
        LifeRules.Kill(lw.W, lw.Queen, lw.W.Date, LifeEventKind.Death, null);
        var content = new LifeContent { StartDate = lw.W.Date };
        content.AddPoolName(LifeWorld.Culture, new PoolName { Ru = "Эадгифу", Female = true, FirstAttested = 800, LastAttested = 1000, Band = 0 });
        Simulation sim = Run(lw, Always(), content);

        LifeEvent arrival = sim.Life!.Log.Events.Single(x => x.Kind == LifeEventKind.TimePerson);
        CharacterId wife = arrival.Subject;
        ref CharacterRow w = ref lw.W.Characters.Get(wife);
        Assert.Equal(lw.King, arrival.Other);
        Assert.Equal(wife, lw.W.Characters.Get(lw.King).PrimarySpouse);
        Assert.Equal("Эадгифу", lw.W.Names[w.Name]);
        Assert.True(w.IsFemale);
        Assert.True(w.House.IsNone);
        Assert.Equal(0UL, w.ContentKey);
        Assert.Equal(CharacterFlags.None, w.Flags & CharacterFlags.Historical);
        Assert.Equal(lw.King, w.Court);
        Assert.InRange(LifeRules.Age(w, lw.W.Date), 18, 35);
        Assert.Empty(WorldInvariants.Check(lw.W));

        // A full court (6 adults) receives nobody.
        LifeWorld full = LifeWorld.Build(married: false);
        LifeRules.Kill(full.W, full.Queen, full.W.Date, LifeEventKind.Death, null);
        for (int i = 0; i < 5; i++)
        {
            full.Add("Беорн", false, GameDate.FromYmd(830 + i, 1, 1), full.HouseB, historical: false);
        }

        Simulation fullSim = Run(full, Always(), content);
        Assert.Equal(0, fullSim.Life!.Log.Count(LifeEventKind.TimePerson));
    }

    [Fact]
    public void PressureFactor_FullBelowSoftShare_ZeroAtCapacity_LinearBetween()
    {
        DemographyTables t = LifeWorld.Tables(x =>
        {
            x.CapacityPerCounty = 4;
            x.PressureSoftShare = Fx.FromRatio(3, 4);
        });

        // 10 counties: capacity 40, soft 30.
        Assert.Equal(Fx.One, Matchmaker.PressureFactor(t, 30, 10));
        Assert.Equal(Fx.FromRatio(1, 2), Matchmaker.PressureFactor(t, 35, 10));
        Assert.Equal(Fx.Zero, Matchmaker.PressureFactor(t, 40, 10));
        Assert.Equal(Fx.Zero, Matchmaker.PressureFactor(t, 400, 10));
    }

    /// <summary>The hard cap below INV-POP (07 §16.2): nobody is matched and nobody conceives.</summary>
    [Fact]
    public void HardCap_StopsMatchingAndConception()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: false);
        DemographyTables t = Always();
        t.PopulationHardCap = 3;
        Simulation sim = Run(lw, t, null, 872);
        Assert.True(lw.W.Characters.Get(son).PrimarySpouse.IsNone);
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.Birth));
    }

    /// <summary>
    /// Many candidates (a test fixture of 600 unmarried adults at one court): one yearly round marries the ruler's family
    /// with the closest-age, highest-scoring partner and stays deterministic across runs.
    /// </summary>
    [Fact]
    public void LargePool_IsDeterministic_AndPrefersRankAndAge()
    {
        static (ulong Hash, CharacterId Spouse) Once()
        {
            LifeWorld lw = LifeWorld.Build();
            CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(845, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
            for (int i = 0; i < 600; i++)
            {
                lw.Add(string.Empty, (i & 1) == 0, GameDate.FromYmd(825 + (i % 25), 1 + (i % 12), 1), lw.HouseB, historical: false);
            }

            // A count's daughter of the right age: rank closer to the king's son than any lowborn candidate.
            TitleId county = lw.Counties[3];
            HouseId countHouse = lw.W.Houses.Create(new HouseRow { Dynasty = lw.W.Dynasties.Create(new DynastyRow()) });
            CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(820, 1, 1), countHouse, historical: false);
            lw.W.Characters.Get(count).Court = CharacterId.None;
            lw.W.SetTitleHolder(county, count);
            lw.W.SetLiege(count, lw.King);
            CharacterId daughter = lw.Add("Эалсвит", true, GameDate.FromYmd(848, 2, 1), countHouse, count, CharacterId.None, historical: false);
            lw.W.RebuildIndexes();
            Run(lw, Always());
            return (lw.W.ComputeHash(), lw.W.Characters.Get(son).PrimarySpouse == daughter ? daughter : CharacterId.None);
        }

        (ulong Hash, CharacterId Spouse) a = Once();
        (ulong Hash, CharacterId Spouse) b = Once();
        Assert.Equal(a, b);
        Assert.False(a.Spouse.IsNone, "the king's son marries the count's daughter");
    }
}
