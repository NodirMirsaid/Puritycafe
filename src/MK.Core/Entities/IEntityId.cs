using System;

namespace MK.Core.Entities
{
    /// <summary>
    /// Typed generational entity handle: slot index + generation (07 §4.2 <c>EntityId&lt;T&gt;</c>).
    /// A handle is valid while the slot's current generation equals <see cref="Generation"/>; after the
    /// row is deleted the generation changes and old handles become detectably stale.
    /// </summary>
    /// <typeparam name="TSelf">The implementing struct (CRTP), so tables can create handles without boxing.</typeparam>
    public interface IEntityId<TSelf> : IEquatable<TSelf>, IComparable<TSelf>
        where TSelf : struct, IEntityId<TSelf>
    {
        /// <summary>Slot index in the owning table (dense, 0-based).</summary>
        int Index { get; }

        /// <summary>Slot generation; 0 means "no entity".</summary>
        ushort Generation { get; }

        /// <summary>True for the default ("none") handle.</summary>
        bool IsNone { get; }

        /// <summary>Index and generation packed into 64 bits (stable, for hashing and saves).</summary>
        ulong Packed { get; }

        /// <summary>
        /// Factory used by generic code: <c>default(TId).Create(index, generation)</c>
        /// (C# 9 has no static interface members).
        /// </summary>
        TSelf Create(int index, ushort generation);
    }
}
