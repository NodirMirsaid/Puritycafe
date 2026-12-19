using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// The Great Army as a deck of cards and the schedule of its leaders (19 §4.6, <c>attacks.yaml great_host.leaders</c>).
    /// </summary>
    public sealed partial class WarExt
    {
        /// <summary>The second leader of the host army (870–871: Halfdan and Bagsecg, ASC 871); none for other armies.</summary>
        public CharacterId HostCoLeader(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            AttackState s = world.Wars.Ext.Attack;
            if (!HostActive(world) || !s.Host.Formed || s.Host.Army != army || army.IsNone)
            {
                return CharacterId.None;
            }

            HostLeaderStep? step = CurrentStep(world);
            if (step == null || string.IsNullOrEmpty(step.CoLeader))
            {
                return CharacterId.None;
            }

            CharacterId co = ByKey(world, step.CoLeader);
            return WarQueries.IsLiving(world, co) ? co : CharacterId.None;
        }

        private HostLeaderStep? CurrentStep(World world)
        {
            HostLeaderStep? best = null;
            for (int i = 0; i < Atk.HostLeaders.Count; i++)
            {
                if (Atk.HostLeaders[i].From <= world.Date && (best == null || Atk.HostLeaders[i].From >= best.From))
                {
                    best = Atk.HostLeaders[i];
                }
            }

            return best;
        }

        private static CharacterId ByKey(World world, string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return CharacterId.None;
            }

            ulong h = Fnv1a64.Hash(key);
            foreach (CharacterId id in world.Characters)
            {
                if (world.Characters.Get(id).ContentKey == h)
                {
                    return id;
                }
            }

            return CharacterId.None;
        }
    }
}
