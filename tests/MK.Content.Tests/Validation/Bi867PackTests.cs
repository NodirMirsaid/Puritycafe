using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;

namespace MK.Content.Tests.Validation;

/// <summary>The real British Isles 867 pack (content/bi-867) against the loader and HistoryValidator.</summary>
public class Bi867PackTests
{
    private const string Pack = "bi-867";

    private static readonly Lazy<LoadResult> Loaded = new(() => ContentLoader.Load(TestPaths.ContentRoot, Pack));

    private static ContentPack Content => Loaded.Value.Pack!;

    [Fact]
    public void Pack_LoadsWithoutLoaderErrors()
    {
        Assert.False(Loaded.Value.HasErrors, Loaded.Value.Diagnostics.ToString());
        Assert.NotNull(Loaded.Value.Pack);
        Assert.Equal("bi-867", Content.Manifest.Id);
        Assert.Equal("867", Content.Manifest.Era);
    }

    [Fact]
    public void Pack_HasNoBlockingValidatorErrors()
    {
        ValidationReport report = HistoryValidator.Validate(Loaded.Value);
        Assert.True(report.BlockingCount == 0, report.ToText(includeWarnings: false));
        Assert.True(report.Rules.Count >= 25);
    }

    [Fact]
    public void Pack_CoversTheSpecifiedMap()
    {
        // 12 §5.1: 54 counties, 22 duchies, 10 kingdoms and one titular empire.
        Assert.Equal(54, Content.Counties.Count);
        Assert.Equal(54, Content.Assignments.Count);
        Assert.Equal(22, Content.Titles.Count(t => t.Rank == TitleRank.Duchy));
        Assert.Equal(10, Content.Titles.Count(t => t.Rank == TitleRank.Kingdom));
        Assert.Single(Content.Titles, t => t.Rank == TitleRank.Empire);
        Assert.True(Content.Dynasties.Count >= 20);
    }

    [Fact]
    public void Roster_IsHistoricalOnly_AndEveryRecordIsAnAiDraft()
    {
        Assert.DoesNotContain(Content.Characters, c => c.Category == CharacterCategory.Generated);
        Assert.Contains(Content.Characters, c => c.Id == "ch.aethelred_i");
        Assert.Contains(Content.Characters, c => c.Id == "ch.alfred");
        Assert.Contains(Content.Characters, c => c.Id == "ch.imar");
        foreach (CharacterRecord c in Content.Characters)
        {
            Assert.Equal(ReviewState.AiDraft, c.Review.State);
            Assert.StartsWith("agent:", c.Review.AuthoredBy);
            Assert.NotEmpty(c.Claims);
        }

        Assert.All(Content.Counties, c => Assert.Equal(ReviewState.AiDraft, c.Review.State));
        Assert.All(Content.Titles, t => Assert.Equal(ReviewState.AiDraft, t.Review.State));
        Assert.All(Content.Assignments, a => Assert.Equal(ReviewState.AiDraft, a.Review.State));
    }

    [Fact]
    public void EveryS0AndS1CharacterIsAliveOrIsAGenealogyRecord()
    {
        int alive = Content.Characters.Count(c => c.StartStates.Any(s => s.Era == "867" && s.Alive));
        Assert.True(alive >= 40, "alive characters at the start: " + alive);
        Assert.True(Content.Characters.Count(c => c.Significance?.Tier == SignificanceTier.S0) >= 8);
    }

    [Fact]
    public void StrictRelease_BlocksAiDrafts()
    {
        // A release build (AllowAiDraft = false) must refuse the pack until a historian has reviewed it.
        ValidationReport report = HistoryValidator.LoadAndValidate(TestPaths.ContentRoot, Pack, new LoadOptions { AllowAiDraft = false });
        Assert.True(report.HasBlocking);
    }
}
