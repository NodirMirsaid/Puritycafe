using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;

namespace MK.Content.Tests.Validation;

/// <summary>The British Isles 1066 pack (content/bi-1066) against the loader and HistoryValidator.</summary>
public class Bi1066PackTests
{
    private const string Pack = "bi-1066";

    private static readonly Lazy<LoadResult> Loaded = new(() => ContentLoader.Load(TestPaths.ContentRoot, Pack));

    private static ContentPack Content => Loaded.Value.Pack!;

    [Fact]
    public void Pack_LoadsWithoutLoaderErrors()
    {
        Assert.False(Loaded.Value.HasErrors, Loaded.Value.Diagnostics.ToString());
        Assert.NotNull(Loaded.Value.Pack);
        Assert.Equal("bi-1066", Content.Manifest.Id);
        Assert.Equal("1066", Content.Manifest.Era);
    }

    [Fact]
    public void Pack_HasNoBlockingValidatorErrors()
    {
        ValidationReport report = HistoryValidator.Validate(Loaded.Value);
        Assert.True(report.BlockingCount == 0, report.ToText(includeWarnings: false));
    }

    [Fact]
    public void Pack_UsesTheSameCountiesAsBi867()
    {
        LoadResult bi867 = ContentLoader.Load(TestPaths.ContentRoot, "bi-867");
        Assert.Equal(54, Content.Counties.Count);
        Assert.Equal(54, Content.Assignments.Count);
        Assert.Equal(
            bi867.Pack!.Counties.Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal),
            Content.Counties.Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal));
        Assert.Contains(Content.Titles, t => t.Id == "kgd.england");
        Assert.Contains(Content.Titles, t => t.Id == "kgd.isles");
        Assert.Contains(Content.Titles, t => t.Id == "dch.northumbria" && t.Rank == TitleRank.Duchy);
    }

    [Fact]
    public void Roster_IsHistoricalOnly_AndEveryRecordIsAnAiDraftByThisStream()
    {
        Assert.DoesNotContain(Content.Characters, c => c.Category == CharacterCategory.Generated);
        Assert.Contains(Content.Characters, c => c.Id == "ch.harold_ii");
        Assert.Contains(Content.Characters, c => c.Id == "ch.william_nmd");
        Assert.Contains(Content.Characters, c => c.Id == "ch.harald_hardrada");
        foreach (CharacterRecord c in Content.Characters)
        {
            Assert.Equal(ReviewState.AiDraft, c.Review.State);
            Assert.Contains(c.Review.AuthoredBy, new[] { "agent:bi1066", "agent:r1066" });
            Assert.NotEmpty(c.Claims);
        }

        Assert.All(Content.Counties, c => Assert.Equal(ReviewState.AiDraft, c.Review.State));
        Assert.All(Content.Titles, t => Assert.Equal(ReviewState.AiDraft, t.Review.State));
        Assert.All(Content.Assignments, a => Assert.Equal(ReviewState.AiDraft, a.Review.State));
    }

    [Fact]
    public void CoreRoster_HasTheSpecifiedS0Rulers()
    {
        int alive = Content.Characters.Count(c => c.StartStates.Any(s => s.Era == "1066" && s.Alive));
        Assert.True(alive >= 70, "alive characters at the start: " + alive);
        Assert.True(Content.Characters.Count(c => c.Significance?.Tier == SignificanceTier.S0) >= 5);
    }

    [Fact]
    public void StrictRelease_BlocksAiDrafts()
    {
        ValidationReport report = HistoryValidator.LoadAndValidate(TestPaths.ContentRoot, Pack, new LoadOptions { AllowAiDraft = false });
        Assert.True(report.HasBlocking);
    }
}
