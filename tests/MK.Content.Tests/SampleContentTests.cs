using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;
using MK.Core;

namespace MK.Content.Tests;

/// <summary>The real repository content: content/sources.yaml and the sample pack content/_sample.</summary>
public class SampleContentTests
{
    private static LoadResult LoadSample(LoadOptions? options = null) => ContentLoader.Load(TestPaths.ContentRoot, "_sample", options);

    [Fact]
    public void SamplePack_LoadsWithoutErrors()
    {
        LoadResult result = LoadSample();
        Assert.False(result.HasErrors, result.Diagnostics.ToString());
        Assert.NotNull(result.Pack);
    }

    [Fact]
    public void SourceRegistry_ContainsFirstWave()
    {
        LoadResult result = LoadSample();
        Assert.True(result.Sources.Sources.Count >= 60);
        SourceRecord asc = result.Sources.Find("src.asc")!;
        Assert.Equal(new[] { SourceClass.P1 }, asc.Classes);
        Assert.Equal(ReviewState.AiDraft, asc.Review.State);
        Assert.Equal(new[] { SourceClass.P1, SourceClass.P2 }, result.Sources.Find("src.cs")!.Classes);
        Assert.True(result.Sources.Contains("src.dethem"));
        Assert.Null(result.Sources.Find("src.wikipedia"));
        foreach (SourceRecord s in result.Sources.Sources)
        {
            Assert.NotEmpty(s.Classes);
            Assert.False(string.IsNullOrWhiteSpace(s.BiasRu));
        }
    }

    [Fact]
    public void SamplePack_HasExpectedRecords()
    {
        ContentPack pack = LoadSample().Pack!;
        Assert.Equal("_sample", pack.Manifest.Id);
        Assert.Equal("867", pack.Manifest.Era);
        Assert.Equal(GameDate.FromYmd(867, 1, 1), pack.Manifest.StartDate);
        Assert.Equal(new[] { "ch.aethelwulf", "ch.aethelred_i", "ch.alfred", "ch.aethelswith", "ch.ealhswith" }, pack.Characters.Select(c => c.Id));
        Assert.Equal(new[] { "ch.aethelflaed", "ch.edward_elder", "ch.guthrum", "ch.asser" }, pack.BirthsArrivals.Select(b => b.Id));
        Assert.Equal(7, pack.NamePools.Count);
        Assert.Null(pack.IdSnapshot);
        Assert.Empty(pack.IdMigrations);
        Assert.Single(pack.Dynasties);
        Assert.Single(pack.Houses);
        Assert.Single(pack.Titles);
        Assert.Equal(2, pack.Counties.Count);
        Assert.Single(pack.Places);
        Assert.Equal(2, pack.Assignments.Count);

        foreach (IHistoricalRecord r in pack.AllRecords())
        {
            Assert.Equal(ReviewState.AiDraft, r.Review.State); // agent-written data is always flagged
            Assert.NotEmpty(r.Claims);
        }
    }

    [Fact]
    public void AethelredI_MatchesSpecExample()
    {
        CharacterRecord c = LoadSample().Pack!.Characters.Single(x => x.Id == "ch.aethelred_i");
        Assert.Equal("Æþelræd", c.Names.Period!.Text);
        Assert.Equal("ang", c.Names.Period.Lang);
        Assert.Equal("Этельред I", c.Names.RegnalRu);
        Assert.Equal(Sex.Male, c.Sex);
        Assert.Equal("0847~", c.Birth.Edtf.Normalized);
        Assert.Equal(GameDate.FromYmd(847, 7, 1), c.Birth.Game);
        Assert.Equal(DateRule.ApproxYear, c.Birth.Rule);
        Assert.True(c.Birth.IsAssumption);
        Assert.Equal(GameDate.FromYmd(871, 4, 23), c.Death!.Game);
        Assert.Equal(DateRule.TraditionDay, c.Death.Rule);
        Assert.Equal("ch.aethelwulf", c.Father);
        Assert.Equal(SignificanceTier.S0, c.Significance!.Tier);
        Assert.Equal(78, c.Significance.Score);
        CharacterStartState s = c.StartStates.Single();
        Assert.Equal("867", s.Era);
        Assert.True(s.Alive);
        Assert.Equal("kgd.wessex", s.Titles.Single().Title);
        Assert.Equal("0865", s.Titles.Single().From!.Normalized);
        Claim death = c.Claims.Single(x => x.Field == "death");
        Assert.Equal(Reliability.B, death.Reliability);
        Assert.Equal(new[] { "src.asc", "src.asser" }, death.Sources.Select(x => x.Src));
        Assert.Equal("s.a. 871", death.Sources[0].Locus);
    }

    [Fact]
    public void Alfred_ExactDeath_AndYearBirth()
    {
        CharacterRecord c = LoadSample().Pack!.Characters.Single(x => x.Id == "ch.alfred");
        Assert.Equal(GameDate.FromYmd(899, 10, 26), c.Death!.Game);
        Assert.Equal(DateRule.Exact, c.Death.Rule);
        Assert.False(c.Death.IsAssumption);
        Assert.Equal(GameDate.FromYmd(849, 7, 1), c.Birth.Game);
        Assert.True(c.Birth.IsAssumption);
        Assert.Equal(17, GameDate.FromYmd(867, 1, 1).YearsSince(c.Birth.Game!.Value));
    }

    [Fact]
    public void TitleAndCounties_AreLinked()
    {
        ContentPack pack = LoadSample().Pack!;
        TitleRecord wessex = pack.Titles.Single();
        Assert.Equal(TitleRank.Kingdom, wessex.Rank);
        Assert.Equal("cty.winchester", wessex.Capital);
        Assert.Equal("Westseaxe", wessex.NamesByEra.Single().Period!.Text);
        Assert.True(wessex.Exists.Single().Value);
        Assert.Null(wessex.DejureParent.Single().Value);
        Assert.Null(wessex.HolderHistory[1].To);
        CountyRecord winchester = pack.Counties.Single(c => c.Id == "cty.winchester");
        Assert.Equal("Wintanceaster", winchester.Names[0].Text);
        Assert.True(winchester.Names[2].Modern);
        Assert.Equal("plc.winchester", winchester.Center!.Place);
        Assert.All(pack.Assignments, a => Assert.Equal("ch.aethelred_i", a.Holder));
        Assert.Equal(new[] { HoldingType.Castle, HoldingType.Town, HoldingType.Temple }, pack.Assignments[0].Holdings);
        Assert.Equal("asg.867.cty.winchester", pack.Assignments[0].Id);
    }

    [Fact]
    public void AiDrafts_AreWarnings_ByDefault_AndErrors_InReleaseMode()
    {
        LoadResult dev = LoadSample();
        Assert.Contains(dev.Diagnostics.Items, d => d.Code == LoadCodes.AiDraft && d.Severity == DiagnosticSeverity.Warning);
        Assert.Contains(dev.Diagnostics.Items, d => d.Code == LoadCodes.OpenCheck);

        LoadResult release = LoadSample(new LoadOptions { AllowAiDraft = false });
        Assert.True(release.HasErrors);
        int records = release.Pack!.AllRecords().Count() + release.Pack.NamePools.Count;
        Assert.Equal(records, release.Diagnostics.Items.Count(d => d.Code == LoadCodes.AiDraft && d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Loading_IsDeterministic()
    {
        string a = LoadSample().Diagnostics.ToString();
        string b = LoadSample().Diagnostics.ToString();
        Assert.Equal(a, b);
        var p1 = LoadSample().Pack!;
        var p2 = LoadSample().Pack!;
        Assert.Equal(p1.Characters.Select(c => c.Birth.Game), p2.Characters.Select(c => c.Birth.Game));
    }

    [Fact]
    public void BirthsAndArrivals_Sample()
    {
        ContentPack pack = LoadSample().Pack!;
        BirthArrivalRecord edward = pack.BirthsArrivals.Single(b => b.Id == "ch.edward_elder");
        Assert.Equal(BirthArrivalKind.Birth, edward.Kind);
        Assert.Equal("ch.alfred", edward.Father);
        Assert.Equal("ch.ealhswith", edward.Mother);
        Assert.Equal(GameDate.FromYmd(874, 7, 1), edward.BirthWindow!.Game);
        Assert.Same(edward.BirthWindow, edward.BirthDate);
        Assert.Null(edward.Appearance);

        BirthArrivalRecord guthrum = pack.BirthsArrivals.Single(b => b.Id == "ch.guthrum");
        Assert.Equal(BirthArrivalKind.Arrival, guthrum.Kind);
        Assert.Equal(ArrivalRole.WarLeader, guthrum.Role);
        Assert.Equal("0875", guthrum.FirstMention!.Normalized);
        Assert.Equal("0871", guthrum.Appearance!.Normalized);
        Assert.Equal("Великое летнее войско", guthrum.ArrivesWith!.HostRu);
        Assert.Equal("H-01", guthrum.ArrivesWith.Chain);
        Assert.Equal(DateRule.Inferred, guthrum.Birth!.Rule);
        Assert.Equal("norse", guthrum.Faith);

        BirthArrivalRecord asser = pack.BirthsArrivals.Single(b => b.Id == "ch.asser");
        Assert.Equal("0885~", asser.Appearance!.Normalized);
        Assert.Equal(GameDate.FromYmd(909, 7, 1), asser.Death!.Game);
    }

    [Fact]
    public void NamePool_Sample()
    {
        ContentPack pack = LoadSample().Pack!;
        NameRecord alfred = pack.NamePools.Single(n => n.NamePeriod == "Ælfred");
        Assert.Equal("Альфред", alfred.NameRu);
        Assert.Equal(Sex.Male, alfred.Sex);
        Assert.Equal("anglo_saxon", alfred.Culture);
        Assert.Equal(849, alfred.FirstAttested);
        Assert.Equal(1086, alfred.LastAttested);
        Assert.Equal(FrequencyBand.Mid, alfred.FrequencyBand);
        Assert.False(alfred.RoyalOnly);
        Assert.Equal(new[] { "src.asser", "src.domesday" }, alfred.Src.Select(s => s.Src));
        Assert.Equal("name.anglo_saxon.m.Ælfred", alfred.Key);
        Assert.All(pack.NamePools, n => Assert.Equal(ReviewState.AiDraft, n.Review.State));
    }

    [Fact]
    public void Sample_NewRecordTypes_PassTheirRules()
    {
        // The sample is intentionally incomplete for VAL-T06/P02/C13, but the births, arrivals and name pools
        // must be clean: VAL-C17 only reports the two cultures without a pool (Guthrum, Asser).
        var options = new HistoryValidatorOptions { OnlyRules = new[] { "VAL-C15", "VAL-C16", "VAL-C17", "VAL-C21", "VAL-C22", "VAL-C23", "VAL-C26", "VAL-M01", "VAL-M02", "VAL-M03", "VAL-P01", "VAL-P08" } };
        ValidationReport report = HistoryValidator.Validate(LoadSample(), options);
        Assert.False(report.HasBlocking, report.ToText(includeWarnings: true));
        IReadOnlyList<Diagnostic> c17 = report.WithCode("VAL-C17");
        Assert.Equal(2, c17.Count);
        Assert.All(c17, d => Assert.Contains("has no name pool", d.Message));
    }
}
