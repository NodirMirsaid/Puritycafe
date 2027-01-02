using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;
using MK.Core;
using static MK.Content.Tests.Validation.ValidationFixture;

namespace MK.Content.Tests.Validation;

/// <summary>
/// Sprint-3 pipeline rules (R-11, R-12): VAL-C17 name pools, VAL-C21 clergy, VAL-C22/VAL-C23 births and
/// arrivals from births_arrivals.yaml, VAL-P01 ID stability and the claim-level is_assumption of VAL-C15.
/// </summary>
public class PipelineRuleTests
{
    private static IReadOnlyList<Diagnostic> Hits(ValidationFixture f, string code) => f.Run().WithCode(code);

    private static void AssertClean(ValidationFixture f, params string[] codes)
    {
        ValidationReport r = f.Run();
        foreach (string code in codes)
        {
            Assert.True(r.WithCode(code).Count == 0, code + " fired:\n" + r.ToText());
        }
    }

    private static void AssertFires(ValidationFixture f, string code, DiagnosticSeverity severity, string? messagePart = null)
    {
        IReadOnlyList<Diagnostic> hits = Hits(f, code);
        Assert.True(hits.Any(d => d.Severity == severity && (messagePart == null || d.Message.Contains(messagePart))), code + " (" + severity + ", '" + messagePart + "') did not fire:\n" + f.Run().ToText());
    }

    private static NameRecord Name(string period, string ru, Sex sex, int first = 700, int last = 1100, string culture = "anglo_saxon") => new()
    {
        NamePeriod = period,
        NameRu = ru,
        Sex = sex,
        Culture = culture,
        FirstAttested = first,
        LastAttested = last,
        FrequencyBand = FrequencyBand.Mid,
        Src = new[] { new SourceRef { Src = "src.a", Locus = "s.a. 867" } },
        Review = Draft,
        Origin = new SourceLocation("name_pools.yaml", 1),
    };

    /// <summary>Pool covering every name of the valid fixture.</summary>
    private static ValidationFixture WithPool()
    {
        ValidationFixture f = Valid();
        f.NamePools.Add(Name("Fæder", "Отец", Sex.Male));
        f.NamePools.Add(Name("Mōdor", "Мать", Sex.Female));
        f.NamePools.Add(Name("Cyning", "Король", Sex.Male));
        f.NamePools.Add(Name("Ealdormann", "Элдормен", Sex.Male));
        return f;
    }

    private static BirthArrivalRecord Baby(string window = "0870", string? mother = "ch.mother") => new()
    {
        Id = "ch.baby",
        Kind = BirthArrivalKind.Birth,
        Names = new CharacterNames { Period = new LocalizedText("ang", "Bearn"), Ru = "Младенец" },
        Sex = Sex.Female,
        BirthWindow = D(window),
        Father = "ch.king",
        Mother = mother,
        House = "house.h",
        Dynasty = "dyn.d",
        Culture = "anglo_saxon",
        Faith = "chr_united",
        Reliability = Reliability.A,
        Claims = new[] { Cl("existence") },
        Review = Draft,
        Origin = new SourceLocation("births_arrivals.yaml", 1),
    };

    private static BirthArrivalRecord Arrival(string birth = "0840", string firstMention = "0871", string? appears = null) => new()
    {
        Id = "ch.newcomer",
        Kind = BirthArrivalKind.Arrival,
        Names = new CharacterNames { Period = new LocalizedText("non", "Gestr"), Ru = "Гость" },
        Sex = Sex.Male,
        Birth = D(birth),
        FirstMention = E(firstMention),
        Appears = appears == null ? null : E(appears),
        Role = ArrivalRole.WarLeader,
        Culture = "norse_danish",
        Faith = "norse",
        Reliability = Reliability.A,
        Claims = new[] { Cl("first_mention", firstMention) },
        Review = Draft,
        Origin = new SourceLocation("births_arrivals.yaml", 20),
    };

    // ------------------------------------------------------------------ fixture

    [Fact]
    public void ValidFixture_WithBirthArrivalAndPool_IsClean()
    {
        ValidationFixture f = WithPool();
        f.NamePools.Add(Name("Bearn", "Младенец", Sex.Female));
        f.BirthsArrivals.Add(Baby());
        f.BirthsArrivals.Add(Arrival());
        f.NamePools.Add(Name("Gestr", "Гость", Sex.Male, culture: "norse_danish"));
        f.IdSnapshot = new IdSnapshot { Ids = f.Build().StableIds(), File = "test/.ids-snapshot" };
        ValidationReport r = f.Run();
        Assert.True(r.Diagnostics.Items.Count == 0, r.ToText());
    }

    [Fact]
    public void Catalogue_ContainsTheNewRules()
    {
        var codes = HistoryValidator.CreateRules().Select(r => r.Code).ToList();
        Assert.Contains("VAL-C17", codes);
        Assert.Contains("VAL-C21", codes);
        Assert.Contains("VAL-C23", codes);
        Assert.Contains("VAL-P01", codes);
        Assert.Equal(RuleLevel.Warning, HistoryValidator.CreateRules().Single(r => r.Code == "VAL-C17").Level);
        Assert.Equal(RuleLevel.Warning, HistoryValidator.CreateRules().Single(r => r.Code == "VAL-C21").Level);
        Assert.Equal(RuleLevel.Blocking, HistoryValidator.CreateRules().Single(r => r.Code == "VAL-C23").Level);
        Assert.Equal(RuleLevel.Mixed, HistoryValidator.CreateRules().Single(r => r.Code == "VAL-P01").Level);
    }

    // ------------------------------------------------------------------ VAL-C17

    [Fact]
    public void C17_NoPools_RuleIsInactive() => AssertClean(Valid(), "VAL-C17");

    [Fact]
    public void C17_AllNamesPooled_IsClean() => AssertClean(WithPool(), "VAL-C17");

    [Fact]
    public void C17_MatchesByRussianFormToo()
    {
        ValidationFixture f = WithPool();
        f.NamePools.RemoveAll(n => n.NameRu == "Король");
        f.NamePools.Add(Name("Cyninc", "Король", Sex.Male));
        AssertClean(f, "VAL-C17");
    }

    [Fact]
    public void C17_NameMissingFromPool_Warns()
    {
        ValidationFixture f = WithPool();
        f.NamePools.RemoveAll(n => n.NameRu == "Король");
        AssertFires(f, "VAL-C17", DiagnosticSeverity.Warning, "is not in the anglo_saxon pool");
    }

    [Fact]
    public void C17_PoolNameOfTheOtherSex_DoesNotMatch()
    {
        ValidationFixture f = WithPool();
        f.NamePools.RemoveAll(n => n.NameRu == "Король");
        f.NamePools.Add(Name("Cyning", "Король", Sex.Female));
        AssertFires(f, "VAL-C17", DiagnosticSeverity.Warning, "Cyning");
    }

    [Fact]
    public void C17_HistoricalNameOverride_Silences()
    {
        ValidationFixture f = WithPool();
        f.NamePools.RemoveAll(n => n.NameRu == "Король");
        f.Char("ch.king", c => c with { HistoricalNameOverride = true });
        AssertClean(f, "VAL-C17");
    }

    [Fact]
    public void C17_WindowNotCoveringBirth_Warns()
    {
        ValidationFixture f = WithPool();
        f.NamePools.RemoveAll(n => n.NameRu == "Король");
        f.NamePools.Add(Name("Cyning", "Король", Sex.Male, first: 1000, last: 1100)); // king born 845 < 1000 - 100
        AssertFires(f, "VAL-C17", DiagnosticSeverity.Warning, "does not cover the birth year 845");
    }

    [Fact]
    public void C17_CultureWithoutPool_IsReportedOnce()
    {
        ValidationFixture f = WithPool();
        f.Char("ch.count", c => c with { Culture = "welsh" });
        f.Char("ch.king", c => c with { Culture = "welsh" });
        IReadOnlyList<Diagnostic> hits = Hits(f, "VAL-C17");
        Assert.Single(hits);
        Assert.Contains("'welsh' has no name pool", hits[0].Message);
        Assert.Equal(DiagnosticSeverity.Warning, hits[0].Severity);
    }

    [Fact]
    public void C17_UnnamedHistoricalPerson_IsNotChecked()
    {
        // Review s3/pipeline: "Дочь Кинаэда" (bi-867) is a label, not a name; it must not be asked to be pooled.
        ValidationFixture f = WithPool();
        f.NamePools.RemoveAll(n => n.NameRu == "Элдормен");
        f.Char("ch.count", c => c with { Category = CharacterCategory.HistoricalUnnamed });
        AssertClean(f, "VAL-C17");
    }

    [Fact]
    public void C17_ChecksBirthsAndArrivals()
    {
        ValidationFixture f = WithPool();
        f.BirthsArrivals.Add(Baby());
        AssertFires(f, "VAL-C17", DiagnosticSeverity.Warning, "Bearn");
    }

    // ------------------------------------------------------------------ VAL-C21

    private static ValidationFixture FatherIsCleric(string ordained, ClericalRite rite = ClericalRite.Latin, bool exception = false)
        => Valid().Char("ch.father", c => c with { Clergy = new ClergyInfo { Order = ClericalOrder.Priest, Rite = rite, Ordained = E(ordained), ChildrenException = exception } });

    [Fact]
    public void C21_ChildBeforeOrdination_IsClean() => AssertClean(FatherIsCleric("0850"), "VAL-C21");

    [Fact]
    public void C21_ChildAfterOrdination_Warns() => AssertFires(FatherIsCleric("0840"), "VAL-C21", DiagnosticSeverity.Warning, "ch.king");

    [Fact]
    public void C21_AttestedException_IsClean() => AssertClean(FatherIsCleric("0840", exception: true), "VAL-C21");

    [Fact]
    public void C21_GreekRite_IsClean() => AssertClean(FatherIsCleric("0840", ClericalRite.Greek), "VAL-C21");

    [Fact]
    public void C21_ConceptionBeforeOrdination_IsClean()
    {
        // Ordained on 1 June 845, child born in 845: conceived before the ordination for any day of 845.
        AssertClean(FatherIsCleric("0845-06-01").Char("ch.king", c => c with { Birth = D("0845") }), "VAL-C21");
    }

    [Fact]
    public void C21_CoversHistoricalBirths()
    {
        ValidationFixture f = Valid().Char("ch.king", c => c with { Clergy = new ClergyInfo { Order = ClericalOrder.Bishop, Rite = ClericalRite.Latin, Ordained = E("0866") } });
        f.BirthsArrivals.Add(Baby());
        AssertFires(f, "VAL-C21", DiagnosticSeverity.Warning, "ch.baby");
    }

    // ------------------------------------------------------------------ VAL-C22 (births_arrivals)

    [Fact]
    public void C22_BirthEntry_Valid()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby());
        AssertClean(f, "VAL-C22", "VAL-M02", "VAL-C09");
    }

    [Fact]
    public void C22_MotherTooOld_ForTheWholeWindow()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby("0876")); // mother born 825: 50–51 at 875–877
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "14–48");
    }

    [Fact]
    public void C22_MotherTooYoung_ForTheWholeWindow()
    {
        ValidationFixture f = Valid().Char("ch.mother", c => c with { Birth = D("0860") });
        f.BirthsArrivals.Add(Baby("0870")); // mother 8–11 in 869–871
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "14–48");
    }

    [Fact]
    public void C22_WindowPlusOneYear_IsTolerated()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby("0874")); // mother 48 at 873-07-01..874 window minus one year
        AssertClean(f, "VAL-C22");
    }

    [Fact]
    public void C22_FatherTooYoung()
    {
        ValidationFixture f = Valid().Char("ch.king", c => c with { Birth = D("0858"), Claims = new[] { Cl("names"), Cl("birth", "0858"), Cl("death", "0890"), Cl("father", "ch.father"), Cl("mother", "ch.mother"), Cl("start_states") } });
        f.BirthsArrivals.Add(Baby("0870")); // king 11–13 in 869–871
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "under 15");
    }

    [Fact]
    public void C22_WindowBeforeStart()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby("0866"));
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "ends before the start");
    }

    [Fact]
    public void C22_GameDateWithinTheFirstMonth()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby() with { BirthWindow = Resolved("0867", GameDate.FromYmd(867, 1, 15)) });
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "one month after the start");
    }

    [Fact]
    public void C22_MissingParent()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby(mother: null));
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "needs both parents");
    }

    [Fact]
    public void C22_ParentDeadBeforeWindow()
    {
        ValidationFixture f = Valid().Char("ch.mother", c => c with { Death = D("0868") });
        f.BirthsArrivals.Add(Baby("0870"));
        AssertFires(f, "VAL-C22", DiagnosticSeverity.Error, "dead before");
    }

    [Fact]
    public void C22_ParentMayBeAnotherHistoricalBirth()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby("0870") with { Sex = Sex.Female });
        f.BirthsArrivals.Add(Baby("0890") with { Id = "ch.grandchild", Mother = "ch.baby", Origin = new SourceLocation("births_arrivals.yaml", 40) });
        AssertClean(f, "VAL-C22", "VAL-M02", "VAL-C09");
    }

    // ------------------------------------------------------------------ VAL-C23

    [Fact]
    public void C23_AdultArrival_IsClean()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival("0840", "0871"));
        AssertClean(f, "VAL-C23");
    }

    [Fact]
    public void C23_ArrivalYoungerThan15_ByBounds()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival("0860", "0870"));
        AssertFires(f, "VAL-C23", DiagnosticSeverity.Error, "at most 10");
    }

    [Fact]
    public void C23_ArrivalYoungerThan15_ByGameDates()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival() with { Birth = Resolved("XXXX", GameDate.FromYmd(860, 7, 1)) });
        AssertFires(f, "VAL-C23", DiagnosticSeverity.Error, "by game dates");
    }

    [Fact]
    public void C23_AppearsOverridesFirstMention()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival("0857", "0875", appears: "0871")); // 14 at 871 although 18 at the first mention
        AssertFires(f, "VAL-C23", DiagnosticSeverity.Error, "appears");
    }

    [Fact]
    public void C23_UnknownBirth_IsNotChecked()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival("XXXX", "0871"));
        AssertClean(f, "VAL-C23");
    }

    [Fact]
    public void C23_AppearanceBeforeStart()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival("0820", "0860"));
        AssertFires(f, "VAL-C23", DiagnosticSeverity.Error, "before the start");
    }

    // ------------------------------------------------------------------ VAL-P01

    private static ValidationFixture WithSnapshot(params string[] extraIds)
    {
        ValidationFixture f = Valid();
        f.IdSnapshot = new IdSnapshot { Ids = f.Build().StableIds().Concat(extraIds).OrderBy(i => i, StringComparer.Ordinal).ToArray(), File = "test/.ids-snapshot" };
        return f;
    }

    private static IdMigration Migration(string from, string? to, string note = "Переименовано") => new() { From = from, To = to, NoteRu = note, Origin = new SourceLocation("id_migrations.yaml", 1) };

    [Fact]
    public void P01_NoSnapshot_IsSilent() => AssertClean(Valid(), "VAL-P01");

    [Fact]
    public void P01_UnchangedIds_AreClean() => AssertClean(WithSnapshot(), "VAL-P01");

    [Fact]
    public void P01_AddedIds_AreClean()
    {
        ValidationFixture f = WithSnapshot();
        f.BirthsArrivals.Add(Baby());
        AssertClean(f, "VAL-P01");
    }

    [Fact]
    public void P01_RemovedCounty_IsAnError()
    {
        IReadOnlyList<Diagnostic> hits = Hits(WithSnapshot("cty.gone"), "VAL-P01");
        Diagnostic d = Assert.Single(hits);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Equal("test/.ids-snapshot", d.File);
        Assert.Contains("cty.gone", d.Path);
    }

    [Fact]
    public void P01_RemovedCharacter_IsAWarning()
        => AssertFires(WithSnapshot("ch.gone"), "VAL-P01", DiagnosticSeverity.Warning, "ch.gone");

    [Fact]
    public void P01_MigrationToExistingId_IsClean()
    {
        ValidationFixture f = WithSnapshot("cty.gone", "ch.gone");
        f.IdMigrations.Add(Migration("cty.gone", "cty.one"));
        f.IdMigrations.Add(Migration("ch.gone", null, "Тождество: объединён с ch.king"));
        AssertClean(f, "VAL-P01");
    }

    [Fact]
    public void P01_MigrationToTitleOfAnotherRank_IsClean()
    {
        ValidationFixture f = WithSnapshot("dch.gone");
        f.IdMigrations.Add(Migration("dch.gone", "kgd.k"));
        AssertClean(f, "VAL-P01");
    }

    [Fact]
    public void P01_MigrationFromCountyToTitle_IsAnError()
    {
        // Review s3/pipeline: counties were grouped with title ranks, so cty.* → kgd.* passed.
        ValidationFixture f = WithSnapshot("cty.gone");
        f.IdMigrations.Add(Migration("cty.gone", "kgd.k"));
        AssertFires(f, "VAL-P01", DiagnosticSeverity.Error, "different kinds");
    }

    [Fact]
    public void P01_MigrationTargetMissing()
    {
        ValidationFixture f = WithSnapshot("cty.gone");
        f.IdMigrations.Add(Migration("cty.gone", "cty.nowhere"));
        AssertFires(f, "VAL-P01", DiagnosticSeverity.Error, "does not exist");
    }

    [Fact]
    public void P01_MigrationOfAnExistingId()
    {
        ValidationFixture f = WithSnapshot();
        f.IdMigrations.Add(Migration("cty.one", "cty.two"));
        AssertFires(f, "VAL-P01", DiagnosticSeverity.Error, "still exists");
    }

    [Fact]
    public void P01_MigrationAcrossKinds()
    {
        ValidationFixture f = WithSnapshot("cty.gone");
        f.IdMigrations.Add(Migration("cty.gone", "ch.king"));
        AssertFires(f, "VAL-P01", DiagnosticSeverity.Error, "different kinds");
    }

    [Fact]
    public void P01_MigrationWithoutReason()
    {
        ValidationFixture f = WithSnapshot("cty.gone");
        f.IdMigrations.Add(Migration("cty.gone", "cty.one", " "));
        AssertFires(f, "VAL-P01", DiagnosticSeverity.Error, "reason");
    }

    // ------------------------------------------------------------------ VAL-C15 on claims (R-12)

    private static ValidationFixture CountClaim(Reliability rel, bool? assumption)
        => Valid().Char("ch.count", c => c with { Claims = new[] { Cl("names"), Cl("start_states", rel: rel) with { IsAssumption = assumption } } });

    [Fact]
    public void C15_ClassCClaim_WithoutFlag_IsAnAssumptionByItself()
    {
        Assert.True(Cl("x", rel: Reliability.C).EffectiveIsAssumption);
        Assert.False(Cl("x", rel: Reliability.B).EffectiveIsAssumption);
        AssertClean(CountClaim(Reliability.C, null), "VAL-C15");
    }

    [Fact]
    public void C15_ClassBReconstruction_MayCarryTheFlag()
    {
        Assert.True((Cl("x", rel: Reliability.B) with { IsAssumption = true }).EffectiveIsAssumption);
        AssertClean(CountClaim(Reliability.B, true), "VAL-C15");
    }

    [Fact]
    public void C15_ClassCClaim_MarkedNotAssumption_IsAnError()
        => AssertFires(CountClaim(Reliability.C, false), "VAL-C15", DiagnosticSeverity.Error, "class C claim");

    [Fact]
    public void C15_ClassAClaim_MarkedAssumption_IsAnError()
        => AssertFires(CountClaim(Reliability.A, true), "VAL-C15", DiagnosticSeverity.Error, "class A claim");

    [Fact]
    public void C15_BirthArrivalRecord_ClassC_NeedsFlag()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival() with { Reliability = Reliability.C });
        AssertFires(f, "VAL-C15", DiagnosticSeverity.Error);
    }

    // ------------------------------------------------------------------ references & reference lists

    [Fact]
    public void M02_BirthArrivalReferences()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby() with { Father = "ch.nobody" });
        f.BirthsArrivals.Add(Arrival() with { ArrivesWith = new ArrivalHost { HostRu = "Войско", Companions = new[] { "ch.baby" } }, Location = "cty.nowhere" });
        ValidationReport r = f.Run();
        Assert.Contains(r.WithCode("VAL-M02"), d => d.Message.Contains("ch.nobody"));
        Assert.Contains(r.WithCode("VAL-M02"), d => d.Message.Contains("is not an arrival"));
        Assert.Contains(r.WithCode("VAL-M02"), d => d.Message.Contains("cty.nowhere"));
    }

    [Fact]
    public void C09_BirthParentSex()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby() with { Mother = "ch.count" });
        AssertFires(f, "VAL-C09", DiagnosticSeverity.Error, "not female");
    }

    [Fact]
    public void P08_BirthArrivalAndPoolCultures()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Arrival() with { Culture = "klingon" });
        f.NamePools.Add(Name("Worf", "Ворф", Sex.Male, culture: "klingon"));
        ValidationReport r = f.Run();
        Assert.Equal(2, r.WithCode("VAL-P08").Count(d => d.Message.Contains("klingon")));
    }

    [Fact]
    public void C14_And_S03_And_M03_CoverPoolNames()
    {
        ValidationFixture f = Valid();
        f.NamePools.Add(Name("Fæder", "Отец", Sex.Male) with
        {
            Src = new[] { new SourceRef { Src = "src.unknown", Locus = " " } },
            Review = new ReviewInfo { State = ReviewState.AiDraft },
        });
        ValidationReport r = f.Run();
        Assert.Single(r.WithCode("VAL-C14"));
        Assert.Single(r.WithCode("VAL-S03"));
        Assert.Single(r.WithCode("VAL-M03"));
    }

    [Fact]
    public void C26_And_C16_CoverBirthArrivalDates()
    {
        ValidationFixture f = Valid();
        f.BirthsArrivals.Add(Baby() with { BirthWindow = Resolved("0870", GameDate.FromYmd(871, 1, 1), DateRule.Manual, false) });
        ValidationReport r = f.Run();
        Assert.NotEmpty(r.WithCode("VAL-C26"));
        Assert.NotEmpty(r.WithCode("VAL-C16"));
    }

    private static HistDate Resolved(string edtf, GameDate? game, DateRule? rule = DateRule.Inferred, bool? assumption = true)
        => HistDate.Resolve(EdtfParser.Parse(edtf), game, rule, assumption, new List<KeyValuePair<string, string>>());
}
