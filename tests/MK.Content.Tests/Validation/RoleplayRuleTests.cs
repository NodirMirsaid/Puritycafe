using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Tests.Validation;

/// <summary>
/// Role-play content of bi-867 (rp/history): the trait catalogue and personalities (<c>personality.yaml</c>, VAL-R01…R08)
/// and the role-play episodes (<c>episodes/*.yaml</c>: historical personal episodes and court-life «Вести», VAL-R09…R11 and
/// the episode rules of <see cref="EventReader"/>).
/// </summary>
public class RoleplayRuleTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentRoot, "bi-867"));

    private static ContentPack Pack => Bi867.Value.Pack!;

    private static List<string> PersonalityErrors(Func<PersonalityRecord, PersonalityRecord> edit, string id = "pers.alfred")
    {
        ContentPack pack = Pack with { Personalities = Pack.Personalities.Select(p => p.Id == id ? edit(p) : p).ToList() };
        var bag = new DiagnosticBag();
        PersonalityReader.Validate(pack, Bi867.Value.Sources, bag, new LoadOptions { AllowAiDraft = true });
        return bag.Items.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message).ToList();
    }

    private static List<string> EpisodeErrors(Func<EventRecord, EventRecord> edit, string id)
    {
        ContentPack pack = Pack with { Episodes = Pack.Episodes.Select(e => e.Id == id ? edit(e) : e).ToList() };
        var bag = new DiagnosticBag();
        EventReader.Validate(pack, Bi867.Value.Sources, bag, new LoadOptions { AllowAiDraft = true });
        return bag.Items.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message).ToList();
    }

    private static EventTerm Term(string kind, params (string, string)[] args)
        => new() { Kind = kind, Args = args.Select(a => new KeyValuePair<string, string>(a.Item1, a.Item2)).ToArray() };

    private static EventRecord WithEffect(EventRecord e, EventTerm term)
        => e with { Options = e.Options.Select((o, i) => i == 0 ? o with { Effects = new[] { term } } : o).ToList() };

    // ------------------------------------------------------------------ the shipped content

    [Fact]
    public void Bi867_RoleplayContent_LoadsWithoutErrors()
    {
        LoadResult load = Bi867.Value;
        Assert.False(load.HasErrors, load.Diagnostics.ToString());
        Assert.Empty(PersonalityErrors(p => p));
        Assert.Empty(EpisodeErrors(e => e, "ev.p_swinbeorg_871"));
    }

    [Fact]
    public void TraitCatalogue_HasNinePairsOfNravy()
    {
        var personality = Pack.Traits.Where(t => t.Kind == TraitKind.Personality).ToList();
        Assert.Equal(18, personality.Count);
        Assert.All(personality, t => Assert.Equal(3, t.LevelsRu.Count));
        Assert.All(personality, t => Assert.Contains(personality, o => o.Id == t.Pair && o.Pair == t.Id));
        Assert.Equal(8, Pack.Traits.Count(t => t.Kind == TraitKind.Coping));
    }

    [Fact]
    public void Personalities_CoverTheWessexCast_WithThreeSourcedNravy()
    {
        string[] required =
        {
            "ch.aethelred_i", "ch.alfred", "ch.ealhswith", "ch.aethelswith", "ch.burgred", "ch.ceolwulf_ii", "ch.imar", "ch.halfdan",
            "ch.ubba", "ch.bagsecg", "ch.guthrum", "ch.oscetel", "ch.anwend", "ch.heahmund", "ch.ealhstan", "ch.aethelwulf_brk",
            "ch.odda_devon", "ch.aethelnoth_som", "ch.wulfhere_wil", "ch.waerferth", "ch.plegmund", "ch.asser", "ch.grimbald",
            "ch.john_old_saxon", "ch.edward_elder", "ch.aethelflaed", "ch.aethelred_lord", "ch.aethelweard_a", "ch.aethelwold_aetheling",
            "ch.aethelhelm_aetheling", "ch.haesten",
        };
        var people = Pack.Personalities.Select(p => p.Character).ToHashSet();
        Assert.All(required, c => Assert.Contains(c, people));
        Assert.All(Pack.Personalities, p => Assert.Equal(3, p.Traits.Count));
        Assert.All(Pack.Personalities, p => Assert.Contains(PersonalityRecord.InterpretationMarker, p.InterpretationRu, StringComparison.OrdinalIgnoreCase));
        Assert.All(Pack.Personalities.SelectMany(p => p.Traits.Where(t => t.Basis != TraitBasisKind.Role).Select(t => (p, t))),
            x => Assert.Contains(x.p.Claims, c => c.Field == "traits." + x.t.Trait));
    }

    [Fact]
    public void Alfred_IllnessHuntingAndLearning_AreAttestedExtras()
    {
        PersonalityRecord alfred = Pack.Personalities.Single(p => p.Character == "ch.alfred");
        Assert.Contains(alfred.Extra, x => x.Trait == "tr.hidden_ailment");
        Assert.Contains(alfred.Extra, x => x.Trait == "tr.huntsman");
        Assert.Contains(alfred.Extra, x => x.Trait == "tr.bookman");
        Assert.All(alfred.Extra, x => Assert.NotEqual(Reliability.C, alfred.Claims.Single(c => c.Field == "extra." + x.Trait).Reliability));
        Assert.Contains(alfred.Relations, r => r.With == "ch.guthrum" && r.Arc == "godparent");
        Assert.Contains(alfred.Relations, r => r.With == "ch.asser" && r.Arc == "mentor");
    }

    [Fact]
    public void Episodes_AtLeastFortyHistoricalAndSixtyCourt()
    {
        var historical = Pack.Episodes.Where(e => e.Kind == EventKind.Historical).ToList();
        var court = Pack.Episodes.Where(e => e.Kind == EventKind.Court).ToList();
        Assert.True(historical.Count >= 40, "historical episodes: " + historical.Count);
        Assert.True(court.Count >= 60, "court Вести: " + court.Count);
        Assert.All(historical, e => Assert.NotEmpty(e.Claims));
        Assert.All(historical, e => Assert.Contains(e.Trigger.Conditions, c => c.Kind == "player_is"));
        Assert.All(Pack.Episodes, e => Assert.InRange(EventReader.Words(e.TextRu), 1, EventRecord.MaxWordsEpisode));
        Assert.All(Pack.Episodes, e => Assert.InRange(e.Options.Count, 2, 4));
        Assert.All(court, e => Assert.Contains(e.Options, o => o.Seals.Count > 0));
        Assert.All(court, e => Assert.True(e.Trigger.Once || e.Trigger.CooldownYears >= 1, e.Id));
        Assert.All(court, e => Assert.All(e.Actors, a => Assert.Null(a.Character)));
        Assert.True(court.Select(e => e.Chain).Where(c => c != null).Distinct().Count() >= 10, "court chains");
    }

    [Fact]
    public void CakesStory_IsALegend_WithAClassCClaim()
    {
        EventRecord cakes = Pack.Episodes.Single(e => e.Id == "ev.p_burnt_loaves_legend");
        Assert.True(cakes.Legend);
        Assert.Contains("предани", cakes.TextRu, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(cakes.Claims, c => c.Reliability == Reliability.C && c.Field == "text_ru");
        Assert.DoesNotContain(cakes.Options, o => o.AsHistory);
    }

    [Fact]
    public void Ashdown_Episode_ReplacesThePrototypeEvent()
        => Assert.Equal("ev.h_ashdown_871", Pack.Episodes.Single(e => e.Id == "ev.p_ashdown_mass_871").Replaces);

    // ------------------------------------------------------------------ personality rules

    [Fact]
    public void OppositeNravy_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with { Traits = new[] { p.Traits[0], p.Traits[1], new PersonalityTrait { Trait = "tr.idle", Depth = 1, Basis = TraitBasisKind.Role } } }),
            m => m.StartsWith(RoleplayCodes.ThreeTraits, StringComparison.Ordinal) && m.Contains("opposite", StringComparison.Ordinal));

    [Fact]
    public void Passion_WithoutASource_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with { Traits = p.Traits.Select((t, i) => i == 0 ? t with { Depth = 3, Basis = TraitBasisKind.Inference } : t).ToList() }),
            m => m.Contains("Страсть", StringComparison.Ordinal));

    [Fact]
    public void RoleTrait_DeeperThanOne_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with { Traits = p.Traits.Select(t => t.Basis == TraitBasisKind.Role ? t with { Depth = 2 } : t).ToList() }, "pers.ealhswith"),
            m => m.Contains("basis: role", StringComparison.Ordinal));

    [Fact]
    public void MissingInterpretationLine_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with { InterpretationRu = "Нравы — по источникам." }), m => m.StartsWith(RoleplayCodes.Interpretation, StringComparison.Ordinal));

    [Fact]
    public void ExtraTrait_FromALegend_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with
        {
            Claims = p.Claims.Select(c => c.Field == "extra.tr.huntsman" ? c with { Reliability = Reliability.C, IsAssumption = true } : c).ToList(),
        }), m => m.StartsWith(RoleplayCodes.Attested, StringComparison.Ordinal) && m.Contains("class C", StringComparison.Ordinal));

    [Fact]
    public void Thread_WithoutAClaim_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with { Claims = p.Claims.Where(c => c.Field != "relations.ch.guthrum").ToList() }),
            m => m.StartsWith(RoleplayCodes.Sourced, StringComparison.Ordinal) && m.Contains("ch.guthrum", StringComparison.Ordinal));

    [Fact]
    public void Thread_AfterTheOtherPersonsDeath_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with
        {
            Relations = p.Relations.Select(r => r.With == "ch.aethelred_i" ? r with { From = EdtfParser.Parse("0880") } : r).ToList(),
        }), m => m.StartsWith(RoleplayCodes.Threads, StringComparison.Ordinal) && m.Contains("death", StringComparison.Ordinal));

    [Fact]
    public void ReferenceGameTerm_InPlayerText_IsAnError()
        => Assert.Contains(PersonalityErrors(p => p with { TraitBasisRu = p.TraitBasisRu + " Высокий стресс." }), m => m.StartsWith(RoleplayCodes.OwnTerms, StringComparison.Ordinal));

    // ------------------------------------------------------------------ episode rules

    [Fact]
    public void CourtVest_NamingAPerson_IsAnError()
        => Assert.Contains(EpisodeErrors(e => WithEffect(e, Term("opinion", ("of", "ch.alfred"), ("amount", "5"), ("years", "2"))), "ev.c_feast_hall"),
            m => m.StartsWith(RoleplayCodes.CourtNamesNoOne, StringComparison.Ordinal));

    [Fact]
    public void CourtVest_WithAFixedActor_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Actors = new[] { new EventActor { Key = "a", Character = "ch.alfred" } } }, "ev.c_feast_hall"),
            m => m.StartsWith(RoleplayCodes.CourtNamesNoOne, StringComparison.Ordinal) && m.Contains("actor", StringComparison.Ordinal));

    [Fact]
    public void CourtVest_WithAHistoricalChoice_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Options = e.Options.Select((o, i) => i == 0 ? o with { AsHistory = true } : o).ToList() }, "ev.c_feast_hall"),
            m => m.StartsWith(RoleplayCodes.CourtNamesNoOne, StringComparison.Ordinal));

    [Fact]
    public void TwoHistoricalChoices_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Options = e.Options.Select(o => o with { AsHistory = true }).ToList() }, "ev.p_swinbeorg_871"),
            m => m.StartsWith(RoleplayCodes.OneHistory, StringComparison.Ordinal));

    [Fact]
    public void MemoryValence_OutOfScale_IsAnError()
        => Assert.Contains(EpisodeErrors(e => WithEffect(e, Term("memory", ("holder", "ch.alfred"), ("subject", "player"), ("valence", "5"), ("class", "long"), ("reason_ru", "текст"))), "ev.p_swinbeorg_871"),
            m => m.StartsWith(RoleplayCodes.TermRanges, StringComparison.Ordinal));

    [Fact]
    public void HistoricalEpisode_WithoutPlayerIs_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Trigger = e.Trigger with { Conditions = e.Trigger.Conditions.Where(c => c.Kind != "player_is").ToList() } }, "ev.p_swinbeorg_871"),
            m => m.Contains("player_is", StringComparison.Ordinal));

    [Fact]
    public void Legend_WithoutAClassCClaim_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Claims = e.Claims.Select(c => c with { Reliability = Reliability.B, IsAssumption = null }).ToList() }, "ev.p_burnt_loaves_legend"),
            m => m.Contains("class C claim on text_ru", StringComparison.Ordinal));

    [Fact]
    public void ChainStep_WithoutALinkToAnEarlierStep_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Trigger = e.Trigger with { Conditions = e.Trigger.Conditions.Where(c => c.Kind != "chose" && c.Kind != "fired").ToList() } }, "ev.p_aller_font_878"),
            m => m.Contains("earlier step", StringComparison.Ordinal));

    [Fact]
    public void UnknownPlaceholder_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { TextRu = e.TextRu + " {z}" }, "ev.c_feast_hall"), m => m.Contains("placeholder {z}", StringComparison.Ordinal));

    [Fact]
    public void DefaultOption_HiddenByNrav_IsAnError()
        => Assert.Contains(EpisodeErrors(e => e with { Options = e.Options.Select(o => o.Id == e.DefaultOption ? o with { OnlyTrait = "tr.bold" } : o).ToList() }, "ev.c_feast_hall"),
            m => m.Contains("only_trait", StringComparison.Ordinal));

    [Fact]
    public void RoleplayTerm_InEventsYaml_IsAnError()
    {
        ContentPack pack = Pack with { Events = Pack.Events.Select((e, i) => i == 0 ? WithEffect(e, Term("discord", ("amount", "10"))) : e).ToList() };
        var bag = new DiagnosticBag();
        EventReader.Validate(pack, Bi867.Value.Sources, bag, new LoadOptions { AllowAiDraft = true });
        Assert.Contains(bag.Items, d => d.Severity == DiagnosticSeverity.Error && d.Message.Contains("role-play term", StringComparison.Ordinal));
    }
}
