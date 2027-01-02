using System.Collections.Generic;
using MK.Core;

namespace MK.Content.Model
{
    /// <summary>Kind of a record of <c>chapters.yaml</c> (21 «Завязка»).</summary>
    public enum ChapterKind
    {
        /// <summary>A chapter of the campaign: dated, with an opening text, a history note and 4–6 deeds.</summary>
        Chapter,

        /// <summary>The evergreen pool «Дела короля»: repeating deeds that are always open.</summary>
        Evergreen,

        /// <summary>One opening scene before the first day: a true line with a date and sources, no deeds.</summary>
        Prologue,
    }

    /// <summary>Closed vocabularies of <c>chapters.yaml</c>: what the simulation and the page understand.</summary>
    public static class ChapterVocabulary
    {
        /// <summary>Conditions a deed is checked by (<c>MK.Sim.Deeds.DeedCondition</c> reads the same names).</summary>
        public static readonly IReadOnlyList<string> Conditions = new[]
        {
            "council_tasks", "works_started", "buildings", "treaty_alliances", "alliances", "fort_counties", "heir_married", "ruler_married",
            "keep_realm", "army_men", "host_battles_won", "battles_won", "wars_won", "host_peace", "gold", "prestige", "piety",
            "realm_counties", "capital_development", "free_vassal_consents", "building_line", "children", "loyal_vassals", "family_married",
        };

        /// <summary>Kinds of a deed for the player: land, people, war, dynasty, faith.</summary>
        public static readonly IReadOnlyList<string> Areas = new[] { "land", "people", "war", "dynasty", "faith" };

        /// <summary>Sheets of the page a navigation hint may name.</summary>
        public static readonly IReadOnlyList<string> Sheets = new[] { "realm", "court", "armies", "county", "holding", "character", "chronicle", "map" };

        /// <summary>Engravings a chapter or a prologue scene may ask for (<c>docs/design-system</c>, <c>pl-867-*</c>).</summary>
        public static readonly IReadOnlyList<string> Plates = new[]
        {
            "pl-867-01-longships", "pl-867-02-shieldwall", "pl-867-03-breach", "pl-867-04-york", "pl-867-05-witan", "pl-867-06-scriptorium",
            "pl-867-07-feast", "pl-867-08-burial", "pl-867-13-ruler-ill", "pl-867-14-fyrd-home",
        };
    }

    /// <summary>Where the page leads the player for a deed: a sheet, its tab and an optional target id.</summary>
    public sealed record DeedNav
    {
        /// <summary>Sheet (<see cref="ChapterVocabulary.Sheets"/>).</summary>
        public string Sheet { get; init; } = string.Empty;

        /// <summary>Tab of the sheet, if any.</summary>
        public string? Tab { get; init; }

        /// <summary>Target: <c>capital</c>, <c>heir</c>, a county id or null.</summary>
        public string? Target { get; init; }
    }

    /// <summary>
    /// A deed («Дело») of a chapter or of the evergreen pool: what the player does, why and how, the condition the simulation checks
    /// and the reward of the claim. Everything here is a game rule [ИГРА]; no historical statement lives in a deed.
    /// </summary>
    public sealed record DeedRecord
    {
        /// <summary>Stable ID <c>deed.&lt;name&gt;</c> (it is written to command journals).</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Kind for the player (<see cref="ChapterVocabulary.Areas"/>).</summary>
        public string Area { get; init; } = string.Empty;

        /// <summary>The capstone of its chapter.</summary>
        public bool Capstone { get; init; }

        /// <summary>Title.</summary>
        public string TitleRu { get; init; } = string.Empty;

        /// <summary>«Зачем»: one line, why a king would want it.</summary>
        public string WhyRu { get; init; } = string.Empty;

        /// <summary>«Как»: one line naming the screen.</summary>
        public string HowRu { get; init; } = string.Empty;

        /// <summary>Progress line with the placeholders <c>{have}</c> and <c>{need}</c>.</summary>
        public string ProgressRu { get; init; } = string.Empty;

        /// <summary>Condition (<see cref="ChapterVocabulary.Conditions"/>).</summary>
        public string Condition { get; init; } = string.Empty;

        /// <summary>How much is needed (for a relative deed: how much more than at the opening).</summary>
        public int Need { get; init; }

        /// <summary>Parameter of the condition (the building line of <c>building_line</c>, the opinion of <c>loyal_vassals</c>).</summary>
        public int Param { get; init; }

        /// <summary>Counted from the value on the day the deed opened (always so in the evergreen pool).</summary>
        public bool Relative { get; init; }

        /// <summary>Navigation hint.</summary>
        public DeedNav Nav { get; init; } = new DeedNav();

        /// <summary>Reward: prestige.</summary>
        public int Prestige { get; init; }

        /// <summary>Reward: piety.</summary>
        public int Piety { get; init; }

        /// <summary>Reward: gold.</summary>
        public int Gold { get; init; }
    }

    /// <summary>
    /// A record of <c>chapters.yaml</c> (21 «Завязка»): a chapter of the Wessex campaign, the evergreen pool or a prologue scene.
    /// The history note of a chapter and the line of a prologue scene are historical statements: each is a claim with a source and a
    /// reliability mark. The opening text, the teaser and the deeds are game text.
    /// </summary>
    public sealed record ChapterRecord : IHistoricalRecord
    {
        /// <summary>Stable ID <c>chp.&lt;name&gt;</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Kind.</summary>
        public ChapterKind Kind { get; init; }

        /// <summary>Order among the records of its kind (1…).</summary>
        public int Order { get; init; }

        /// <summary>Roman numeral of a chapter.</summary>
        public string? Numeral { get; init; }

        /// <summary>Title.</summary>
        public string TitleRu { get; init; } = string.Empty;

        /// <summary>Years of a chapter as shown («867–870»).</summary>
        public string? YearsRu { get; init; }

        /// <summary>First day of a chapter by the calendar of history.</summary>
        public GameDate? From { get; init; }

        /// <summary>Last day of a chapter: the next one opens on the day after it at the latest.</summary>
        public GameDate? Until { get; init; }

        /// <summary>Opening text of a chapter: what threatens the player now (game text, no statement about the past).</summary>
        public string? IntroRu { get; init; }

        /// <summary>One line shown while the chapter is still ahead.</summary>
        public string? TeaserRu { get; init; }

        /// <summary>Engraving (<see cref="ChapterVocabulary.Plates"/>).</summary>
        public string? Plate { get; init; }

        /// <summary>Date of a prologue scene as shown («1 ноября 866 года»).</summary>
        public string? DateRu { get; init; }

        /// <summary>The line of a prologue scene.</summary>
        public string? TextRu { get; init; }

        /// <summary>Deeds (none in a prologue scene).</summary>
        public IReadOnlyList<DeedRecord> Deeds { get; init; } = new DeedRecord[0];

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }
}
