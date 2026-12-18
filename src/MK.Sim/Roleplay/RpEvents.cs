using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// The role-play extension of the «Вести» engine (18 §14.5, §18.4): actor binding, role-play conditions and effects, the price
    /// of the chosen option and the chronicle line. Called by <see cref="EventEngine"/> when <see cref="World.RoleplayEnabled"/>.
    /// </summary>
    public static class RpEvents
    {
        /// <summary>Actors of an instance (None-filled array when unbound).</summary>
        public static CharacterId[] ActorsOf(World w, int instance)
        {
            BindingRow? b = w.Roleplay.BindingOf(instance);
            var a = new CharacterId[5];
            if (b != null)
            {
                Array.Copy(b.Actors, a, 5);
            }

            return a;
        }

        /// <summary>Resolves a person reference: player (the owner), an actor, or a fixed person of the pack.</summary>
        public static CharacterId Resolve(World w, ActorRef r, CharacterId owner, CharacterId[] actors)
        {
            switch (r.Kind)
            {
                case 1: return owner;
                case 2: return r.Actor < actors.Length ? actors[r.Actor] : CharacterId.None;
                case 3: return EventEngine.ByKey(w, r.Key);
                default: return CharacterId.None;
            }
        }

        /// <summary>Records the actors of a new instance and the chain step.</summary>
        public static void Bound(World w, int instance, EventDef d, CharacterId[] actors)
        {
            var row = new BindingRow { Instance = instance, Def = d.Key };
            Array.Copy(actors, row.Actors, Math.Min(5, actors.Length));
            w.Roleplay.Bindings.Add(row);
            if (d.Chain != 0)
            {
                ChainRow c = w.Roleplay.EnsureChain(d.Chain);
                c.Step = (byte)d.ChainStep;
                c.Last = w.Date;
                c.Reign = (ushort)Rp.ReignNo(w);
                Array.Copy(actors, c.Actors, 5);
            }
        }

        // ------------------------------------------------------------------ binding (18 §8.5)

        /// <summary>
        /// Binds the actors of <paramref name="d"/> for <paramref name="owner"/>: fixed persons by key, chain actors from the previous
        /// node, roles from the circle by score with a 3:2:1 draw among the top three (<c>RPBIND</c>); one person, one role.
        /// Returns false when a required actor cannot be found.
        /// </summary>
        public static bool Bind(World w, EventDef d, CharacterId owner, RpCircle? circle, out CharacterId[] actors)
        {
            actors = new CharacterId[5];
            if (d.Actors.Count == 0)
            {
                return true;
            }

            ChainRow? chain = d.Chain != 0 ? w.Roleplay.ChainOf(d.Chain) : null;
            var used = new List<CharacterId> { owner };
            foreach (ActorSpec a in d.Actors)
            {
                CharacterId pick = CharacterId.None;
                if (a.Character != 0)
                {
                    pick = EventEngine.ByKey(w, a.Character);
                    if (pick.IsNone || used.Contains(pick))
                    {
                        return false;
                    }
                }
                else
                {
                    if (chain != null && d.ChainStep > 1 && a.Slot < 5 && Rp.Living(w, chain.Actors[a.Slot]) && !used.Contains(chain.Actors[a.Slot]) && Fits(w, a, owner, chain.Actors[a.Slot]))
                    {
                        pick = chain.Actors[a.Slot];
                    }
                    else
                    {
                        circle ??= RpCircle.Of(w, owner);
                        pick = ByRole(w, d, a, owner, circle, used);
                    }

                    if (pick.IsNone)
                    {
                        return false;
                    }
                }

                used.Add(pick);
                if (a.Slot >= 0 && a.Slot < 5)
                {
                    actors[a.Slot] = pick;
                }
            }

            return true;
        }

        private static CharacterId ByRole(World w, EventDef d, ActorSpec a, CharacterId owner, RpCircle circle, List<CharacterId> used)
        {
            List<CharacterId> pool = Candidates(w, a.Role ?? "courtier", owner, circle);
            var scored = new List<KeyValuePair<int, CharacterId>>();
            foreach (CharacterId c in pool)
            {
                if (used.Contains(c) || !Fits(w, a, owner, c))
                {
                    continue;
                }

                scored.Add(new KeyValuePair<int, CharacterId>(Score(w, a, owner, c, circle), c));
            }

            if (scored.Count == 0)
            {
                return CharacterId.None;
            }

            scored.Sort((x, y) => x.Key != y.Key ? y.Key.CompareTo(x.Key) : x.Value.CompareTo(y.Value));
            int n = Math.Min(3, scored.Count);
            int total = n == 1 ? 3 : n == 2 ? 5 : 6;
            Rng rng = Rng.For(w.Seed, Rp.StreamBind, d.Key, (ulong)w.Date.Days, (ulong)a.Slot);
            int roll = rng.NextInt(total);
            int idx = roll < 3 ? 0 : roll < 5 ? 1 : 2;
            return scored[Math.Min(idx, n - 1)].Value;
        }

        private static int Score(World w, ActorSpec a, CharacterId owner, CharacterId c, RpCircle circle)
        {
            int s = 0;
            if (a.Trait != null)
            {
                s += 10 * Rp.Depth(w, c, a.Trait);
            }
            else
            {
                PersonalityRow? p = w.Roleplay.PersonalityOf(c);
                if (p != null)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        s = Math.Max(s, 10 * p.Depth(i));
                    }
                }
            }

            s += Math.Abs(RoleplayOpinion.Total(w, c, owner)) / 5;
            if (circle.Contains(c))
            {
                s += 25;
            }

            if (Rp.AnyBond(w, owner, c) != null)
            {
                s += 20;
            }

            int mi = w.Roleplay.FirstMemoryOf(c, owner);
            if (mi < w.Roleplay.Memories.Count && w.Roleplay.Memories[mi].Holder == c && w.Roleplay.Memories[mi].Subject == owner)
            {
                s += 10;
            }

            DirectorState dir = w.Roleplay.Director;
            foreach (KeyValuePair<CharacterId, GameDate> e in dir.Echoes)
            {
                if (e.Key == c && e.Value >= w.Date)
                {
                    s += 20;
                }
            }

            foreach (KeyValuePair<CharacterId, GameDate> m in dir.LastMainActors)
            {
                if (m.Key == c && m.Value.AddDays(180) >= w.Date)
                {
                    s -= 40;
                }
            }

            return s;
        }

        /// <summary>Candidates of a role (§8.5) from the circle; sorted by id.</summary>
        public static List<CharacterId> Candidates(World w, string role, CharacterId owner, RpCircle circle)
        {
            var list = new List<CharacterId>();
            ref CharacterRow o = ref w.Characters.Get(owner);
            switch (role)
            {
                case "spouse":
                    if (Rp.Living(w, o.PrimarySpouse))
                    {
                        list.Add(o.PrimarySpouse);
                    }

                    break;
                case "heir":
                case "child":
                case "ward":
                case "sibling":
                    foreach (CharacterId c in circle.House)
                    {
                        ref CharacterRow r = ref w.Characters.Get(c);
                        bool own = r.Father == owner || r.Mother == owner;
                        bool sib = (!o.Father.IsNone && r.Father == o.Father) || (!o.Mother.IsNone && r.Mother == o.Mother);
                        int age = Rp.Age(w, c);
                        if ((role == "heir" && own && (r.Flags & CharacterFlags.Female) == 0)
                            || (role == "child" && own && age < 16)
                            || (role == "ward" && !own && age < 16 && c != o.PrimarySpouse)
                            || (role == "sibling" && sib))
                        {
                            list.Add(c);
                        }
                    }

                    if (role == "heir" && list.Count > 1)
                    {
                        // The eldest son.
                        LifeRules.SortByAge(w, list);
                        list.RemoveRange(1, list.Count - 1);
                    }

                    if (role == "ward")
                    {
                        foreach (CharacterId c in circle.Court)
                        {
                            if (Rp.Age(w, c) < 16)
                            {
                                list.Add(c);
                            }
                        }
                    }

                    break;
                case "vassal":
                case "ealdorman":
                    list.AddRange(circle.Vassals);
                    break;
                case "thegn":
                    foreach (CharacterId c in circle.Court)
                    {
                        if (!w.Characters.Get(c).IsFemale)
                        {
                            list.Add(c);
                        }
                    }

                    if (list.Count == 0)
                    {
                        list.AddRange(circle.Vassals);
                    }

                    break;
                case "bishop":
                case "cleric":
                    list.AddRange(circle.Clergy);
                    break;
                case "friend":
                    foreach (CharacterId c in circle.All())
                    {
                        if (w.Roleplay.BondOf(owner, c, Rp.Friend) != null || w.Roleplay.BondOf(owner, c, Rp.Confidant) != null)
                        {
                            list.Add(c);
                        }
                    }

                    break;
                case "guest":
                    list.AddRange(circle.Guests);
                    break;
                default:
                    list.AddRange(circle.Court);
                    if (list.Count == 0)
                    {
                        list.AddRange(circle.Vassals);
                    }

                    break;
            }

            list.Sort((a, b) => a.CompareTo(b));
            return list;
        }

        private static bool Fits(World w, ActorSpec a, CharacterId owner, CharacterId c)
        {
            if (!Rp.Living(w, c))
            {
                return false;
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            int age = Rp.Age(w, c);
            if ((a.MinAge >= 0 && age < a.MinAge) || (a.MaxAge >= 0 && age > a.MaxAge))
            {
                return false;
            }

            if (a.Sex == 'm' && r.IsFemale)
            {
                return false;
            }

            if (a.Sex == 'f' && !r.IsFemale)
            {
                return false;
            }

            if (a.Trait != null && !Rp.HasTrait(w, c, a.Trait))
            {
                return false;
            }

            if (a.NotTrait != null && Rp.HasTrait(w, c, a.NotTrait))
            {
                return false;
            }

            if (a.Thread != null && !HasArc(w, owner, c, a.Thread))
            {
                return false;
            }

            if (a.MinOpinion != int.MinValue || a.MaxOpinion != int.MaxValue)
            {
                int op = RoleplayOpinion.Total(w, c, owner);
                if (op < a.MinOpinion || op > a.MaxOpinion)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HasArc(World w, CharacterId x, CharacterId y, string arc)
        {
            int ai = Rp.ArcIndex(arc);
            RoleplayState.Order(x, y, out CharacterId a, out CharacterId b);
            List<BondRow> bonds = w.Roleplay.Bonds;
            for (int i = w.Roleplay.FirstBond(a, b); i < bonds.Count && bonds[i].A == a && bonds[i].B == b; i++)
            {
                if (bonds[i].Arc == ai || (ai < 0 && Rp.BondWords[bonds[i].Kind] == arc))
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ conditions (18 §18.4.2)

        /// <summary>Tests a role-play condition; null when <paramref name="c"/> is not a role-play word.</summary>
        public static bool? Condition(World w, EventTermDef c, CharacterId owner, CharacterId[] actors)
        {
            GameDate date = w.Date;
            switch (c.Kind)
            {
                case "player_is":
                {
                    CharacterId x = EventEngine.ByKey(w, c.Character);
                    return !x.IsNone && x == owner;
                }

                case "dead":
                    return c.Character != 0 && EventEngine.ByKey(w, c.Character).IsNone && WasEver(w, c.Character);
                case "married":
                {
                    CharacterId x = EventEngine.ByKey(w, c.Character);
                    return !x.IsNone && Rp.Living(w, w.Characters.Get(x).PrimarySpouse);
                }

                case "fired":
                    return Fired(w, Rp.Key(c.Str("event") ?? string.Empty), -1);
                case "chose":
                {
                    ulong key = Rp.Key(c.Str("event") ?? string.Empty);
                    EventDef? d = w.EventCatalog.Find(key);
                    int opt = d == null ? -2 : OptionIndex(d, c.Str("option"));
                    return opt >= 0 && Fired(w, key, opt);
                }

                case "age_at_least":
                {
                    CharacterId x = Resolve(w, c.Ref("who"), owner, actors);
                    return Rp.Living(w, x) && Rp.Age(w, x) >= c.Int("years");
                }

                case "opinion_below":
                {
                    CharacterId x = Resolve(w, c.Ref("of"), owner, actors);
                    return Rp.Living(w, x) && RoleplayOpinion.Total(w, x, owner) < c.Int("amount");
                }

                case "thread":
                {
                    CharacterId x = Resolve(w, c.Ref("with"), owner, actors);
                    if (!Rp.Living(w, x))
                    {
                        return false;
                    }

                    BondRow? b = ArcBond(w, owner, x, c.Str("arc") ?? string.Empty);
                    if (b == null)
                    {
                        return false;
                    }

                    return b.Tension >= c.Int("min_tension", -1000) && b.Tension <= c.Int("max_tension", 1000);
                }

                case "discord_at_least":
                    return (w.Roleplay.InnerOf(owner)?.Stress ?? 0) >= c.Int("amount");
                case "discord_below":
                    return (w.Roleplay.InnerOf(owner)?.Stress ?? 0) < c.Int("amount");
                case "integrity_below":
                    return (w.Roleplay.InnerOf(owner)?.Integrity ?? 50) < c.Int("amount");
                case "integrity":
                    return (w.Roleplay.InnerOf(owner)?.Integrity ?? 50) >= c.Int("amount");
                case "has_trait":
                {
                    CharacterId x = Resolve(w, c.Ref("who"), owner, actors);
                    return Rp.Living(w, x) && Rp.HasTrait(w, x, c.Str("trait") ?? string.Empty);
                }

                case "reign_days_at_most":
                    return date - w.Roleplay.Reign.Start <= c.Int("days");
                case "season":
                {
                    string s = c.Str("season") ?? string.Empty;
                    int m = date.Month;
                    string now = m >= 3 && m <= 5 ? "spring" : m >= 6 && m <= 8 ? "summer" : m >= 9 && m <= 11 ? "autumn" : "winter";
                    return s == now;
                }

                case "has_bond":
                {
                    CharacterId x = Resolve(w, c.Ref("with"), owner, actors);
                    int k = Array.IndexOf(Rp.BondWords, c.Str("bond") ?? string.Empty);
                    return Rp.Living(w, x) && k >= 0 && w.Roleplay.BondOf(owner, x, k) != null;
                }

                case "has_secret":
                {
                    CharacterId about = Resolve(w, c.Ref("about"), owner, actors);
                    CharacterId by = c.Str("known_by") == null ? owner : Resolve(w, c.Ref("known_by"), owner, actors);
                    foreach (SecretRow s in w.Roleplay.Secrets)
                    {
                        if (s.About == about && s.IsKnownBy(by) && !s.Revealed)
                        {
                            return true;
                        }
                    }

                    return false;
                }

                case "scheme_against_player":
                    foreach (SchemeRow s in w.Roleplay.Schemes)
                    {
                        if (s.Target == owner && SchemeKinds.IsHostile(s.Kind))
                        {
                            return true;
                        }
                    }

                    return false;
                case "child_age":
                {
                    int min = c.Int("min");
                    int max = c.Int("max", 99);
                    foreach (CharacterId id in w.Characters)
                    {
                        ref CharacterRow r = ref w.Characters.Get(id);
                        if ((r.Father == owner || r.Mother == owner) && Rp.Living(w, id))
                        {
                            int age = Rp.Age(w, id);
                            if (age >= min && age <= max)
                            {
                                return true;
                            }
                        }
                    }

                    return false;
                }

                case "has_coping":
                    return (w.Roleplay.InnerOf(owner)?.Coping ?? 0) != 0;
                case "has_vow":
                {
                    VowRow? v = w.Roleplay.VowOf(owner);
                    string? which = c.Str("vow");
                    return v != null && v.State == VowState.Active && (which == null || VowCatalog.Find(which)?.Key == v.Vow);
                }

                case "vow_milestone":
                {
                    VowRow? v = w.Roleplay.VowOf(owner);
                    int step = c.Int("step", 1);
                    return v != null && VowCatalog.Find(c.Str("vow"))?.Key == v.Vow && step >= 1 && (v.Milestones & (1 << (step - 1))) != 0;
                }

                case "place":
                {
                    CountyId loc = w.Characters.Get(owner).Location;
                    string p = c.Str("place") ?? string.Empty;
                    if (p == "coast")
                    {
                        return w.EventCatalog.IsCoastal(loc);
                    }

                    if (p == "domain")
                    {
                        return w.Counties.Contains(loc) && WarQueries.CountyHolder(w, loc) == owner;
                    }

                    return w.Counties.Contains(loc) && WarQueries.CountyHolder(w, loc) != owner;
                }

                default:
                    return null;
            }
        }

        private static bool WasEver(World w, ulong key)
        {
            foreach (CharacterId id in w.Characters)
            {
                if (w.Characters.Get(id).ContentKey == key)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether the «Весть» <paramref name="key"/> fired (and option <paramref name="option"/> chosen when ≥ 0) in the history.</summary>
        public static bool Fired(World w, ulong key, int option)
        {
            List<EventRecordRow> h = w.Events.History;
            for (int i = 0; i < h.Count; i++)
            {
                if (h[i].Def == key && (option < 0 || (h[i].Option == option && h[i].Skipped != 0xFF)))
                {
                    return true;
                }
            }

            if (option < 0)
            {
                for (int i = 0; i < w.Events.Active.Count; i++)
                {
                    if (w.Events.Active[i].Def == key)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Index of option <paramref name="id"/> (−1 when none).</summary>
        public static int OptionIndex(EventDef d, string? id)
        {
            for (int i = 0; i < d.Options.Count; i++)
            {
                if (d.Options[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        private static BondRow? ArcBond(World w, CharacterId x, CharacterId y, string arc)
        {
            int ai = Rp.ArcIndex(arc);
            RoleplayState.Order(x, y, out CharacterId a, out CharacterId b);
            List<BondRow> bonds = w.Roleplay.Bonds;
            for (int i = w.Roleplay.FirstBond(a, b); i < bonds.Count && bonds[i].A == a && bonds[i].B == b; i++)
            {
                if (bonds[i].Arc == ai)
                {
                    return bonds[i];
                }
            }

            int kind = Rp.KindOfArc(arc, 0);
            return kind >= 0 ? w.Roleplay.BondOf(x, y, kind) : null;
        }

        // ------------------------------------------------------------------ effects (18 §18.4.3)

        /// <summary>Applies a role-play effect; null when <paramref name="t"/> is not a role-play word.</summary>
        public static bool? Effect(World w, EventDef d, int option, int term, CharacterId owner, CharacterId[] actors, EventTermDef t)
        {
            switch (t.Kind)
            {
                case "memory":
                {
                    CharacterId holder = Resolve(w, t.Ref("holder"), owner, actors);
                    CharacterId subject = Resolve(w, t.Ref("subject"), owner, actors);
                    if (!Rp.Living(w, holder) || subject.IsNone)
                    {
                        return false;
                    }

                    int kind = MemoryKinds.IndexOf(t.Str("mem"));
                    int? valence = t.Str("valence") != null ? t.Int("valence") : (int?)null;
                    MemoryClass? cls = ClassOf(t.Str("class"));
                    MemoryRow? m = Rp.AddMemory(w, holder, subject, kind < 0 ? MemoryRow.FreeKind : kind, valence, cls, d.Key, option, term);
                    string? witness = t.Str("witness");
                    if (witness != null && m != null)
                    {
                        int n = 0;
                        foreach (CharacterId c in RpCircle.Of(w, owner).All())
                        {
                            if (n >= 4)
                            {
                                break;
                            }

                            if (c != holder && c != subject && Rp.Adult(w, c) && Rp.HasTrait(w, c, witness))
                            {
                                Rp.AddMemory(w, c, subject, m.Kind, m.Valence, m.Class, d.Key, option, term);
                                n++;
                            }
                        }
                    }

                    return true;
                }

                case "thread":
                {
                    CharacterId x = Resolve(w, t.Ref("with"), owner, actors);
                    string arc = t.Str("arc") ?? string.Empty;
                    if (!Rp.Living(w, x) || x == owner)
                    {
                        return false;
                    }

                    int tension = t.Int("tension");
                    BondRow? b = ArcBond(w, owner, x, arc);
                    if (b != null)
                    {
                        b.Tension = (short)RpMath.Clamp(b.Tension + tension, -100, 100);
                        b.ArcStep = (byte)((b.ArcStep & 0xF0) | Math.Min(15, b.Step + 1));
                        if (b.Kind == Rp.Friend && b.Tension >= 60)
                        {
                            Rp.AddBond(w, owner, x, Rp.Confidant, b.Tension, b.Arc, b.Step);
                        }

                        return true;
                    }

                    int kind = Rp.KindOfArc(arc, tension);
                    return Rp.AddBond(w, owner, x, kind, tension, Rp.ArcIndex(arc), 1) != null;
                }

                case "bond_tension":
                {
                    CharacterId x = Resolve(w, t.Ref("with"), owner, actors);
                    BondRow? b = Rp.Living(w, x) ? Rp.AnyBond(w, owner, x) : null;
                    if (b == null)
                    {
                        return false;
                    }

                    b.Tension = (short)RpMath.Clamp(b.Tension + t.Int("amount"), -100, 100);
                    return true;
                }

                case "discord":
                    if (t.A < 0)
                    {
                        Rp.AddStress(w, owner, t.A, true);
                    }
                    else
                    {
                        Rp.AddStress(w, owner, t.A);
                    }

                    return true;
                case "integrity":
                    Rp.AddIntegrity(w, owner, t.A);
                    return true;
                case "trait_xp":
                {
                    PersonalityRow? p = w.Roleplay.PersonalityOf(owner);
                    int slot = p?.SlotOf(w.RpContent.Traits.IndexOf(t.Str("trait"))) ?? -1;
                    if (slot < 0)
                    {
                        return false;
                    }

                    p!.Exp[slot] = (byte)RpMath.Clamp(p.Exp[slot] + t.A, 0, 40);
                    return true;
                }

                case "add_trait":
                case "remove_trait":
                {
                    CharacterId who = Resolve(w, t.Ref("who"), owner, actors);
                    if (!Rp.Living(w, who))
                    {
                        return false;
                    }

                    return SetTrait(w, who, t.Str("trait") ?? string.Empty, t.Kind == "add_trait");
                }

                case "secret":
                {
                    CharacterId about = Resolve(w, t.Ref("about"), owner, actors);
                    CharacterId by = t.Str("known_by") == null ? owner : Resolve(w, t.Ref("known_by"), owner, actors);
                    int kind = Array.IndexOf(SecretKinds.All, t.Str("secret") ?? string.Empty);
                    if (!Rp.Living(w, about) || kind < 0)
                    {
                        return false;
                    }

                    SecretRow s = Secrets.Create(w, about, kind);
                    s.AddKnower(by);
                    return true;
                }

                case "reveal_secret":
                {
                    CharacterId about = Resolve(w, t.Ref("about"), owner, actors);
                    CharacterId to = t.Str("to") == null ? owner : Resolve(w, t.Ref("to"), owner, actors);
                    foreach (SecretRow s in w.Roleplay.Secrets)
                    {
                        if (s.About == about && !s.Revealed)
                        {
                            s.AddKnower(to);
                            return true;
                        }
                    }

                    return false;
                }

                case "hook":
                {
                    CharacterId holder = Resolve(w, t.Ref("holder"), owner, actors);
                    CharacterId over = Resolve(w, t.Ref("over"), owner, actors);
                    if (!Rp.Living(w, holder) || !Rp.Living(w, over) || holder == over)
                    {
                        return false;
                    }

                    w.Roleplay.AddHook(holder, over, t.Str("strength") == "strong", w.Date, 0);
                    return true;
                }

                case "leave_court":
                {
                    CharacterId who = Resolve(w, t.Ref("who"), owner, actors);
                    if (!Rp.Living(w, who) || who == owner || !w.Characters.Get(who).PrimaryTitle.IsNone)
                    {
                        return false;
                    }

                    w.Characters.Get(who).Court = CharacterId.None;
                    return true;
                }

                case "chronicle":
                {
                    EventOptionDef o = d.Options[option];
                    w.RpLog.Annal(w.Date, owner, CharacterId.None, t.Str("text_ru") ?? string.Empty, o.AsHistory, d.Historical && !o.AsHistory && HasHistoryOption(d), t.Int("weight", 1), d.Key, Rp.ReignNo(w));
                    return true;
                }

                case "vow":
                    return VowSystem.Take(w, owner, VowCatalog.Find(t.Str("vow")), true);
                case "trait_weight":
                {
                    CharacterId who = Resolve(w, t.Ref("who"), owner, actors);
                    int ti = w.RpContent.Traits.IndexOf(t.Str("trait"));
                    if (!Rp.Living(w, who) || ti < 0)
                    {
                        return false;
                    }

                    ChildWeightsRow cw = w.Roleplay.EnsureChild(who);
                    cw.Weight[ti] = (short)Math.Max(0, cw.Weight[ti] + t.Int("amount"));
                    return true;
                }

                case "edu_points":
                {
                    CharacterId who = Resolve(w, t.Ref("who"), owner, actors);
                    if (!Rp.Living(w, who))
                    {
                        return false;
                    }

                    ChildWeightsRow cw = w.Roleplay.EnsureChild(who);
                    cw.EduPoints = (byte)RpMath.Clamp(cw.EduPoints + t.Int("amount"), 0, 15);
                    return true;
                }

                case "start_scheme":
                {
                    CharacterId target = Resolve(w, t.Ref("target"), owner, actors);
                    CharacterId by = t.Str("owner") == null ? owner : Resolve(w, t.Ref("owner"), owner, actors);
                    int kind = SchemeKinds.IndexOf(t.Str("scheme"));
                    return kind >= 0 && SchemeSystem.Start(w, by, target, CharacterId.None, kind) == null;
                }

                case "byname":
                    Discord.GiveByname(w, owner);
                    return true;
                default:
                    return null;
            }
        }

        private static bool HasHistoryOption(EventDef d)
        {
            foreach (EventOptionDef o in d.Options)
            {
                if (o.AsHistory)
                {
                    return true;
                }
            }

            return false;
        }

        private static MemoryClass? ClassOf(string? s)
        {
            switch (s)
            {
                case "eternal": return MemoryClass.Eternal;
                case "long": return MemoryClass.Long;
                case "short": return MemoryClass.Short;
                default: return null;
            }
        }

        /// <summary>Adds or removes a trait: personality traits occupy slots, others are bits (coping in step with Inner).</summary>
        public static bool SetTrait(World w, CharacterId who, string id, bool on)
        {
            TraitCatalog cat = w.RpContent.Traits;
            int pi = cat.IndexOf(id);
            if (pi >= 0)
            {
                PersonalityRow p = w.Roleplay.EnsurePersonality(who);
                int slot = p.SlotOf(pi);
                if (on)
                {
                    if (slot >= 0)
                    {
                        return true;
                    }

                    int pairSlot = p.SlotOf(cat.PairOf(pi));
                    int free = pairSlot >= 0 ? pairSlot : Array.IndexOf(p.Trait, PersonalityRow.NoTrait);
                    if (free < 0)
                    {
                        return false;
                    }

                    p.Trait[free] = (ushort)pi;
                    p.Exp[free] = 5;
                    p.Basis[free] = (byte)RpBasis.Grown;
                    return true;
                }

                if (slot < 0)
                {
                    return false;
                }

                p.Trait[slot] = PersonalityRow.NoTrait;
                p.Exp[slot] = 0;
                return true;
            }

            int bit = cat.BitOf(id);
            if (bit < 0)
            {
                return false;
            }

            Rp.SetBit(w, who, bit, on);
            return true;
        }

        // ------------------------------------------------------------------ resolve (price, chronicle, chains)

        /// <summary>
        /// Called by <see cref="EventEngine.Resolve"/> before the effects: applies the price of the option to the chooser, writes the
        /// chronicle line of a historical choice (when the option has no own <c>chronicle</c> effect) and drops the binding after.
        /// </summary>
        public static void BeforeEffects(World w, EventDef d, int option, CharacterId owner)
        {
            CostResult cost = ActCost.ForOption(w, owner, d, option);
            ActCost.Apply(w, owner, cost);
            EventOptionDef o = d.Options[option];
            bool ownChronicle = false;
            foreach (EventTermDef t in o.Effects)
            {
                ownChronicle |= t.Kind == "chronicle";
            }

            if (!ownChronicle && d.Historical && d.Episode)
            {
                // Летопись говорит прозой (18 §11.4): «Этельред решил: «Назвать Альфреда „вторым“ перед витаном»» — как в исходе Вести.
                string text = Rp.NameOf(w, owner) + (w.Characters.Contains(owner) && w.Characters.Get(owner).IsFemale ? " решила: «" : " решил: «")
                    + o.LabelRu.Replace("«", "„").Replace("»", "“") + "»";
                w.RpLog.Annal(w.Date, owner, CharacterId.None, text, o.AsHistory, !o.AsHistory && HasHistoryOption(d), 2, d.Key, Rp.ReignNo(w));
            }
        }

        /// <summary>Drops the binding of a closed instance.</summary>
        public static void Closed(World w, int instance)
        {
            List<BindingRow> b = w.Roleplay.Bindings;
            for (int i = 0; i < b.Count; i++)
            {
                if (b[i].Instance == instance)
                {
                    b.RemoveAt(i);
                    return;
                }
            }
        }
    }
}
