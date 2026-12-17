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
    /// explodes in 50 years. Everyone marries under the interim rule, so the growth is fast (see docs/dev/s3-life.md).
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
        Assert.True(sim.Life.Log.Count(LifeEventKind.Marriage) > 10, "interim marriages: " + sim.Life.Log.Count(LifeEventKind.Marriage));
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
