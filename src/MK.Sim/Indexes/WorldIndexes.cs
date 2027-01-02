using System;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Indexes
{
    /// <summary>
    /// Derived reverse indexes of the world (07 §4.1, 08 SIM-04 sprint 2): children of a character,
    /// direct vassals of a liege, titles held by a character. They are not part of the world hash: they
    /// are a pure function of the tables and are checked against a rebuild by
    /// <see cref="WorldInvariants"/> (INV-INDEX).
    /// </summary>
    /// <remarks>
    /// Rules (shared by incremental maintenance in <see cref="World"/> and by <see cref="Rebuild"/>):
    /// a live character is listed under its <see cref="CharacterRow.Father"/> and
    /// <see cref="CharacterRow.Mother"/> and under its <see cref="CharacterRow.Liege"/> when those handles
    /// are live; a live title is listed under its live <see cref="TitleRow.Holder"/>. Dangling references are
    /// not indexed (they are reported by INV-DANGLING instead).
    /// </remarks>
    public sealed class WorldIndexes
    {
        /// <summary>Parent character slot → children.</summary>
        public OneToManyIndex<CharacterId> Children { get; } = new OneToManyIndex<CharacterId>();

        /// <summary>Liege character slot → direct vassals (every character whose liege it is, landed or not).</summary>
        public OneToManyIndex<CharacterId> Vassals { get; } = new OneToManyIndex<CharacterId>();

        /// <summary>Holder character slot → held titles.</summary>
        public OneToManyIndex<TitleId> HeldTitles { get; } = new OneToManyIndex<TitleId>();

        /// <summary>Children of <paramref name="parent"/> (empty for a stale handle).</summary>
        public ReadOnlySpan<CharacterId> ChildrenOf(World world, CharacterId parent)
            => world.Characters.Contains(parent) ? Children.Get(parent.Index) : ReadOnlySpan<CharacterId>.Empty;

        /// <summary>Direct vassals of <paramref name="liege"/> (empty for a stale handle).</summary>
        public ReadOnlySpan<CharacterId> VassalsOf(World world, CharacterId liege)
            => world.Characters.Contains(liege) ? Vassals.Get(liege.Index) : ReadOnlySpan<CharacterId>.Empty;

        /// <summary>Titles held by <paramref name="holder"/> (empty for a stale handle).</summary>
        public ReadOnlySpan<TitleId> TitlesOf(World world, CharacterId holder)
            => world.Characters.Contains(holder) ? HeldTitles.Get(holder.Index) : ReadOnlySpan<TitleId>.Empty;

        /// <summary>Recomputes all indexes from the tables.</summary>
        public void Rebuild(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Children.Clear();
            Vassals.Clear();
            HeldTitles.Clear();
            foreach (CharacterId id in world.Characters)
            {
                AddCharacter(world, id);
            }

            foreach (TitleId t in world.Titles)
            {
                AddTitle(world, t);
            }
        }

        /// <summary>Indexes a live character under its father, mother and liege.</summary>
        internal void AddCharacter(World world, CharacterId id)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            if (world.Characters.Contains(c.Father))
            {
                Children.Add(c.Father.Index, id);
            }

            if (world.Characters.Contains(c.Mother) && c.Mother != c.Father)
            {
                Children.Add(c.Mother.Index, id);
            }

            if (world.Characters.Contains(c.Liege))
            {
                Vassals.Add(c.Liege.Index, id);
            }
        }

        /// <summary>Removes a character from the lists of its father, mother and liege.</summary>
        internal void RemoveCharacter(World world, CharacterId id)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            if (world.Characters.Contains(c.Father))
            {
                Children.Remove(c.Father.Index, id);
            }

            if (world.Characters.Contains(c.Mother))
            {
                Children.Remove(c.Mother.Index, id);
            }

            if (world.Characters.Contains(c.Liege))
            {
                Vassals.Remove(c.Liege.Index, id);
            }
        }

        /// <summary>Indexes a live title under its holder.</summary>
        internal void AddTitle(World world, TitleId id)
        {
            CharacterId holder = world.Titles.Get(id).Holder;
            if (world.Characters.Contains(holder))
            {
                HeldTitles.Add(holder.Index, id);
            }
        }

        /// <summary>Removes a title from its holder's list.</summary>
        internal void RemoveTitle(World world, TitleId id)
        {
            CharacterId holder = world.Titles.Get(id).Holder;
            if (world.Characters.Contains(holder))
            {
                HeldTitles.Remove(holder.Index, id);
            }
        }
    }
}
