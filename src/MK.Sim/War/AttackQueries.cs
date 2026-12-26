using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Read-only queries of the attacks stream (16 §2): fortification U, raid victims, raid hostility.</summary>
    public static class AttackQueries
    {
        /// <summary>
        /// Fortification U of a county (16 §1: burh 0..3): the construction stream's provider when wired
        /// (<see cref="WarState.FortU"/>), else the core's integer fort level.
        /// </summary>
        public static Fx FortU(World world, WarRules rules, CountyId county)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Counties.Contains(county))
            {
                return Fx.Zero;
            }

            Func<World, CountyId, Fx>? p = world.Wars.FortU;
            return p != null ? Fx.Max(Fx.Zero, p(world, county)) : Fx.FromInt(WarQueries.FortLevel(world, rules, county));
        }

        /// <summary>The ruler whose realm a raid targets (top liege of the target's holder); none when unheld.</summary>
        public static CharacterId Victim(World world, in RaidRow r)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId h = WarQueries.CountyHolder(world, r.Target);
            return h.IsNone ? CharacterId.None : WarQueries.TopLiege(world, h);
        }

        /// <summary>
        /// True when the raid army <paramref name="raid"/> and the army <paramref name="other"/> fight on meeting (16 §2.2.1:
        /// raids are interceptable): the other army belongs to the realm of the raid's victim, or to the realm whose county
        /// the raid stands in, and no truce binds the raider and that realm.
        /// </summary>
        public static bool RaidHostile(World world, in RaidRow raid, in ArmyRow other)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Characters.Contains(other.Owner) || other.Owner == raid.Raider)
            {
                return false;
            }

            CharacterId top = WarQueries.TopLiege(world, other.Owner);
            if (WarQueries.InRealmOf(world, raid.Raider, top))
            {
                return false;
            }

            CharacterId victim = Victim(world, raid);
            bool hit = !victim.IsNone && top == victim;
            if (!hit && world.Armies.Contains(raid.Army))
            {
                CharacterId h = WarQueries.CountyHolder(world, world.Armies.Get(raid.Army).Location);
                hit = !h.IsNone && WarQueries.TopLiege(world, h) == top;
            }

            return hit && !world.Wars.HasTruce(raid.Raider, top, world.Date);
        }

        /// <summary>True when two armies fight as raid and interceptor (either way round).</summary>
        public static bool RaidPair(World world, ArmyId a, ArmyId b, out int raid, out ArmyId raidArmy)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarExtState e = world.Wars.Ext;
            raidArmy = ArmyId.None;
            raid = e.RaidIndex(a);
            if (raid >= 0 && RaidHostile(world, e.Raids[raid], world.Armies.Get(b)))
            {
                raidArmy = a;
                return true;
            }

            raid = e.RaidIndex(b);
            if (raid >= 0 && RaidHostile(world, e.Raids[raid], world.Armies.Get(a)))
            {
                raidArmy = b;
                return true;
            }

            raid = -1;
            return false;
        }
    }
}
