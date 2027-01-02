using System;
using System.Collections.Generic;

namespace MK.Core.Entities
{
    /// <summary>Thrown when a stale (deleted or never issued) handle is dereferenced.</summary>
    public sealed class StaleEntityIdException : InvalidOperationException
    {
        /// <summary>Creates the exception.</summary>
        public StaleEntityIdException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Dense table of struct rows addressed by typed generational handles (07 §4.1 <c>Table&lt;T&gt;</c>).
    /// </summary>
    /// <remarks>
    /// <para><b>Layout.</b> Rows live in one array; a parallel array stores each slot's generation and
    /// liveness. Deleted slots go to a LIFO free list and are reused by later <see cref="Create"/> calls
    /// with an incremented generation, so handles to the old row are detected as stale.</para>
    /// <para><b>Generations.</b> Slots start at generation 1. When a slot's generation would exceed
    /// <see cref="ushort.MaxValue"/> the slot is retired (never reused) instead of wrapping, which keeps
    /// stale detection exact.</para>
    /// <para><b>Determinism.</b> Allocation order depends only on the sequence of create/delete calls.
    /// Iteration (<see cref="GetEnumerator"/>) is always in ascending slot index and does not allocate.</para>
    /// </remarks>
    /// <typeparam name="TId">Handle type.</typeparam>
    /// <typeparam name="TRow">Row struct.</typeparam>
    public sealed class EntityTable<TId, TRow>
        where TId : struct, IEntityId<TId>
        where TRow : struct
    {
        private TRow[] _rows;
        private ushort[] _generations;
        private bool[] _alive;
        private int[] _free;
        private int _freeCount;
        private int _slotCount;
        private int _count;
        private int _retired;

        /// <summary>Creates an empty table.</summary>
        public EntityTable(int initialCapacity = 16)
        {
            if (initialCapacity < 1)
            {
                initialCapacity = 1;
            }

            _rows = new TRow[initialCapacity];
            _generations = new ushort[initialCapacity];
            _alive = new bool[initialCapacity];
            _free = new int[initialCapacity];
        }

        /// <summary>Number of live rows.</summary>
        public int Count => _count;

        /// <summary>Number of slots ever used (high-water mark); live slots are in [0, SlotCount).</summary>
        public int SlotCount => _slotCount;

        /// <summary>Number of slots permanently retired because their generation was exhausted.</summary>
        public int RetiredCount => _retired;

        /// <summary>Adds a row and returns its handle.</summary>
        public TId Create(in TRow row)
        {
            int index;
            if (_freeCount > 0)
            {
                index = _free[--_freeCount];
            }
            else
            {
                if (_slotCount == _rows.Length)
                {
                    Grow();
                }

                index = _slotCount++;
                _generations[index] = 0;
            }

            ushort generation = (ushort)(_generations[index] + 1);
            _generations[index] = generation;
            _alive[index] = true;
            _rows[index] = row;
            _count++;
            return default(TId).Create(index, generation);
        }

        /// <summary>Deletes a live row. Throws <see cref="StaleEntityIdException"/> for a stale handle.</summary>
        public void Delete(TId id)
        {
            if (!TryDelete(id))
            {
                throw new StaleEntityIdException("Cannot delete stale or unknown id " + id);
            }
        }

        /// <summary>Deletes a live row; returns false (and changes nothing) for a stale handle.</summary>
        public bool TryDelete(TId id)
        {
            if (!Contains(id))
            {
                return false;
            }

            int index = id.Index;
            _alive[index] = false;
            _rows[index] = default;
            _count--;
            if (_generations[index] == ushort.MaxValue)
            {
                _retired++; // never reuse: the next generation would wrap to 0 / alias old handles
            }
            else
            {
                _free[_freeCount++] = index;
            }

            return true;
        }

        /// <summary>True when <paramref name="id"/> refers to a live row of this table.</summary>
        public bool Contains(TId id)
        {
            int index = id.Index;
            return !id.IsNone
                && (uint)index < (uint)_slotCount
                && _alive[index]
                && _generations[index] == id.Generation;
        }

        /// <summary>Reference to the row; throws <see cref="StaleEntityIdException"/> for a stale handle.</summary>
        public ref TRow Get(TId id)
        {
            if (!Contains(id))
            {
                throw new StaleEntityIdException("Stale or unknown id " + id);
            }

            return ref _rows[id.Index];
        }

        /// <summary>Copies the row out if the handle is live.</summary>
        public bool TryGet(TId id, out TRow row)
        {
            if (Contains(id))
            {
                row = _rows[id.Index];
                return true;
            }

            row = default;
            return false;
        }

        /// <summary>True when slot <paramref name="index"/> currently holds a live row.</summary>
        public bool IsSlotAlive(int index) => (uint)index < (uint)_slotCount && _alive[index];

        /// <summary>Current generation of slot <paramref name="index"/> (live or free); 0 for never-used slots.</summary>
        public ushort GenerationAt(int index)
        {
            if ((uint)index >= (uint)_slotCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _generations[index];
        }

        /// <summary>
        /// Free slots in reuse order from the end (the last element is reused first). Exposed so that
        /// state hashes and saves capture the allocator state, which determines future handles.
        /// </summary>
        public ReadOnlySpan<int> FreeList => new ReadOnlySpan<int>(_free, 0, _freeCount);

        /// <summary>Handle of the live row in slot <paramref name="index"/>.</summary>
        public TId IdAt(int index)
        {
            if (!IsSlotAlive(index))
            {
                throw new StaleEntityIdException("Slot " + index + " is not alive");
            }

            return default(TId).Create(index, _generations[index]);
        }

        /// <summary>Row in slot <paramref name="index"/> without generation check (hot loops after <see cref="IsSlotAlive"/>).</summary>
        public ref TRow RowAt(int index)
        {
            if ((uint)index >= (uint)_slotCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return ref _rows[index];
        }

        /// <summary>Removes all rows. Generations are kept, so old handles stay stale.</summary>
        public void Clear()
        {
            for (int i = 0; i < _slotCount; i++)
            {
                if (_alive[i])
                {
                    TryDelete(IdAt(i));
                }
            }
        }

        /// <summary>Allocation-free enumeration of live handles in ascending slot order.</summary>
        public Enumerator GetEnumerator() => new Enumerator(this);

        /// <summary>
        /// Debug invariant check: counts, free list and generations are mutually consistent.
        /// Returns a list of problems (empty when consistent).
        /// </summary>
        public IReadOnlyList<string> CheckIntegrity()
        {
            var problems = new List<string>();
            int alive = 0;
            var inFree = new bool[_slotCount];
            for (int i = 0; i < _freeCount; i++)
            {
                int index = _free[i];
                if ((uint)index >= (uint)_slotCount)
                {
                    problems.Add("free list entry out of range: " + index);
                    continue;
                }

                if (_alive[index])
                {
                    problems.Add("free list contains live slot " + index);
                }

                if (inFree[index])
                {
                    problems.Add("free list contains slot twice: " + index);
                }

                inFree[index] = true;
            }

            for (int i = 0; i < _slotCount; i++)
            {
                if (_alive[i])
                {
                    alive++;
                    if (_generations[i] == 0)
                    {
                        problems.Add("live slot with generation 0: " + i);
                    }
                }
            }

            if (alive != _count)
            {
                problems.Add("count mismatch: counted " + alive + ", stored " + _count);
            }

            if (_count + _freeCount + _retired != _slotCount)
            {
                problems.Add("slot accounting mismatch");
            }

            return problems;
        }

        private void Grow()
        {
            int newSize = _rows.Length * 2;
            Array.Resize(ref _rows, newSize);
            Array.Resize(ref _generations, newSize);
            Array.Resize(ref _alive, newSize);
            Array.Resize(ref _free, newSize);
        }

        /// <summary>Struct enumerator over live handles.</summary>
        public struct Enumerator
        {
            private readonly EntityTable<TId, TRow> _table;
            private int _index;

            internal Enumerator(EntityTable<TId, TRow> table)
            {
                _table = table;
                _index = -1;
            }

            /// <summary>Current handle.</summary>
            public TId Current => default(TId).Create(_index, _table._generations[_index]);

            /// <summary>Advances to the next live slot.</summary>
            public bool MoveNext()
            {
                while (++_index < _table._slotCount)
                {
                    if (_table._alive[_index])
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
