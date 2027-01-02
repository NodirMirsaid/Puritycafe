using System;
using MK.Core.Entities;
using MK.Content.Validation;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Read-only questions about sides, realms and counties in war (05 §14, §15.5). A vassal's land is on the side of
    /// the nearest war participant up its liege chain; armies belong to direct participants only.
    /// </summary>
    public static class WarQueries
    {
        /// <summary>True when <paramref name="id"/> is a live, living character.</summary>
        public static bool IsLiving(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return world.Characters.Contains(id) && world.Characters.Get(id).IsAlive;
        }

        /// <summary>Holder of a county's county title (none when vacant).</summary>
        public static CharacterId CountyHolder(World world, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            TitleId t = world.Counties.Get(county).Title;
            return world.Titles.Contains(t) ? world.Titles.Get(t).Holder : CharacterId.None;
        }

        /// <summary>Top of the liege chain of <paramref name="id"/> (itself when independent).</summary>
        public static CharacterId TopLiege(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId cur = id;
            for (int steps = 0; steps <= world.Characters.Count && world.Characters.Contains(cur); steps++)
            {
                CharacterId up = world.Characters.Get(cur).Liege;
                if (up.IsNone || !world.Characters.Contains(up))
                {
                    return cur;
                }

                cur = up;
            }

            return cur;
        }

        /// <summary>True when <paramref name="ruler"/> is <paramref name="id"/> or above it in the liege chain.</summary>
        public static bool InRealmOf(World world, CharacterId id, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId cur = id;
            for (int steps = 0; steps <= world.Characters.Count && !cur.IsNone && world.Characters.Contains(cur); steps++)
            {
                if (cur == ruler)
                {
                    return true;
                }

                cur = world.Characters.Get(cur).Liege;
            }

            return false;
        }

        /// <summary>
        /// Side of <paramref name="id"/> in <paramref name="war"/>: its own participation, else the participation of the
        /// nearest liege above it; <see cref="WarSide.None"/> when outside both realms.
        /// </summary>
        public static WarSide SideOf(World world, WarId war, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId cur = id;
            for (int steps = 0; steps <= world.Characters.Count && !cur.IsNone && world.Characters.Contains(cur); steps++)
            {
                WarSide s = world.Wars.DirectSide(war, cur);
                if (s != WarSide.None)
                {
                    return s;
                }

                cur = world.Characters.Get(cur).Liege;
            }

            return WarSide.None;
        }

        /// <summary>The other side.</summary>
        public static WarSide Opposite(WarSide side) => side == WarSide.Attacker ? WarSide.Defender : side == WarSide.Defender ? WarSide.Attacker : WarSide.None;

        /// <summary>Side owning a county de facto in <paramref name="war"/> (its holder's side), ignoring occupation.</summary>
        public static WarSide OwnerSide(World world, WarId war, CountyId county) => SideOf(world, war, CountyHolder(world, county));

        /// <summary>Side controlling a county in <paramref name="war"/>: the occupier's side when occupied in this war, else the owner side.</summary>
        public static WarSide ControllerSide(World world, WarId war, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CountyWarRow row = world.Wars.PeekCounty(county.Index);
            if (row.OccupiedIn == war && !row.Occupier.IsNone)
            {
                return world.Wars.DirectSide(war, row.Occupier);
            }

            return OwnerSide(world, war, county);
        }

        /// <summary>
        /// First active war (slot order) in which <paramref name="a"/> and <paramref name="b"/> are direct participants on
        /// opposite sides; <see cref="WarId.None"/> when none.
        /// </summary>
        public static WarId EnemyWar(World world, CharacterId a, CharacterId b)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (WarId w in world.Wars.Wars)
            {
                WarSide sa = world.Wars.DirectSide(w, a);
                if (sa != WarSide.None && world.Wars.DirectSide(w, b) == Opposite(sa))
                {
                    return w;
                }
            }

            return WarId.None;
        }

        /// <summary>
        /// First active war (slot order) in which <paramref name="owner"/> is a direct participant and
        /// <paramref name="county"/> is controlled by the other side; <see cref="WarId.None"/> when the county is not hostile.
        /// </summary>
        public static WarId HostileWar(World world, CharacterId owner, CountyId county, out WarSide side)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (WarId w in world.Wars.Wars)
            {
                WarSide s = world.Wars.DirectSide(w, owner);
                if (s != WarSide.None && ControllerSide(world, w, county) == Opposite(s))
                {
                    side = s;
                    return w;
                }
            }

            side = WarSide.None;
            return WarId.None;
        }

        /// <summary>True when <paramref name="county"/> is friendly ground for <paramref name="owner"/> in every war it fights (controlled by its side or neutral to it).</summary>
        public static bool IsFriendly(World world, CharacterId owner, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (WarId w in world.Wars.Wars)
            {
                WarSide s = world.Wars.DirectSide(w, owner);
                if (s != WarSide.None)
                {
                    WarSide c = ControllerSide(world, w, county);
                    if (c != s && c != WarSide.None)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>Faith family (03 §6): <c>chr</c>, <c>isl</c>, <c>jud</c> by prefix, else the faith itself; null when unknown.</summary>
        public static string? FaithFamily(ushort faith)
        {
            if (faith == 0 || faith > ReferenceData.Faiths.Count)
            {
                return null;
            }

            string id = ReferenceData.Faiths[faith - 1];
            int us = id.IndexOf('_');
            return us > 0 ? id.Substring(0, us) : id;
        }

        /// <summary>Fort level of a county (05 §14.7): <see cref="CountyRow.FortLevel"/>, else the base level when it has a castle, hillfort or town.</summary>
        public static int FortLevel(World world, WarRules rules, CountyId county)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            ref CountyRow c = ref world.Counties.Get(county);
            if (c.FortLevel > 0)
            {
                return c.FortLevel;
            }

            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId h = c.GetHolding(s);
                if (world.Holdings.Contains(h))
                {
                    HoldingKind k = world.Holdings.Get(h).Kind;
                    if (k == HoldingKind.Castle || k == HoldingKind.Hillfort || k == HoldingKind.Town)
                    {
                        return rules.BaseFortLevel;
                    }
                }
            }

            return 0;
        }

        /// <summary>Garrison of a county (05 §14.7): <see cref="CountyRow.Garrison"/>, else garrison per fort level × level.</summary>
        public static int Garrison(World world, WarRules rules, CountyId county)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int g = world.Counties.Get(county).Garrison;
            return g > 0 ? g : rules.GarrisonPerFortLevel * FortLevel(world, rules, county);
        }

        /// <summary>Capital county of a ruler (<see cref="RealmSetup.CapitalOf"/>), or its first domain county by slot.</summary>
        public static CountyId Capital(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Characters.Contains(ruler))
            {
                return CountyId.None;
            }

            CountyId cap = RealmSetup.CapitalOf(world, ruler);
            if (world.Counties.Contains(cap) && CountyHolder(world, cap) == ruler)
            {
                return cap;
            }

            foreach (CountyId c in world.Counties)
            {
                if (CountyHolder(world, c) == ruler)
                {
                    return c;
                }
            }

            return world.Counties.Contains(cap) ? cap : CountyId.None;
        }

        /// <summary>True when the character can command or fight as a knight: living, adult, free.</summary>
        public static bool IsFitForWar(World world, CharacterId id, int minAge)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!IsLiving(world, id))
            {
                return false;
            }

            ref CharacterRow c = ref world.Characters.Get(id);
            return (c.Flags & CharacterFlags.Prisoner) == 0 && world.Date.YearsSince(c.Birth) >= minAge;
        }
    }
}
