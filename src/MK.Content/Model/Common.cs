using System.Collections.Generic;
using MK.Core;

namespace MK.Content.Model
{
    /// <summary>Certainty class of a fact (12 §1.9.2): A — reliable, B — probable, C — reconstruction/late tradition.</summary>
    public enum Reliability
    {
        /// <summary>Attested by a contemporary source or scholarly consensus.</summary>
        A,

        /// <summary>Probable; accepted by most modern research.</summary>
        B,

        /// <summary>Late tradition, saga or reconstruction (requires <c>is_assumption</c>).</summary>
        C,
    }

    /// <summary>Review state of a record (12 §4.3.1) plus the MK extension <c>ai_draft</c>.</summary>
    public enum ReviewState
    {
        /// <summary>
        /// Written by an AI agent (08 §4, AI-01..AI-09). Same build rights as <see cref="Draft"/> (dev only),
        /// but explicitly flagged: a human researcher must check every fact against the cited source
        /// before moving the record to <see cref="Researched"/>.
        /// </summary>
        AiDraft,

        /// <summary>Created by a researcher.</summary>
        Draft,

        /// <summary>All mandatory claims filled, validator clean.</summary>
        Researched,

        /// <summary>Checked by a second researcher.</summary>
        CrossChecked,

        /// <summary>Reviewed by the external regional consultant.</summary>
        ConsultantReviewed,

        /// <summary>Signed by the project historian.</summary>
        Signed,

        /// <summary>Frozen for release.</summary>
        Locked,

        /// <summary>A contradiction was found; dev builds only.</summary>
        Disputed,
    }

    /// <summary>Where a record came from (for diagnostics and tooling).</summary>
    public sealed record SourceLocation(string File, int Line)
    {
        /// <inheritdoc/>
        public override string ToString() => File + ":" + Line;
    }

    /// <summary>A reference to a registry source with a locus (12 §4.2.1).</summary>
    public sealed record SourceRef
    {
        /// <summary>Registry ID, e.g. <c>src.asc</c> (must exist in <c>sources.yaml</c>, VAL-C14).</summary>
        public string Src { get; init; } = string.Empty;

        /// <summary>Annal year (s.a.), chapter, section or map number; never empty (VAL-S03).</summary>
        public string Locus { get; init; } = string.Empty;

        /// <summary>Optional original wording (≤ 300 characters).</summary>
        public string? OriginalText { get; init; }
    }

    /// <summary>An alternative value of a disputed claim, kept for the codex (12 §1.4.4).</summary>
    public sealed record ClaimAlternative
    {
        /// <summary>Alternative value (EDTF for dates).</summary>
        public string? Value { get; init; }

        /// <summary>Certainty class of the alternative.</summary>
        public Reliability? Reliability { get; init; }

        /// <summary>Sources supporting the alternative.</summary>
        public IReadOnlyList<SourceRef> Sources { get; init; } = new SourceRef[0];

        /// <summary>Free note.</summary>
        public string? Note { get; init; }
    }

    /// <summary>A sourced statement about one field of a record (12 §4.2.1).</summary>
    public sealed record Claim
    {
        /// <summary>Field of the record the claim supports (top-level key, optionally dotted), or <c>existence</c>.</summary>
        public string Field { get; init; } = string.Empty;

        /// <summary>Claimed value as text (EDTF for dates); optional.</summary>
        public string? Value { get; init; }

        /// <summary>Certainty class.</summary>
        public Reliability Reliability { get; init; }

        /// <summary>At least one source.</summary>
        public IReadOnlyList<SourceRef> Sources { get; init; } = new SourceRef[0];

        /// <summary>Free note (Russian).</summary>
        public string? Note { get; init; }

        /// <summary>Alternative values for the codex.</summary>
        public IReadOnlyList<ClaimAlternative> Alternatives { get; init; } = new ClaimAlternative[0];

        /// <summary>
        /// Explicit assumption flag of the claimed value (R-12, 12 §4.2.1): null when absent. A class C claim
        /// is an assumption by itself, so the flag is only needed for B-class reconstructions; an explicit
        /// <c>false</c> on class C or <c>true</c> on class A contradicts the class (VAL-C15).
        /// </summary>
        public bool? IsAssumption { get; init; }

        /// <summary>Whether the codex shows the value as an assumption: the explicit flag, else class C.</summary>
        public bool EffectiveIsAssumption => IsAssumption ?? Reliability == Reliability.C;
    }

    /// <summary>Review metadata of a record (12 §4.2.2 <c>review</c>).</summary>
    public sealed record ReviewInfo
    {
        /// <summary>Current state.</summary>
        public ReviewState State { get; init; }

        /// <summary>Author marker, e.g. <c>agent:A-DATA</c> or a researcher id.</summary>
        public string? AuthoredBy { get; init; }

        /// <summary>Researcher id.</summary>
        public string? Researcher { get; init; }

        /// <summary>Second researcher id.</summary>
        public string? CrossChecker { get; init; }

        /// <summary>External consultant id.</summary>
        public string? Consultant { get; init; }

        /// <summary>Project historian id.</summary>
        public string? Historian { get; init; }

        /// <summary>Signature date (real-world calendar, informational only).</summary>
        public string? SignedAt { get; init; }

        /// <summary>Review notes.</summary>
        public string? Notes { get; init; }
    }

    /// <summary>Text in a given language (<c>lang</c> is an ISO 639 code: ang, non, sga, la, ru, en...).</summary>
    public sealed record LocalizedText(string Lang, string Text);

    /// <summary>A value that differs per start era (<c>"867"</c>, <c>"1066"</c>).</summary>
    /// <typeparam name="T">Value type.</typeparam>
    public sealed record EraValue<T>(string Era, T Value);

    /// <summary>Geographic point in degrees, stored as fixed point (no floating point in content).</summary>
    public sealed record GeoPoint(Fx Lon, Fx Lat);

    /// <summary>Common shape of every historical record.</summary>
    public interface IHistoricalRecord
    {
        /// <summary>Stable ID, e.g. <c>ch.alfred</c>.</summary>
        string Id { get; }

        /// <summary>Sourced claims.</summary>
        IReadOnlyList<Claim> Claims { get; }

        /// <summary>Review metadata.</summary>
        ReviewInfo Review { get; }

        /// <summary>File and line of the record.</summary>
        SourceLocation Origin { get; }
    }
}
