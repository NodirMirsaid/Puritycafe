using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Life
{
    /// <summary>
    /// World operations of the life cycle shared by the systems and the tests: death with its consequences,
    /// creation of characters during play, marriage, family helpers. Every operation keeps the derived
    /// indexes and the invariants of <see cref="WorldInvariants"/>.
    /// </summary>
    public static class LifeRules
    {
        /// <summary>Age in full years on <paramref name="date"/>.</summary>
        public static int Age(in CharacterRow c, GameDate date) => date.YearsSince(c.Birth);

        /// <summary>Same day <paramref name="months"/> months later (the day is clamped to the month length).</summary>
        public static GameDate AddMonths(GameDate date, int months)
        {
            date.Deconstruct(out int y, out int m, out int d);
            int total = (y * 12) + (m - 1) + months;
            int ny = total / 12;
            int nm = (total % 12) + 1;
            return GameDate.FromYmd(ny, nm, Math.Min(d, GameDate.DaysInMonth(ny, nm)));
        }

        /// <summary>The lord whose court the character lives at: <see cref="CharacterRow.Court"/>, or the character itself.</summary>
        public static CharacterId CourtOf(World world, CharacterId id)
        {
            CharacterId court = world.Characters.Get(id).Court;
            return court.IsNone ? id : court;
        }

        /// <summary>True when both live in one court (05 §5.6 «оба в одном дворе»).</summary>
        public static bool SameCourt(World world, CharacterId a, CharacterId b)
        {
            ref CharacterRow ra = ref world.Characters.Get(a);
            ref CharacterRow rb = ref world.Characters.Get(b);
            return ra.Court == b || rb.Court == a || CourtOf(world, a) == CourtOf(world, b);
        }

        /// <summary>True when <paramref name="id"/> is a live handle of a living character.</summary>
        public static bool IsLiving(World world, CharacterId id) => world.Characters.Contains(id) && world.Characters.Get(id).IsAlive;

        /// <summary>Dynasty of a character (through its house); none for lowborn.</summary>
        public static DynastyId DynastyOf(World world, CharacterId id)
        {
            HouseId h = world.Characters.Get(id).House;
            return world.Houses.Contains(h) ? world.Houses.Get(h).Dynasty : DynastyId.None;
        }

        /// <summary>
        /// Blood relation close enough to forbid a matched marriage (05 §5.4, §15.2 «близкое родство»): the two share an ancestor within two
        /// generations or one is such an ancestor of the other (siblings, parent/child, grandparents, uncles
        /// and aunts, first cousins).
        /// </summary>
        public static bool AreCloseKin(World world, CharacterId a, CharacterId b)
        {
            Span<CharacterId> sa = stackalloc CharacterId[7];
            Span<CharacterId> sb = stackalloc CharacterId[7];
            int na = Lineage(world, a, sa);
            int nb = Lineage(world, b, sb);
            for (int i = 0; i < na; i++)
            {
                for (int j = 0; j < nb; j++)
                {
                    if (sa[i] == sb[j])
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // The character, its parents and grandparents (known handles only).
        private static int Lineage(World world, CharacterId id, Span<CharacterId> into)
        {
            int n = 0;
            into[n++] = id;
            ref CharacterRow c = ref world.Characters.Get(id);
            CharacterId f = c.Father;
            CharacterId m = c.Mother;
            if (world.Characters.Contains(f))
            {
                into[n++] = f;
                ref CharacterRow fr = ref world.Characters.Get(f);
                if (world.Characters.Contains(fr.Father))
                {
                    into[n++] = fr.Father;
                }

                if (world.Characters.Contains(fr.Mother))
                {
                    into[n++] = fr.Mother;
                }
            }

            if (world.Characters.Contains(m))
            {
                into[n++] = m;
                ref CharacterRow mr = ref world.Characters.Get(m);
                if (world.Characters.Contains(mr.Father))
                {
                    into[n++] = mr.Father;
                }

                if (world.Characters.Contains(mr.Mother))
                {
                    into[n++] = mr.Mother;
                }
            }

            return n;
        }

        /// <summary>
        /// Creates a character during play (birth or arrival): indexes it and counts it in its dynasty, making
        /// it the head of a dynasty or house that has no living head.
        /// </summary>
        public static CharacterId CreateCharacter(World world, in CharacterRow row)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId id = world.CreateCharacter(row);
            HouseId house = row.House;
            if (world.Houses.Contains(house))
            {
                ref HouseRow h = ref world.Houses.Get(house);
                if (!IsLiving(world, h.Head))
                {
                    h.Head = id;
                }

                DynastyId dyn = h.Dynasty;
                if (world.Dynasties.Contains(dyn))
                {
                    ref DynastyRow d = ref world.Dynasties.Get(dyn);
                    d.MemberCountAlive++;
                    if (!IsLiving(world, d.Head))
                    {
                        d.Head = id;
                    }
                }
            }

            return id;
        }

        /// <summary>
        /// Marries <paramref name="husband"/> and <paramref name="wife"/> (both living and unmarried). The spouse
        /// without titles moves to the court of the other (the wife, unless only she holds titles) and becomes
        /// part of that court: court and location follow (a landless courtier has no liege, as on day 0).
        /// </summary>
        public static void Marry(World world, CharacterId husband, CharacterId wife)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref CharacterRow hr = ref world.Characters.Get(husband);
            hr.PrimarySpouse = wife;
            hr.Flags &= ~CharacterFlags.Widowed;
            ref CharacterRow wr = ref world.Characters.Get(wife);
            wr.PrimarySpouse = husband;
            wr.Flags &= ~CharacterFlags.Widowed;
            bool wifeRules = world.Indexes.TitlesOf(world, wife).Length > 0;
            bool husbandRules = world.Indexes.TitlesOf(world, husband).Length > 0;
            if (wifeRules && husbandRules)
            {
                return; // two rulers keep their courts (05 §15.1); the matchmaker does not pair two landed rulers
            }

            CharacterId mover = wifeRules ? husband : wife;
            CharacterId host = wifeRules ? wife : husband;
            CharacterId lord = CourtOf(world, host);
            if (lord == mover)
            {
                return;
            }

            ref CharacterRow m = ref world.Characters.Get(mover);
            m.Court = lord;
            m.Location = world.Characters.Get(host).Location;
        }

        /// <summary>True when making <paramref name="liege"/> the liege of <paramref name="id"/> would close a liege cycle.</summary>
        public static bool WouldCycle(World world, CharacterId id, CharacterId liege)
        {
            CharacterId cur = liege;
            int steps = 0;
            while (world.Characters.Contains(cur) && steps++ <= world.Characters.Count)
            {
                if (cur == id)
                {
                    return true;
                }

                cur = world.Characters.Get(cur).Liege;
            }

            return false;
        }

        /// <summary>
        /// Death of a character (05 §5.6) and its consequences: the dead flag and date, an unborn child of a dead
        /// mother is lost, the widowed spouse is free, the titles pass by the succession laws
        /// (<see cref="Succession"/>), vassals and courtiers follow the heir, the dynasty count and heads are
        /// updated. The dead row stays in the table (genealogy, 07 §5.2.1). With <paramref name="economy"/> the funeral
        /// and the treasury split of 11 §6.6.6 / §8.3 are applied (see <see cref="Succession.OnDeath"/>).
        /// </summary>
        /// <param name="world">World.</param>
        /// <param name="id">The dying character.</param>
        /// <param name="date">Date of death.</param>
        /// <param name="kind">Journal kind of the death.</param>
        /// <param name="log">Life journal, if any.</param>
        /// <param name="economy">Balance tables for the economy hooks; null skips the funeral.</param>
        public static void Kill(World world, CharacterId id, GameDate date, LifeEventKind kind, LifeLog? log, BalanceTables? economy = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref CharacterRow c = ref world.Characters.Get(id);
            if (!c.IsAlive)
            {
                return;
            }

            c.Flags |= CharacterFlags.Dead;
            c.Death = date < c.Birth ? c.Birth : date;
            world.Pregnancies.Remove(id);

            CharacterId spouse = c.PrimarySpouse;
            if (IsLiving(world, spouse) && world.Characters.Get(spouse).PrimarySpouse == id)
            {
                ref CharacterRow widow = ref world.Characters.Get(spouse);
                widow.PrimarySpouse = CharacterId.None;
                widow.Flags |= CharacterFlags.Widowed; // free to remarry (DYN-04)
            }

            log?.Add(new LifeEvent(date, kind, id, CharacterId.None, TitleId.None));
            Succession.OnDeath(world, id, date, log, economy);

            // The dead no longer belongs to a court or a realm (the vassal index lists live handles).
            world.SetLiege(id, CharacterId.None);
            ref CharacterRow dead = ref world.Characters.Get(id);
            dead.Court = CharacterId.None;
            dead.Flags &= ~CharacterFlags.Ruler;

            UpdateHeads(world, id);
        }

        // Dynasty member count and heads after the death of id.
        private static void UpdateHeads(World world, CharacterId id)
        {
            HouseId house = world.Characters.Get(id).House;
            if (!world.Houses.Contains(house))
            {
                return;
            }

            DynastyId dyn = world.Houses.Get(house).Dynasty;
            if (world.Dynasties.Contains(dyn))
            {
                ref DynastyRow d = ref world.Dynasties.Get(dyn);
                d.MemberCountAlive = Math.Max(0, d.MemberCountAlive - 1);
                if (d.Head == id || !IsLiving(world, d.Head))
                {
                    CharacterId head = BestMember(world, dyn, HouseId.None);
                    world.Dynasties.Get(dyn).Head = head;
                }
            }

            ref HouseRow h = ref world.Houses.Get(house);
            if (h.Head == id || !IsLiving(world, h.Head))
            {
                CharacterId head = BestMember(world, DynastyId.None, house);
                world.Houses.Get(house).Head = head;
            }
        }

        /// <summary>
        /// Living member of a dynasty (or of a house) who should head it: the highest title tier, then the
        /// oldest, then the lowest slot (a total order). None when the line is extinct.
        /// </summary>
        public static CharacterId BestMember(World world, DynastyId dynasty, HouseId house)
        {
            CharacterId best = CharacterId.None;
            TitleTier bestTier = TitleTier.None;
            GameDate bestBirth = default;
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (!c.IsAlive || c.House.IsNone)
                {
                    continue;
                }

                if (!house.IsNone ? c.House != house : (!world.Houses.Contains(c.House) || world.Houses.Get(c.House).Dynasty != dynasty))
                {
                    continue;
                }

                TitleTier tier = world.TopTier(id);
                if (best.IsNone || tier > bestTier || (tier == bestTier && c.Birth < bestBirth))
                {
                    best = id;
                    bestTier = tier;
                    bestBirth = c.Birth;
                }
            }

            return best;
        }

        /// <summary>Living children of <paramref name="parent"/>, oldest first (birth, then slot).</summary>
        public static void LivingChildren(World world, CharacterId parent, List<CharacterId> into)
        {
            if (into is null)
            {
                throw new ArgumentNullException(nameof(into));
            }

            into.Clear();
            ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, parent);
            for (int i = 0; i < kids.Length; i++)
            {
                if (world.Characters.Get(kids[i]).IsAlive)
                {
                    into.Add(kids[i]);
                }
            }

            SortByAge(world, into);
        }

        /// <summary>Sorts characters oldest first; ties by slot index (total order).</summary>
        public static void SortByAge(World world, List<CharacterId> list)
        {
            if (list is null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            // Insertion sort: lists are short and the order must not depend on the runtime's sort.
            for (int i = 1; i < list.Count; i++)
            {
                CharacterId x = list[i];
                GameDate bx = world.Characters.Get(x).Birth;
                int j = i - 1;
                while (j >= 0 && Older(world, x, bx, list[j]))
                {
                    list[j + 1] = list[j];
                    j--;
                }

                list[j + 1] = x;
            }
        }

        private static bool Older(World world, CharacterId x, GameDate bx, CharacterId y)
        {
            GameDate by = world.Characters.Get(y).Birth;
            return bx < by || (bx == by && x.Index < y.Index);
        }

        /// <summary>Date of the most recent birth among the children of <paramref name="mother"/>; null when none.</summary>
        public static GameDate? LastChildBirth(World world, CharacterId mother)
        {
            GameDate? last = null;
            ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, mother);
            for (int i = 0; i < kids.Length; i++)
            {
                ref CharacterRow k = ref world.Characters.Get(kids[i]);
                if (k.Mother == mother && (last == null || k.Birth > last.Value))
                {
                    last = k.Birth;
                }
            }

            return last;
        }
    }
}
