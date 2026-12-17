using System;
using MK.Core.Entities;

namespace MK.Sim.Indexes
{
    /// <summary>
    /// Reverse index "parent slot → sorted list of child handles" (07 §4.1: vassals of a liege, children of
    /// a parent, titles of a holder). Lists are kept sorted by the child handle (<see cref="IEntityId{TSelf}"/>
    /// total order), so enumeration is deterministic whatever the insertion order. Storage is one growable
    /// array per parent slot; reading a list returns a span and does not allocate.
    /// </summary>
    /// <typeparam name="TChild">Handle type of the children.</typeparam>
    public sealed class OneToManyIndex<TChild>
        where TChild : struct, IEntityId<TChild>
    {
        private TChild[]?[] _items = new TChild[]?[16];
        private int[] _counts = new int[16];
        private int _total;

        /// <summary>Total number of (parent, child) pairs.</summary>
        public int TotalCount => _total;

        /// <summary>Upper bound (exclusive) of parent slots that may have entries.</summary>
        public int ParentCapacity => _counts.Length;

        /// <summary>Children of the parent in slot <paramref name="parentIndex"/>, sorted.</summary>
        public ReadOnlySpan<TChild> Get(int parentIndex)
        {
            if ((uint)parentIndex >= (uint)_counts.Length)
            {
                return ReadOnlySpan<TChild>.Empty;
            }

            TChild[]? arr = _items[parentIndex];
            return arr == null ? ReadOnlySpan<TChild>.Empty : new ReadOnlySpan<TChild>(arr, 0, _counts[parentIndex]);
        }

        /// <summary>Number of children of the parent in slot <paramref name="parentIndex"/>.</summary>
        public int CountOf(int parentIndex) => (uint)parentIndex < (uint)_counts.Length ? _counts[parentIndex] : 0;

        /// <summary>Adds <paramref name="child"/> under <paramref name="parentIndex"/>; false if already present.</summary>
        public bool Add(int parentIndex, TChild child)
        {
            if (parentIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(parentIndex));
            }

            EnsureParent(parentIndex);
            TChild[]? arr = _items[parentIndex];
            int n = _counts[parentIndex];
            int pos = n == 0 ? ~0 : Array.BinarySearch(arr!, 0, n, child, Comparer.Instance);
            if (pos >= 0)
            {
                return false;
            }

            pos = ~pos;
            if (arr == null)
            {
                arr = new TChild[4];
                _items[parentIndex] = arr;
            }
            else if (n == arr.Length)
            {
                Array.Resize(ref arr, n * 2);
                _items[parentIndex] = arr;
            }

            Array.Copy(arr, pos, arr, pos + 1, n - pos);
            arr[pos] = child;
            _counts[parentIndex] = n + 1;
            _total++;
            return true;
        }

        /// <summary>Removes <paramref name="child"/> from <paramref name="parentIndex"/>; false if absent.</summary>
        public bool Remove(int parentIndex, TChild child)
        {
            if ((uint)parentIndex >= (uint)_counts.Length || _counts[parentIndex] == 0)
            {
                return false;
            }

            TChild[] arr = _items[parentIndex]!;
            int n = _counts[parentIndex];
            int pos = Array.BinarySearch(arr, 0, n, child, Comparer.Instance);
            if (pos < 0)
            {
                return false;
            }

            Array.Copy(arr, pos + 1, arr, pos, n - pos - 1);
            arr[n - 1] = default;
            _counts[parentIndex] = n - 1;
            _total--;
            return true;
        }

        /// <summary>Removes all children of <paramref name="parentIndex"/>.</summary>
        public void ClearParent(int parentIndex)
        {
            if ((uint)parentIndex >= (uint)_counts.Length)
            {
                return;
            }

            _total -= _counts[parentIndex];
            _counts[parentIndex] = 0;
            TChild[]? arr = _items[parentIndex];
            if (arr != null)
            {
                Array.Clear(arr, 0, arr.Length);
            }
        }

        /// <summary>Removes everything (capacity is kept).</summary>
        public void Clear()
        {
            for (int i = 0; i < _counts.Length; i++)
            {
                ClearParent(i);
            }
        }

        /// <summary>True when both indexes hold exactly the same pairs.</summary>
        public bool SameAs(OneToManyIndex<TChild> other, out int firstDifferentParent)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            int n = Math.Max(_counts.Length, other._counts.Length);
            for (int p = 0; p < n; p++)
            {
                if (!Get(p).SequenceEqual(other.Get(p)))
                {
                    firstDifferentParent = p;
                    return false;
                }
            }

            firstDifferentParent = -1;
            return true;
        }

        private void EnsureParent(int parentIndex)
        {
            if (parentIndex < _counts.Length)
            {
                return;
            }

            int n = _counts.Length;
            while (n <= parentIndex)
            {
                n *= 2;
            }

            Array.Resize(ref _items, n);
            Array.Resize(ref _counts, n);
        }

        private sealed class Comparer : System.Collections.Generic.IComparer<TChild>
        {
            public static readonly Comparer Instance = new Comparer();

            public int Compare(TChild x, TChild y) => x.CompareTo(y);
        }
    }
}
