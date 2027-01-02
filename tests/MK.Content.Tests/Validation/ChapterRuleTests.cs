using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Tests.Validation;

/// <summary>
/// «Главы» and «Дела» of content (chapters.yaml, 21 «Завязка»): the bi-867 file and the rules of <see cref="ChapterReader.Validate"/>.
/// </summary>
public class ChapterRuleTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentRoot, "bi-867"));

    private const string First = "chp.storm_from_north";

    private static List<string> Errors(Func<ChapterRecord, ChapterRecord> edit, string id = First, bool allowDraft = true)
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        pack = pack with { Chapters = pack.Chapters.Select(c => c.Id == id ? edit(c) : c).ToList() };
        var bag = new DiagnosticBag();
        ChapterReader.Validate(pack, load.Sources, bag, new LoadOptions { AllowAiDraft = allowDraft });
        return bag.Items.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message).ToList();
    }

    private static ChapterRecord EditDeed(ChapterRecord c, int index, Func<DeedRecord, DeedRecord> edit)
        => c with { Deeds = c.Deeds.Select((d, i) => i == index ? edit(d) : d).ToList() };

    [Fact]
    public void Bi867_HasFiveChapters_ThePool_AndThePrologue()
    {
        LoadResult load = Bi867.Value;
        Assert.False(load.HasErrors, load.Diagnostics.ToString());
        IReadOnlyList<ChapterRecord> all = load.Pack!.Chapters;
        List<ChapterRecord> chapters = all.Where(c => c.Kind == ChapterKind.Chapter).OrderBy(c => c.Order).ToList();
        Assert.Equal(5, chapters.Count);
        Assert.Single(all, c => c.Kind == ChapterKind.Evergreen);
        Assert.InRange(all.Count(c => c.Kind == ChapterKind.Prologue), 4, 5);
        Assert.Empty(Errors(c => c));
        Assert.Equal(MK.Core.GameDate.FromYmd(867, 1, 1), chapters[0].From);
        Assert.All(chapters, c =>
        {
            Assert.InRange(c.Deeds.Count, 4, 6);
            Assert.Single(c.Deeds, d => d.Capstone);
            Assert.NotEmpty(c.Claims);
            Assert.True(c.Deeds.Select(d => d.Area).Distinct().Count() >= 3, c.Id + " mixes fewer than three kinds of deeds");
        });
        for (int i = 1; i < chapters.Count; i++)
        {
            Assert.Equal(chapters[i - 1].Until!.Value.AddDays(1), chapters[i].From!.Value);
        }

        // new content is a draft until a historian has read it
        Assert.All(all, c => Assert.Equal(ReviewState.AiDraft, c.Review.State));
    }

    [Fact]
    public void Bi867_EveryHistoricalStatement_HasASourceAndAMark()
    {
        LoadResult load = Bi867.Value;
        foreach (ChapterRecord c in load.Pack!.Chapters)
        {
            foreach (Claim claim in c.Claims)
            {
                Assert.False(string.IsNullOrWhiteSpace(claim.Value), c.Id);
                Assert.NotEmpty(claim.Sources);
                Assert.All(claim.Sources, s => Assert.True(load.Sources.Contains(s.Src), c.Id + " cites " + s.Src));
                Assert.Contains(claim.Reliability.ToString(), new[] { "A", "B", "C" });
            }
        }

        // a legend is named a legend and is marked C
        Claim legend = Assert.Single(load.Pack.Chapters.SelectMany(c => c.Claims), x => x.Value!.Contains("хлеб", StringComparison.Ordinal));
        Assert.Equal("C", legend.Reliability.ToString());
        Assert.Contains("легенда", legend.Value!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Bi867_Prologue_TellsNothingAfterTheStartAsPast()
    {
        // The scenes before the first day speak of 865–866 and of the present; the one scene that looks ahead says so in its date line.
        List<ChapterRecord> scenes = Bi867.Value.Pack!.Chapters.Where(c => c.Kind == ChapterKind.Prologue).OrderBy(c => c.Order).ToList();
        foreach (ChapterRecord s in scenes)
        {
            Assert.False(string.IsNullOrEmpty(s.DateRu));
            Assert.Contains(s.Plate, ChapterVocabulary.Plates);
            bool ahead = s.DateRu!.Contains("настоящей истории", StringComparison.Ordinal);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s.TextRu + " " + s.DateRu, "\\b8[0-9][0-9]\\b"))
            {
                Assert.True(int.Parse(m.Value) <= 866, s.Id + " names the year " + m.Value);
            }

            if (ahead)
            {
                Assert.DoesNotContain("пали", s.TextRu!, StringComparison.Ordinal); // future tense only: «не устоят», «устоит»
                Assert.Contains("В игре", s.TextRu!, StringComparison.Ordinal);
            }
        }

        Assert.Single(scenes, s => s.DateRu!.Contains("настоящей истории", StringComparison.Ordinal));
    }

    [Fact]
    public void Bi867_GameTexts_OfChapters_NameNoYearAfterTheStart()
    {
        // intro, teaser and the texts of deeds are shown in a game that may have gone another way: no dated statements there
        foreach (ChapterRecord c in Bi867.Value.Pack!.Chapters.Where(c => c.Kind != ChapterKind.Prologue))
        {
            string text = c.IntroRu + " " + c.TeaserRu + " " + string.Join(" ", c.Deeds.Select(d => d.TitleRu + " " + d.WhyRu + " " + d.HowRu + " " + d.ProgressRu));
            Assert.DoesNotMatch("\\b8[0-9][0-9]\\b", text);
        }
    }

    [Fact]
    public void ChapterWithoutHistory_IsAnError()
        => Assert.Contains(Errors(c => c with { Claims = Array.Empty<Claim>() }), m => m.Contains("history note", StringComparison.Ordinal));

    [Fact]
    public void ClaimWithUnknownSource_IsAnError()
        => Assert.Contains(Errors(c => c with { Claims = c.Claims.Select(x => x with { Sources = new[] { new SourceRef { Src = "src.nothing" } } }).ToList() }), m => m.Contains("unknown source", StringComparison.Ordinal));

    [Fact]
    public void ClaimWithoutStatement_IsAnError()
        => Assert.Contains(Errors(c => c with { Claims = c.Claims.Select(x => x with { Value = null }).ToList() }), m => m.Contains("needs a value", StringComparison.Ordinal));

    [Fact]
    public void TwoCapstones_OrNone_IsAnError()
    {
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Capstone = true })), m => m.Contains("exactly one capstone", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { Deeds = c.Deeds.Select(d => d with { Capstone = false }).ToList() }), m => m.Contains("exactly one capstone", StringComparison.Ordinal));
    }

    [Fact]
    public void TooFewOrTooManyDeeds_IsAnError()
    {
        Assert.Contains(Errors(c => c with { Deeds = c.Deeds.Take(3).ToList() }), m => m.Contains("4–6 deeds", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { Deeds = c.Deeds.Concat(new[] { c.Deeds[0] with { Id = "deed.extra" } }).ToList() }), m => m.Contains("4–6 deeds", StringComparison.Ordinal));
    }

    [Fact]
    public void BadDeed_IsAnError()
    {
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Condition = "win_the_game" })), m => m.Contains("unknown condition", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Area = "magic" })), m => m.Contains("unknown area", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Nav = new DeedNav { Sheet = "nowhere" } })), m => m.Contains("unknown sheet", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Nav = new DeedNav { Sheet = "county", Target = "cty.atlantis" } })), m => m.Contains("nav.target", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Need = 0 })), m => m.Contains("need must be 1 or more", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Prestige = 0, Piety = 0, Gold = 0 })), m => m.Contains("reward", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Prestige = -5 })), m => m.Contains("reward", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { ProgressRu = "сколько-то" })), m => m.Contains("{have}", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 1, d => d with { Id = c.Deeds[0].Id })), m => m.Contains("duplicate deed id", StringComparison.Ordinal));
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Id = "council" })), m => m.Contains("malformed deed id", StringComparison.Ordinal));
    }

    [Fact]
    public void OverlappingChapters_AndBadDates_AreErrors()
    {
        Assert.Contains(Errors(c => c with { Until = MK.Core.GameDate.FromYmd(869, 6, 1) }), m => m.Contains("without overlap", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { Until = MK.Core.GameDate.FromYmd(866, 1, 1) }), m => m.Contains("'until' is before 'from'", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { IntroRu = null }), m => m.Contains("a chapter needs", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { Plate = "pl-unknown" }), m => m.Contains("unknown plate", StringComparison.Ordinal));
    }

    [Fact]
    public void PoolDeed_MustBeRelative_AndPrologueNeedsItsLineAndSource()
    {
        Assert.Contains(Errors(c => EditDeed(c, 0, d => d with { Relative = false }), "chp.kings_deeds"), m => m.Contains("must be relative", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { TextRu = null }, "chp.prologue_york"), m => m.Contains("a prologue scene needs", StringComparison.Ordinal));
        Assert.Contains(Errors(c => c with { Claims = Array.Empty<Claim>() }, "chp.prologue_york"), m => m.Contains("needs a claim", StringComparison.Ordinal));
    }

    [Fact]
    public void AiDraft_IsRefused_WhenDraftsAreNotAllowed()
        => Assert.Contains(Errors(c => c, allowDraft: false), m => m.Contains("unreviewed AI draft", StringComparison.Ordinal));

    [Fact]
    public void ChaptersFile_IsReadFromYaml_WithItsOwnKeys()
    {
        using var temp = new TempContent();
        temp.Write("pack/chapters.yaml", """
            - id: chp.scene
              kind: prologue
              order: 1
              title_ru: "Сцена"
              date_ru: "865 год"
              text_ru: "Войско пришло."
              plate: pl-867-01-longships
              claims:
                - field: text_ru
                  value: "Войско пришло"
                  reliability: A
                  sources:
                    - { src: src.asc, locus: "s.a. 866" }
              review: { state: ai_draft }
            - id: chp.pool
              kind: evergreen
              order: 1
              title_ru: "Дела"
              deeds:
                - id: deed.save
                  area: land
                  relative: true
                  title_ru: "Запас"
                  why_ru: "Зачем"
                  how_ru: "Как"
                  progress_ru: "{have} из {need}"
                  condition: gold
                  need: 10
                  nav: { sheet: realm, tab: treasury }
                  reward: { prestige: 5, gold: 1 }
                  surprise: 1
              review: { state: ai_draft }
            """);
        LoadResult load = temp.Load();
        Assert.NotNull(load.Pack);
        Assert.Equal(2, load.Pack!.Chapters.Count);
        DeedRecord deed = Assert.Single(load.Pack.Chapters[1].Deeds);
        Assert.Equal("gold", deed.Condition);
        Assert.Equal(10, deed.Need);
        Assert.True(deed.Relative);
        Assert.Equal("treasury", deed.Nav.Tab);
        Assert.Equal(5, deed.Prestige);
        Assert.Equal(1, deed.Gold);
        Assert.Equal("Войско пришло.", load.Pack.Chapters[0].TextRu);

        // an unknown key of a deed is reported, not swallowed
        Assert.Contains(load.Diagnostics.Items, d => d.Message.Contains("surprise", StringComparison.Ordinal));
    }
}
