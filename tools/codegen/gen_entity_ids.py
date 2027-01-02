#!/usr/bin/env python3
"""Generates src/MK.Core/Entities/EntityIds.cs: typed generational ID structs (07 §4.2, 08 SIM-04).
All structs share one template so they cannot drift apart. To add an ID type, append it to ENTITIES and run:
    python3 tools/codegen/gen_entity_ids.py > src/MK.Core/Entities/EntityIds.cs
"""
import sys

# (type name without "Id", summary fragment, section of docs/game-spec/07)
ENTITIES = [
    ('Character', 'a character row', '§5.2.1'),
    ('Dynasty', 'a dynasty row', '§5.2.3'),
    ('House', 'a house (cadet branch) row', '§5.2.3'),
    ('Title', 'a title row, any rank barony..empire', '§5.2.4'),
    ('County', 'a county row', '§5.2.5'),
    ('Holding', 'a holding row: castle, town, temple', '§5.2.5'),
    ('Army', 'an army row', '§5.2.9'),
    ('War', 'a war row', '§5.2.9'),
]

HEADER = """// Typed generational IDs. Produced by tools/codegen/gen_entity_ids.py from one template:
// edit the template there and regenerate instead of editing this file by hand.
using System;
using System.Globalization;

namespace MK.Core.Entities
{
"""

TEMPLATE = """    /// <summary>Typed generational handle of @@DESC@@ (07 @@SEC@@). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct @@NAME@@Id : IEntityId<@@NAME@@Id>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly @@NAME@@Id None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public @@NAME@@Id(int index, ushort generation)
        {
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            Index = index;
            Generation = generation;
        }

        /// <inheritdoc/>
        public int Index { get; }

        /// <inheritdoc/>
        public ushort Generation { get; }

        /// <inheritdoc/>
        public bool IsNone => Generation == 0;

        /// <inheritdoc/>
        public ulong Packed => ((ulong)Generation << 32) | (uint)Index;

        /// <summary>Inverse of <see cref="Packed"/>.</summary>
        public static @@NAME@@Id FromPacked(ulong packed) => new @@NAME@@Id((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public @@NAME@@Id Create(int index, ushort generation) => new @@NAME@@Id(index, generation);

        /// <inheritdoc/>
        public bool Equals(@@NAME@@Id other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is @@NAME@@Id other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(@@NAME@@Id other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>@@NAME@@#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "@@NAME@@#none" : "@@NAME@@#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(@@NAME@@Id a, @@NAME@@Id b) => a.Equals(b);
        public static bool operator !=(@@NAME@@Id a, @@NAME@@Id b) => !a.Equals(b);
#pragma warning restore CS1591
    }

"""

FOOTER = """}
"""


def main():
    blocks = [
        TEMPLATE.replace("@@NAME@@", name).replace("@@DESC@@", desc).replace("@@SEC@@", sec)
        for name, desc, sec in ENTITIES
    ]
    # Structs are separated by one blank line; the last one is followed directly by the footer.
    text = HEADER + "".join(blocks).rstrip("\n") + "\n" + FOOTER
    sys.stdout.write(text)


if __name__ == "__main__":
    main()
