using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Life
{
    /// <summary>
    /// Interim succession on death (until DYN-02, 08 Sp4): the «Раздел» algorithm of 05 §9.1, the default law
    /// of most cultures in 867, with the gender law «Предпочтение мужчин» (05 §9.2) for every title. Succession
    /// and gender laws stored on titles are not read yet. Clerics never inherit. Without any heir the titles
    /// escheat to the liege of the dead; without a liege, each title goes to the holder of the closest de jure
    /// title above it, or becomes vacant when there is none. Deterministic: heirs and titles
    /// are ordered by total orders ending with the slot index.
    /// </summary>
    public static class Succession
    {
        /// <summary>
        /// Heirs of <paramref name="dead"/> by 05 §9.1 step 1 with male preference: living children (sons, or
        /// daughters when there are no sons), oldest first; otherwise the children of the eldest child's line;
        /// otherwise siblings; otherwise paternal, then maternal uncles and aunts; otherwise the nearest living
        /// member of the dynasty (one heir: highest tier, then oldest). Clerics are skipped. Empty when none.
        /// </summary>
        public static List<CharacterId> Heirs(World world, CharacterId dead)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var heirs = new List<CharacterId>();
            var tmp = new List<CharacterId>();
            ref CharacterRow d = ref world.Characters.Get(dead);

            // 1. Children.
            Eligible(world, world.Indexes.ChildrenOf(world, dead), dead, tmp);
            if (Preferred(world, tmp, heirs))
            {
                return heirs;
            }

            // 2. Grandchildren by the line of the eldest child (sons' lines first, then daughters').
            var children = new List<CharacterId>();
            ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, dead);
            for (int i = 0; i < kids.Length; i++)
            {
                children.Add(kids[i]);
            }

            LifeRules.SortByAge(world, children);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    if (world.Characters.Get(children[i]).IsFemale != (pass == 1))
                    {
                        continue;
                    }

                    Eligible(world, world.Indexes.ChildrenOf(world, children[i]), dead, tmp);
                    if (Preferred(world, tmp, heirs))
                    {
                        return heirs;
                    }
                }
            }

            // 3. Siblings (children of the father, or of the mother when the father is unknown).
            CharacterId parent = world.Characters.Contains(d.Father) ? d.Father : d.Mother;
            if (world.Characters.Contains(parent))
            {
                Eligible(world, world.Indexes.ChildrenOf(world, parent), dead, tmp);
                if (Preferred(world, tmp, heirs))
                {
                    return heirs;
                }
            }

            // 4. Uncles and aunts: the father's siblings, then the mother's.
            CharacterId[] parents = { d.Father, d.Mother };
            foreach (CharacterId p in parents)
            {
                if (!world.Characters.Contains(p))
                {
                    continue;
                }

                ref CharacterRow pr = ref world.Characters.Get(p);
                CharacterId gp = world.Characters.Contains(pr.Father) ? pr.Father : pr.Mother;
                if (!world.Characters.Contains(gp))
                {
                    continue;
                }

                Eligible(world, world.Indexes.ChildrenOf(world, gp), p, tmp);
                if (Preferred(world, tmp, heirs))
                {
                    return heirs;
                }
            }

            // 5. Nearest member of the dynasty: one heir, men first, then highest tier, then oldest.
            DynastyId dyn = LifeRules.DynastyOf(world, dead);
            if (!dyn.IsNone)
            {
                CharacterId best = CharacterId.None;
                foreach (CharacterId id in world.Characters)
                {
                    if (id == dead || !CanInherit(world, id) || LifeRules.DynastyOf(world, id) != dyn)
                    {
                        continue;
                    }

                    if (best.IsNone || Better(world, id, best))
                    {
                        best = id;
                    }
                }

                if (!best.IsNone)
                {
                    heirs.Add(best);
                }
            }

            return heirs;
        }

        /// <summary>
        /// Passes the titles of <paramref name="dead"/> (05 §9.1 steps 2–6) and moves its vassals, courtiers,
        /// holdings, armies and treasury. Called by <see cref="LifeRules.Kill"/> after the dead flag is set.
        /// The treasury (gold or debt) is split among the heirs who receive titles by
        /// <see cref="Ceremonies.InheritTreasury"/> (11 §8.3, BAL-051); the main heir takes over the dead ruler's realm
        /// settings, МД12 and construction queue. With <paramref name="economy"/> the main heir then pays the funeral of a
        /// titled ruler (11 §6.6.6, <see cref="Ceremonies.PayFuneral"/>; [ИГРА, временно]: paid at once, refused at the
        /// debt limit).
        /// </summary>
        /// <param name="world">World.</param>
        /// <param name="dead">The dead character (dead flag already set).</param>
        /// <param name="date">Date of death.</param>
        /// <param name="log">Life journal, if any.</param>
        /// <param name="economy">Balance tables for the funeral; null skips it.</param>
        public static void OnDeath(World world, CharacterId dead, GameDate date, LifeLog? log, BalanceTables? economy = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var held = new List<TitleId>();
            ReadOnlySpan<TitleId> span = world.Indexes.TitlesOf(world, dead);
            for (int i = 0; i < span.Length; i++)
            {
                held.Add(span[i]);
            }

            List<CharacterId> heirs = held.Count > 0 || world.Rulers.Contains(dead) ? Heirs(world, dead) : new List<CharacterId>();
            TitleTier deadTop = held.Count > 0 ? world.TopTier(dead) : TitleTier.None;
            CharacterId deadLiege = LifeRules.IsLiving(world, world.Characters.Get(dead).Liege) ? world.Characters.Get(dead).Liege : CharacterId.None;
            CharacterId main = heirs.Count > 0 ? heirs[0] : deadLiege;

            // Top tier held before the inheritance, per heir (decides who changes liege).
            var prevTop = new TitleTier[heirs.Count];
            for (int i = 0; i < heirs.Count; i++)
            {
                prevTop[i] = world.TopTier(heirs[i]);
            }

            var receivedTop = new TitleTier[heirs.Count];
            if (held.Count > 0)
            {
                CharacterId[] to = Partition(world, held, heirs, main);
                for (int i = 0; i < held.Count; i++)
                {
                    world.SetTitleHolder(held[i], to[i]);
                    log?.Add(new LifeEvent(date, LifeEventKind.TitleTransfer, dead, to[i], held[i]));
                    int k = heirs.IndexOf(to[i]);
                    TitleTier tier = world.Titles.Get(held[i]).Tier;
                    if (k >= 0 && tier > receivedTop[k])
                    {
                        receivedTop[k] = tier;
                    }
                }
            }

            // Lieges of the heirs (05 §9.1 step 6).
            for (int i = 0; i < heirs.Count; i++)
            {
                CharacterId h = heirs[i];
                if (receivedTop[i] == TitleTier.None || (receivedTop[i] < prevTop[i] && world.Characters.Get(h).Liege != dead))
                {
                    continue;
                }

                CharacterId liege = deadLiege;
                if (i > 0 && InsideRealmOf(world, h, heirs[0]))
                {
                    liege = heirs[0];
                }

                SetLiegeSafe(world, h, liege);
                ref CharacterRow hr = ref world.Characters.Get(h);
                if (hr.Court == dead)
                {
                    hr.Court = CharacterId.None; // a landed heir of the court's lord holds his own court
                }
            }

            // Vassals of the dead: landed ones go to the heir holding the closest de jure title above them,
            // the others to the main heir (or the escheat target).
            var vassals = new List<CharacterId>();
            ReadOnlySpan<CharacterId> vs = world.Indexes.VassalsOf(world, dead);
            for (int i = 0; i < vs.Length; i++)
            {
                vassals.Add(vs[i]);
            }

            foreach (CharacterId v in vassals)
            {
                int hi = heirs.IndexOf(v);
                if (!world.Characters.Get(v).IsAlive || (hi >= 0 && receivedTop[hi] != TitleTier.None))
                {
                    continue;
                }

                CharacterId liege = main;
                TitleId pt = world.Characters.Get(v).PrimaryTitle;
                if (world.Titles.Contains(pt) && world.Titles.Get(pt).Holder == v)
                {
                    CharacterId above = HolderAbove(world, pt);
                    if (above != v && !above.IsNone && (heirs.Contains(above) || (heirs.Count == 0 && main.IsNone)))
                    {
                        liege = above;
                    }
                }

                SetLiegeSafe(world, v, liege == v ? CharacterId.None : liege);
            }

            // Courtiers of the dead move to the court of the main heir.
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (c.IsAlive && c.Court == dead)
                {
                    c.Court = main == id ? CharacterId.None : main;
                }
            }

            // Towns and temples owned by the dead.
            foreach (HoldingId hid in world.Holdings)
            {
                ref HoldingRow h = ref world.Holdings.Get(hid);
                if (h.Owner == dead)
                {
                    h.Owner = main;
                }
            }

            // Armies: commanders lose the command, armies of the dead pass to the main heir or are disbanded.
            var disband = new List<ArmyId>();
            foreach (ArmyId aid in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(aid);
                if (a.Commander == dead)
                {
                    a.Commander = CharacterId.None;
                }

                if (a.Owner == dead)
                {
                    if (main.IsNone)
                    {
                        disband.Add(aid);
                    }
                    else
                    {
                        a.Owner = main;
                    }
                }
            }

            foreach (ArmyId aid in disband)
            {
                world.Armies.Delete(aid);
            }

            MoveTreasury(world, dead, heirs, main, deadTop, economy);

            // Primary titles and the ruler flag of everyone whose holdings changed.
            UpdatePrimary(world, dead);
            foreach (CharacterId h in heirs)
            {
                UpdatePrimary(world, h);
            }

            if (!main.IsNone)
            {
                UpdatePrimary(world, main);
            }
        }

        /// <summary>Highest tier first; then more counties of the dead's domain de jure inside; then slot.</summary>
        private static void SortTitles(World world, List<TitleId> titles, List<TitleId> domain)
        {
            var size = new int[titles.Count];
            for (int i = 0; i < titles.Count; i++)
            {
                foreach (TitleId c in domain)
                {
                    if (world.Titles.Get(c).Tier == TitleTier.County && IsDejureInside(world, c, titles[i]))
                    {
                        size[i]++;
                    }
                }
            }

            for (int i = 1; i < titles.Count; i++)
            {
                TitleId x = titles[i];
                int sx = size[i];
                int j = i - 1;
                while (j >= 0 && Before(world, x, sx, titles[j], size[j]))
                {
                    titles[j + 1] = titles[j];
                    size[j + 1] = size[j];
                    j--;
                }

                titles[j + 1] = x;
                size[j + 1] = sx;
            }
        }

        private static bool Before(World world, TitleId a, int sa, TitleId b, int sb)
        {
            TitleTier ta = world.Titles.Get(a).Tier;
            TitleTier tb = world.Titles.Get(b).Tier;
            if (ta != tb)
            {
                return ta > tb;
            }

            return sa != sb ? sa > sb : a.Index < b.Index;
        }

        // 05 §9.1 steps 2–5. Returns the new holder of every title of `held` (same order as `held` after sorting).
        private static CharacterId[] Partition(World world, List<TitleId> held, List<CharacterId> heirs, CharacterId escheat)
        {
            SortTitles(world, held, new List<TitleId>(held));
            var to = new CharacterId[held.Count];
            int n = heirs.Count;
            if (n == 0)
            {
                // Escheat: to the liege of the dead; without one, to the holder of the closest de jure title
                // above (the overlord holds it directly, as «держание без известного держателя», 09 §C.0.3); else vacant.
                for (int i = 0; i < to.Length; i++)
                {
                    to[i] = escheat.IsNone ? HolderAbove(world, held[i]) : escheat;
                }

                return to;
            }

            TitleTier top = world.Titles.Get(held[0]).Tier;
            to[0] = heirs[0];

            // Step 3: other titles of the primary's tier, round robin from the second heir.
            int k = 0;
            for (int i = 1; i < held.Count; i++)
            {
                if (world.Titles.Get(held[i]).Tier == top)
                {
                    to[i] = heirs[(1 + k++) % n];
                }
            }

            // Step 4: duchies (kingdoms for an empire...) below the primary: the first heir takes at least half.
            var mids = new List<int>();
            for (int i = 1; i < held.Count; i++)
            {
                TitleTier t = world.Titles.Get(held[i]).Tier;
                if (t < top && t > TitleTier.County)
                {
                    mids.Add(i);
                }
            }

            int firstShare = (mids.Count + 1) / 2;
            for (int m = 0; m < mids.Count; m++)
            {
                to[mids[m]] = m < firstShare ? heirs[0] : heirs[(1 + (m - firstShare)) % n];
            }

            // Step 5: counties follow the heir of their closest de jure carrier — an inherited title above a
            // county other than the primary one: the titles of step 4 and those of the primary's tier given out
            // in step 3 (a duke's second duchy carries its counties to its heir); the others go round robin, the
            // capital of the primary title to the first heir.
            var carriers = new List<int>(mids);
            for (int i = 1; i < held.Count; i++)
            {
                if (world.Titles.Get(held[i]).Tier == top && top > TitleTier.County)
                {
                    carriers.Add(i);
                }
            }

            CountyId capital = world.Titles.Get(held[0]).Capital;
            TitleId capitalTitle = world.Counties.Contains(capital) ? world.Counties.Get(capital).Title : TitleId.None;
            int rr = 1;
            for (int i = 0; i < held.Count; i++)
            {
                if (!to[i].IsNone || world.Titles.Get(held[i]).Tier != TitleTier.County)
                {
                    continue;
                }

                CharacterId owner = CharacterId.None;
                TitleTier ownerTier = TitleTier.None;
                for (int m = 0; m < carriers.Count; m++)
                {
                    TitleTier t = world.Titles.Get(held[carriers[m]]).Tier;
                    if ((owner.IsNone || t < ownerTier) && IsDejureInside(world, held[i], held[carriers[m]]))
                    {
                        owner = to[carriers[m]];
                        ownerTier = t;
                    }
                }

                if (owner.IsNone)
                {
                    owner = held[i] == capitalTitle ? heirs[0] : heirs[rr++ % n];
                }

                to[i] = owner;
            }

            // Anything left (a lower title held without the matching tiers) goes to the first heir.
            for (int i = 0; i < to.Length; i++)
            {
                if (to[i].IsNone)
                {
                    to[i] = heirs[0];
                }
            }

            return to;
        }

        private static bool IsDejureInside(World world, TitleId inner, TitleId outer)
        {
            TitleId cur = world.Titles.Get(inner).DejureParent;
            int steps = 0;
            while (world.Titles.Contains(cur) && steps++ <= world.Titles.Count)
            {
                if (cur == outer)
                {
                    return true;
                }

                cur = world.Titles.Get(cur).DejureParent;
            }

            return false;
        }

        // Holder of the closest de jure ancestor of `title` that someone living holds.
        private static CharacterId HolderAbove(World world, TitleId title)
        {
            TitleId cur = world.Titles.Get(title).DejureParent;
            int steps = 0;
            while (world.Titles.Contains(cur) && steps++ <= world.Titles.Count)
            {
                CharacterId h = world.Titles.Get(cur).Holder;
                if (LifeRules.IsLiving(world, h))
                {
                    return h;
                }

                cur = world.Titles.Get(cur).DejureParent;
            }

            return CharacterId.None;
        }

        // 05 §9.1 step 6: a junior heir stays inside the realm of the first heir when one of its titles lies de jure
        // inside a highest-tier title of the first heir (not inside some lower title the first heir happens to hold).
        private static bool InsideRealmOf(World world, CharacterId junior, CharacterId first)
        {
            ReadOnlySpan<TitleId> mine = world.Indexes.TitlesOf(world, junior);
            ReadOnlySpan<TitleId> his = world.Indexes.TitlesOf(world, first);
            TitleTier top = world.TopTier(first);
            for (int i = 0; i < mine.Length; i++)
            {
                for (int j = 0; j < his.Length; j++)
                {
                    if (world.Titles.Get(his[j]).Tier == top && IsDejureInside(world, mine[i], his[j]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void SetLiegeSafe(World world, CharacterId id, CharacterId liege)
        {
            if (!liege.IsNone && (!LifeRules.IsLiving(world, liege) || LifeRules.WouldCycle(world, id, liege)))
            {
                liege = CharacterId.None;
            }

            world.SetLiege(id, liege);
        }

        private static void MoveTreasury(World world, CharacterId dead, List<CharacterId> heirs, CharacterId main, TitleTier deadTop, BalanceTables? economy)
        {
            if (!world.Rulers.Contains(dead))
            {
                return;
            }

            RulerRow row = world.Rulers.Get(dead);
            if (main.IsNone || !world.Characters.Contains(main) || (heirs.Count == 0 && !world.Rulers.Contains(main)))
            {
                world.Rulers.Remove(dead);
                return;
            }

            if (!world.Rulers.Contains(main))
            {
                // The main heir takes over the realm: government, contract, court, retinue, МД12, debt stage and
                // construction queue (11 §8.3); the gold is split below.
                world.Rulers.RemoveAt(main.Index);
                RulerRow taken = row;
                taken.RaisedLevy = 0;
                taken.Gold = Fx.Zero;
                world.Rulers.Add(main, taken);
            }

            var takers = new List<CharacterId> { main };
            for (int i = 1; i < heirs.Count; i++)
            {
                if (world.Indexes.TitlesOf(world, heirs[i]).Length > 0 && !takers.Contains(heirs[i]))
                {
                    if (!world.Rulers.Contains(heirs[i]))
                    {
                        world.EnsureRuler(heirs[i]).Government = row.Government;
                    }

                    takers.Add(heirs[i]);
                }
            }

            // Gold or debt passes in full (11 §8.3); on a partition in proportion to the heirs' income (BAL-051).
            Ceremonies.InheritTreasury(world, dead, takers);
            world.Rulers.Remove(dead);
            if (economy != null && heirs.Count > 0 && deadTop != TitleTier.None)
            {
                Ceremonies.PayFuneral(world, economy, main, deadTop, out _);
            }
        }

        private static void UpdatePrimary(World world, CharacterId id)
        {
            if (!world.Characters.Contains(id))
            {
                return;
            }

            ReadOnlySpan<TitleId> titles = world.Indexes.TitlesOf(world, id);
            ref CharacterRow c = ref world.Characters.Get(id);
            if (titles.Length == 0 || !c.IsAlive)
            {
                if (c.IsAlive)
                {
                    c.PrimaryTitle = TitleId.None;
                }

                c.Flags &= ~CharacterFlags.Ruler;
                return;
            }

            TitleTier top = world.TopTier(id);
            if (world.Titles.Contains(c.PrimaryTitle) && world.Titles.Get(c.PrimaryTitle).Holder == id && world.Titles.Get(c.PrimaryTitle).Tier == top)
            {
                c.Flags |= CharacterFlags.Ruler;
                return;
            }

            TitleId best = TitleId.None;
            for (int i = 0; i < titles.Length; i++)
            {
                if (world.Titles.Get(titles[i]).Tier == top && (best.IsNone || titles[i].Index < best.Index))
                {
                    best = titles[i];
                }
            }

            c.PrimaryTitle = best;
            c.Flags |= CharacterFlags.Ruler;
        }

        private static bool CanInherit(World world, CharacterId id)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            return c.IsAlive && (c.Flags & CharacterFlags.Clergy) == 0;
        }

        private static void Eligible(World world, ReadOnlySpan<CharacterId> from, CharacterId except, List<CharacterId> into)
        {
            into.Clear();
            for (int i = 0; i < from.Length; i++)
            {
                if (from[i] != except && CanInherit(world, from[i]))
                {
                    into.Add(from[i]);
                }
            }

            LifeRules.SortByAge(world, into);
        }

        // Male preference: the men of the list, or the women when there are no men. True when any.
        private static bool Preferred(World world, List<CharacterId> candidates, List<CharacterId> heirs)
        {
            heirs.Clear();
            for (int pass = 0; pass < 2 && heirs.Count == 0; pass++)
            {
                foreach (CharacterId c in candidates)
                {
                    if (world.Characters.Get(c).IsFemale == (pass == 1))
                    {
                        heirs.Add(c);
                    }
                }
            }

            return heirs.Count > 0;
        }

        private static bool Better(World world, CharacterId a, CharacterId b)
        {
            ref CharacterRow ra = ref world.Characters.Get(a);
            ref CharacterRow rb = ref world.Characters.Get(b);
            if (ra.IsFemale != rb.IsFemale)
            {
                return !ra.IsFemale;
            }

            TitleTier ta = world.TopTier(a);
            TitleTier tb = world.TopTier(b);
            if (ta != tb)
            {
                return ta > tb;
            }

            return ra.Birth < rb.Birth || (ra.Birth == rb.Birth && a.Index < b.Index);
        }
    }
}
