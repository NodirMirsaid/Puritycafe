using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Tests;

/// <summary>Every loader check reports a diagnostic with code, file, line and path.</summary>
public class LoaderDiagnosticsTests
{
    private const string GoodCharacter = """
        - id: ch.alfred
          names: { ru: "Альфред" }
          sex: m
          birth: "0849"
          reliability: A
          category: historical
          claims:
            - field: birth
              reliability: A
              sources: [ { src: src.asser, locus: "гл. 1" } ]
          review: { state: draft }
        """;

    private static IReadOnlyList<Diagnostic> LoadCharacters(string yaml, string? extraFile = null, string? extraText = null)
    {
        using var t = new TempContent();
        t.Write("pack/characters.yaml", yaml);
        if (extraFile != null)
        {
            t.Write(extraFile, extraText!);
        }

        return t.Load().Diagnostics.Items;
    }

    private static void AssertHasError(IReadOnlyList<Diagnostic> diags, string code, string? pathContains = null)
    {
        Assert.True(
            diags.Any(d => d.Severity == DiagnosticSeverity.Error && d.Code == code && (pathContains == null || (d.Path ?? string.Empty).Contains(pathContains))),
            "expected " + code + " in:\n" + string.Join("\n", diags));
    }

    [Fact]
    public void GoodRecord_HasNoErrors()
    {
        var diags = LoadCharacters(GoodCharacter);
        Assert.DoesNotContain(diags, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void YamlSyntaxError_IsReportedWithLine()
    {
        var diags = LoadCharacters("- id: ch.x\n  sex: m: f\n");
        Diagnostic d = diags.Single(x => x.Code == LoadCodes.YamlSyntax);
        Assert.Equal("pack/characters.yaml", d.File);
        Assert.Equal(2, d.Line);
    }

    [Fact]
    public void UnclosedFlowMapping_IsYamlSyntaxError()
    {
        var diags = LoadCharacters("- id: ch.x\n  names: { ru: \"a\"\n  sex: m\n");
        Assert.Single(diags, x => x.Code == LoadCodes.YamlSyntax);
    }

    [Fact]
    public void UnknownSource_IsValC14()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("src.asser", "src.wikipedia")), "VAL-C14");
    }

    [Fact]
    public void EmptyLocus_IsValS03()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("locus: \"гл. 1\"", "locus: \"\"")), "VAL-S03");
    }

    [Fact]
    public void BadEdtf_IsValC25_WithPath()
    {
        var diags = LoadCharacters(GoodCharacter.Replace("birth: \"0849\"", "birth: \"около 849\""));
        AssertHasError(diags, "VAL-C25", "(ch.alfred).birth");
        Diagnostic d = diags.First(x => x.Code == "VAL-C25");
        Assert.Equal(4, d.Line);
        Assert.StartsWith("pack/characters.yaml:4: error VAL-C25 at [0](ch.alfred).birth", d.ToString());
    }

    [Fact]
    public void GameDateOutsideEdtf_IsValC26()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("birth: \"0849\"", "birth: { edtf: \"0849\", game: \"0850-01-01\", rule: manual }")), "VAL-C26");
    }

    [Fact]
    public void DerivedDateMarkedNotAssumption_IsValC16()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("birth: \"0849\"", "birth: { edtf: \"0849\", is_assumption: false }")), "VAL-C16");
    }

    [Fact]
    public void UnknownField_IsReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("sex: m", "sex: m\n  hair: red")), LoadCodes.UnknownField, ".hair");
    }

    [Fact]
    public void MissingRequired_IsReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("  sex: m\n", string.Empty)), LoadCodes.Required, ".sex");
        AssertHasError(LoadCharacters(GoodCharacter.Replace("  birth: \"0849\"\n", string.Empty)), LoadCodes.Required, ".birth");
        AssertHasError(LoadCharacters(GoodCharacter.Replace("  review: { state: draft }", string.Empty)), LoadCodes.Required, ".review");
    }

    [Fact]
    public void BadEnumValue_IsReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("sex: m", "sex: x")), LoadCodes.BadValue, ".sex");
        AssertHasError(LoadCharacters(GoodCharacter.Replace("state: draft", "state: approved")), LoadCodes.BadValue, ".state");
        AssertHasError(LoadCharacters(GoodCharacter.Replace("reliability: A\n  category", "reliability: D\n  category")), LoadCodes.BadValue, ".reliability");
    }

    [Fact]
    public void DuplicateId_IsReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter + "\n" + GoodCharacter), LoadCodes.DuplicateId);
    }

    [Fact]
    public void WrongPrefix_And_MalformedId_AreReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("id: ch.alfred", "id: dyn.alfred")), LoadCodes.BadId);
        AssertHasError(LoadCharacters(GoodCharacter.Replace("id: ch.alfred", "id: ch.Alfred")), LoadCodes.BadId);
    }

    [Fact]
    public void UnresolvedReference_IsReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("sex: m", "sex: m\n  father: ch.nobody")), LoadCodes.UnresolvedReference);
    }

    [Fact]
    public void RecordWithoutClaims_IsReported()
    {
        string yaml = GoodCharacter.Substring(0, GoodCharacter.IndexOf("  claims:", StringComparison.Ordinal)) + "  review: { state: draft }\n";
        AssertHasError(LoadCharacters(yaml), LoadCodes.NoClaims);
    }

    [Fact]
    public void ClaimWithoutSources_And_UnknownClaimField_AreReported()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("sources: [ { src: src.asser, locus: \"гл. 1\" } ]", "sources: []")), LoadCodes.Required);
        AssertHasError(LoadCharacters(GoodCharacter.Replace("field: birth", "field: shoe_size")), LoadCodes.UnknownClaimField);
    }

    [Fact]
    public void ReliabilityC_WithoutAssumption_IsValC15()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("reliability: A\n  category", "reliability: C\n  category")), "VAL-C15");
    }

    [Fact]
    public void GeneratedCharacter_IsValC18()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("category: historical", "category: generated")), "VAL-C18");
    }

    [Fact]
    public void BirthAfterDeath_IsValC01()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("birth: \"0849\"", "birth: \"0849\"\n  death: \"0840\"")), "VAL-C01");
    }

    [Fact]
    public void AliveAtStart_ButDead_IsValC02_AndUnborn_IsValC19()
    {
        AssertHasError(LoadCharacters(GoodCharacter.Replace("birth: \"0849\"", "birth: \"0849\"\n  death: \"0860\"\n  start_states: { \"867\": { alive: true } }")), "VAL-C02");
        AssertHasError(LoadCharacters(GoodCharacter.Replace("birth: \"0849\"", "birth: \"0870\"\n  start_states: { \"867\": { alive: true } }")), "VAL-C19");
    }

    [Fact]
    public void FatherMustBeMale_IsValC09()
    {
        string mother = """

            - id: ch.mother
              names: { ru: "Мать" }
              sex: f
              birth: "XXXX"
              reliability: B
              category: historical
              claims: [ { field: existence, reliability: B, sources: [ { src: src.asc, locus: "s.a. 853" } ] } ]
              review: { state: draft }
            """;
        AssertHasError(LoadCharacters(GoodCharacter.Replace("sex: m", "sex: m\n  father: ch.mother") + mother), "VAL-C09");
    }

    [Fact]
    public void CharactersDirectory_IsLoadedInOrdinalOrder()
    {
        using var t = new TempContent();
        t.Write("pack/characters/b.yaml", GoodCharacter.Replace("ch.alfred", "ch.beta"));
        t.Write("pack/characters/a.yaml", GoodCharacter.Replace("ch.alfred", "ch.alpha"));
        t.Write("pack/characters.yaml", GoodCharacter);
        LoadResult r = t.Load();
        Assert.False(r.HasErrors, r.Diagnostics.ToString());
        Assert.Equal(new[] { "ch.alfred", "ch.alpha", "ch.beta" }, r.Pack!.Characters.Select(c => c.Id));
    }

    [Fact]
    public void UnrecognisedFile_IsWarning()
    {
        using var t = new TempContent();
        t.Write("pack/assignments_867.yaml", "[]");
        Assert.Contains(t.Load().Diagnostics.Items, d => d.Severity == DiagnosticSeverity.Warning && d.File == "pack/assignments_867.yaml");
    }

    [Fact]
    public void MissingPack_And_MissingRegistry_AreReported()
    {
        using var t = new TempContent();
        File.Delete(Path.Combine(t.Root, "sources.yaml"));
        Directory.Delete(Path.Combine(t.Root, "pack"), true);
        LoadResult r = t.Load();
        Assert.Null(r.Pack);
        Assert.Equal(2, r.Diagnostics.Items.Count(d => d.Code == LoadCodes.FileMissing));
    }

    [Fact]
    public void ManifestIdMustMatchDirectory()
    {
        using var t = new TempContent();
        t.Write("pack/pack.yaml", TempContent.Manifest.Replace("id: pack", "id: other"));
        AssertHasError(t.Load().Diagnostics.Items, LoadCodes.BadId);
    }

    [Fact]
    public void SourceRegistry_Rules()
    {
        using var t = new TempContent();
        t.Write("sources.yaml", """
            - id: src.wiki
              class: T
              title_ru: "Википедия"
              bias_ru: "—"
              review: { state: draft }
            - id: src.nobias
              class: P1
              title_ru: "Без примечания"
              review: { state: draft }
            - id: src.nobias
              class: X9
              title_ru: "Дубликат"
              bias_ru: "—"
              review: { state: draft }
            """);
        var diags = t.Load().Diagnostics.Items;
        AssertHasError(diags, "VAL-S02");
        AssertHasError(diags, "VAL-S01");
        AssertHasError(diags, LoadCodes.DuplicateId);
        AssertHasError(diags, LoadCodes.BadValue);
    }

    [Fact]
    public void TitleRules()
    {
        using var t = new TempContent();
        t.Write("pack/titles.yaml", """
            - id: kgd.a
              rank: kingdom
              names_by_era: { "867": { ru: "А" } }
              dejure_parent: { "867": dch.b }
              game_construct: true
              review: { state: draft }
            - id: dch.b
              rank: duchy
              names_by_era: { "867": { ru: "Б" } }
              game_construct: true
              capital: cty.nowhere
              review: { state: draft }
            - id: cty.c
              rank: county
              names_by_era: { "867": { ru: "В" } }
              game_construct: true
              review: { state: draft }
            """);
        var diags = t.Load().Diagnostics.Items;
        AssertHasError(diags, "VAL-T01");
        AssertHasError(diags, LoadCodes.UnresolvedReference);
        AssertHasError(diags, LoadCodes.BadValue); // county rank in titles.yaml
        Assert.DoesNotContain(diags, d => d.Code == LoadCodes.NoClaims); // game constructs are exempt
    }

    [Fact]
    public void AssignmentRules()
    {
        using var t = new TempContent();
        t.Write("pack/characters.yaml", GoodCharacter.Replace("birth: \"0849\"", "birth: \"0849\"\n  death: \"0860\""));
        t.Write("pack/counties.yaml", """
            - id: cty.a
              names: [ { lang: ang, text: "A" } ]
              claims: [ { field: names, reliability: A, sources: [ { src: src.asc, locus: "s.a. 871" } ] } ]
              review: { state: draft }
            """);
        t.Write("pack/assignments.yaml", """
            - county: cty.a
              holder: ch.alfred
              held_by_liege: true
              holdings: [ castle ]
              claims: [ { field: holder, reliability: A, sources: [ { src: src.asc, locus: "s.a. 871" } ] } ]
              review: { state: draft }
            - county: cty.a
              unorganized: true
              holdings: [ castle, town, palace ]
              claims: [ { field: holder, reliability: A, sources: [ { src: src.asc, locus: "s.a. 871" } ] } ]
              review: { state: draft }
            """);
        var diags = t.Load().Diagnostics.Items;
        AssertHasError(diags, "VAL-P10");
        AssertHasError(diags, "VAL-C03");
        AssertHasError(diags, LoadCodes.DuplicateId);
        AssertHasError(diags, LoadCodes.BadValue);   // holder + held_by_liege, and 'palace'
        AssertHasError(diags, LoadCodes.Required);   // held_by_liege without liege
    }

    [Theory]
    [InlineData("  liege: ch.alfred\n  autonomy: loose\n", LoadCodes.BadValue)]
    [InlineData("  autonomy: free\n", LoadCodes.BadValue)] // a term between a vassal and his liege: no liege, no term (20 §9.5)
    public void Autonomy_IsStrict(string lines, string code)
    {
        using var t = new TempContent();
        t.Write("pack/characters.yaml", GoodCharacter);
        t.Write("pack/assignments.yaml", "- county: cty.a\n  holder: ch.alfred\n" + lines
            + "  holdings: [ castle ]\n  claims: [ { field: holder, reliability: A, sources: [ { src: src.asc, locus: \"s.a. 871\" } ] } ]\n  review: { state: draft }\n");
        IReadOnlyList<Diagnostic> diags = t.Load().Diagnostics.Items;
        Assert.True(diags.Any(d => d.Severity == DiagnosticSeverity.Error && d.Code == code && (d.Path + d.Message).Contains("autonomy", StringComparison.Ordinal)), string.Join("\n", diags));
    }

    [Fact]
    public void PlaceAndCounty_ReferencesAndCoordinates()
    {
        using var t = new TempContent();
        t.Write("pack/places.yaml", """
            - id: plc.a
              type: burh
              names: [ { lang: ang, text: "A", src: src.unknown } ]
              county: cty.missing
              lonlat: [ -1.0815, 153.9623 ]
              claims: [ { field: existence, reliability: A, sources: [ { src: src.asc, locus: "s.a. 878" } ] } ]
              review: { state: draft }
            """);
        var diags = t.Load().Diagnostics.Items;
        AssertHasError(diags, "VAL-C14");
        AssertHasError(diags, LoadCodes.UnresolvedReference);
        AssertHasError(diags, LoadCodes.BadValue); // latitude out of range
    }

    [Fact]
    public void Coordinates_AreParsedAsFixedPoint()
    {
        using var t = new TempContent();
        t.Write("pack/places.yaml", """
            - id: plc.york
              type: settlement
              names: [ { lang: ang, text: "Eoforwīc" } ]
              lonlat: [ -1.0815, 53.9623 ]
              claims: [ { field: existence, reliability: A, sources: [ { src: src.asc, locus: "s.a. 867" } ] } ]
              review: { state: draft }
            """);
        LoadResult r = t.Load();
        Assert.False(r.HasErrors, r.Diagnostics.ToString());
        PlaceRecord p = r.Pack!.Places.Single();
        Assert.Equal(MK.Core.Fx.Parse("-1.0815"), p.LonLat!.Lon);
        Assert.Equal("53.9623", p.LonLat.Lat.ToString(4));
        Assert.Equal(PlaceType.Settlement, p.Type);
    }
}
