using System.Text.RegularExpressions;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>22 §3.3: the hand-written fields of the pack name real counties, tiles and sources.</summary>
public class LineFieldsDataTests
{
    private static string Pack => Path.Combine(TestPaths.ContentDir, "bi-867");

    private static HashSet<string> Ids(string file)
        => Regex.Matches(File.ReadAllText(file), @"(?m)^- id: ([\w.]+)\s*$").Select(m => m.Groups[1].Value).ToHashSet();

    [Fact]
    public void EveryField_NamesAnExistingCounty_Tiles_AndSource()
    {
        LineGround ground = LineKit.Rules.Ground;
        LineFields fields = BalanceLoader.LoadFields(Pack, ground);
        HashSet<string> counties = Ids(Path.Combine(Pack, "counties.yaml"));
        HashSet<string> sources = Ids(Path.Combine(TestPaths.ContentDir, "sources.yaml"));

        Assert.All(fields.Counties, f => Assert.Contains(f.Id, counties));
        Assert.All(fields.Counties.Concat(fields.Battles), f =>
        {
            Assert.Equal(LineRules.MaxColumns, f.Tiles.Length);
            Assert.All(f.Tiles, t => Assert.InRange(t, 0, ground.Tiles.Count - 1));
            Assert.Contains(f.Source, sources);
            Assert.NotEmpty(f.NoteRu);
            Assert.NotEmpty(f.Locus);
            Assert.Equal("ai_draft", f.ReviewState);
        });
    }

    [Fact]
    public void FieldsOfTheSouth_FollowTheTableOfTheSpec()
    {
        LineGround ground = LineKit.Rules.Ground;
        LineFields fields = BalanceLoader.LoadFields(Pack, ground);
        var table = new Dictionary<string, string>
        {
            ["cty.winchester"] = "marsh field hill",
            ["cty.wilton"] = "hill field ford",
            ["cty.dorchester"] = "hill field ford",
            ["cty.somerton"] = "marsh hill wood",
            ["cty.exeter"] = "ford hill wood",
            ["cty.reading"] = "ford field hill",
            ["cty.chichester"] = "wood hill shore",
            ["cty.canterbury"] = "ford field shore",
            ["cty.essex"] = "wood field shore",
            ["cty.london"] = "field field ford",
        };

        string Tiles(LineFieldRecord f) => string.Join(" ", f.Tiles.Select(t => ground.Tiles[t].Id));

        Assert.Equal(table, fields.Counties.ToDictionary(f => f.Id, Tiles));
        Assert.Equal("ford field ford", Tiles(fields.OfBattle("gb.reading_871")!));
    }

    [Fact]
    public void Fields_GiveTheDefence_NoMoreThanTheLimit()
    {
        LineGround ground = LineKit.Rules.Ground;
        LineFields fields = BalanceLoader.LoadFields(Pack, ground);

        // The cap holds by the data alone, without the clamp of the odds: the tile and its extra against the worst suit.
        Assert.All(fields.Counties.Concat(fields.Battles), f => Assert.All(f.Tiles, t =>
            Assert.InRange(ground.Tiles[t].Place + ground.Tiles[t].ExtraPlace, 0, ground.PlaceCap)));
    }

    [Fact]
    public void Reliability_A_IsOnlyForBattles_AndUnprovenFordsAreC()
    {
        LineFields fields = BalanceLoader.LoadFields(Pack, LineKit.Rules.Ground);
        Assert.All(fields.Counties, f => Assert.NotEqual("A", f.Rel));
        Assert.Equal("C", fields.OfCounty("cty.london")!.Rel);
        Assert.Equal("C", fields.OfCounty("cty.wilton")!.Rel);
    }
}
