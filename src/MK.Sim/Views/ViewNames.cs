using System;
using System.Runtime.CompilerServices;
using MK.Core.Entities;
using MK.Sim.Loading;

namespace MK.Sim.Views
{
    /// <summary>
    /// Display names for the views. Titles carry no name in the world state (the content names live in
    /// <see cref="LoadedWorld"/>), so the host attaches its name source to the world once. Read-only, outside
    /// the world hash; without an attachment the views fall back to <see cref="World.Names"/>.
    /// </summary>
    public static class ViewNames
    {
        private sealed class Source
        {
            public Source(Func<TitleId, string> titles, Func<CharacterId, string> characters)
            {
                Titles = titles;
                Characters = characters;
            }

            public Func<TitleId, string> Titles { get; }

            public Func<CharacterId, string> Characters { get; }
        }

        private static readonly ConditionalWeakTable<World, Source> Sources = new ConditionalWeakTable<World, Source>();

        /// <summary>Uses the content names of <paramref name="loaded"/> for its world.</summary>
        public static void Attach(LoadedWorld loaded)
        {
            if (loaded is null)
            {
                throw new ArgumentNullException(nameof(loaded));
            }

            Attach(loaded.World, loaded.Name, loaded.Name);
        }

        /// <summary>Uses <paramref name="titles"/> and <paramref name="characters"/> for the names of <paramref name="world"/>.</summary>
        public static void Attach(World world, Func<TitleId, string> titles, Func<CharacterId, string> characters)
        {
            if (world is null || titles is null || characters is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : titles is null ? nameof(titles) : nameof(characters));
            }

            Sources.Remove(world);
            Sources.Add(world, new Source(titles, characters));
        }

        /// <summary>Name of a title; empty when unknown.</summary>
        public static string Title(World world, TitleId t)
        {
            if (world is null || !world.Titles.Contains(t))
            {
                return string.Empty;
            }

            return Sources.TryGetValue(world, out Source? s) ? s.Titles(t) ?? string.Empty : world.Names[world.Titles.Get(t).Name];
        }

        /// <summary>Name of a character; empty when unknown.</summary>
        public static string Character(World world, CharacterId c)
        {
            if (world is null || !world.Characters.Contains(c))
            {
                return string.Empty;
            }

            return Sources.TryGetValue(world, out Source? s) ? s.Characters(c) ?? string.Empty : world.Names[world.Characters.Get(c).Name];
        }
    }
}
