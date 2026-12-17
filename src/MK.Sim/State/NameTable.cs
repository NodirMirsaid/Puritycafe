using System;
using System.Collections.Generic;
using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>
    /// Personal names of the world (<see cref="CharacterRow.Name"/> indexes into it, 1-based; 0 means "no
    /// name"). Append-only: an interned name keeps its index forever, so the table is part of the state and
    /// of <see cref="World.ComputeHash"/>. Holds given names only (12 §1.5.1 <c>name_ru</c>): historical
    /// characters get the given name extracted from their record at load, characters born in play get a
    /// name chosen by the naming rules of 12 §1.5.2 from attested names.
    /// </summary>
    public sealed class NameTable
    {
        private readonly List<string> _names = new List<string>();

        // Lookup only (never enumerated): name → 1-based index.
        private readonly Dictionary<string, ushort> _index = new Dictionary<string, ushort>(StringComparer.Ordinal);

        /// <summary>Number of names.</summary>
        public int Count => _names.Count;

        /// <summary>Name with 1-based index <paramref name="index"/>; empty for 0 or an unknown index.</summary>
        public string this[int index] => index >= 1 && index <= _names.Count ? _names[index - 1] : string.Empty;

        /// <summary>Returns the 1-based index of <paramref name="name"/>, adding it when absent.</summary>
        public ushort Intern(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("name is empty", nameof(name));
            }

            if (_index.TryGetValue(name, out ushort i))
            {
                return i;
            }

            if (_names.Count >= ushort.MaxValue)
            {
                throw new InvalidOperationException("Name table is full");
            }

            _names.Add(name);
            i = (ushort)_names.Count;
            _index.Add(name, i);
            return i;
        }

        /// <summary>1-based index of <paramref name="name"/>, 0 when the table does not hold it.</summary>
        public ushort Find(string name) => name != null && _index.TryGetValue(name, out ushort i) ? i : (ushort)0;

        /// <summary>Appends the table (count, then every name in index order) to <paramref name="hash"/>.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(_names.Count);
            for (int i = 0; i < _names.Count; i++)
            {
                hash.Append(_names[i]);
            }
        }
    }
}
