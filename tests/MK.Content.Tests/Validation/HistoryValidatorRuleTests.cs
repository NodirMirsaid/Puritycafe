using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;
using MK.Core;
using static MK.Content.Tests.Validation.ValidationFixture;

namespace MK.Content.Tests.Validation;

/// <summary>
/// One test per HistoryValidator rule: the valid fixture is clean for the rule (positive case) and a
/// minimal mutation makes the rule fire with the expected severity (negative case).
/// </summary>
public class HistoryValidatorRuleTests
{
    private static void AssertClean(string code, ValidationFixture f)
    {
        ValidationReport r = f.Run();
        Assert.True(r.WithCode(code).Count == 0, code + " fired on valid data:\n" + r.Diagnostics);
    }

    private static void AssertFires(string code, ValidationFixture f, DiagnosticSeverity severity = DiagnosticSeverity.Error)
    {
        ValidationReport r = f.Run();
        IReadOnlyList<Diagnostic> hits = r.WithCode(code);
        Assert.True(hits.Count > 0, code + " did not fire:\n" + r.Diagnostics);
        Assert.Contains(hits, d => d.Severity == severity);
    }

    private static void Check(string code, Func<ValidationFixture, ValidationFixture> breakIt, DiagnosticSeverity severity = DiagnosticSeverity.Error)
    {
        AssertClean(code, Valid());
        AssertFires(code, breakIt(Valid()), severity);
    }

    private static HistDate Resolved(string edtf, GameDate? game, DateRule? rule, bool? assumption)
        => HistDate.Resolve(EdtfParser.Parse(edtf), game, rule, assumption, new List<KeyValuePair<string, string>>());

    // ------------------------------------------------------------------ fixture & catalogue

    [Fact]
    public void ValidFixture_HasNoDiagnosticsAtAll()
    {
        ValidationReport r = Valid().Run();
        Assert.True(r.Diagnostics.Items.Count == 0, r.Diagnostics.ToString());
        Assert.False(r.HasBlocking);
    }

    [Fact]
    public void Catalogue_HasAtLeast25UniqueRules()
    {
        IReadOnlyList<ValidationRule> rules = HistoryValidator.CreateRules();
        Assert.True(rules.Count >= 25);
        Assert.Equal(rules.Count, rules.Select(r => r.Code).Distinct().Count());
        Assert.All(rules, r => Assert.Matches(@"^VAL-[CTPSWMGN]\d\d$", r.Code));
    }

    [Fact]
    public void OnlyRules_RestrictsTheRun()
    {
        ValidationFixture f = Valid().Char("ch.count", c => c with { Category = CharacterCategory.Generated, Culture = "martian" });
        ValidationReport r = f.Run(new HistoryValidatorOptions { OnlyRules = new[] { "VAL-C18" } });
        Assert.Single(r.Rules);
        Assert.All(r.Diagnostics.Items, d => Assert.Equal("VAL-C18", d.Code));
    }

    // ------------------------------------------------------------------ VAL-C

    [Fact]
    public void C01_BirthAfterDeath() => Check("VAL-C01", f => f.Char("ch.king", c => c with { Death = D("0840") }));

    [Fact]
    public void C02_AliveButDeadBeforeStart() => Check("VAL-C02", f => f.Char("ch.count", c => c with { Death = D("0860") }));

    [Fact]
    public void C03_HolderNotAlive() => Check("VAL-C03", f => f.Char("ch.count", c => c with { StartStates = new[] { Dead } }));

    [Fact]
    public void C04_MotherTooYoung()
    {
        Check("VAL-C04", f => f.Char("ch.mother", c => c with { Birth = D("0838") }));
        AssertFires("VAL-C04", Valid().Char("ch.mother", c => c with { Birth = D("0832") }), DiagnosticSeverity.Warning);
    }

    [Fact]
    public void C05_FatherTooYoung()
    {
        Check("VAL-C05", f => f.Char("ch.father", c => c with { Birth = D("0835") }));
        AssertFires("VAL-C05", Valid().Char("ch.father", c => c with { Birth = D("0760") }), DiagnosticSeverity.Warning);
    }

    [Fact]
    public void C06_FatherDeadBeforeConception() => Check("VAL-C06", f => f.Char("ch.father", c => c with { Death = D("0843") }));

    [Fact]
    public void C07_MotherDeadBeforeBirth() => Check("VAL-C07", f => f.Char("ch.mother", c => c with { Death = D("0844"), StartStates = new[] { Dead } }));

    [Fact]
    public void C08_KinshipCycle() => Check("VAL-C08", f => f.Char("ch.father", c => c with { Father = "ch.king" }));

    [Fact]
    public void C09_ParentSex() => Check("VAL-C09", f => f.Char("ch.king", c => c with { Mother = "ch.count" }));

    [Fact]
    public void C10_OverlappingMarriages() => Check("VAL-C10", f => f.Char("ch.mother", c => c with
    {
        Spouses = c.Spouses.Append(new SpouseLink { Id = "ch.count", From = E("0850"), Reliability = Reliability.B }).ToArray(),
    }));

    [Fact]
    public void C10_MoreDanicoIsExempt()
    {
        ValidationFixture f = Valid().Char("ch.mother", c => c with
        {
            Spouses = c.Spouses.Append(new SpouseLink { Id = "ch.count", Type = "more_danico", From = E("0850"), Reliability = Reliability.B }).ToArray(),
        });
        Assert.Empty(f.Run().WithCode("VAL-C10"));
    }

    [Fact]
    public void C11_MarriageAge()
    {
        Check("VAL-C11", f => f.Char("ch.mother", c => c with { Spouses = new[] { new SpouseLink { Id = "ch.father", From = E("0830"), Reliability = Reliability.A } } }));
        AssertFires("VAL-C11", Valid().Char("ch.mother", c => c with { Spouses = new[] { new SpouseLink { Id = "ch.father", From = E("0839"), Reliability = Reliability.A } } }), DiagnosticSeverity.Warning);
    }

    [Fact]
    public void C12_ChildOutsideFathersHouse() => Check("VAL-C12", f => f.Char("ch.king", c => c with { House = null }), DiagnosticSeverity.Warning);

    [Fact]
    public void C13_S0WithoutMandatoryClaim() => Check("VAL-C13", f => f.Char("ch.king", c => c with { Claims = c.Claims.Where(x => x.Field != "birth").ToArray() }));

    [Fact]
    public void C14_SourceNotInRegistry() => Check("VAL-C14", f => f.Char("ch.king", c => c with { Claims = c.Claims.Append(Cl("names", src: "src.unknown")).ToArray() }));

    [Fact]
    public void C15_ClassCWithoutAssumption() => Check("VAL-C15", f => f.Char("ch.count", c => c with { Reliability = Reliability.C, IsAssumption = false }));

    [Fact]
    public void C16_DerivedDateWithoutAssumption() => Check("VAL-C16", f => f.Char("ch.king", c => c with { Birth = Resolved("0845", null, null, false) }));

    [Fact]
    public void C18_GeneratedCharacter() => Check("VAL-C18", f => f.Char("ch.count", c => c with { Category = CharacterCategory.Generated }));

    [Fact]
    public void C19_AliveButNotYetBorn() => Check("VAL-C19", f => f.Char("ch.count", c => c with { Birth = D("0870") }));

    [Fact]
    public void C20_MinorHolder() => Check("VAL-C20", f => f.Char("ch.count", c => c with { Birth = D("0860") }), DiagnosticSeverity.Warning);

    [Fact]
    public void C22_HistoricalBirth()
    {
        static ValidationFixture WithBaby(ValidationFixture f, string? mother)
        {
            f.Characters.Add(new CharacterRecord
            {
                Id = "ch.baby",
                Names = new CharacterNames { Ru = "Младенец" },
                Sex = Sex.Female,
                Birth = D("0870"),
                Father = "ch.king",
                Mother = mother,
                House = "house.h",
                Dynasty = "dyn.d",
                Culture = "anglo_saxon",
                Faith = "chr_united",
                StartStates = new[] { Dead },
                Reliability = Reliability.A,
                Category = CharacterCategory.HistoricalBirth,
                Claims = new[] { Cl("existence") },
                Review = Draft,
                Origin = new SourceLocation("characters.yaml", 900),
            });
            return f;
        }

        AssertClean("VAL-C22", WithBaby(Valid(), "ch.mother"));
        AssertFires("VAL-C22", WithBaby(Valid(), null));
    }

    [Fact]
    public void C24_PossibleDuplicate() => Check("VAL-C24", f =>
    {
        CharacterRecord king = f.Characters.Single(c => c.Id == "ch.king");
        f.Characters.Add(king with { Id = "ch.king_2", StartStates = new[] { Alive("cty.one") }, Significance = null, Origin = new SourceLocation("characters.yaml", 901) });
        return f;
    }, DiagnosticSeverity.Warning);

    [Fact]
    public void C25_ClaimDateDoesNotParse() => Check("VAL-C25", f => f.Char("ch.king", c => c with { Claims = c.Claims.Select(x => x.Field == "birth" ? x with { Value = "08??" } : x).ToArray() }));

    [Fact]
    public void C26_GameDateOutsideEdtf() => Check("VAL-C26", f => f.Char("ch.king", c => c with { Birth = Resolved("0845", GameDate.FromYmd(850, 1, 1), DateRule.Manual, true) }));

    // ------------------------------------------------------------------ VAL-T

    [Fact]
    public void T01_DejureParentNotHigher() => Check("VAL-T01", f => f.Title("kgd.k", t => t with { DejureParent = new[] { new EraValue<string?>("867", "dch.d") } }));

    [Fact]
    public void T02_DejureCycle() => Check("VAL-T02", f => f.Title("kgd.k", t => t with { DejureParent = new[] { new EraValue<string?>("867", "dch.d") } }));

    [Fact]
    public void T03_OverlappingTenures() => Check("VAL-T03", f => f.Title("kgd.k", t => t with
    {
        HolderHistory = t.HolderHistory.Append(new TitleTenure { Holder = "ch.count", From = E("0850"), To = E("0855"), Reliability = Reliability.C }).ToArray(),
    }));

    [Fact]
    public void T03_CoRulersMayOverlap()
    {
        ValidationFixture f = Valid().Title("kgd.k", t => t with
        {
            HolderHistory = t.HolderHistory.Append(new TitleTenure { Holder = "ch.count", From = E("0850"), To = E("0855"), Reliability = Reliability.C, CoRuler = true }).ToArray(),
        });
        Assert.Empty(f.Run().WithCode("VAL-T03"));
    }

    [Fact]
    public void T04_HolderDeadDuringTenure() => Check("VAL-T04", f => f.Title("kgd.k", t => t with
    {
        HolderHistory = new[] { new TitleTenure { Holder = "ch.father", From = E("0860"), To = E("0865"), Reliability = Reliability.A } },
    }));

    [Fact]
    public void T05_LiegeRanksBelowVassal() => Check("VAL-T05", f => f.Char("ch.count", c => c with { StartStates = new[] { Alive("cty.two", "ch.mother") } }), DiagnosticSeverity.Warning);

    [Fact]
    public void T06_CapitalOutsideTerritory() => Check("VAL-T06", f =>
    {
        f.Titles.Add(new TitleRecord
        {
            Id = "dch.x",
            Rank = TitleRank.Duchy,
            NamesByEra = new[] { new EraName { Era = "867", Ru = "Икс", Period = new LocalizedText("ang", "X") } },
            Exists = new[] { new EraValue<bool>("867", false) },
            DejureParent = new[] { new EraValue<string?>("867", "kgd.k") },
            Capital = "cty.two",
            Claims = new[] { Cl("existence") },
            Review = Draft,
            Origin = new SourceLocation("titles.yaml", 900),
        });
        return f;
    });

    [Fact]
    public void T07_HeldTitleMarkedNonExistent() => Check("VAL-T07", f => f.Char("ch.count", c => c with { StartStates = new[] { Alive("cty.two", "ch.king", null, "dch.d") } }));

    [Fact]
    public void T08_ExistingTitleWithoutHolder() => Check("VAL-T08", f => f.Title("dch.d", t => t with { Exists = new[] { new EraValue<bool>("867", true) } }));

    // ------------------------------------------------------------------ VAL-P

    [Fact]
    public void P02_CountyParentNotADuchy() => Check("VAL-P02", f => f.County("cty.two", c => c with { DejureParent = new[] { new EraValue<string?>("867", "kgd.k") } }));

    [Fact]
    public void P03_CountyWithoutAssignment() => Check("VAL-P03", f =>
    {
        f.Assignments.RemoveAll(a => a.County == "cty.two");
        return f;
    });

    [Fact]
    public void P04_CenterWithoutClaim()
    {
        Check("VAL-P04", f => f.County("cty.one", c => c with { Claims = c.Claims.Where(x => x.Field != "center").ToArray() }));
        AssertFires("VAL-P04", Valid().County("cty.one", c => c with { Center = null }), DiagnosticSeverity.Warning);
    }

    [Fact]
    public void P06_NoPeriodName()
    {
        static CountyRecord ModernOnly(CountyRecord c) => c with { Names = c.Names.Where(n => n.Modern).ToArray(), RuPeriod = new LocalizedText[0] };
        Check("VAL-P06", f => f.County("cty.one", ModernOnly));
        ValidationFixture elsewhere = Valid().County("cty.one", ModernOnly);
        elsewhere.Manifest = elsewhere.Manifest with { Region = "it" };
        AssertFires("VAL-P06", elsewhere, DiagnosticSeverity.Warning);
    }

    [Fact]
    public void P07_PeriodFormMissing() => Check("VAL-P07", f => f.Place("plc.one", p => p with { Names = new[] { new PlaceName { Lang = "en", Text = "Town", Modern = true } } }), DiagnosticSeverity.Warning);

    [Fact]
    public void P08_UnknownCulture() => Check("VAL-P08", f => f.Char("ch.count", c => c with { Culture = "martian" }));

    [Fact]
    public void P09_HolySiteOfUnknownFaith() => Check("VAL-P09", f => f.County("cty.one", c => c with { HolySiteOf = new[] { "unknown_faith" } }));

    [Fact]
    public void P10_HoldingSlots() => Check("VAL-P10", f => f.Assign("cty.two", a => a with { Holdings = new[] { HoldingType.Castle, HoldingType.Town } }));

    // ------------------------------------------------------------------ VAL-S, VAL-W

    [Fact]
    public void S01_SourceWithoutBias()
    {
        Check("VAL-S01", f =>
        {
            f.Sources[1] = f.Sources[1] with { BiasRu = " " };
            return f;
        });
        ValidationFixture dash = Valid();
        dash.Sources[1] = dash.Sources[1] with { BiasRu = "—" };
        AssertFires("VAL-S01", dash, DiagnosticSeverity.Warning);
    }

    [Fact]
    public void S02_TertiarySource() => Check("VAL-S02", f =>
    {
        f.Sources.Add(new SourceRecord { Id = "src.wiki", Classes = new[] { SourceClass.R }, TitleRu = "Wikipedia", BiasRu = "x" });
        return f;
    });

    [Fact]
    public void S03_EmptyLocus() => Check("VAL-S03", f => f.Char("ch.king", c => c with { Claims = c.Claims.Append(Cl("names", locus: "")).ToArray() }));

    [Fact]
    public void W01_DuplicateWikidataQid() => Check("VAL-W01", f => f
        .Char("ch.king", c => c with { WikidataQid = "Q1" })
        .Char("ch.count", c => c with { WikidataQid = "Q1" }));

    // ------------------------------------------------------------------ VAL-M

    [Fact]
    public void M01_DuplicateOrMalformedId()
    {
        Check("VAL-M01", f => f.Char("ch.count", c => c with { Id = "ch.king" }));
        AssertFires("VAL-M01", Valid().Place("plc.two", p => p with { Id = "plc.Two" }));
    }

    [Fact]
    public void M02_UnresolvedReference() => Check("VAL-M02", f => f.Char("ch.king", c => c with { Dynasty = "dyn.none" }));

    [Fact]
    public void M03_AiDraftWithoutAuthor() => Check("VAL-M03", f => f.Char("ch.count", c => c with { Review = new ReviewInfo { State = ReviewState.AiDraft } }));

    [Fact]
    public void M04_CertaintyClassMissing() => Check("VAL-M04", f => f.Title("kgd.k", t => t with
    {
        HolderHistory = t.HolderHistory.Select(h => h with { Reliability = null }).ToArray(),
    }));

    [Fact]
    public void M05_RoleWithoutSource()
    {
        Check("VAL-M05", f => f.Char("ch.count", c => c with { Claims = c.Claims.Where(x => x.Field != "start_states").ToArray() }));
        AssertFires("VAL-M05", Valid().Assign("cty.two", a => a with { Claims = new Claim[0] }));
    }

    [Fact]
    public void M06_HouseOfAnotherDynasty() => Check("VAL-M06", f => f.Char("ch.king", c => c with { Dynasty = "dyn.e" }));

    [Fact]
    public void M07_LiegeCycle() => Check("VAL-M07", f => f.Char("ch.king", c => c with { StartStates = new[] { Alive("cty.one", "ch.count", null, "kgd.k") } }));

    [Fact]
    public void M08_AliveWithoutGameBirth() => Check("VAL-M08", f => f.Char("ch.count", c => c with { Birth = D("XXXX") }));

    [Fact]
    public void M10_HistoryNamesAnotherHolderAtTheStart() => Check("VAL-M10", f => f.Title("kgd.k", t => t with
    {
        HolderHistory = new[]
        {
            new TitleTenure { Holder = "ch.father", From = E("0840"), To = E("0858"), Reliability = Reliability.A },
            new TitleTenure { Holder = "ch.count", From = E("0858"), Reliability = Reliability.B },
        },
    }));

    [Fact]
    public void M10_HistoryEndsBeforeTheStart() => Check("VAL-M10", f => f.Title("kgd.k", t => t with
    {
        HolderHistory = new[] { new TitleTenure { Holder = "ch.king", From = E("0858"), To = E("0862"), Reliability = Reliability.A } },
    }));

    [Fact]
    public void M10_HistoryHolderWithoutStartState() => Check("VAL-M10", f => f.Char("ch.king", c => c with { StartStates = new[] { Alive("cty.one") } }));

    [Fact]
    public void M10_UncertainTenureStartIsAccepted()
    {
        ValidationFixture f = Valid().Title("kgd.k", t => t with
        {
            HolderHistory = new[] { new TitleTenure { Holder = "ch.king", From = E("[0862..0870]"), Reliability = Reliability.B } },
        });
        Assert.Empty(f.Run().WithCode("VAL-M10"));
    }

    [Fact]
    public void M09_SpouseNotReciprocal() => Check("VAL-M09", f => f.Char("ch.father", c => c with { Spouses = new SpouseLink[0] }), DiagnosticSeverity.Warning);

    // ------------------------------------------------------------------ 20 §9.5: autonomy of a vassal

    [Fact]
    public void M05_AutonomyNeedsItsOwnClaim()
    {
        ValidationFixture f = Valid();
        int i = f.Assignments.FindIndex(a => a.County == "cty.two");
        f.Assignments[i] = f.Assignments[i] with { Autonomy = VassalAutonomyKind.Free };
        AssertFires("VAL-M05", f);
        f.Assignments[i] = f.Assignments[i] with { Claims = f.Assignments[i].Claims.Append(Cl("autonomy", "free", Reliability.B)).ToArray() };
        AssertClean("VAL-M05", f);
    }
}
