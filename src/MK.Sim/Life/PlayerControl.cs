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
            world.Events.ReignFrom = world.Date;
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
        /// The character who carries the player's flag after <paramref name="dead"/> by <paramref name="plan"/> (17 §7.1): the main
        /// heir when the line continues by the law (<see cref="ContinuesLine"/>); otherwise — the realm escheated, was elected away or
        /// the dead held nothing — the best living member of the dead's house, then of the dynasty (<see cref="LifeRules.BestMember"/>:
        /// highest tier, then the eldest, then the slot), so «Конец рода» comes only when the house and the dynasty are extinct
        /// [ИГРА: «игра кончается, только если в доме не осталось наследника»]. None when nobody is left.
        /// </summary>
        public static CharacterId Successor(World world, CharacterId dead, SuccessionPlan plan)
        {
            if (world is null || plan is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(plan));
            }

            if (ContinuesLine(world, plan))
            {
                return plan.Main;
            }

            HouseId house = world.Characters.Get(dead).House;
            if (house.IsNone || !world.Houses.Contains(house))
            {
                return CharacterId.None;
            }

            CharacterId best = LifeRules.BestMember(world, DynastyId.None, house);
            if (best.IsNone || best == dead)
            {
                best = LifeRules.BestMember(world, world.Houses.Get(house).Dynasty, HouseId.None);
            }

            return best == dead ? CharacterId.None : best;
        }

        /// <summary>
        /// Called by <see cref="Succession.OnDeath"/> after the titles moved: when the dead was the player, the flag passes to
        /// <see cref="Successor"/> (<see cref="LifeEventKind.PlayerHandover"/>), else the dead keeps it
        /// (<see cref="LifeEventKind.LineEnded"/>).
        /// </summary>
        internal static void HandOver(World world, CharacterId dead, SuccessionPlan plan, GameDate date, LifeLog? log, MK.Sim.Events.ReignRow reign)
        {
            ref CharacterRow d = ref world.Characters.Get(dead);
            if ((d.Flags & CharacterFlags.Player) == 0)
            {
                return;
            }

            CharacterId next = Successor(world, dead, plan);
            bool ended = next.IsNone || !LifeRules.IsLiving(world, next);
            reign.Successor = ended ? CharacterId.None : next;
            world.Events.Reigns.Add(reign);
            if (ended)
            {
                log?.Add(new LifeEvent(date, LifeEventKind.LineEnded, dead, plan.Main, plan.Primary));
                return;
            }

            d.Flags &= ~CharacterFlags.Player;
            ref CharacterRow h = ref world.Characters.Get(next);
            h.Flags |= CharacterFlags.Player;
            world.Events.ReignFrom = date;
            log?.Add(new LifeEvent(date, LifeEventKind.PlayerHandover, dead, next, h.PrimaryTitle));
        }

        /// <summary>
        /// The reign record of <paramref name="dead"/> taken before the succession moves anything (S16 «итог правления»: years,
        /// counties of the realm, prestige, treasury); an empty row for a character who is not the player.
        /// </summary>
        internal static MK.Sim.Events.ReignRow ReignAtDeath(World world, CharacterId dead, GameDate date)
        {
            if ((world.Characters.Get(dead).Flags & CharacterFlags.Player) == 0)
            {
                return default;
            }

            var r = new MK.Sim.Events.ReignRow { Ruler = dead, From = world.Events.ReignFrom, To = date, Counties = RealmCounties(world, dead) };
            if (world.Rulers.Contains(dead))
            {
                ref MK.Sim.State.RulerRow rr = ref world.Rulers.Get(dead);
                r.Prestige = rr.Prestige.FloorToInt();
                r.Gold = rr.Gold.FloorToInt();
            }

            return r;
        }

        /// <summary>Counties whose holder is <paramref name="ruler"/> or has it at the top of the liege chain.</summary>
        public static int RealmCounties(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int n = 0;
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = MK.Sim.War.WarQueries.CountyHolder(world, c);
                if (!h.IsNone && (h == ruler || MK.Sim.War.WarQueries.TopLiege(world, h) == ruler))
                {
                    n++;
                }
            }

            return n;
        }
    }
}
