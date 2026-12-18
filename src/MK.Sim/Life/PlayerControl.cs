using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Life
{
    /// <summary>
    /// The player's character (17 §7.1, 05 §9; closes L-09 of sprint 3). The player is the living character with
    /// <see cref="CharacterFlags.Player"/>; on death the flag passes inside the tick to the main heir of the succession
    /// (<see cref="Succession.OnDeath"/>), so a journal replay repeats it and the hash covers it (the flag is in the character
    /// row). When the house has no heir the dead character keeps the flag: «Конец рода» is the state "a character holds the
    /// player flag and none of them is alive" (<see cref="IsLineEnded"/>), no extra state is needed.
    /// </summary>
    public static class PlayerControl
    {
        /// <summary>Makes <paramref name="id"/> the only player character (day 0 or a test).</summary>
        public static void SetPlayer(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!LifeRules.IsLiving(world, id))
            {
                throw new ArgumentException("the player must be a living character", nameof(id));
            }

            foreach (CharacterId c in world.Characters)
            {
                world.Characters.Get(c).Flags &= ~CharacterFlags.Player;
            }

            world.Characters.Get(id).Flags |= CharacterFlags.Player;
        }

        /// <summary>The living player character with the lowest slot (none when there is no player or the line ended).</summary>
        public static CharacterId Current(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (CharacterId c in world.Characters)
            {
                ref CharacterRow r = ref world.Characters.Get(c);
                if (r.IsAlive && (r.Flags & CharacterFlags.Player) != 0)
                {
                    return c;
                }
            }

            return CharacterId.None;
        }

        /// <summary>True when <paramref name="id"/> is a living player character.</summary>
        public static bool IsPlayer(World world, CharacterId id)
            => world != null && LifeRules.IsLiving(world, id) && (world.Characters.Get(id).Flags & CharacterFlags.Player) != 0;

        /// <summary>«Конец рода»: some character carries the player flag and none of them is alive.</summary>
        public static bool IsLineEnded(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            bool any = false;
            foreach (CharacterId c in world.Characters)
            {
                ref CharacterRow r = ref world.Characters.Get(c);
                if ((r.Flags & CharacterFlags.Player) == 0)
                {
                    continue;
                }

                if (r.IsAlive)
                {
                    return false;
                }

                any = true;
            }

            return any;
        }

        /// <summary>
        /// True when a succession by <paramref name="plan"/> keeps the game for the player: the titles went to an heir of the
        /// house or dynasty by the law (routes <see cref="SuccessionRoute.Law"/>, <see cref="SuccessionRoute.Dynasty"/>,
        /// <see cref="SuccessionRoute.FemaleLine"/>), not to a liege, an overlord or an elected vassal (17 §7.1).
        /// </summary>
        public static bool ContinuesLine(World world, SuccessionPlan plan)
        {
            if (world is null || plan is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(plan));
            }

            bool route = plan.Route == SuccessionRoute.Law || plan.Route == SuccessionRoute.Dynasty || plan.Route == SuccessionRoute.FemaleLine;
            return route && !plan.Main.IsNone && plan.Main != plan.Dead && LifeRules.IsLiving(world, plan.Main);
        }

        /// <summary>
        /// Called by <see cref="Succession.OnDeath"/> after the titles moved: when the dead was the player, the flag passes to the
        /// main heir (<see cref="LifeEventKind.PlayerHandover"/>), else the dead keeps it (<see cref="LifeEventKind.LineEnded"/>).
        /// </summary>
        internal static void HandOver(World world, CharacterId dead, SuccessionPlan plan, GameDate date, LifeLog? log)
        {
            ref CharacterRow d = ref world.Characters.Get(dead);
            if ((d.Flags & CharacterFlags.Player) == 0)
            {
                return;
            }

            if (!ContinuesLine(world, plan))
            {
                log?.Add(new LifeEvent(date, LifeEventKind.LineEnded, dead, plan.Main, plan.Primary));
                return;
            }

            d.Flags &= ~CharacterFlags.Player;
            ref CharacterRow h = ref world.Characters.Get(plan.Main);
            h.Flags |= CharacterFlags.Player;
            log?.Add(new LifeEvent(date, LifeEventKind.PlayerHandover, dead, plan.Main, h.PrimaryTitle));
        }
    }
}
