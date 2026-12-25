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
    /// The planned outcome of a succession (05 §9.5 «Если я умру сейчас»): the law that decided it, the heirs in order and
    /// the new holder of every title. <see cref="Succession.Preview"/> builds it without touching the world;
    /// <see cref="Succession.OnDeath"/> builds the same plan and applies it, so the preview always matches the result
    /// (DYN-02 acceptance).
    /// </summary>
    public sealed class SuccessionPlan
    {
        internal SuccessionPlan(CharacterId dead)
        {
            Dead = dead;
        }

        /// <summary>The character whose succession this is.</summary>
        public CharacterId Dead { get; }

        /// <summary>Succession law of the primary title (the default rule for a landless character).</summary>
        public SuccessionLaw Law { get; internal set; }

        /// <summary>Gender law of the primary title.</summary>
        public GenderLaw Gender { get; internal set; }

        /// <summary>How the titles found their holders.</summary>
        public SuccessionRoute Route { get; internal set; }

        /// <summary>Heirs in order (the first is the main heir); empty when the titles escheat or become vacant.</summary>
        public List<CharacterId> Heirs { get; } = new List<CharacterId>();

        /// <summary>The main recipient: the first heir, the liege, the elected vassal; none when nobody takes the realm.</summary>
        public CharacterId Main { get; internal set; }

        /// <summary>Titles of the dead, highest tier first (the first is the primary title).</summary>
        public List<TitleId> Titles { get; } = new List<TitleId>();

        /// <summary>New holder of <see cref="Titles"/>[i]; none when the title becomes vacant.</summary>
        public List<CharacterId> To { get; } = new List<CharacterId>();

        /// <summary>The primary title (none for a landless character).</summary>
        public TitleId Primary => Titles.Count > 0 ? Titles[0] : TitleId.None;

        /// <summary>The planned holder of <paramref name="title"/> (none when it is not a title of the dead or becomes vacant).</summary>
        public CharacterId HolderOf(TitleId title)
        {
            int i = Titles.IndexOf(title);
            return i >= 0 ? To[i] : CharacterId.None;
        }
    }

    /// <summary>
    /// Succession on death (DYN-02, 05 §9.1–§9.2). The law and gender law of the primary title of the dead decide the
    /// heirs of all his titles (a realm has one law; vassals inherit by the laws of their own titles):
    /// <list type="bullet">
    /// <item>«Раздел» (<see cref="SuccessionLaw.Partition"/>): the family order of 05 §9.1 step 1 (children, the eldest
    /// child's line, siblings, uncles and aunts, the nearest member of the dynasty), all share by steps 2–6;</item>
    /// <item>«Старший наследник» (<see cref="SuccessionLaw.Primogeniture"/>): the first of that order takes everything;</item>
    /// <item>«Лествица» (<see cref="SuccessionLaw.Seniority"/>): the eldest member of the dynasty by the gender law takes
    /// everything; without one, the first of the family order.</item>
    /// </list>
    /// Clerics never inherit. Without any heir the titles escheat to the living liege; without one, each goes to the holder
    /// of the closest de jure title above; what is left goes to a vassal elected by the great vassals of the dead (or by the
    /// holders of the titles de jure inside his realm) [ИГРА]; under «Мужская линия» the female line comes last [ИГРА];
    /// only then a title becomes vacant. Deterministic: heirs and titles are ordered by total orders ending with the slot.
    /// </summary>
    public static class Succession
    {
        /// <summary>Heirs of <paramref name="dead"/> by the law of the primary title, in order (empty when none).</summary>
        public static List<CharacterId> Heirs(World world, CharacterId dead) => Preview(world, dead).Heirs;

        /// <summary>
        /// Plans the succession of <paramref name="dead"/> without changing the world (05 §9.5 «Если я умру сейчас»).
        /// Works for a living character (the preview) and for one whose dead flag is already set (the real succession);
        /// both give the same plan.
        /// </summary>
        /// <param name="world">World.</param>
        /// <param name="dead">The character whose succession is planned.</param>
        /// <param name="rules">Succession tables for the fallbacks; null uses <see cref="SuccessionTables.Defaults"/>.</param>
        public static SuccessionPlan Preview(World world, CharacterId dead, SuccessionTables? rules = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            rules ??= SuccessionTables.Defaults;
            var plan = new SuccessionPlan(dead);
            ReadOnlySpan<TitleId> span = world.Indexes.TitlesOf(world, dead);
            for (int i = 0; i < span.Length; i++)
            {
                plan.Titles.Add(span[i]);
            }

            SortTitles(world, plan.Titles);
            SuccessionRule rule = rules.Default;
            if (plan.Titles.Count > 0)
            {
                ref TitleRow primary = ref world.Titles.Get(plan.Titles[0]);
                rule = new SuccessionRule((SuccessionLaw)primary.SuccessionLaw, (GenderLaw)primary.GenderLaw);
            }

            plan.Law = rule.Law;
            plan.Gender = rule.Gender;
            plan.Route = SuccessionRoute.Law;
            FindHeirs(world, dead, plan);

            CharacterId deadLiege = world.Characters.Get(dead).Liege;
            deadLiege = deadLiege != dead && LifeRules.IsLiving(world, deadLiege) ? deadLiege : CharacterId.None;
            if (plan.Heirs.Count > 0)
            {
                plan.Main = plan.Heirs[0];
                Partition(world, plan);
                return plan;
            }

            // No heir: escheat (liege, then the holder above, then the election of a great vassal), else vacant.
            if (!deadLiege.IsNone)
            {
                plan.Route = SuccessionRoute.Liege;
                plan.Main = deadLiege;
                for (int i = 0; i < plan.Titles.Count; i++)
                {
                    plan.To.Add(deadLiege);
                }

                return plan;
            }

            bool any = false;
            bool left = false;
            for (int i = 0; i < plan.Titles.Count; i++)
            {
                // The overlord holds it directly, as «держание без известного держателя», 09 §C.0.3.
                CharacterId above = HolderAbove(world, plan.Titles[i], dead);
                plan.To.Add(above);
                any |= !above.IsNone;
                left |= above.IsNone;
            }

            plan.Route = any ? SuccessionRoute.DejureAbove : SuccessionRoute.Vacant;
            CharacterId taker = CharacterId.None;
            if (left && rules.VassalElection)
            {
                taker = Elect(world, dead, plan.Titles);
                plan.Route = taker.IsNone ? plan.Route : SuccessionRoute.Election;
            }

            if (left && taker.IsNone && plan.Gender == GenderLaw.MaleOnly)
            {
                var female = new List<CharacterId>();
                FamilyHeirs(world, dead, GenderLaw.MalePreference, female);
                taker = female.Count > 0 ? female[0] : CharacterId.None;
                plan.Route = taker.IsNone ? plan.Route : SuccessionRoute.FemaleLine;
            }

            if (!taker.IsNone)
            {
                plan.Main = taker;
                plan.Heirs.Add(taker);
                for (int i = 0; i < plan.To.Count; i++)
                {
                    if (plan.To[i].IsNone)
                    {
                        plan.To[i] = taker;
                    }
                }
            }

            return plan;
        }

        /// <summary>
        /// Passes the titles of <paramref name="dead"/> by <see cref="Preview"/> (05 §9.1 steps 2–6) and moves its vassals,
        /// courtiers, holdings, armies and treasury. Called by <see cref="LifeRules.Kill"/> after the dead flag is set.
        /// The treasury (gold or debt) is split among the heirs who receive titles by
        /// <see cref="Ceremonies.InheritTreasury"/> (11 §8.3, BAL-051); the main heir takes over the dead ruler's realm
        /// settings, МД12 and construction queue. With <paramref name="economy"/> the main heir then pays the funeral of a
        /// titled ruler (11 §6.6.6, <see cref="Ceremonies.PayFuneral"/>; [ИГРА, временно]: paid at once, refused at the
        /// debt limit), and the succession fallbacks come from <see cref="BalanceTables.Succession"/>.
        /// </summary>
        /// <param name="world">World.</param>
        /// <param name="dead">The dead character (dead flag already set).</param>
        /// <param name="date">Date of death.</param>
        /// <param name="log">Life journal, if any.</param>
        /// <param name="economy">Balance tables for the funeral and the succession fallbacks; null skips the funeral.</param>
        public static void OnDeath(World world, CharacterId dead, GameDate date, LifeLog? log, BalanceTables? economy = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            MK.Sim.Events.ReignRow reign = PlayerControl.ReignAtDeath(world, dead, date);
            bool titled = world.Indexes.TitlesOf(world, dead).Length > 0;
            SuccessionPlan plan = titled || world.Rulers.Contains(dead) ? Preview(world, dead, economy?.Succession) : new SuccessionPlan(dead);
            List<CharacterId> heirs = plan.Heirs;
            List<TitleId> held = plan.Titles;
            TitleTier deadTop = held.Count > 0 ? world.TopTier(dead) : TitleTier.None;
            CharacterId deadLiege = LifeRules.IsLiving(world, world.Characters.Get(dead).Liege) ? world.Characters.Get(dead).Liege : CharacterId.None;
            CharacterId main = plan.Main;
            VassalAutonomy deadAutonomy = world.Rulers.Contains(dead) ? world.Rulers.Get(dead).Autonomy : VassalAutonomy.Ordinary;
            TitleId termsTitle = world.Rulers.Contains(dead) ? world.Rulers.Get(dead).AutonomyTitle : TitleId.None;

            // Top tier held before the inheritance, per heir (decides who changes liege).
            var prevTop = new TitleTier[heirs.Count];
            for (int i = 0; i < heirs.Count; i++)
            {
                prevTop[i] = world.TopTier(heirs[i]);
            }

            var receivedTop = new TitleTier[heirs.Count];
            for (int i = 0; i < held.Count; i++)
            {
                world.SetTitleHolder(held[i], plan.To[i]);
                log?.Add(new LifeEvent(date, LifeEventKind.TitleTransfer, dead, plan.To[i], held[i]));
                int k = heirs.IndexOf(plan.To[i]);
                TitleTier tier = world.Titles.Get(held[i]).Tier;
                if (k >= 0 && tier > receivedTop[k])
                {
                    receivedTop[k] = tier;
                }
            }

            if (held.Count > 0)
            {
                log?.Add(new LifeEvent(date, LifeEventKind.Succession, dead, main, plan.Primary, (byte)((int)plan.Law | ((int)plan.Route << 4))));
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
                    CharacterId above = HolderAbove(world, pt, dead);
                    if (above != v && !above.IsNone && (heirs.Contains(above) || (heirs.Count == 0 && main.IsNone)))
                    {
                        liege = above;
                    }
                }

                // 20 §9.5: the death of the liege does not touch the terms of a vassal who passes to the heir.
                VassalAutonomy terms = world.Rulers.Contains(v) ? world.Rulers.Get(v).Autonomy : VassalAutonomy.Ordinary;
                TitleId ofTitle = world.Rulers.Contains(v) ? world.Rulers.Get(v).AutonomyTitle : TitleId.None;
                SetLiegeSafe(world, v, liege == v ? CharacterId.None : liege);
                if (terms != VassalAutonomy.Ordinary && !world.Characters.Get(v).Liege.IsNone)
                {
                    world.SetAutonomy(v, terms, ofTitle);
                }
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

            bool ownRealm = world.Rulers.Contains(main);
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

            for (int i = 0; i < plan.To.Count; i++)
            {
                if (!plan.To[i].IsNone)
                {
                    UpdatePrimary(world, plan.To[i]);
                }
            }

            // 20 §9.5: the terms of the dead vassal belong to a title (Cornwall) and pass with it to the heir who holds it from the
            // same liege, when it is his chief title or he has the chief title of the dead man too. An heir of a higher rank and an
            // escheat to the liege are ordinary, and so is everybody else who inherits.
            CharacterId next = world.Titles.Contains(termsTitle) ? world.Titles.Get(termsTitle).Holder : CharacterId.None;
            bool pass = deadAutonomy != VassalAutonomy.Ordinary && !deadLiege.IsNone && next != dead && world.Rulers.Contains(next)
                && world.Characters.Get(next).Liege == deadLiege
                && (world.Characters.Get(next).PrimaryTitle == termsTitle || world.Characters.Get(next).PrimaryTitle == plan.Primary);
            if (pass)
            {
                world.SetAutonomy(next, deadAutonomy, termsTitle);
            }

            if (world.Rulers.Contains(main) && !ownRealm && !(pass && next == main))
            {
                world.SetAutonomy(main, VassalAutonomy.Ordinary, TitleId.None);
            }

            // 17 §7.1: the player's flag follows the main heir (after the primary titles are settled).
            PlayerControl.HandOver(world, dead, plan, date, log, reign);
        }

        // The heirs of the plan by its law and gender law.
        private static void FindHeirs(World world, CharacterId dead, SuccessionPlan plan)
        {
            if (plan.Law == SuccessionLaw.EldestAdultOfHouse)
            {
                CharacterId adult = EldestAdultOfHouse(world, dead, plan.Gender);
                if (!adult.IsNone)
                {
                    plan.Heirs.Add(adult);
                    return;
                }
            }

            if (plan.Law == SuccessionLaw.Seniority)
            {
                CharacterId eldest = EldestOfDynasty(world, dead, plan.Gender);
                if (!eldest.IsNone)
                {
                    plan.Heirs.Add(eldest);
                    return;
                }
            }

            bool fromDynasty = FamilyHeirs(world, dead, plan.Gender, plan.Heirs);
            if (fromDynasty)
            {
                plan.Route = SuccessionRoute.Dynasty;
            }

            if (plan.Law != SuccessionLaw.Partition && plan.Heirs.Count > 1)
            {
                plan.Heirs.RemoveRange(1, plan.Heirs.Count - 1); // one heir takes everything
            }
        }

        /// <summary>
        /// 05 §9.1 step 1 with the gender law: living children, oldest first; otherwise the children of the eldest child's
        /// line (sons' lines first unless the law is «Равное»); otherwise siblings; otherwise paternal, then maternal uncles
        /// and aunts; otherwise the nearest living member of the dynasty (one heir). Returns true when the heir came from the
        /// dynasty clause.
        /// </summary>
        private static bool FamilyHeirs(World world, CharacterId dead, GenderLaw gender, List<CharacterId> heirs)
        {
            var tmp = new List<CharacterId>();
            ref CharacterRow d = ref world.Characters.Get(dead);

            // 1. Children.
            Eligible(world, world.Indexes.ChildrenOf(world, dead), dead, tmp);
            if (Admit(world, tmp, gender, heirs))
            {
                return false;
            }

            // 2. Grandchildren by the line of the eldest child (sons' lines first, then daughters').
            var children = new List<CharacterId>();
            ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, dead);
            for (int i = 0; i < kids.Length; i++)
            {
                children.Add(kids[i]);
            }

            LifeRules.SortByAge(world, children);
            int passes = gender == GenderLaw.Equal ? 1 : 2;
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    if (passes == 2 && world.Characters.Get(children[i]).IsFemale != (pass == 1))
                    {
                        continue;
                    }

                    Eligible(world, world.Indexes.ChildrenOf(world, children[i]), dead, tmp);
                    if (Admit(world, tmp, gender, heirs))
                    {
                        return false;
                    }
                }
            }

            // 3. Siblings (children of the father, or of the mother when the father is unknown).
            CharacterId parent = world.Characters.Contains(d.Father) ? d.Father : d.Mother;
            if (world.Characters.Contains(parent))
            {
                Eligible(world, world.Indexes.ChildrenOf(world, parent), dead, tmp);
                if (Admit(world, tmp, gender, heirs))
                {
                    return false;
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
                if (Admit(world, tmp, gender, heirs))
                {
                    return false;
                }
            }

            // 5. Nearest member of the dynasty: one heir by the gender law, then highest tier, then oldest.
            DynastyId dyn = LifeRules.DynastyOf(world, dead);
            if (dyn.IsNone)
            {
                return false;
            }

            CharacterId best = CharacterId.None;
            foreach (CharacterId id in world.Characters)
            {
                if (id == dead || !CanInherit(world, id) || LifeRules.DynastyOf(world, id) != dyn || !Allowed(world, id, gender))
                {
                    continue;
                }

                if (best.IsNone || Better(world, id, best, gender))
                {
                    best = id;
                }
            }

            if (best.IsNone)
            {
                return false;
            }

            heirs.Add(best);
            return true;
        }

        /// <summary>Age of majority for «Старший этелинг» (05 §5: совершеннолетие в 16 лет).</summary>
        public const int AdultAge = 16;

        // «Старший этелинг» [ИГРА]: the eldest adult living member of the house of the dead admitted by the gender law (men first
        // under male preference); none when the house has no adult. Ordered by birth, then the slot (total order).
        private static CharacterId EldestAdultOfHouse(World world, CharacterId dead, GenderLaw gender)
        {
            HouseId house = world.Characters.Get(dead).House;
            if (house.IsNone)
            {
                return CharacterId.None;
            }

            CharacterId best = CharacterId.None;
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (id == dead || c.House != house || !CanInherit(world, id) || !Allowed(world, id, gender) || LifeRules.Age(c, world.Date) < AdultAge)
                {
                    continue;
                }

                if (best.IsNone)
                {
                    best = id;
                    continue;
                }

                ref CharacterRow b = ref world.Characters.Get(best);
                if (gender == GenderLaw.MalePreference && c.IsFemale != b.IsFemale)
                {
                    best = c.IsFemale ? best : id;
                    continue;
                }

                if (c.Birth < b.Birth || (c.Birth == b.Birth && id.Index < best.Index))
                {
                    best = id;
                }
            }

            return best;
        }

        // «Лествица»: the eldest living member of the dynasty admitted by the gender law (men first under male preference).
        private static CharacterId EldestOfDynasty(World world, CharacterId dead, GenderLaw gender)
        {
            DynastyId dyn = LifeRules.DynastyOf(world, dead);
            if (dyn.IsNone)
            {
                return CharacterId.None;
            }

            CharacterId best = CharacterId.None;
            foreach (CharacterId id in world.Characters)
            {
                if (id == dead || !CanInherit(world, id) || LifeRules.DynastyOf(world, id) != dyn || !Allowed(world, id, gender))
                {
                    continue;
                }

                ref CharacterRow c = ref world.Characters.Get(id);
                if (best.IsNone)
                {
                    best = id;
                    continue;
                }

                ref CharacterRow b = ref world.Characters.Get(best);
                if (gender == GenderLaw.MalePreference && c.IsFemale != b.IsFemale)
                {
                    best = c.IsFemale ? best : id;
                    continue;
                }

                if (c.Birth < b.Birth || (c.Birth == b.Birth && id.Index < best.Index))
                {
                    best = id;
                }
            }

            return best;
        }

        // [ИГРА] fallback after 05 §9.1 «Выборный стол» without opinions: the landed direct vassals of the dead — or, when he
        // has none, the holders of the titles de jure inside his duchies and kingdoms (the great men of the realm) — vote for
        // the strongest of themselves: highest tier, then the sum of skills, then prestige, then the eldest, then the slot.
        private static CharacterId Elect(World world, CharacterId dead, List<TitleId> titles)
        {
            CharacterId best = CharacterId.None;
            ReadOnlySpan<CharacterId> vs = world.Indexes.VassalsOf(world, dead);
            for (int i = 0; i < vs.Length; i++)
            {
                CharacterId v = vs[i];
                if (v != dead && CanInherit(world, v) && world.Indexes.TitlesOf(world, v).Length > 0 && (best.IsNone || Stronger(world, v, best)))
                {
                    best = v;
                }
            }

            if (!best.IsNone)
            {
                return best;
            }

            foreach (TitleId t in world.Titles)
            {
                CharacterId h = world.Titles.Get(t).Holder;
                if (h == dead || h.IsNone || !CanInherit(world, h) || (!best.IsNone && !Stronger(world, h, best)))
                {
                    continue;
                }

                for (int i = 0; i < titles.Count; i++)
                {
                    if (world.Titles.Get(titles[i]).Tier > TitleTier.County && IsDejureInside(world, t, titles[i]))
                    {
                        best = h;
                        break;
                    }
                }
            }

            return best;
        }

        private static bool Stronger(World world, CharacterId a, CharacterId b)
        {
            TitleTier ta = world.TopTier(a);
            TitleTier tb = world.TopTier(b);
            if (ta != tb)
            {
                return ta > tb;
            }

            int sa = Skills(world.Characters.Get(a));
            int sb = Skills(world.Characters.Get(b));
            if (sa != sb)
            {
                return sa > sb;
            }

            Fx pa = world.Rulers.Contains(a) ? world.Rulers.Get(a).Prestige : Fx.Zero;
            Fx pb = world.Rulers.Contains(b) ? world.Rulers.Get(b).Prestige : Fx.Zero;
            if (pa != pb)
            {
                return pa > pb;
            }

            GameDate ba = world.Characters.Get(a).Birth;
            GameDate bb = world.Characters.Get(b).Birth;
            return ba < bb || (ba == bb && a.Index < b.Index);
        }

        private static int Skills(in CharacterRow c) => c.Diplomacy + c.Martial + c.Stewardship + c.Intrigue + c.Learning + c.Prowess;

        /// <summary>Highest tier first; then more counties of the dead's domain de jure inside; then slot.</summary>
        private static void SortTitles(World world, List<TitleId> titles)
        {
            var size = new int[titles.Count];
            for (int i = 0; i < titles.Count; i++)
            {
                for (int c = 0; c < titles.Count; c++)
                {
                    if (world.Titles.Get(titles[c]).Tier == TitleTier.County && IsDejureInside(world, titles[c], titles[i]))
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

        // 05 §9.1 steps 2–5 over the sorted titles of the plan; fills plan.To.
        private static void Partition(World world, SuccessionPlan plan)
        {
            List<TitleId> held = plan.Titles;
            List<CharacterId> heirs = plan.Heirs;
            var to = new CharacterId[held.Count];
            int n = heirs.Count;
            if (held.Count == 0)
            {
                return;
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
            // in step 3 (a duke's second duchy carries its counties to its heir).
            var carriers = new List<int>(mids);
            for (int i = 1; i < held.Count; i++)
            {
                if (world.Titles.Get(held[i]).Tier == top && top > TitleTier.County)
                {
                    carriers.Add(i);
                }
            }

            var counties = new int[n];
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

                to[i] = owner;
            }

            for (int i = 0; i < held.Count; i++)
            {
                if (!to[i].IsNone && world.Titles.Get(held[i]).Tier == TitleTier.County)
                {
                    counties[heirs.IndexOf(to[i])]++;
                }
            }

            // The other counties: the capital of the primary title to the first heir, the rest one by one to the heir
            // with the fewest counties so far, the first heir on ties (L-13: «по кругу» without leaving the first heir
            // with fewer counties than a junior one; [ИГРА] reading of 05 §9.1 step 5).
            CountyId capital = world.Titles.Get(held[0]).Capital;
            TitleId capitalTitle = world.Counties.Contains(capital) ? world.Counties.Get(capital).Title : TitleId.None;
            for (int i = 0; i < held.Count; i++)
            {
                if (to[i].IsNone && held[i] == capitalTitle)
                {
                    to[i] = heirs[0];
                    counties[0]++;
                }
            }

            for (int i = 0; i < held.Count; i++)
            {
                if (!to[i].IsNone || world.Titles.Get(held[i]).Tier != TitleTier.County)
                {
                    continue;
                }

                int pick = 0;
                for (int h = 1; h < n; h++)
                {
                    if (counties[h] < counties[pick])
                    {
                        pick = h;
                    }
                }

                to[i] = heirs[pick];
                counties[pick]++;
            }

            // Anything left (a lower title held without the matching tiers) goes to the first heir.
            for (int i = 0; i < to.Length; i++)
            {
                plan.To.Add(to[i].IsNone ? heirs[0] : to[i]);
            }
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

        // Holder of the closest de jure ancestor of `title` that someone living (other than `except`) holds.
        private static CharacterId HolderAbove(World world, TitleId title, CharacterId except)
        {
            TitleId cur = world.Titles.Get(title).DejureParent;
            int steps = 0;
            while (world.Titles.Contains(cur) && steps++ <= world.Titles.Count)
            {
                CharacterId h = world.Titles.Get(cur).Holder;
                if (h != except && LifeRules.IsLiving(world, h))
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

        private static bool Allowed(World world, CharacterId id, GenderLaw gender)
            => gender != GenderLaw.MaleOnly || !world.Characters.Get(id).IsFemale;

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

        // The gender law over one group of candidates (oldest first): «Предпочтение мужчин» — the men, or the women when
        // there are no men; «Мужская линия» — the men only; «Равное» — everyone. True when anyone is admitted.
        private static bool Admit(World world, List<CharacterId> candidates, GenderLaw gender, List<CharacterId> heirs)
        {
            heirs.Clear();
            if (gender == GenderLaw.Equal)
            {
                heirs.AddRange(candidates);
                return heirs.Count > 0;
            }

            int passes = gender == GenderLaw.MaleOnly ? 1 : 2;
            for (int pass = 0; pass < passes && heirs.Count == 0; pass++)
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

        private static bool Better(World world, CharacterId a, CharacterId b, GenderLaw gender)
        {
            ref CharacterRow ra = ref world.Characters.Get(a);
            ref CharacterRow rb = ref world.Characters.Get(b);
            if (gender != GenderLaw.Equal && ra.IsFemale != rb.IsFemale)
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
