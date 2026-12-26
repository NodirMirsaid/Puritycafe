using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>
    /// Light council (17 §8, 05 §12): who may sit on a seat, which tasks a seat takes, whether a task acts on a county, automatic
    /// appointment and the AI's task choice. The seats live on <see cref="RulerRow"/> (hashed). No allocation.
    /// </summary>
    public static class Council
    {
        /// <summary>Number of seats.</summary>
        public const int Seats = RulerRow.CouncilSeats;

        /// <summary>Skill of <paramref name="member"/> that serves seat <paramref name="seat"/>.</summary>
        public static int Skill(in CharacterRow member, CouncilSeatKind seat)
        {
            switch (seat)
            {
                case CouncilSeatKind.Envoy: return member.Diplomacy;
                case CouncilSeatKind.Marshal: return member.Martial;
                case CouncilSeatKind.Treasurer: return member.Stewardship;
                case CouncilSeatKind.Spymaster: return member.Intrigue;
                default: return member.Learning;
            }
        }

        /// <summary>Seat that may take task <paramref name="task"/>.</summary>
        public static CouncilSeatKind SeatOf(CouncilTask task)
        {
            switch (task)
            {
                case CouncilTask.Develop:
                case CouncilTask.Taxes:
                    return CouncilSeatKind.Treasurer;
                case CouncilTask.Defend:
                case CouncilTask.Levy:
                    return CouncilSeatKind.Marshal;
                case CouncilTask.Watch:
                case CouncilTask.GuardCourt:
                case CouncilTask.FindSecrets:
                    return CouncilSeatKind.Spymaster;
                case CouncilTask.Church:
                    return CouncilSeatKind.Chaplain;
                default:
                    return CouncilSeatKind.Envoy;
            }
        }

        /// <summary>True when task <paramref name="task"/> targets a county.</summary>
        public static bool NeedsCounty(CouncilTask task) => task == CouncilTask.Develop || task == CouncilTask.Defend || task == CouncilTask.Levy;

        /// <summary>
        /// Whether <paramref name="member"/> may sit on the council of <paramref name="ruler"/>: alive, at least 16, not the ruler, and a
        /// vassal or courtier, a child or the spouse of the ruler; null when allowed, else a stable reason code.
        /// </summary>
        public static string? CheckMember(World world, BalanceTables b, CharacterId ruler, CharacterId member)
        {
            if (!world.Characters.Contains(member) || !world.Characters.Get(member).IsAlive)
            {
                return "NoSuchCharacter";
            }

            if (member == ruler)
            {
                return "NotEligible";
            }

            ref CharacterRow m = ref world.Characters.Get(member);
            if (world.Date.YearsSince(m.Birth) < b.Works.Council.MinAge)
            {
                return "TooYoung";
            }

            bool bound = m.Liege == ruler || m.Court == ruler || m.Father == ruler || m.Mother == ruler
                || (world.Characters.Contains(ruler) && world.Characters.Get(ruler).PrimarySpouse == member);
            return bound ? null : "NotEligible";
        }

        /// <summary>True when the seat is held by a member who may still sit there.</summary>
        public static bool SeatValid(World world, BalanceTables b, CharacterId ruler, in CouncilSeat seat)
            => !seat.Member.IsNone && CheckMember(world, b, ruler, seat.Member) == null;

        /// <summary>
        /// True when the seat <paramref name="seatKind"/> of <paramref name="ruler"/> works on <paramref name="task"/> (for a county task: on
        /// <paramref name="county"/>), with a valid member of skill ≥ <see cref="CouncilRules.MinSkill"/>.
        /// </summary>
        public static bool TaskActiveOn(World world, BalanceTables b, CharacterId ruler, CouncilSeatKind seatKind, CouncilTask task, CountyId county)
        {
            if (!world.Rulers.Contains(ruler))
            {
                return false;
            }

            CouncilSeat seat = world.Rulers.Get(ruler).GetSeat(seatKind);
            if (seat.Task != task || (NeedsCounty(task) && seat.Target != county) || !SeatValid(world, b, ruler, seat))
            {
                return false;
            }

            return Skill(world.Characters.Get(seat.Member), seatKind) >= b.Works.Council.MinSkill;
        }

        /// <summary>Skill of the member on a working seat (0 when the seat is empty or the member is gone).</summary>
        public static int SeatSkill(World world, BalanceTables b, CharacterId ruler, CouncilSeatKind seatKind)
        {
            if (!world.Rulers.Contains(ruler))
            {
                return 0;
            }

            CouncilSeat seat = world.Rulers.Get(ruler).GetSeat(seatKind);
            return SeatValid(world, b, ruler, seat) ? Skill(world.Characters.Get(seat.Member), seatKind) : 0;
        }

        /// <summary>True when <paramref name="member"/> already sits on another seat of the council.</summary>
        public static bool SitsElsewhere(in RulerRow r, CharacterId member, CouncilSeatKind except)
        {
            for (int s = 0; s < Seats; s++)
            {
                if ((CouncilSeatKind)s != except && r.GetSeat((CouncilSeatKind)s).Member == member)
                {
                    return true;
                }
            }

            return false;
        }

        // Seats in the order they are filled: the two seats that ask for a man of a certain kind come first, or an earlier seat
        // could take the only one (20, волна M2: the king's wife must not be Воевода while a grown man is at hand).
        private static readonly CouncilSeatKind[] FillOrder =
        {
            CouncilSeatKind.Marshal, CouncilSeatKind.Chaplain, CouncilSeatKind.Envoy, CouncilSeatKind.Treasurer, CouncilSeatKind.Spymaster,
        };

        /// <summary>
        /// Fills every vacant (or no longer valid) seat with the best free candidate: vassals, children and the spouse; for Воевода
        /// and Духовник also the people of the court while nobody of the wished kind is among them. First the wished kind of
        /// person (<see cref="Fitness"/>), then the skill, ties by the lower handle. A free vassal is not called to the council of
        /// his liege (20 §9.5). Only the automatic choice prefers: a command may seat anybody <see cref="CheckMember"/> allows.
        /// With <paramref name="assignTasks"/> a filled seat without a task gets the default task (<see cref="DefaultTask"/>); the
        /// player's council starts without tasks (17 §6 action 7: the player sets them).
        /// </summary>
        public static void AutoAppoint(World world, BalanceTables b, CharacterId ruler, bool assignTasks = true)
        {
            ref RulerRow r = ref world.Rulers.Get(ruler);
            for (int s = 0; s < Seats; s++)
            {
                CouncilSeatKind kind = FillOrder[s];
                CouncilSeat seat = r.GetSeat(kind);
                if (SeatValid(world, b, ruler, seat))
                {
                    continue;
                }

                var pick = new Pick { Who = CharacterId.None, Fit = -1, Skill = -1 };
                Consider(world, b, ruler, r, kind, world.Indexes.VassalsOf(world, ruler), ref pick);
                Consider(world, b, ruler, r, kind, world.Indexes.ChildrenOf(world, ruler), ref pick);
                CharacterId spouse = world.Characters.Contains(ruler) ? world.Characters.Get(ruler).PrimarySpouse : CharacterId.None;
                if (!spouse.IsNone)
                {
                    ConsiderOne(world, b, ruler, r, kind, spouse, ref pick);
                }

                if (pick.Fit < BestFit(kind))
                {
                    foreach (CharacterId c in world.Characters)
                    {
                        if (world.Characters.Get(c).Court == ruler)
                        {
                            ConsiderOne(world, b, ruler, r, kind, c, ref pick);
                        }
                    }
                }

                seat.Member = pick.Who;
                if (pick.Who.IsNone || (seat.Task != CouncilTask.None && SeatOf(seat.Task) != kind))
                {
                    seat.Task = CouncilTask.None;
                    seat.Target = CountyId.None;
                }

                if (!pick.Who.IsNone && assignTasks && seat.Task == CouncilTask.None)
                {
                    seat.Task = DefaultTask(kind);
                    seat.Target = NeedsCounty(seat.Task) ? DefaultTarget(world, b, ruler, seat.Task) : CountyId.None;
                }

                r.SetSeat(kind, seat);
            }
        }

        /// <summary>
        /// How well a person fits the seat before the skill is looked at (history of the 9th century): Воевода — a layman (2), then a
        /// cleric (1), then a woman (0), for the host was led by the king and the ealdormen (ASC); Духовник — a cleric (2), then a man (1), then a
        /// woman (0). The other seats ask for skill only (0).
        /// </summary>
        public static int Fitness(in CharacterRow member, CouncilSeatKind seat)
        {
            switch (seat)
            {
                case CouncilSeatKind.Marshal: return member.IsFemale ? 0 : (member.Flags & CharacterFlags.Clergy) != 0 ? 1 : 2;
                case CouncilSeatKind.Chaplain: return (member.Flags & CharacterFlags.Clergy) != 0 ? 2 : member.IsFemale ? 0 : 1;
                default: return 0;
            }
        }

        private static int BestFit(CouncilSeatKind seat) => seat == CouncilSeatKind.Marshal || seat == CouncilSeatKind.Chaplain ? 2 : 0;

        private struct Pick
        {
            public CharacterId Who;
            public int Fit;
            public int Skill;
        }

        private static void Consider(World world, BalanceTables b, CharacterId ruler, in RulerRow r, CouncilSeatKind kind, ReadOnlySpan<CharacterId> list, ref Pick best)
        {
            for (int i = 0; i < list.Length; i++)
            {
                ConsiderOne(world, b, ruler, r, kind, list[i], ref best);
            }
        }

        private static void ConsiderOne(World world, BalanceTables b, CharacterId ruler, in RulerRow r, CouncilSeatKind kind, CharacterId c, ref Pick best)
        {
            if (CheckMember(world, b, ruler, c) != null || SitsElsewhere(r, c, kind) || VassalContracts.IsFree(world, c))
            {
                return;
            }

            ref CharacterRow row = ref world.Characters.Get(c);
            int fit = Fitness(row, kind);
            int skill = Skill(row, kind);
            if (fit > best.Fit || (fit == best.Fit && (skill > best.Skill || (skill == best.Skill && c.CompareTo(best.Who) < 0))))
            {
                best.Who = c;
                best.Fit = fit;
                best.Skill = skill;
            }
        }

        /// <summary>Default task of a seat (17 §8): the Treasurer develops, the Marshal guards the border, the Spymaster watches, the Chaplain keeps the church.</summary>
        public static CouncilTask DefaultTask(CouncilSeatKind kind)
        {
            switch (kind)
            {
                case CouncilSeatKind.Treasurer: return CouncilTask.Develop;
                case CouncilSeatKind.Marshal: return CouncilTask.Defend;
                case CouncilSeatKind.Spymaster: return CouncilTask.Watch;
                case CouncilSeatKind.Chaplain: return CouncilTask.Church;
                default: return CouncilTask.None;
            }
        }

        /// <summary>
        /// Default target of a county task: «Обустраивать» — the domain county with the most room to grow (era limit − development,
        /// × terrain growth; ties by the lower county); a Marshal task — the capital.
        /// </summary>
        public static CountyId DefaultTarget(World world, BalanceTables b, CharacterId ruler, CouncilTask task)
        {
            if (task != CouncilTask.Develop)
            {
                return RealmSetup.CapitalOf(world, ruler);
            }

            int eraLimit = b.Works.EraAt(world.Date.Year).DevelopmentLimit;
            CountyId best = CountyId.None;
            Fx bestScore = Fx.Zero;
            foreach (TitleId t in world.Indexes.TitlesOf(world, ruler))
            {
                if (!world.Titles.Contains(t) || world.Titles.Get(t).Tier != TitleTier.County)
                {
                    continue;
                }

                CountyId cid = world.Titles.Get(t).Capital;
                if (!world.Counties.Contains(cid) || world.Counties.Get(cid).Tenure != CountyTenure.Direct)
                {
                    continue;
                }

                ref CountyRow c = ref world.Counties.Get(cid);
                TerrainDef terrain = b.Terrain(c.Terrain);
                int limit = Math.Min(Math.Min(terrain.DevelopmentLimit, 100), eraLimit);
                Fx score = Fx.FromInt(Math.Max(0, limit - c.Development)) * terrain.DevelopmentGrowth;
                if (best.IsNone || score > bestScore || (score == bestScore && cid.CompareTo(best) < 0))
                {
                    best = cid;
                    bestScore = score;
                }
            }

            return best.IsNone ? RealmSetup.CapitalOf(world, ruler) : best;
        }
    }
}
