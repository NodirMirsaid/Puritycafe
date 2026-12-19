using MK.Content.Loading;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Loading;
using MK.Sim.Map;

namespace MK.Sim.Tests;

/// <summary>Immutable county adjacency graph loaded into the World (static content, outside the world hash).</summary>
public class CountyGraphTests
{
    private static CountyLink Half(int to, LinkKind kind = LinkKind.Land)
        => new(new CountyId(to, 1), kind, kind == LinkKind.Land ? LandCost.Open : LandCost.None, kind == LinkKind.Sea ? SeaCrossing.Strait : SeaCrossing.None, false, MajorRiver.None, Fx.FromInt(6));

    private static (CountyId, CountyLink) H(int from, int to, LinkKind kind = LinkKind.Land) => (new CountyId(from, 1), Half(to, kind));

    [Fact]
    public void Create_SortsNeighboursByIndex_AndFindsLinks()
    {
        var g = CountyGraph.Create(4, new[] { H(0, 3), H(3, 0), H(0, 1), H(1, 0), H(0, 2, LinkKind.Sea), H(2, 0, LinkKind.Sea) });
        Assert.Equal(3, g.LinkCount);
        ReadOnlySpan<CountyLink> n = g.Neighbours(new CountyId(0, 1));
        Assert.Equal(new[] { 1, 2, 3 }, n.ToArray().Select(l => l.To.Index).ToArray());
        Assert.True(g.AreLandNeighbours(new CountyId(0, 1), new CountyId(3, 1)));
        Assert.False(g.AreLandNeighbours(new CountyId(0, 1), new CountyId(2, 1)));
        Assert.True(g.AreLinked(new CountyId(2, 1), new CountyId(0, 1)));
        Assert.False(g.AreLinked(new CountyId(1, 1), new CountyId(3, 1)));
    }

    [Fact]
    public void Create_IsIndependentOfInputOrder()
    {
        var a = CountyGraph.Create(4, new[] { H(0, 1), H(1, 0), H(2, 3), H(3, 2) });
        var b = CountyGraph.Create(4, new[] { H(3, 2), H(1, 0), H(2, 3), H(0, 1) });
        Assert.Equal(a.Checksum, b.Checksum);
    }

    [Fact]
    public void Create_RejectsAsymmetricSelfLoopDuplicateAndOutOfRange()
    {
        Assert.Throws<ArgumentException>(() => CountyGraph.Create(3, new[] { H(0, 1) }));
        Assert.Throws<ArgumentException>(() => CountyGraph.Create(3, new[] { H(1, 1) }));
        Assert.Throws<ArgumentException>(() => CountyGraph.Create(3, new[] { H(0, 1), H(1, 0), H(0, 1), H(1, 0) }));
        Assert.Throws<ArgumentException>(() => CountyGraph.Create(2, new[] { H(0, 5), H(5, 0) }));
    }

    [Fact]
    public void UnknownCounty_HasNoNeighbours()
    {
        var g = CountyGraph.Create(2, new[] { H(0, 1), H(1, 0) });
        Assert.True(g.Neighbours(CountyId.None).IsEmpty);
        Assert.True(g.Neighbours(new CountyId(9, 1)).IsEmpty);
    }

    [Fact]
    public void TravelTimes_FollowSpec_RoadMinusTenPercent()
    {
        TravelTimes t = TravelTimes.Default;
        Assert.Equal(Fx.FromInt(6), t.Land(LandCost.Open, false));
        Assert.Equal(Fx.FromInt(10), t.Land(LandCost.Rough, false));
        Assert.True(t.Land(LandCost.Open, true) < t.Land(LandCost.Open, false));
        Assert.Equal(Fx.FromInt(15), t.Sea(SeaCrossing.Strait));
        Assert.Equal(Fx.FromInt(40), t.Sea(SeaCrossing.OpenSea));
    }

    [Theory]
    [InlineData("bi-867")]
    [InlineData("bi-1066")]
    public void LoadedWorld_GraphIsSymmetricSortedAndConnected(string pack)
    {
        LoadResult load = ContentLoader.Load(TestPaths.ContentDir, pack);
        LoadedWorld lw = pack == "bi-867"
            ? WorldLoaderTests.LoadBi867()
            : WorldLoader.Build(load, TestPaths.Balance, MK.Sim.Balance.BalanceLoader.LoadStartRules(TestPaths.BalanceDir, "1066"), new WorldLoadOptions { Seed = 42 });
        CountyGraph g = lw.World.Adjacency;
        int slots = lw.World.Counties.SlotCount;
        Assert.Equal(54, slots);
        Assert.True(g.LinkCount >= 54);

        for (int i = 0; i < slots; i++)
        {
            var from = new CountyId(i, 1);
            ReadOnlySpan<CountyLink> row = g.Neighbours(from);
            Assert.False(row.IsEmpty);
            for (int k = 0; k < row.Length; k++)
            {
                Assert.NotEqual(i, row[k].To.Index);
                if (k > 0)
                {
                    Assert.True(row[k - 1].To.Index < row[k].To.Index);
                }

                Assert.True(g.TryGetLink(row[k].To, from, out CountyLink back));
                Assert.Equal(row[k].Kind, back.Kind);
                Assert.Equal(row[k].TravelDays, back.TravelDays);
                Assert.Equal(row[k].River, back.River);
                Assert.True(row[k].TravelDays >= Fx.FromInt(5) && row[k].TravelDays <= Fx.FromInt(40));
            }
        }

        var seen = new bool[slots];
        var stack = new Stack<int>();
        stack.Push(0);
        seen[0] = true;
        while (stack.Count > 0)
        {
            int c = stack.Pop();
            foreach (CountyLink l in g.Neighbours(new CountyId(c, 1)).ToArray())
            {
                if (!seen[l.To.Index])
                {
                    seen[l.To.Index] = true;
                    stack.Push(l.To.Index);
                }
            }
        }

        Assert.All(seen, Assert.True);
    }

    [Fact]
    public void LoadedWorld_SameContent_SameChecksum_AndHashIgnoresGraph()
    {
        LoadedWorld a = WorldLoaderTests.LoadBi867(42);
        LoadedWorld b = WorldLoaderTests.LoadBi867(42);
        Assert.NotEqual(0UL, a.World.Adjacency.Checksum);
        Assert.Equal(a.World.Adjacency.Checksum, b.World.Adjacency.Checksum);
        ulong before = a.World.ComputeHash();
        a.World.Adjacency = CountyGraph.Empty;
        Assert.Equal(before, a.World.ComputeHash());
    }

    [Fact]
    public void Bi867_MajorRiverCrossingsAreFlaggedOnLandLinksOnly()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867();
        CountyGraph g = lw.World.Adjacency;
        int rivers = 0;
        for (int i = 0; i < lw.World.Counties.SlotCount; i++)
        {
            foreach (CountyLink l in g.Neighbours(new CountyId(i, 1)).ToArray())
            {
                if (l.IsRiverCrossing)
                {
                    rivers++;
                    Assert.Equal(LinkKind.Land, l.Kind);
                }
            }
        }

        Assert.True(rivers >= 10, "expected the major river crossings to be flagged, got " + rivers);
    }
}
