using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;

namespace MK.Content.Tests.Validation;

/// <summary>Adjacency records (adjacency.yaml) and rules VAL-G05, VAL-G08, VAL-G11, VAL-N01, VAL-N02.</summary>
public class AdjacencyRuleTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentRoot, "bi-867"));

    private static readonly Lazy<LoadResult> Bi1066 = new(() => ContentLoader.Load(TestPaths.ContentRoot, "bi-1066"));

    private static ValidationReport Run(ContentPack pack, LoadResult load) => HistoryValidator.Validate(pack, load.Sources);

    private static IReadOnlyList<AdjacencyRecord> With(IReadOnlyList<AdjacencyRecord> src, string county, Func<AdjacencyRecord, AdjacencyRecord> edit)
        => src.Select(r => r.County == county ? edit(r) : r).ToList();

    public static IEnumerable<object[]> Packs()
    {
        yield return new object[] { "bi-867" };
        yield return new object[] { "bi-1066" };
    }

    private static LoadResult Pack(string name) => name == "bi-867" ? Bi867.Value : Bi1066.Value;

    [Theory]
    [MemberData(nameof(Packs))]
    public void RealPack_HasOneRecordPerCounty_AndPassesAdjacencyRules(string name)
    {
        LoadResult load = Pack(name);
        Assert.False(load.HasErrors, load.Diagnostics.ToString());
        ContentPack pack = load.Pack!;
        Assert.Equal(54, pack.Adjacency.Count);
        Assert.Equal(
            pack.Counties.Select(c => c.Id).OrderBy(i => i, StringComparer.Ordinal),
            pack.Adjacency.Select(a => a.County).OrderBy(i => i, StringComparer.Ordinal));
        ValidationReport report = Run(pack, load);
        foreach (string code in new[] { "VAL-G05", "VAL-G08", "VAL-G11", "VAL-N01" })
        {
            Assert.Empty(report.WithCode(code));
        }
    }

    [Theory]
    [MemberData(nameof(Packs))]
    public void RealPack_HasLandSeaAndRiverLinks_AndGameConstructMarking(string name)
    {
        ContentPack pack = Pack(name).Pack!;
        Assert.Contains(pack.Adjacency, a => a.Land.Any(l => l.Road));
        Assert.Contains(pack.Adjacency, a => a.Sea.Any(s => s.Crossing == SeaCrossingType.OpenSea));
        Assert.Contains(pack.Adjacency, a => a.Sea.Any(s => s.Crossing == SeaCrossingType.Strait));
        foreach (string river in new[] { "thames", "severn", "humber", "trent", "shannon" })
        {
            Assert.Contains(pack.Adjacency, a => a.Land.Any(l => l.River == river));
        }

        Assert.All(pack.Adjacency, a => Assert.All(a.Claims, c => Assert.True(c.IsAssumption)));
    }

    [Fact]
    public void Symmetry_MissingReverseLink_IsBlocking()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        AdjacencyRecord first = pack.Adjacency[0];
        LandLink link = first.Land[0];
        ContentPack broken = pack with { Adjacency = With(pack.Adjacency, link.To, r => r with { Land = r.Land.Where(l => l.To != first.County).ToList() }) };
        Assert.NotEmpty(Run(broken, load).WithCode("VAL-G05"));
    }

    [Fact]
    public void Symmetry_MismatchedAttributes_IsBlocking()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        AdjacencyRecord first = pack.Adjacency[0];
        LandLink link = first.Land[0];
        ContentPack broken = pack with
        {
            Adjacency = With(pack.Adjacency, first.County, r => r with { Land = r.Land.Select(l => l.To == link.To ? l with { Road = !l.Road } : l).ToList() }),
        };
        Assert.NotEmpty(Run(broken, load).WithCode("VAL-G05"));
    }

    [Fact]
    public void Symmetry_SelfLoop_IsBlocking()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        string id = pack.Adjacency[0].County;
        ContentPack broken = pack with { Adjacency = With(pack.Adjacency, id, r => r with { Land = r.Land.Concat(new[] { new LandLink { To = id, Cost = LandCostClass.Open } }).ToList() }) };
        Assert.NotEmpty(Run(broken, load).WithCode("VAL-G05"));
    }

    [Fact]
    public void Symmetry_UnknownCounty_IsBlocking()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        string id = pack.Adjacency[0].County;
        ContentPack broken = pack with { Adjacency = With(pack.Adjacency, id, r => r with { Land = r.Land.Concat(new[] { new LandLink { To = "cty.atlantis", Cost = LandCostClass.Open } }).ToList() }) };
        Assert.NotEmpty(Run(broken, load).WithCode("VAL-G05"));
    }

    [Fact]
    public void Symmetry_MissingCountyRecord_IsBlocking()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        ContentPack broken = pack with { Adjacency = pack.Adjacency.Skip(1).ToList() };
        Assert.NotEmpty(Run(broken, load).WithCode("VAL-G05"));
    }

    [Fact]
    public void Connectivity_IsolatedCounty_IsBlocking()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        string isolated = pack.Adjacency[0].County;
        var cleaned = pack.Adjacency
            .Select(r => r.County == isolated
                ? r with { Land = new LandLink[0], Sea = new SeaLink[0] }
                : r with { Land = r.Land.Where(l => l.To != isolated).ToList(), Sea = r.Sea.Where(s => s.To != isolated).ToList() })
            .ToList();
        Assert.NotEmpty(Run(pack with { Adjacency = cleaned }, load).WithCode("VAL-G08"));
    }
}
