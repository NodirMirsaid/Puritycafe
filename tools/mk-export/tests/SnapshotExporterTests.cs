using System.Text.Json;
using MK.Content.Loading;
using MK.Core;
using MK.Sim.Balance;
using MK.Sim.Life;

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

    private static string ExportBi867(int years, bool life = false) => ExportPack("bi-867", "867", years, life);

    private static string ExportPack(string pack, string era, int years, bool life)
    {
        string root = RepoRoot;
        LoadResult load = ContentLoader.Load(Path.Combine(root, "content"), pack, new LoadOptions());
        BalanceTables balance = BalanceLoader.LoadDirectory(Path.Combine(root, "balance"));
        StartRules start = BalanceLoader.LoadStartRules(Path.Combine(root, "balance"), era);
        var options = new ExportOptions
        {
            Seed = 42,
            Years = years,
            Demography = life ? DemographyLoader.LoadDirectory(Path.Combine(root, "balance")) : null,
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
            // A ruler's series runs from its first sample while it rules (19 §4.6: kings lead their households from day 0,
            // so a king may fall in the first year, like Ælla and Osberht at York in 867, ASC [A]).
            int len = r.GetProperty("gold").GetArrayLength();
            Assert.InRange(len, 1, 13 - r.GetProperty("first").GetInt32());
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

    [Fact]
    public void LifeExportIsDeterministic()
    {
        Assert.Equal(ExportBi867(6, true), ExportBi867(6, true));
    }

    [Fact]
    public void LifeCycleProducesDatedEventsAndChangesTheWorldHash()
    {
        using JsonDocument off = JsonDocument.Parse(ExportBi867(10));
        using JsonDocument on = JsonDocument.Parse(ExportBi867(10, true));
        JsonElement root = on.RootElement;
        Assert.True(root.GetProperty("meta").GetProperty("life").GetProperty("enabled").GetBoolean());
        Assert.False(off.RootElement.GetProperty("meta").GetProperty("life").GetProperty("enabled").GetBoolean());
        Assert.NotEqual(off.RootElement.GetProperty("meta").GetProperty("hash_final").GetString(), root.GetProperty("meta").GetProperty("hash_final").GetString());
        Assert.Equal(0, off.RootElement.GetProperty("life_events").GetArrayLength());

        // The journal is dated, in order, and has every kind the prototype shows.
        string prev = string.Empty;
        var kinds = new HashSet<string>();
        foreach (JsonElement e in root.GetProperty("life_events").EnumerateArray())
        {
            string date = e.GetProperty("date").GetString()!;
            Assert.True(string.CompareOrdinal(prev, date) <= 0, "life_events are not in date order");
            prev = date;
            kinds.Add(e.GetProperty("kind").GetString()!);
            if (e.GetProperty("origin").GetString() == "history")
            {
                Assert.True(e.TryGetProperty("claim", out JsonElement claim) && claim.ValueKind == JsonValueKind.Object && claim.GetProperty("sources").GetArrayLength() > 0, "historical life event without sourced claim: " + e.GetProperty("who").GetString());
                Assert.DoesNotContain("gen.", e.GetProperty("who").GetString());
            }
        }

        Assert.Contains("death", kinds);
        Assert.Contains("birth", kinds);
        Assert.Contains("succession", kinds);
        Assert.Contains("marriage", kinds);

        // A historical death is shown once: in life_events, not again in events.
        var lifeDeaths = new HashSet<string>(root.GetProperty("life_events").EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "death" && e.GetProperty("origin").GetString() == "history").Select(e => e.GetProperty("who").GetString()!));
        foreach (JsonElement e in root.GetProperty("events").EnumerateArray())
        {
            if (e.GetProperty("kind").GetString() == "death")
            {
                Assert.DoesNotContain(e.GetProperty("who").GetString()!, lifeDeaths);
            }
        }

        // Born characters carry no invented history: no claims, "sim" origin, parents resolvable.
        var ids = new HashSet<string>(root.GetProperty("characters").EnumerateArray().Select(c => c.GetProperty("id").GetString()!));
        foreach (JsonElement b in root.GetProperty("born_characters").EnumerateArray())
        {
            ids.Add(b.GetProperty("id").GetString()!);
        }

        foreach (JsonElement b in root.GetProperty("born_characters").EnumerateArray())
        {
            Assert.Equal("sim", b.GetProperty("origin").GetString());
            Assert.StartsWith("gen.", b.GetProperty("id").GetString());
            foreach (string parent in new[] { "father", "mother" })
            {
                if (b.GetProperty(parent).GetString() is string pid)
                {
                    Assert.Contains(pid, ids);
                }
            }
        }

        // Every county change names a county of the pack.
        var counties = new HashSet<string>(root.GetProperty("counties").EnumerateArray().Select(c => c.GetProperty("id").GetString()!));
        foreach (JsonElement c in root.GetProperty("county_changes").EnumerateArray())
        {
            Assert.Contains(c.GetProperty("county").GetString()!, counties);
        }
    }

    /// <summary>
    /// The prototype data in docs/prototype/data is the output of mk-export with the parameters of
    /// docs/prototype/README.md (seed 42, 20 years, «Летопись» with historical deaths). Any change of content, balance or
    /// rules must regenerate it together with the golden files; integ/war first missed this (the prototype kept the
    /// sprint-4 snapshot with hash layout v6 and no wars).
    /// </summary>
    [Theory]
    [InlineData("bi-867", "867")]
    [InlineData("bi-1066", "1066")]
    public void CommittedPrototypeData_IsTheCurrentExport(string pack, string era)
    {
        string file = Path.Combine(RepoRoot, "docs", "prototype", "data", pack + ".json");
        string committed = File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal);
        string fresh = ExportPack(pack, era, 20, true);
        if (committed == fresh)
        {
            return;
        }

        using JsonDocument a = JsonDocument.Parse(committed);
        using JsonDocument b = JsonDocument.Parse(fresh);
        JsonElement ma = a.RootElement.GetProperty("meta");
        JsonElement mb = b.RootElement.GetProperty("meta");
        Assert.Fail(
            file + " is stale: committed day 0 " + ma.GetProperty("hash_day0").GetString() + ", final " + ma.GetProperty("hash_final").GetString()
            + "; current export day 0 " + mb.GetProperty("hash_day0").GetString() + ", final " + mb.GetProperty("hash_final").GetString()
            + ". Regenerate: dotnet run --project tools/mk-export/src -- --pack " + pack + " --years 20 --seed 42 (docs/prototype/README.md).");
    }

    [Fact]
    public void Bi1066Exports()
    {
        using JsonDocument doc = JsonDocument.Parse(ExportPack("bi-1066", "1066", 3, true));
        JsonElement root = doc.RootElement;
        Assert.Equal("1066-09-01", root.GetProperty("meta").GetProperty("start_date").GetString());
        Assert.Equal(54, root.GetProperty("counties").GetArrayLength());
        Assert.Equal(ExportPack("bi-1066", "1066", 3, true), ExportPack("bi-1066", "1066", 3, true));
    }
}
