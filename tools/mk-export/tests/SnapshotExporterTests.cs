using System.Text.Json;
using MK.Content.Loading;
using MK.Core;
using MK.Sim.Balance;

namespace MK.Tools.Export.Tests;

/// <summary>Minimal checks of mk-export: determinism, document shape, projection and number formatting.</summary>
public class SnapshotExporterTests
{
    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MedievalKingdoms.sln")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new InvalidOperationException("MedievalKingdoms.sln not found");
        }
    }

    private static string ExportBi867(int years)
    {
        string root = RepoRoot;
        LoadResult load = ContentLoader.Load(Path.Combine(root, "content"), "bi-867", new LoadOptions());
        BalanceTables balance = BalanceLoader.LoadDirectory(Path.Combine(root, "balance"));
        StartRules start = BalanceLoader.LoadStartRules(Path.Combine(root, "balance"), "867");
        var options = new ExportOptions
        {
            Seed = 42,
            Years = years,
            MapPoints = SnapshotExporter.LoadMapPoints(Path.Combine(root, "tools", "mk-export", "data", "place-lonlat.csv")),
        };
        return SnapshotExporter.Export(load, balance, start, options);
    }

    [Fact]
    public void ExportIsDeterministic()
    {
        Assert.Equal(ExportBi867(1), ExportBi867(1));
    }

    [Fact]
    public void SnapshotHasExpectedShape()
    {
        using JsonDocument doc = JsonDocument.Parse(ExportBi867(1));
        JsonElement root = doc.RootElement;
        Assert.Equal(SnapshotExporter.Schema, root.GetProperty("meta").GetProperty("schema").GetString());
        Assert.Equal("0867-01-01", root.GetProperty("meta").GetProperty("start_date").GetString());

        // 1 year = day 0 + 12 monthly samples.
        Assert.Equal(13, root.GetProperty("timeline").GetProperty("dates").GetArrayLength());
        foreach (JsonElement r in root.GetProperty("timeline").GetProperty("rulers").EnumerateArray())
        {
            Assert.Equal(13 - r.GetProperty("first").GetInt32(), r.GetProperty("gold").GetArrayLength());
        }

        // Every county has map coordinates inside the 760 × 885 view and a holder or an explicit null.
        JsonElement counties = root.GetProperty("counties");
        Assert.Equal(54, counties.GetArrayLength());
        foreach (JsonElement c in counties.EnumerateArray())
        {
            JsonElement xy = c.GetProperty("xy");
            Assert.InRange(xy[0].GetDouble(), 0, 760);
            Assert.InRange(xy[1].GetDouble(), 0, 885);
            Assert.True(c.TryGetProperty("holder", out _));
        }

        // Every source referenced by a claim is listed in "sources".
        var listed = new HashSet<string>(root.GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("id").GetString()!));
        foreach (JsonElement ch in root.GetProperty("characters").EnumerateArray())
        {
            foreach (JsonElement cl in ch.GetProperty("claims").EnumerateArray())
            {
                foreach (JsonElement s in cl.GetProperty("sources").EnumerateArray())
                {
                    Assert.Contains(s.GetProperty("src").GetString()!, listed);
                }
            }
        }

        // The chronicle events of 867 include the deaths at York on 21 March (ASC s.a. 867).
        Assert.Contains(root.GetProperty("events").EnumerateArray(), e => e.GetProperty("date").GetString() == "0867-03-21" && e.GetProperty("who").GetString() == "ch.aelle");
    }

    [Fact]
    public void ProjectionMatchesDesignSystemPreview()
    {
        // York (−1.08, 53.96) is drawn at (541, 483) in the MapLabels preview of the design system.
        (Fx x, Fx y) = SnapshotExporter.Project(Fx.Parse("-1.08"), Fx.Parse("53.96"));
        Assert.InRange(x.RoundToInt(), 537, 545);
        Assert.InRange(y.RoundToInt(), 479, 487);
    }

    [Theory]
    [InlineData("12.50", "12.5")]
    [InlineData("3.00", "3")]
    [InlineData("-0.00", "0")]
    [InlineData("120", "120")]
    [InlineData("-7.25", "-7.25")]
    public void TrimsDecimalStrings(string input, string expected)
    {
        Assert.Equal(expected, Json.Trim(input));
    }
}
