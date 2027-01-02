using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>A pregnancy (05 §5.6 «Зачатие»): mother, father, conception day and due day.</summary>
    public struct PregnancyRow : IHashableRow
    {
        /// <summary>Mother (live, female).</summary>
        public CharacterId Mother;

        /// <summary>Father (legal and biological in v0).</summary>
        public CharacterId Father;

        /// <summary>Day of conception.</summary>
        public GameDate Conceived;

        /// <summary>Day of birth.</summary>
        public GameDate Due;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Mother.Packed);
            hash.Append(Father.Packed);
            hash.Append(Conceived);
            hash.Append(Due);
        }
    }

    /// <summary>
    /// Side table of current pregnancies, at most one per mother, kept sorted by mother slot index (a total
    /// order: a slot holds one live character at a time). Part of the state and of <see cref="World.ComputeHash"/>.
    /// </summary>
    public sealed class PregnancyTable
    {
        private readonly List<PregnancyRow> _rows = new List<PregnancyRow>();

        /// <summary>Number of pregnancies.</summary>
        public int Count => _rows.Count;

        /// <summary>Pregnancy at position <paramref name="i"/> (ascending mother slot).</summary>
        public PregnancyRow this[int i] => _rows[i];

        /// <summary>True when <paramref name="mother"/> is pregnant.</summary>
        public bool Contains(CharacterId mother) => Find(mother) >= 0;

        /// <summary>Position of the pregnancy of <paramref name="mother"/>, or −1.</summary>
        public int Find(CharacterId mother)
        {
            int lo = 0;
            int hi = _rows.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int c = _rows[mid].Mother.Index.CompareTo(mother.Index);
                if (c == 0)
                {
                    return _rows[mid].Mother == mother ? mid : -1;
                }

                if (c < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return -1;
        }

        /// <summary>Adds a pregnancy; throws when the mother is already pregnant.</summary>
        public void Add(in PregnancyRow row)
        {
            int i = 0;
            while (i < _rows.Count && _rows[i].Mother.Index < row.Mother.Index)
            {
                i++;
            }

            if (i < _rows.Count && _rows[i].Mother.Index == row.Mother.Index)
            {
                throw new InvalidOperationException("Slot of mother " + row.Mother + " already has a pregnancy");
            }

            _rows.Insert(i, row);
        }

        /// <summary>Removes the pregnancy of <paramref name="mother"/>; false when there is none.</summary>
        public bool Remove(CharacterId mother)
        {
            int i = Find(mother);
            if (i < 0)
            {
                return false;
            }

            _rows.RemoveAt(i);
            return true;
        }

        /// <summary>Appends the table (count, then rows by mother slot) to <paramref name="hash"/>.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(_rows.Count);
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].AppendTo(hash);
            }
        }
    }
}
