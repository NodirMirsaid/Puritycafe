using System.Collections.Generic;

namespace MK.Content.Model
{
    /// <summary>
    /// Committed list of the pack's stable IDs from the previous accepted version (<c>&lt;pack&gt;/.ids-snapshot</c>),
    /// used by VAL-P01. Written by <c>mk-validate --update-id-snapshot</c>.
    /// </summary>
    public sealed record IdSnapshot
    {
        /// <summary>IDs in ordinal order.</summary>
        public IReadOnlyList<string> Ids { get; init; } = new string[0];

        /// <summary>Snapshot file (for diagnostics).</summary>
        public string File { get; init; } = string.Empty;
    }

    /// <summary>
    /// An ID change declared in <c>id_migrations.yaml</c> (12 §4.3.4: after release only IDs are migrated in
    /// saves). <see cref="To"/> = null retires the ID.
    /// </summary>
    public sealed record IdMigration
    {
        /// <summary>Old ID (must no longer exist in the pack).</summary>
        public string From { get; init; } = string.Empty;

        /// <summary>New ID of the same type, or null when the entity is removed.</summary>
        public string? To { get; init; }

        /// <summary>Pack version that made the change.</summary>
        public string? Since { get; init; }

        /// <summary>Reason (Russian; mandatory).</summary>
        public string NoteRu { get; init; } = string.Empty;

        /// <summary>File and line.</summary>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }
}
