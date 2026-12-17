using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.Time
{
    /// <summary>
    /// Bucket scheduling of 07 §4.3: an entity is processed once per period on the day given by
    /// <c>hash(slot) mod N</c>. The hash is a mix of the slot index (SplitMix64 finaliser with a per-kind
    /// salt), so the bucket of a slot never changes and a reused slot keeps its bucket.
    /// </summary>
    /// <remarks>
    /// <para><b>Monthly</b> (N = 30): on day <c>d</c> of a month (1-based) bucket <c>d − 1</c> is processed;
    /// day 31 processes nothing; on the last day of a shorter month every remaining bucket (up to 29) is
    /// processed. Every bucket is therefore due exactly once per calendar month.</para>
    /// <para><b>Yearly</b> (N = 365): on day-of-year <c>k</c> (0-based) bucket <c>k</c> is processed; 31 December
    /// of a leap year (k = 365) processes nothing.</para>
    /// <para>The day an entity is processed depends only on its slot and the date, never on how many days a
    /// host simulates per frame (speed independence, SIM-05).</para>
    /// </remarks>
    public static class Buckets
    {
        /// <summary>Monthly bucket count (07 §4.3).</summary>
        public const int MonthlyBuckets = 30;

        /// <summary>Yearly bucket count (07 §4.3).</summary>
        public const int YearlyBuckets = 365;

        /// <summary>Bucket of a slot index for a period of <paramref name="buckets"/> days.</summary>
        public static int Of(int slotIndex, ulong salt, int buckets)
            => (int)(Rng.Mix(unchecked(((ulong)(uint)slotIndex) ^ salt)) % (ulong)buckets);

        /// <summary>Range [first, last] of monthly buckets due on <paramref name="date"/>; false when none.</summary>
        public static bool MonthlyDue(GameDate date, out int first, out int last)
        {
            date.Deconstruct(out int year, out int month, out int day);
            int dim = GameDate.DaysInMonth(year, month);
            if (day > MonthlyBuckets)
            {
                first = last = -1;
                return false;
            }

            first = day - 1;
            last = day == dim ? MonthlyBuckets - 1 : first;
            return true;
        }

        /// <summary>Yearly bucket due on <paramref name="date"/>; false on 31 December of a leap year.</summary>
        public static bool YearlyDue(GameDate date, out int bucket)
        {
            bucket = date.DayOfYear;
            return bucket < YearlyBuckets;
        }
    }

    /// <summary>
    /// Lazily grown "bucket → slot indexes" lists for one table. Slots are appended in increasing order as
    /// the table's slot count grows, so each list is sorted and enumeration is deterministic; only the
    /// slots of the due bucket are visited (no O(all) scan per day). Not part of the state: it is a pure
    /// function of the slot count.
    /// </summary>
    public sealed class BucketSchedule
    {
        private readonly List<int>[] _slots;
        private readonly ulong _salt;
        private int _covered;

        /// <summary>Creates a schedule with <paramref name="buckets"/> buckets and a per-kind salt.</summary>
        public BucketSchedule(int buckets, ulong salt)
        {
            if (buckets <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(buckets));
            }

            _slots = new List<int>[buckets];
            for (int i = 0; i < buckets; i++)
            {
                _slots[i] = new List<int>();
            }

            _salt = salt;
        }

        /// <summary>Number of buckets.</summary>
        public int BucketCount => _slots.Length;

        /// <summary>Bucket of <paramref name="slotIndex"/>.</summary>
        public int BucketOf(int slotIndex) => Buckets.Of(slotIndex, _salt, _slots.Length);

        /// <summary>Slot indexes of <paramref name="bucket"/> (after <see cref="Cover"/>), ascending.</summary>
        public List<int> Slots(int bucket) => _slots[bucket];

        /// <summary>Makes sure slots [0, slotCount) are assigned to buckets.</summary>
        public void Cover(int slotCount)
        {
            for (; _covered < slotCount; _covered++)
            {
                _slots[BucketOf(_covered)].Add(_covered);
            }
        }
    }
}
