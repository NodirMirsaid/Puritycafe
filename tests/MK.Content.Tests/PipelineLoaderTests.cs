using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Tests;

/// <summary>Loader for the sprint-3 file types: births_arrivals, name_pools, id_migrations and .ids-snapshot.</summary>
public class PipelineLoaderTests
{
    private const string Parents = """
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
        - id: ch.ealhswith
          names: { ru: "Эалсвит" }
          sex: f
          birth: "0852~"
          reliability: B
          category: historical
          claims:
            - field: existence
              reliability: A
              sources: [ { src: src.asser, locus: "гл. 29" } ]
          review: { state: draft }
        """;

    private const string Birth = """
        - id: ch.child
          kind: birth
          names: { period: { lang: ang, text: "Æþelflæd" }, ru: "Этельфлед" }
          sex: f
          father: ch.alfred
          mother: ch.ealhswith
          birth_window: { edtf: "0870~", rule: approx_year, is_assumption: true }
          culture: anglo_saxon
          faith: chr_united
          reliability: A
          claims:
            - field: existence
              reliability: A
              sources: [ { src: src.asser, locus: "гл. 75" } ]
          review: { state: ai_draft, authored_by: "agent:test" }
        """;

    private const string Arrival = """
        - id: ch.guest
          kind: arrival
          names: { ru: "Гость" }
          sex: m
          birth: { edtf: "XXXX", game: "0840-07-01", rule: inferred, is_assumption: true }
          first_mention: "0875"
          appears: "0871"
          role: war_leader
          arrives_with: { host_ru: "Великое летнее войско", chain: H-01 }
          culture: norse_danish
          faith: norse
          reliability: A
          claims:
            - field: first_mention
              value: "0875"
              reliability: A
              sources: [ { src: src.asc, locus: "s.a. 875" } ]
          review: { state: ai_draft, authored_by: "agent:test" }
        """;

    private const string Pool = """
        - name_period: "Ælfred"
          name_ru: "Альфред"
          sex: m
          culture: anglo_saxon
          first_attested: 849
          last_attested: 1086
          frequency_band: mid
          royal_only: false
          src: [ { src: src.asc, locus: "s.a. 871" } ]
          review: { state: ai_draft, authored_by: "agent:test" }
        """;

    private static LoadResult Load(params (string File, string Text)[] files)
    {
        using var t = new TempContent();
        t.Write("pack/characters.yaml", Parents);
        foreach ((string file, string text) in files)
        {
            t.Write(file, text);
        }

        return t.Load();
    }

    private static void AssertHasError(LoadResult r, string code, string? pathContains = null)
    {
        Assert.True(
            r.Diagnostics.Items.Any(d => d.Severity == DiagnosticSeverity.Error && d.Code == code && (pathContains == null || (d.Path ?? string.Empty).Contains(pathContains))),
            "expected " + code + " (" + pathContains + ") in:\n" + string.Join("\n", r.Diagnostics.Items));
    }

    private static void AssertNoErrors(LoadResult r)
        => Assert.False(r.Diagnostics.HasErrors, string.Join("\n", r.Diagnostics.Items));

    [Fact]
    public void BirthAndArrival_Load()
    {
        LoadResult r = Load(("pack/births_arrivals.yaml", Birth + "\n" + Arrival));
        AssertNoErrors(r);
        BirthArrivalRecord child = r.Pack!.BirthsArrivals.Single(b => b.Id == "ch.child");
        Assert.Equal(BirthArrivalKind.Birth, child.Kind);
        Assert.Equal("ch.alfred", child.Father);
        Assert.Equal(DateRule.ApproxYear, child.BirthDate!.Rule);
        BirthArrivalRecord guest = r.Pack.BirthsArrivals.Single(b => b.Id == "ch.guest");
        Assert.Equal(ArrivalRole.WarLeader, guest.Role);
        Assert.Equal("H-01", guest.ArrivesWith!.Chain);
        Assert.Equal(871, guest.Appearance!.Start!.Value.Year);
        Assert.Contains(r.Pack.AllRecords(), x => x.Id == "ch.guest");
    }

    [Fact]
    public void Birth_WithoutParents_IsRequired()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Birth.Replace("  mother: ch.ealhswith\n", string.Empty))), LoadCodes.Required, "mother");

    [Fact]
    public void Birth_WithArrivalFields_IsRejected()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Birth.Replace("  sex: f\n", "  sex: f\n  role: noble\n"))), LoadCodes.BadValue, "role");

    [Fact]
    public void Arrival_WithoutFirstMention_IsRequired()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Arrival.Replace("  first_mention: \"0875\"\n", string.Empty))), LoadCodes.Required, "first_mention");

    [Fact]
    public void Arrival_AppearingAfterFirstMention_IsBadValue()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Arrival.Replace("appears: \"0871\"", "appears: \"0878\""))), LoadCodes.BadValue, "appears");

    [Fact]
    public void BirthArrival_UnknownField_IsLoad004()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Birth.Replace("  sex: f\n", "  sex: f\n  title: kgd.wessex\n"))), LoadCodes.UnknownField, "title");

    [Fact]
    public void BirthArrival_UnknownParent_IsUnresolved()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Birth.Replace("father: ch.alfred", "father: ch.nobody"))), LoadCodes.UnresolvedReference);

    [Fact]
    public void BirthArrival_DuplicatesCharacterId()
        => AssertHasError(Load(("pack/births_arrivals.yaml", Birth.Replace("ch.child", "ch.alfred"))), LoadCodes.DuplicateId);

    [Fact]
    public void BirthArrival_ClassCClaimMarkedNotAssumption_IsValC15()
    {
        string yaml = Arrival.Replace("      reliability: A\n      sources", "      reliability: C\n      is_assumption: false\n      sources");
        AssertHasError(Load(("pack/births_arrivals.yaml", yaml)), "VAL-C15");
    }

    [Fact]
    public void NamePool_LoadsFromDirectory()
    {
        LoadResult r = Load(("pack/name_pools/anglo_saxon.yaml", Pool));
        AssertNoErrors(r);
        NameRecord n = Assert.Single(r.Pack!.NamePools);
        Assert.Equal("name.anglo_saxon.m.Ælfred", n.Key);
        Assert.Equal(FrequencyBand.Mid, n.FrequencyBand);
        Assert.Equal("pack/name_pools/anglo_saxon.yaml", n.Origin.File);
    }

    [Fact]
    public void NamePool_WithoutSources_IsRequired()
        => AssertHasError(Load(("pack/name_pools/x.yaml", Pool.Replace("  src: [ { src: src.asc, locus: \"s.a. 871\" } ]\n", "  src: []\n"))), LoadCodes.Required, "src");

    [Fact]
    public void NamePool_InvertedWindow_IsBadValue()
        => AssertHasError(Load(("pack/name_pools/x.yaml", Pool.Replace("last_attested: 1086", "last_attested: 800"))), LoadCodes.BadValue);

    [Fact]
    public void NamePool_UnknownSource_IsValC14()
        => AssertHasError(Load(("pack/name_pools/x.yaml", Pool.Replace("src: src.asc", "src: src.forum"))), "VAL-C14");

    [Fact]
    public void NamePool_Duplicate_IsLoad006()
        => AssertHasError(Load(("pack/name_pools/x.yaml", Pool + "\n" + Pool)), LoadCodes.DuplicateId);

    [Fact]
    public void Migrations_Load_AndDuplicatesAreRejected()
    {
        const string M = """
            - from: cty.old
              to: cty.new
              since: "0.2.0"
              note_ru: "Переименовано по Domesday"
            """;
        LoadResult ok = Load(("pack/id_migrations.yaml", M));
        AssertNoErrors(ok);
        IdMigration m = Assert.Single(ok.Pack!.IdMigrations);
        Assert.Equal("cty.new", m.To);
        AssertHasError(Load(("pack/id_migrations.yaml", M + "\n" + M)), LoadCodes.DuplicateId);
        AssertHasError(Load(("pack/id_migrations.yaml", M.Replace("cty.old", "Bad Id"))), LoadCodes.BadId);
    }

    [Fact]
    public void Snapshot_IsReadSortedAndSkipsComments()
    {
        LoadResult r = Load(("pack/.ids-snapshot", "# header\nch.b\n\nch.a\n"));
        AssertNoErrors(r);
        Assert.Equal(new[] { "ch.a", "ch.b" }, r.Pack!.IdSnapshot!.Ids);
        Assert.Null(Load().Pack!.IdSnapshot);
    }

    [Fact]
    public void Snapshot_MalformedLine_IsBadValue()
        => AssertHasError(Load(("pack/.ids-snapshot", "ch.a extra\n")), LoadCodes.BadValue);

    [Fact]
    public void Snapshot_FormatRoundTrips()
    {
        LoadResult r = Load(("pack/births_arrivals.yaml", Birth));
        string text = IdSnapshots.Format(r.Pack!);
        Assert.DoesNotContain("\r", text);
        string[] ids = text.Split('\n').Where(l => l.Length > 0 && l[0] != '#').ToArray();
        Assert.Equal(new[] { "ch.alfred", "ch.child", "ch.ealhswith" }, ids);
    }
}
