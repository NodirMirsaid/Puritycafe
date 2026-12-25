using System;
using System.Collections.Generic;
using MK.Content.Validation;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Progress of one Great work (11 §5.4) in the world. Row <c>i</c> of <see cref="GreatWorkTable"/> belongs to
    /// <see cref="EconomyConstants.GreatWorks"/>[<c>i</c>]. A phase advances only in months it is paid (rule 3); an
    /// abandoned work keeps its progress («замирает»).
    /// </summary>
    public struct GreatWorkRow : IHashableRow
    {
        /// <summary>County of the work; <see cref="CountyId.None"/> when the place is not on the map of the pack.</summary>
        public CountyId County;

        /// <summary>Phases completed.</summary>
        public byte PhasesDone;

        /// <summary>True while the current phase has been founded (laid down) and is being paid.</summary>
        public bool Active;

        /// <summary>Months of the current phase already paid.</summary>
        public ushort MonthsPaid;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(County.Packed);
            hash.Append(PhasesDone);
            hash.Append(Active);
            hash.Append(MonthsPaid);
        }
    }

    /// <summary>
    /// State of all Great works, one row per <see cref="EconomyConstants.GreatWorks"/> entry, in the order of
    /// <c>economy.yaml</c> (a total order). Part of the world hash (tag 11). Filled at day 0 by
    /// <see cref="RealmSetup.SetUpGreatWorks"/>.
    /// </summary>
    public sealed class GreatWorkTable
    {
        private GreatWorkRow[] _rows = Array.Empty<GreatWorkRow>();

        /// <summary>Number of rows.</summary>
        public int Count => _rows.Length;

        /// <summary>Row <paramref name="index"/>.</summary>
        public ref GreatWorkRow this[int index] => ref _rows[index];

        /// <summary>Replaces all rows by <paramref name="count"/> empty rows.</summary>
        public void Reset(int count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            _rows = count == 0 ? Array.Empty<GreatWorkRow>() : new GreatWorkRow[count];
        }

        /// <summary>Appends the table to a state hash: count, then every row.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(_rows.Length);
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i].AppendTo(hash);
            }
        }
    }

    /// <summary>Rules of Great works (11 §5.4, §6.6.6 «Закладка Великой стройки», §12.2) shared by the economy and the AI.</summary>
    public static class GreatWorks
    {
        /// <summary>Price of one phase: <c>cost × price index / phases</c>.</summary>
        public static Fx PhaseCost(GreatWorkDef def, Fx priceIndex)
        {
            if (def is null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            return def.Cost * priceIndex / def.Phases;
        }

        /// <summary>Monthly payment of a phase: the phase price spread evenly over its years.</summary>
        public static Fx MonthlyPayment(GreatWorkDef def, Fx priceIndex) => PhaseCost(def, priceIndex) / def.PhaseMonths;

        /// <summary>True when all phases are done.</summary>
        public static bool IsComplete(GreatWorkDef def, in GreatWorkRow row) => def != null && row.PhasesDone >= def.Phases;

        /// <summary>
        /// True when a character of faith <paramref name="faith"/> (1-based index in <see cref="ReferenceData.Faiths"/>, 0 = none)
        /// may fund <paramref name="def"/> (11 §5.4 rule 2: the faith must match the type; a fortress — any faith).
        /// </summary>
        public static bool FaithAllows(GreatWorkDef def, int faith)
        {
            if (def is null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (def.FaithPrefix.Length == 0)
            {
                return true;
            }

            IReadOnlyList<string> faiths = ReferenceData.Faiths;
            return faith > 0 && faith <= faiths.Count && faiths[faith - 1].StartsWith(def.FaithPrefix, StringComparison.Ordinal);
        }

        /// <summary>
        /// Who funds and owns the work of row <paramref name="row"/> [трактовка 11 §5.4, §12.2 «ранг К+»]: the first ruler
        /// of rank <paramref name="minTier"/> or higher up the liege chain from the county holder (a Great work is the
        /// crown's affair: in a kingdom the king lays it down even when a vassal holds the county); the county holder
        /// when nobody in the chain has that rank; none when off-map or vacant.
        /// </summary>
        public static CharacterId FunderOf(World world, in GreatWorkRow row, TitleTier minTier)
        {
            CharacterId holder = HolderOf(world, row);
            CharacterId c = holder;
            int bound = world.Characters.Count;
            for (int steps = 0; world.Characters.Contains(c) && steps <= bound; steps++)
            {
                if (world.TopTier(c) >= minTier)
                {
                    return c;
                }

                if (VassalContracts.IsFree(world, c))
                {
                    break; // 20 §9.5: the liege does not build in the land of a free vassal
                }

                c = world.Characters.Get(c).Liege;
            }

            return holder;
        }

        /// <summary>Holder of the county title of row <paramref name="row"/>; none when off-map or vacant.</summary>
        public static CharacterId HolderOf(World world, in GreatWorkRow row)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Counties.Contains(row.County))
            {
                return CharacterId.None;
            }

            TitleId t = world.Counties.Get(row.County).Title;
            return world.Titles.Contains(t) ? world.Titles.Get(t).Holder : CharacterId.None;
        }
    }
}
