using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Hashing;

namespace MK.Sim.Deeds
{
    /// <summary>State bits of a deed.</summary>
    [Flags]
    public enum DeedFlags : byte
    {
        /// <summary>Open and not done.</summary>
        None = 0,

        /// <summary>The condition was met (it stays so: a deed done is not undone).</summary>
        Done = 1,

        /// <summary>The reward was taken.</summary>
        Claimed = 2,

        /// <summary>The chapter ended before the deed was done; nothing is taken for it.</summary>
        Missed = 4,
    }

    /// <summary>The state of one deed.</summary>
    public struct DeedRow
    {
        /// <summary>Flags.</summary>
        public DeedFlags Flags;

        /// <summary>Day it was done (0 while it is not).</summary>
        public int DoneOn;

        /// <summary>The value on the day the deed opened (relative deeds and «keep the realm»).</summary>
        public int Base;

        /// <summary>How many times a deed of the evergreen pool was claimed.</summary>
        public int Round;

        /// <summary>True when done.</summary>
        public readonly bool IsDone => (Flags & DeedFlags.Done) != 0;

        /// <summary>True when the reward was taken.</summary>
        public readonly bool IsClaimed => (Flags & DeedFlags.Claimed) != 0;

        /// <summary>True when missed.</summary>
        public readonly bool IsMissed => (Flags & DeedFlags.Missed) != 0;
    }

    /// <summary>What happened to the deeds on a day (a by-product for the host, like the war log).</summary>
    public enum DeedNoteKind : byte
    {
        /// <summary>A deed was done; <see cref="DeedNote.Index"/> is the deed.</summary>
        DeedDone = 1,

        /// <summary>A reward was claimed; <see cref="DeedNote.Index"/> is the deed.</summary>
        DeedClaimed = 2,

        /// <summary>A chapter opened; <see cref="DeedNote.Index"/> is the chapter.</summary>
        ChapterOpened = 3,

        /// <summary>A chapter ended; <see cref="DeedNote.Index"/> is the chapter, <see cref="DeedNote.Arg"/> is 1 when every deed was claimed, 0 when its time passed.</summary>
        ChapterEnded = 4,
    }

    /// <summary>One line of the deed log.</summary>
    public readonly struct DeedNote
    {
        /// <summary>Creates a line.</summary>
        public DeedNote(GameDate date, DeedNoteKind kind, int index, int arg)
        {
            Date = date;
            Kind = kind;
            Index = index;
            Arg = arg;
        }

        /// <summary>Day.</summary>
        public GameDate Date { get; }

        /// <summary>Kind.</summary>
        public DeedNoteKind Kind { get; }

        /// <summary>Deed or chapter index.</summary>
        public int Index { get; }

        /// <summary>Extra value.</summary>
        public int Arg { get; }
    }

    /// <summary>
    /// «Главы» and «Дела» of the player's line (21 «Завязка»; hashed, tag 17, only when <see cref="Enabled"/>). The deeds belong to
    /// the realm of the player's line, not to one man: when the ruler dies the heir goes on with the same chapter.
    /// </summary>
    public sealed class DeedState
    {
        private DeedRow[] _rows = new DeedRow[0];

        /// <summary>True once the host switched the deeds on for this game (<see cref="DeedSystem.Enable"/>).</summary>
        public bool Enabled { get; internal set; }

        /// <summary>Index of the open chapter; equal to the number of chapters after the last one.</summary>
        public int Chapter { get; internal set; }

        /// <summary>Day the open chapter opened.</summary>
        public GameDate ChapterOpened { get; internal set; }

        /// <summary>Battle reports of the war log already counted.</summary>
        public int BattleCursor { get; internal set; }

        /// <summary>Events of the war log already counted.</summary>
        public int EventCursor { get; internal set; }

        /// <summary>Battles the realm of the player's line won.</summary>
        public int BattlesWon { get; internal set; }

        /// <summary>Battles won against the Great Army.</summary>
        public int HostBattlesWon { get; internal set; }

        /// <summary>Wars won.</summary>
        public int WarsWon { get; internal set; }

        /// <summary>Wars with the Great Army ended without defeat.</summary>
        public int HostPeaces { get; internal set; }

        /// <summary>Number of deed rows.</summary>
        public int Count => _rows.Length;

        /// <summary>Log of the days (not hashed; a replay of the journal writes the same).</summary>
        public List<DeedNote> Log { get; } = new List<DeedNote>();

        /// <summary>The row of deed <paramref name="index"/>.</summary>
        public ref DeedRow Row(int index) => ref _rows[index];

        internal void Resize(int count)
        {
            if (_rows.Length != count)
            {
                Array.Resize(ref _rows, count);
            }
        }

        /// <summary>Appends the state to the world hash.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(Chapter);
            hash.Append(ChapterOpened);
            hash.Append(BattleCursor);
            hash.Append(EventCursor);
            hash.Append(BattlesWon);
            hash.Append(HostBattlesWon);
            hash.Append(WarsWon);
            hash.Append(HostPeaces);
            hash.Append(_rows.Length);
            for (int i = 0; i < _rows.Length; i++)
            {
                hash.Append((byte)_rows[i].Flags);
                hash.Append(_rows[i].DoneOn);
                hash.Append(_rows[i].Base);
                hash.Append(_rows[i].Round);
            }
        }
    }
}
