using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>Population-level sanity and determinism of the life cycle over 50 years.</summary>
public class PopulationTests
{
    private static int Living(World w)
    {
        int n = 0;
        foreach (CharacterId id in w.Characters)
        {
            if (w.Characters.Get(id).IsAlive)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>
    /// 30 game couples at one court (test fixture, not content). With the spec rates a marriage gives 4–7
    /// children (05 §5.6 [оценка]; ±1 of tolerance for a sample of 30), and the population neither dies out nor
    /// explodes in 50 years. The matchmaker (05 §15.6) only seeks spouses for the ruler's family, so the children of
    /// the 30 untitled couples stay single (see docs/dev/s4-dynasty.md); the corridor still holds.
    /// </summary>
    [Fact]
    public void SyntheticCourt_StaysInCorridor_For50Years()
    {
        LifeWorld lw = LifeWorld.Build(seed: 7);
        for (int i = 0; i < 30; i++)
        {
            HouseId house = lw.W.Houses.Create(new HouseRow { Dynasty = lw.W.Dynasties.Create(new DynastyRow()) });
            CharacterId man = lw.Add(string.Empty, false, GameDate.FromYmd(837 + (i % 12), 1 + (i % 12), 1), house, historical: false);
            CharacterId woman = lw.Add(string.Empty, true, GameDate.FromYmd(845 + (i % 4), 1 + (i % 12), 1), lw.HouseB, historical: false);
            lw.W.Characters.Get(man).PrimarySpouse = woman;
            lw.W.Characters.Get(woman).PrimarySpouse = man;
        }

        var wives = new List<CharacterId>();
        foreach (CharacterId id in lw.W.Characters)
        {
            ref CharacterRow c = ref lw.W.Characters.Get(id);
            if (c.IsFemale && !c.PrimarySpouse.IsNone && id != lw.Queen)
            {
                wives.Add(id);
            }
        }

        int day0 = Living(lw.W);
        Simulation sim = lw.Sim();
        sim.CheckInvariantsEveryTick = false;
        int min = day0;
        int max = day0;
        for (int y = 868; y <= 917; y++)
        {
            sim.AdvanceTo(GameDate.FromYmd(y, 1, 1));
            int n = Living(lw.W);
            min = Math.Min(min, n);
            max = Math.Max(max, n);
        }

        Assert.Empty(WorldInvariants.Check(lw.W));
        Assert.True(sim.Life!.Log.Count(LifeEventKind.Birth) > 100, "births: " + sim.Life.Log.Count(LifeEventKind.Birth));
        Assert.True(sim.Life.Log.Count(LifeEventKind.Marriage) >= 1, "the ruler's children marry: " + sim.Life.Log.Count(LifeEventKind.Marriage));
        int children = 0;
        foreach (CharacterId w in wives)
        {
            children += lw.W.Indexes.ChildrenOf(lw.W, w).Length;
        }

        int final = Living(lw.W);
        Assert.InRange(children * 10 / wives.Count, 30, 80);
        Assert.InRange(final, day0 / 2, day0 * 5);
        Assert.True(min > 0);
    }

    [Fact]
    public void Bi867_50Years_Deterministic_InvariantsHold()
    {
        static (ulong Hash, int Births, int Deaths) Run(bool checkEveryTick, int stepDays)
        {
            LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
            var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life))
            {
                CheckInvariantsEveryTick = checkEveryTick,
            };
            GameDate end = GameDate.FromYmd(917, 1, 1);
            while (lw.World.Date < end)
            {
                sim.AdvanceDays(Math.Min(stepDays, end.Days - lw.World.Date.Days));
            }

            Assert.Empty(WorldInvariants.Check(lw.World));
            return (lw.World.ComputeHash(), sim.Life!.Log.Count(LifeEventKind.Birth), sim.Life.Log.Count(LifeEventKind.Death));
        }

        (ulong Hash, int Births, int Deaths) a = Run(true, 1);
        (ulong Hash, int Births, int Deaths) b = Run(false, 365 * 50);
        (ulong Hash, int Births, int Deaths) c = Run(false, 97);
        Assert.Equal(a, b);
        Assert.Equal(a, c);
        Assert.True(a.Deaths > 0);
        Assert.True(a.Births > 0);
    }

    /// <summary>
    /// L-08 / DYN-04: bi-867 over 100 years stays inside the mk-sim corridor (living ½×–5× of day 0, at least a third of
    /// the day-0 dynasties alive) and below INV-POP (07 §16.2). One seed here; the 5-seed report is in docs/dev/s4-dynasty.md.
    /// </summary>
    [Fact]
    public void Bi867_100Years_StaysInCorridor()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        World w = lw.World;
        int day0 = Living(w);
        int dyn0 = Dynasties(w);
        var sim = new Simulation(w, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        int max = day0;
        for (int y = 877; y <= 967; y += 10)
        {
            sim.AdvanceTo(GameDate.FromYmd(y, 1, 1));
            max = Math.Max(max, Living(w));
        }

        int final = Living(w);
        Assert.Empty(WorldInvariants.Check(w));
        Assert.InRange(final, day0 / 2, day0 * 5);
        Assert.InRange(max, day0, Math.Min(day0 * 5, WorldInvariants.MaxLivingCharacters));
        Assert.True(Dynasties(w) * 3 >= dyn0, "dynasties " + dyn0 + " → " + Dynasties(w));
        Assert.True(sim.Life!.Log.Count(LifeEventKind.Marriage) > 50);
        Assert.True(sim.Life.Log.Count(LifeEventKind.TimePerson) > 0);
    }

    private static int Dynasties(World w)
    {
        int n = 0;
        foreach (DynastyId id in w.Dynasties)
        {
            n += w.Dynasties.Get(id).MemberCountAlive > 0 ? 1 : 0;
        }

        return n;
    }

    [Fact]
    public void DifferentSeeds_DifferentLives()
    {
        ulong Hash(ulong seed)
        {
            LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
            var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
            sim.AdvanceTo(GameDate.FromYmd(887, 1, 1));
            return lw.World.ComputeHash();
        }

        Assert.NotEqual(Hash(42), Hash(43));
    }
}
