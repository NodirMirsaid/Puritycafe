using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Tests.Validation;

/// <summary>«Вести» of content (events.yaml, 17 §6.2): the bi-867 file and the rules of <see cref="EventReader.Validate"/>.</summary>
public class EventRuleTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentRoot, "bi-867"));

    private static List<string> Errors(Func<EventRecord, EventRecord> edit, string id = "ev.h_eoforwic_867", bool allowDraft = true)
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        pack = pack with { Events = pack.Events.Select(e => e.Id == id ? edit(e) : e).ToList() };
        var bag = new DiagnosticBag();
        EventReader.Validate(pack, load.Sources, bag, new LoadOptions { AllowAiDraft = allowDraft });
        return bag.Items.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message).ToList();
    }

    private static EventTerm Term(string kind, params (string, string)[] args)
        => new() { Kind = kind, Args = args.Select(a => new KeyValuePair<string, string>(a.Item1, a.Item2)).ToArray() };

    [Fact]
    public void Bi867_HasTwelveValidEvents_FourHistorical()
    {
        LoadResult load = Bi867.Value;
        Assert.False(load.HasErrors, load.Diagnostics.ToString());
        IReadOnlyList<EventRecord> ev = load.Pack!.Events;
        Assert.Equal(12, ev.Count);
        Assert.Equal(4, ev.Count(e => e.Kind == EventKind.Historical));
        Assert.All(ev, e => Assert.InRange(EventReader.Words(e.TextRu), 1, EventRecord.MaxWords));
        Assert.All(ev.Where(e => e.Kind == EventKind.Historical), e => Assert.NotEmpty(e.Claims));
        Assert.Empty(Errors(e => e));
    }

    [Fact]
    public void TooLongText_IsAnError()
        => Assert.Contains(Errors(e => e with { TextRu = string.Join(" ", Enumerable.Repeat("слово", 61)) }), m => m.Contains("words", StringComparison.Ordinal));

    [Fact]
    public void OneOption_IsAnError()
        => Assert.Contains(Errors(e => e with { Options = e.Options.Take(1).ToList(), DefaultOption = e.Options[0].Id }), m => m.Contains("2–3 options", StringComparison.Ordinal));

    [Fact]
    public void UnknownEffect_IsAnError()
        => Assert.Contains(Errors(e => e with { Options = e.Options.Select((o, i) => i == 0 ? o with { Effects = new[] { Term("teleport", ("to", "rome")) } } : o).ToList() }), m => m.Contains("not on the white list", StringComparison.Ordinal));

    [Fact]
    public void UnknownCharacter_IsAnError()
        => Assert.Contains(Errors(e => e with { Options = e.Options.Select((o, i) => i == 0 ? o with { Effects = new[] { Term("opinion", ("of", "ch.nobody"), ("amount", "5")) } } : o).ToList() }), m => m.Contains("a character of the pack", StringComparison.Ordinal));

    [Fact]
    public void HistoricalWithoutClaims_IsAnError()
        => Assert.Contains(Errors(e => e with { Claims = new Claim[0] }), m => m.Contains("needs claims", StringComparison.Ordinal));

    [Fact]
    public void MissingDefaultOption_IsAnError()
        => Assert.Contains(Errors(e => e with { DefaultOption = "z" }), m => m.Contains("default_option", StringComparison.Ordinal));

    [Fact]
    public void AiDraft_IsBlockedInAStrictBuild()
        => Assert.Contains(Errors(e => e, allowDraft: false), m => m.Contains("ai_draft", StringComparison.Ordinal));
}
