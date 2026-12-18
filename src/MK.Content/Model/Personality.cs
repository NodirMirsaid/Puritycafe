using System.Collections.Generic;
using MK.Content.Dates;

namespace MK.Content.Model
{
    /// <summary>Kind of a trait of the catalogue (05 §5, 09 A.1.1).</summary>
    public enum TraitKind
    {
        /// <summary>Нрав: one of the paired personality traits (3 per adult), with a depth 1–3 (09 A.1.2).</summary>
        Personality,

        /// <summary>Образование: one per character, levels 1–4 (05 §7.1).</summary>
        Education,

        /// <summary>Увлечение (05 §5.5): hunting, books, pilgrimage.</summary>
        Pastime,

        /// <summary>Болезнь или хворь (05 §5.5), only when attested.</summary>
        Health,

        /// <summary>Стать (05 §5.4), only when attested.</summary>
        Physical,

        /// <summary>Слава (05 §5.5): deeds such as building.</summary>
        Fame,

        /// <summary>Приобретённая черта поступка (например, клятвопреступник).</summary>
        Acquired,

        /// <summary>Черта-отдушина Надрыва (09 A.2.2).</summary>
        Coping,
    }

    /// <summary>
    /// One trait of the catalogue (<c>personality.yaml</c>, ids <c>tr.*</c>): Russian name, the opposite of a personality pair,
    /// the three depth labels (09 A.1.2) or the four education levels (05 §7.1), a short description and the column that maps
    /// it to the reference game for designers only (never shown to the player). Game design [ИГРА], no claims needed.
    /// </summary>
    public sealed record TraitRecord
    {
        /// <summary>Stable ID <c>tr.&lt;name&gt;</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Kind.</summary>
        public TraitKind Kind { get; init; }

        /// <summary>Name (Russian, player-facing).</summary>
        public string NameRu { get; init; } = string.Empty;

        /// <summary>Opposite trait of the pair (personality only).</summary>
        public string? Pair { get; init; }

        /// <summary>Labels of depth 1..3 (personality) or of level 1..4 (education).</summary>
        public IReadOnlyList<string> LevelsRu { get; init; } = new string[0];

        /// <summary>One-line description (Russian, player-facing).</summary>
        public string DescRu { get; init; } = string.Empty;

        /// <summary>Stage label of the design documents (MVP, VS, 1.0).</summary>
        public string? Stage { get; init; }

        /// <summary>Designer mapping to the reference game (internal, never player-facing).</summary>
        public string? RefMapping { get; init; }

        /// <summary>Review metadata.</summary>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <summary>Origin in the file.</summary>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }

    /// <summary>How a trait of a historical person is grounded (09 A.1.1).</summary>
    public enum TraitBasisKind
    {
        /// <summary>A source describes the trait directly (Asser on Alfred's diligence).</summary>
        Source,

        /// <summary>Inferred from recorded deeds (fought nine battles → Храбрый).</summary>
        Inference,

        /// <summary>No personal evidence: chosen by the editor by role and culture [ИГРА]; depth 1 only.</summary>
        Role,
    }

    /// <summary>One personality trait of a person: trait, depth 1–3, basis kind and a short note.</summary>
    public sealed record PersonalityTrait
    {
        /// <summary>Trait ID (<c>tr.*</c>, kind personality).</summary>
        public string Trait { get; init; } = string.Empty;

        /// <summary>Depth 1..3 (Склонность → Нрав → Страсть).</summary>
        public int Depth { get; init; } = 1;

        /// <summary>Basis kind.</summary>
        public TraitBasisKind Basis { get; init; }

        /// <summary>Note (Russian).</summary>
        public string? NoteRu { get; init; }
    }

    /// <summary>An attested non-personality trait (education, pastime, health, physical, fame, acquired) with its dates.</summary>
    public sealed record ExtraTrait
    {
        /// <summary>Trait ID.</summary>
        public string Trait { get; init; } = string.Empty;

        /// <summary>Education level 1..4 (education only).</summary>
        public int? Level { get; init; }

        /// <summary>From (EDTF; none: from birth or the start).</summary>
        public EdtfDate? From { get; init; }

        /// <summary>Until (EDTF; none: for life).</summary>
        public EdtfDate? Until { get; init; }

        /// <summary>Note (Russian).</summary>
        public string? NoteRu { get; init; }
    }

    /// <summary>Arc template of a «Нить» (09 A.5.1) plus the historical arcs needed for 867–925.</summary>
    public static class ThreadArcs
    {
        /// <summary>All arc words: brothers, marriage, mentor, sworn, patron, revenge, church (09 A.5.1); kin, allies, godparent,
        /// dispossessed, liegeman, rivals (this stream).</summary>
        public static readonly IReadOnlyList<string> All = new[]
        {
            "brothers", "marriage", "mentor", "sworn", "patron", "revenge", "church", "kin", "allies", "godparent", "dispossessed", "liegeman", "rivals",
        };
    }

    /// <summary>A starting «Нить» between the person and another real person, attested in sources.</summary>
    public sealed record PersonalityRelation
    {
        /// <summary>The other person (<c>ch.*</c>).</summary>
        public string With { get; init; } = string.Empty;

        /// <summary>Arc (<see cref="ThreadArcs"/>).</summary>
        public string Arc { get; init; } = string.Empty;

        /// <summary>Tension −100..100 at the start of the thread.</summary>
        public int Tension { get; init; }

        /// <summary>When the thread begins (EDTF); none: at the start of the pack.</summary>
        public EdtfDate? From { get; init; }

        /// <summary>Why (Russian, one line).</summary>
        public string BasisRu { get; init; } = string.Empty;
    }

    /// <summary>
    /// Personality of one historical person (<c>personality.yaml</c>, ids <c>pers.*</c>): three personality traits with depth,
    /// attested extra traits, the basis text, the explicit interpretation line (09 A.1.1 rule), an optional historical «Зарок»
    /// (09 A.4) and the starting «Нити» (09 A.5) — each sourced by claims.
    /// </summary>
    public sealed record PersonalityRecord : IHistoricalRecord
    {
        /// <summary>The required interpretation marker (09 A.1.1).</summary>
        public const string InterpretationMarker = "интерпретация составителей";

        /// <summary>Stable ID <c>pers.&lt;name&gt;</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>The person (<c>ch.*</c>, from characters or births_arrivals).</summary>
        public string Character { get; init; } = string.Empty;

        /// <summary>Three personality traits.</summary>
        public IReadOnlyList<PersonalityTrait> Traits { get; init; } = new PersonalityTrait[0];

        /// <summary>Attested extra traits.</summary>
        public IReadOnlyList<ExtraTrait> Extra { get; init; } = new ExtraTrait[0];

        /// <summary>Basis of the choice (Russian), shown in the codex.</summary>
        public string TraitBasisRu { get; init; } = string.Empty;

        /// <summary>Interpretation line (must contain <see cref="InterpretationMarker"/>).</summary>
        public string InterpretationRu { get; init; } = string.Empty;

        /// <summary>Historical «Зарок» (09 A.4), optional.</summary>
        public string? HistoricalVowRu { get; init; }

        /// <summary>The vow word of the historical «Зарок» (18 §4.4: <c>brothers_accord</c>, <c>wessex_letters</c>, …), set with <see cref="HistoricalVowRu"/>.</summary>
        public string? HistoricalVow { get; init; }

        /// <summary>Starting threads.</summary>
        public IReadOnlyList<PersonalityRelation> Relations { get; init; } = new PersonalityRelation[0];

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }
}
