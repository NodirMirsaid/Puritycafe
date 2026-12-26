// Typed generational IDs. Produced by tools/codegen/gen_entity_ids.py from one template:
// edit the template there and regenerate instead of editing this file by hand.
using System;
using System.Globalization;

namespace MK.Core.Entities
{
    /// <summary>Typed generational handle of a character row (07 §5.2.1). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct CharacterId : IEntityId<CharacterId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly CharacterId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public CharacterId(int index, ushort generation)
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
        public static CharacterId FromPacked(ulong packed) => new CharacterId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public CharacterId Create(int index, ushort generation) => new CharacterId(index, generation);

        /// <inheritdoc/>
        public bool Equals(CharacterId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is CharacterId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(CharacterId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>Character#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "Character#none" : "Character#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(CharacterId a, CharacterId b) => a.Equals(b);
        public static bool operator !=(CharacterId a, CharacterId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of a dynasty row (07 §5.2.3). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct DynastyId : IEntityId<DynastyId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly DynastyId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public DynastyId(int index, ushort generation)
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
        public static DynastyId FromPacked(ulong packed) => new DynastyId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public DynastyId Create(int index, ushort generation) => new DynastyId(index, generation);

        /// <inheritdoc/>
        public bool Equals(DynastyId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is DynastyId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(DynastyId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>Dynasty#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "Dynasty#none" : "Dynasty#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(DynastyId a, DynastyId b) => a.Equals(b);
        public static bool operator !=(DynastyId a, DynastyId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of a house (cadet branch) row (07 §5.2.3). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct HouseId : IEntityId<HouseId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly HouseId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public HouseId(int index, ushort generation)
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
        public static HouseId FromPacked(ulong packed) => new HouseId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public HouseId Create(int index, ushort generation) => new HouseId(index, generation);

        /// <inheritdoc/>
        public bool Equals(HouseId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is HouseId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(HouseId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>House#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "House#none" : "House#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(HouseId a, HouseId b) => a.Equals(b);
        public static bool operator !=(HouseId a, HouseId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of a title row, any rank barony..empire (07 §5.2.4). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct TitleId : IEntityId<TitleId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly TitleId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public TitleId(int index, ushort generation)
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
        public static TitleId FromPacked(ulong packed) => new TitleId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public TitleId Create(int index, ushort generation) => new TitleId(index, generation);

        /// <inheritdoc/>
        public bool Equals(TitleId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is TitleId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(TitleId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>Title#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "Title#none" : "Title#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(TitleId a, TitleId b) => a.Equals(b);
        public static bool operator !=(TitleId a, TitleId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of a county row (07 §5.2.5). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct CountyId : IEntityId<CountyId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly CountyId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public CountyId(int index, ushort generation)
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
        public static CountyId FromPacked(ulong packed) => new CountyId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public CountyId Create(int index, ushort generation) => new CountyId(index, generation);

        /// <inheritdoc/>
        public bool Equals(CountyId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is CountyId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(CountyId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>County#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "County#none" : "County#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(CountyId a, CountyId b) => a.Equals(b);
        public static bool operator !=(CountyId a, CountyId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of a holding row: castle, town, temple (07 §5.2.5). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct HoldingId : IEntityId<HoldingId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly HoldingId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public HoldingId(int index, ushort generation)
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
        public static HoldingId FromPacked(ulong packed) => new HoldingId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public HoldingId Create(int index, ushort generation) => new HoldingId(index, generation);

        /// <inheritdoc/>
        public bool Equals(HoldingId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is HoldingId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(HoldingId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>Holding#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "Holding#none" : "Holding#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(HoldingId a, HoldingId b) => a.Equals(b);
        public static bool operator !=(HoldingId a, HoldingId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of an army row (07 §5.2.9). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct ArmyId : IEntityId<ArmyId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly ArmyId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public ArmyId(int index, ushort generation)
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
        public static ArmyId FromPacked(ulong packed) => new ArmyId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public ArmyId Create(int index, ushort generation) => new ArmyId(index, generation);

        /// <inheritdoc/>
        public bool Equals(ArmyId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is ArmyId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(ArmyId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>Army#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "Army#none" : "Army#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(ArmyId a, ArmyId b) => a.Equals(b);
        public static bool operator !=(ArmyId a, ArmyId b) => !a.Equals(b);
#pragma warning restore CS1591
    }

    /// <summary>Typed generational handle of a war row (07 §5.2.9). <c>default</c> is <see cref="None"/>.</summary>
    [Serializable]
    public readonly struct WarId : IEntityId<WarId>
    {
        /// <summary>The "no entity" value (generation 0 is never issued by a table).</summary>
        public static readonly WarId None = default;

        /// <summary>Creates a handle; normally only <see cref="EntityTable{TId, TRow}"/> does this.</summary>
        public WarId(int index, ushort generation)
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
        public static WarId FromPacked(ulong packed) => new WarId((int)(uint)packed, (ushort)(packed >> 32));

        /// <inheritdoc/>
        public WarId Create(int index, ushort generation) => new WarId(index, generation);

        /// <inheritdoc/>
        public bool Equals(WarId other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is WarId other && Equals(other);

        /// <summary>Deterministic hash code.</summary>
        public override int GetHashCode() => unchecked((Index * 397) ^ Generation);

        /// <summary>Total order: by index, then by generation.</summary>
        public int CompareTo(WarId other)
        {
            int c = Index.CompareTo(other.Index);
            return c != 0 ? c : Generation.CompareTo(other.Generation);
        }

        /// <summary>Debug representation, e.g. <c>War#12g3</c>.</summary>
        public override string ToString()
            => IsNone ? "War#none" : "War#" + Index.ToString(CultureInfo.InvariantCulture) + "g" + Generation.ToString(CultureInfo.InvariantCulture);

#pragma warning disable CS1591
        public static bool operator ==(WarId a, WarId b) => a.Equals(b);
        public static bool operator !=(WarId a, WarId b) => !a.Equals(b);
#pragma warning restore CS1591
    }
}
