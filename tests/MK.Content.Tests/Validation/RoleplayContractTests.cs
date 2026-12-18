using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Tests.Validation;

/// <summary>
/// The implementation contract of document 18 §18 (rp/design) as content rules: deed tags, size and the ruler's voice on options,
/// director fields of court «Вести» (VAL-R12), quotas of the court pool and the «Надрыв» ways (VAL-R13), historical vow words
/// (H-8, H-9), the renamed argument of <c>peace</c> and the vocabulary words of H-4.
/// </summary>
public class RoleplayContractTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentRoot, "bi-867"));

    private static ContentPack Pack => Bi867.Value.Pack!;

    private static List<string> EpisodeErrors(Func<EventRecord, EventRecord> edit, Func<EventRecord, bool> which)
    {
        ContentPack pack = Pack with { Episodes = Pack.Episodes.Select(e => which(e) ? edit(e) : e).ToList() };
        var bag = new DiagnosticBag();
        EventReader.Validate(pack, Bi867.Value.Sources, bag, new LoadOptions { AllowAiDraft = true });
        return bag.Items.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message).ToList();
    }

    private static List<string> EpisodeErrors(Func<EventRecord, EventRecord> edit, string id) => EpisodeErrors(edit, e => e.Id == id);

    private static List<string> PersonalityErrors(Func<PersonalityRecord, PersonalityRecord> edit, string id)
    {
        ContentPack pack = Pack with { Personalities = Pack.Personalities.Select(p => p.Id == id ? edit(p) : p).ToList() };
        var bag = new DiagnosticBag();
        PersonalityReader.Validate(pack, Bi867.Value.Sources, bag, new LoadOptions { AllowAiDraft = true });
        return bag.Items.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message).ToList();
    }

    private static EventRecord EditOption(EventRecord e, int index, Func<EventOptionRecord, EventOptionRecord> edit)
        => e with { Options = e.Options.Select((o, i) => i == index ? edit(o) : o).ToList() };

    // ------------------------------------------------------------------ the shipped content meets the contract

    [Fact]
    public void Bi867_Content_HasNoContractErrors()
    {
        Assert.False(Bi867.Value.HasErrors, Bi867.Value.Diagnostics.ToString());
        Assert.Empty(EpisodeErrors(e => e, _ => false));
    }

    [Fact]
    public void EveryCourtVest_HasCategoryShapeSituationAndTags()
    {
        var court = Pack.Episodes.Where(e => e.Kind == EventKind.Court).ToList();
        Assert.Equal(65, court.Count);
        Assert.All(court, e => Assert.NotNull(e.Category));
        Assert.All(court, e => Assert.NotNull(e.Shape));
        Assert.All(court, e => Assert.NotNull(e.Situation));
        Assert.All(court, e => Assert.NotEmpty(e.TraitAffinity));
        Assert.All(Pack.Episodes.SelectMany(e => e.Options), o => Assert.InRange(o.Tags.Count, 1, 3));
    }

    [Fact]
    public void CourtPool_OwnsAWayForEveryNrav_AndAThirdHasHiddenWays()
    {
        var court = Pack.Episodes.Where(e => e.Kind == EventKind.Court).ToList();
        int withOnly = court.Count(e => e.Options.Any(o => o.OnlyTrait != null));
        Assert.True(withOnly * 3 >= court.Count, withOnly + " of " + court.Count);
        var owned = court.SelectMany(e => e.Options).Where(o => o.OnlyTrait != null).Select(o => o.OnlyTrait).ToHashSet();
        Assert.All(Pack.Traits.Where(t => t.Kind == TraitKind.Personality), t => Assert.Contains(t.Id, owned));
        Assert.True(court.Count(e => e.Shape == "ask") * 100 <= court.Count * EventReader.MaxAskSharePct);
    }

    [Fact]
    public void Breaking_OffersTwoOpenWaysAndWaysByNrav_EveryFourYears()
    {
        foreach (string id in new[] { "ev.c_breaking_100", "ev.c_breaking_200", "ev.c_breaking_300" })
        {
            EventRecord e = Pack.Episodes.Single(x => x.Id == id);
            Assert.Equal(2, e.Options.Count(o => o.OnlyTrait == null));
            Assert.Equal(2, e.Options.Count(o => o.OnlyTrait != null));
            Assert.Equal(EventReader.BreakingCooldownYears, e.Trigger.CooldownYears);
            Assert.All(e.Options, o => Assert.Contains(o.Effects, f => f.Kind == "add_trait" && f.Arg("trait")!.StartsWith("tr.cope_", StringComparison.Ordinal)));
        }

        Assert.Contains(RoleplayCodes.Pool, EpisodeErrors(e => e with { Trigger = e.Trigger with { CooldownYears = 2 } }, "ev.c_breaking_200").Select(s => s[..7]));
    }

    [Fact]
    public void UnletteredJudges_NamesNoRealPerson()
    {
        EventRecord e = Pack.Episodes.Single(x => x.Id == "ev.p_unlettered_judges");
        Assert.Empty(e.Actors);
        Assert.DoesNotContain("{a}", e.TextRu, StringComparison.Ordinal);
        Assert.Single(e.Options, o => o.AsHistory);
    }

    [Fact]
    public void HolmeEpisode_ClosesTheDispossessedArc_ForEdward()
    {
        EventRecord e = Pack.Episodes.Single(x => x.Id == "ev.p_holme_902");
        Assert.Equal(EventKind.Historical, e.Kind);
        Assert.Contains(e.Trigger.Conditions, c => c.Kind == "player_is" && c.Arg("character") == "ch.edward_elder");
        Assert.NotEmpty(e.Claims);
    }

    [Theory]
    [InlineData("ev.p_secundarius_867")]
    [InlineData("ev.p_nottingham_peace_868")]
    [InlineData("ev.p_wedding_feast_868")]
    [InlineData("ev.p_ashdown_mass_871")]
    [InlineData("ev.p_swinbeorg_871")]
    [InlineData("ev.p_holy_ring_876")]
    [InlineData("ev.p_chippenham_878")]
    [InlineData("ev.p_athelney_winter_878")]
    [InlineData("ev.p_aller_font_878")]
    [InlineData("ev.p_london_886")]
    [InlineData("ev.p_wimborne_899")]
    [InlineData("ev.p_holme_902")]
    public void P0Episodes_SpeakInTheRulersVoice_OnEveryOption(string id)
    {
        EventRecord e = Pack.Episodes.Single(x => x.Id == id);
        Assert.All(e.Options, o =>
        {
            Assert.False(string.IsNullOrWhiteSpace(o.InnerRu));
            Assert.NotEmpty(o.Tags);
        });
    }

    [Fact]
    public void HistoricalVows_AreWordsOfTheCatalogue()
    {
        Assert.Equal("brothers_accord", Pack.Personalities.Single(p => p.Id == "pers.aethelred_i").HistoricalVow);
        Assert.Equal("wessex_letters", Pack.Personalities.Single(p => p.Id == "pers.alfred").HistoricalVow);
        Assert.Equal("crown_by_right", Pack.Personalities.Single(p => p.Id == "pers.aethelwold_aetheling").HistoricalVow);
        Assert.Null(Pack.Personalities.Single(p => p.Character == "ch.edward_elder").HistoricalVow);
        Assert.Contains(PersonalityErrors(p => p with { HistoricalVow = "historical" }, "pers.alfred"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
        Assert.Contains(PersonalityErrors(p => p with { HistoricalVow = null }, "pers.alfred"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ each rule fires

    [Fact]
    public void UnknownTag_TooManyTags_BadSize_AreErrors()
    {
        Assert.Contains(EpisodeErrors(e => EditOption(e, 0, o => o with { Tags = new[] { "war.flee" } }), "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
        Assert.Contains(EpisodeErrors(e => EditOption(e, 0, o => o with { Tags = new[] { "duty", "ease", "social", "pride" } }), "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
        Assert.Contains(EpisodeErrors(e => EditOption(e, 0, o => o with { Size = "huge" }), "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
    }

    [Fact]
    public void InnerVoice_TooLong_OrOnAnUnmarkedOption_IsAnError()
    {
        string longLine = string.Join(' ', Enumerable.Repeat("слово", EventReader.MaxInnerWords + 1));
        Assert.Contains(EpisodeErrors(e => EditOption(e, 0, o => o with { InnerRu = longLine }), "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
        Assert.Contains(EpisodeErrors(e => EditOption(e, 0, o => o with { InnerRu = "Пью.", Seals = new EventSeal[0], Tags = new string[0] }), "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
    }

    [Fact]
    public void CourtVest_WithoutDirectorFields_IsAnError()
    {
        Assert.Contains(EpisodeErrors(e => e with { Shape = null }, "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
        Assert.Contains(EpisodeErrors(e => e with { Category = "tavern" }, "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
        Assert.Contains(EpisodeErrors(e => e with { Situation = "inner" }, "ev.c_feast_hall"), s => s.StartsWith(RoleplayCodes.Contract, StringComparison.Ordinal));
    }

    [Fact]
    public void Pool_WithoutHiddenWays_IsAnError()
    {
        List<string> errors = EpisodeErrors(e => e with { Options = e.Options.Select(o => o with { OnlyTrait = null }).ToList() }, e => e.Kind == EventKind.Court);
        Assert.Contains(errors, s => s.StartsWith(RoleplayCodes.Pool, StringComparison.Ordinal) && s.Contains("need ≥", StringComparison.Ordinal));
        Assert.Contains(errors, s => s.StartsWith(RoleplayCodes.Pool, StringComparison.Ordinal) && s.Contains("tr.bold", StringComparison.Ordinal));
        Assert.Contains(EpisodeErrors(e => e with { Shape = "ask" }, e => e.Kind == EventKind.Court), s => s.StartsWith(RoleplayCodes.Pool, StringComparison.Ordinal) && s.Contains("'ask'", StringComparison.Ordinal));
    }

    [Fact]
    public void Vocabulary_PeaceArgument_NoLongerCollidesWithKind()
    {
        Assert.Contains(EventVocabulary.Effects["peace"], a => a.Name == "peace_kind");
        Assert.DoesNotContain(EventVocabulary.Effects["peace"], a => a.Name == "kind");
        Assert.DoesNotContain(EventVocabulary.RoleplayEffects.Values.SelectMany(x => x), a => a.Name == "kind");
        Assert.DoesNotContain(EventVocabulary.RoleplayConditions.Values.SelectMany(x => x), a => a.Name == "kind");
    }

    [Fact]
    public void Vocabulary_HasTheWordsOfH4()
    {
        Assert.Contains("peace_of_soul", EventVocabulary.Vows);
        Assert.Contains("brothers_accord", EventVocabulary.Vows);
        Assert.Contains("wessex_letters", EventVocabulary.Vows);
        Assert.Contains(EventVocabulary.RoleplayEffects["secret"].Single(a => a.Name == "secret").Choices, c => c == "enemy_deal");
        foreach (string role in new[] { "nephew", "council", "captive", "hostage", "enemy_leader" })
        {
            Assert.Contains(role, EventVocabulary.Roles);
        }

        Assert.Equal(52, EventVocabulary.MemoryKinds.Count);
        Assert.Equal(24, EventVocabulary.ActTags.Count);
    }
}
