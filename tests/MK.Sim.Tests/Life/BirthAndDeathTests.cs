using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>Natural death and game births (05 §5.6, 12 §1.5.2).</summary>
public class BirthAndDeathTests
{
    [Fact]
    public void Ruler_Dies_EventuallyWithoutBreakingInvariants()
    {
        LifeWorld lw = LifeWorld.Build();
        Simulation sim = lw.Sim(LifeWorld.Tables(t => t.Mortality = new[] { new MortalityBand(0, int.MaxValue, Fx.FromRatio(1, 2)) }));
        sim.AdvanceTo(GameDate.FromYmd(880, 1, 1));

        Assert.False(lw.W.Characters.Get(lw.King).IsAlive);
        Assert.NotEqual(default, lw.W.Characters.Get(lw.King).Death);
        Assert.True(sim.Life!.Log.Count(LifeEventKind.Death) >= 2);
        Assert.Empty(WorldInvariants.Check(lw.W));
        foreach (TitleId t in lw.W.Titles)
        {
            CharacterId h = lw.W.Titles.Get(t).Holder;
            Assert.True(h.IsNone || lw.W.Characters.Get(h).IsAlive);
        }
    }

    [Fact]
    public void MarriedCouple_HasChildren_OfFathersHouse_NamedAfterAncestors()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId grandfather = lw.Add("Этельвульф", false, GameDate.FromYmd(795, 1, 1), lw.HouseA);
        lw.W.SetParents(lw.King, grandfather, CharacterId.None);
        LifeRules.Kill(lw.W, grandfather, GameDate.FromYmd(858, 1, 13), LifeEventKind.Death, null);
        lw.W.RebuildIndexes();

        Simulation sim = lw.Sim(LifeWorld.Tables(LifeWorld.Immortal));
        sim.AdvanceTo(GameDate.FromYmd(877, 1, 1));

        ReadOnlySpan<CharacterId> kids = lw.W.Indexes.ChildrenOf(lw.W, lw.King);
        Assert.True(kids.Length >= 2, "10 years of a fertile marriage give children");
        var names = new List<string>();
        for (int i = 0; i < kids.Length; i++)
        {
            ref CharacterRow c = ref lw.W.Characters.Get(kids[i]);
            Assert.Equal(lw.HouseA, c.House);
            Assert.Equal(lw.Queen, c.Mother);
            Assert.Equal(LifeWorld.Culture, c.Culture);
            Assert.Equal(LifeWorld.Faith, c.Faith);
            Assert.Equal(lw.King, c.Court);
            Assert.Equal(CharacterFlags.None, c.Flags & CharacterFlags.Historical);
            if (c.Name != 0)
            {
                names.Add(lw.W.Names[c.Name]);
            }
        }

        // No pool is loaded: only names of ancestors are used (12 §1.5.2, no invented names).
        var allowed = new[] { "Этельвульф", "Этельред", "Эалсвит" };
        Assert.All(names, n => Assert.Contains(n, allowed));

        // Pregnancies are spaced: 280 days + 12 months of rest (05 §5.6).
        var births = new List<int>();
        for (int i = 0; i < kids.Length; i++)
        {
            births.Add(lw.W.Characters.Get(kids[i]).Birth.Days);
        }

        births.Sort();
        for (int i = 1; i < births.Count; i++)
        {
            Assert.True(births[i] - births[i - 1] >= 365 + 280 - 31);
        }

        Assert.Equal(1 + kids.Length, lw.W.Dynasties.Get(lw.DynA).MemberCountAlive);
        Assert.Empty(WorldInvariants.Check(lw.W));
    }

    [Fact]
    public void LivingSiblingName_IsNotRepeated()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId gf = lw.Add("Этельвульф", false, GameDate.FromYmd(795, 1, 1), lw.HouseA);
        lw.W.SetParents(lw.King, gf, CharacterId.None);
        lw.W.RebuildIndexes();
        Simulation sim = lw.Sim(LifeWorld.Tables(LifeWorld.Immortal));
        sim.AdvanceTo(GameDate.FromYmd(887, 1, 1));

        ReadOnlySpan<CharacterId> kids = lw.W.Indexes.ChildrenOf(lw.W, lw.King);
        var seen = new HashSet<(bool, ushort)>();
        for (int i = 0; i < kids.Length; i++)
        {
            ref CharacterRow c = ref lw.W.Characters.Get(kids[i]);
            if (c.Name != 0)
            {
                Assert.True(seen.Add((c.IsFemale, c.Name)), "two living siblings of one sex share a name");
            }
        }
    }

    [Fact]
    public void NoConception_WhenSpousesLiveAtDifferentCourts()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId other = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        lw.W.Characters.Get(other).Court = CharacterId.None;
        lw.Grant(lw.Counties[3], other);
        lw.W.Characters.Get(lw.Queen).Court = other;
        lw.W.RebuildIndexes();

        Simulation sim = lw.Sim(LifeWorld.Tables(LifeWorld.Immortal));
        sim.AdvanceTo(GameDate.FromYmd(872, 1, 1));
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.Birth));
        Assert.Equal(0, lw.W.Pregnancies.Count);
    }

    [Fact]
    public void UnmarriedCouple_HasNoChildren()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        LifeOptions noHistory = new() { Mode = HistoryMode.Off };
        Simulation sim = lw.Sim(LifeWorld.Tables(t => { LifeWorld.Immortal(t); t.MatchmakingEnabled = false; }), noHistory);
        sim.AdvanceTo(GameDate.FromYmd(872, 1, 1));
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.Birth));
    }

    [Fact]
    public void PregnantMother_DyingCancelsThePregnancy()
    {
        LifeWorld lw = LifeWorld.Build();
        lw.W.Pregnancies.Add(new PregnancyRow { Mother = lw.Queen, Father = lw.King, Conceived = lw.W.Date, Due = lw.W.Date.AddDays(280) });
        LifeRules.Kill(lw.W, lw.Queen, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(0, lw.W.Pregnancies.Count);
        Assert.True(lw.W.Characters.Get(lw.King).PrimarySpouse.IsNone);
        Assert.Empty(WorldInvariants.Check(lw.W));
    }

    [Fact]
    public void Newborn_GetsTablesDefaults()
    {
        LifeWorld lw = LifeWorld.Build();
        lw.W.Pregnancies.Add(new PregnancyRow { Mother = lw.Queen, Father = lw.King, Conceived = lw.W.Date, Due = lw.W.Date.AddDays(2) });
        Simulation sim = lw.Sim(LifeWorld.Tables(LifeWorld.Immortal));
        sim.AdvanceDays(3);
        Assert.Equal(1, sim.Life!.Log.Count(LifeEventKind.Birth));
        LifeEvent e = sim.Life.Log.Events[0];
        ref CharacterRow c = ref lw.W.Characters.Get(e.Subject);
        Assert.Equal(Fx16.FromInt(5), c.Health);
        Assert.Equal(50, c.Fertility);
        Assert.Equal(GameDate.FromYmd(867, 1, 3), c.Birth);
    }

    /// <summary>
    /// Naming without a pool walks all known ancestors. Under pedigree collapse (here: 26 generations, each couple
    /// the children of the previous one) the walk visits each ancestor once instead of 2^26 paths, and still finds
    /// the nearest attested name.
    /// </summary>
    [Fact]
    public void AncestorName_UnderPedigreeCollapse_IsFoundWithoutExplosion()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId father = lw.Add("Беорн", false, GameDate.FromYmd(500, 1, 1), lw.HouseA);
        CharacterId mother = lw.Add("Эадбург", true, GameDate.FromYmd(502, 1, 1), lw.HouseB);
        for (int g = 1; g <= 26; g++)
        {
            var birth = GameDate.FromYmd(500 + (g * 12), 1, 1);
            CharacterId son = lw.Add(string.Empty, false, birth, lw.HouseA, father, mother);
            CharacterId daughter = lw.Add(string.Empty, true, birth, lw.HouseA, father, mother);
            father = son;
            mother = daughter;
        }

        lw.W.RebuildIndexes();
        var naming = new Naming(LifeWorld.Tables(), new LifeContent());
        var rng = new Rng(1, 2);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        ushort name = naming.Choose(lw.W, father, mother, false, GameDate.FromYmd(830, 1, 1), LifeWorld.Culture, lw.DynA, ref rng);
        watch.Stop();
        Assert.Equal("Беорн", lw.W.Names[name]);
        Assert.True(watch.ElapsedMilliseconds < 5000, "ancestor walk took " + watch.ElapsedMilliseconds + " ms");
    }

    /// <summary>INV-DEADLINK covers what a death hands over: an army left with a dead owner is reported; after a proper death it is not.</summary>
    [Fact]
    public void DeadLinkInvariant_CoversArmies_AndKillClearsThem()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(850, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CountyId at = lw.W.Titles.Get(lw.Counties[0]).Capital;
        ArmyId army = lw.W.Armies.Create(new ArmyRow { Owner = lw.King, Commander = lw.King, Location = at, Men = 100, Supply = Fx16.One });

        lw.W.Characters.Get(lw.King).Flags |= CharacterFlags.Dead;
        Assert.Contains(WorldInvariants.Check(lw.W), v => v.Code == InvariantCodes.DeadLink && v.Entity == army.ToString());
        lw.W.Characters.Get(lw.King).Flags &= ~CharacterFlags.Dead;

        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(son, lw.W.Armies.Get(army).Owner);
        Assert.True(lw.W.Armies.Get(army).Commander.IsNone);
        Assert.Empty(WorldInvariants.Check(lw.W));
    }
}
