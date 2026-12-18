using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// Personalities over a life (18 §3.5, §9.2–§9.3, R6): a personality for every new person, the childhood trait at 3, the
    /// education by guardian and focus, the adult traits at 16 (weighted for the player's house; data traits for historical
    /// persons with a source or inference basis), historical extra traits and starting threads by their dates.
    /// </summary>
    public static class Education
    {
        /// <summary>Childhood traits.</summary>
        public static readonly string[] ChildNameRu = { "—", "Любознательный", "Буйный", "Тихий", "Ласковый" };

        /// <summary>Adult traits weighted ×3 by each childhood trait (§3.5).</summary>
        public static readonly string[][] ChildTraits =
        {
            new string[0],
            new[] { "tr.industrious", "tr.devout" },
            new[] { "tr.bold", "tr.irascible" },
            new[] { "tr.solitary", "tr.meek" },
            new[] { "tr.sociable", "tr.openhanded" },
        };

        /// <summary>Default focus of each childhood trait: book, sword, stewardship, word.</summary>
        public static readonly byte[] ChildFocus = { 0, 4, 1, 2, 0 };

        /// <summary>Focus words (index = focus).</summary>
        public static readonly string[] Focuses = { "word", "sword", "stewardship", "shadow", "book" };

        /// <summary>Focus names.</summary>
        public static readonly string[] FocusRu = { "Слово", "Меч", "Хозяйство", "Тень", "Книга" };

        /// <summary>Education levels.</summary>
        public static readonly string[] LevelRu = { "Начатки", "Выучка", "Мастерство", "Великое учение" };

        /// <summary>Skill of a focus.</summary>
        public static int Skill(in CharacterRow r, int focus)
        {
            switch (focus)
            {
                case 0: return r.Diplomacy;
                case 1: return r.Martial;
                case 2: return r.Stewardship;
                case 3: return r.Intrigue;
                default: return r.Learning;
            }
        }

        /// <summary>Creates the personality of a person (data, else random by role) on load or when the person appears.</summary>
        public static PersonalityRow Create(World w, CharacterId c, bool atLoad)
        {
            PersonalityRow p = w.Roleplay.EnsurePersonality(c);
            ref CharacterRow r = ref w.Characters.Get(c);
            int age = w.Date.YearsSince(r.Birth);
            PersonalityDef? def = w.RpContent.Find(r.ContentKey);
            if (age >= 16)
            {
                if (def != null)
                {
                    FromData(w, p, def, true);
                }
                else
                {
                    Random3(w, p, c);
                }
            }
            else if (age >= 3)
            {
                p.Child = (byte)(1 + Rng.For(w.Seed, Rp.StreamTrait, c.Packed, 3).NextInt(4));
            }

            if (def != null)
            {
                p.Detail = RpDetail.Full;
                ExtraTraits(w, c, def, atLoad);
            }

            return p;
        }

        private static void FromData(World w, PersonalityRow p, PersonalityDef def, bool all)
        {
            int slot = 0;
            foreach ((int trait, int depth, RpBasis basis, string? _) in def.Traits)
            {
                if (slot >= 3)
                {
                    break;
                }

                if (!all && basis == RpBasis.Role)
                {
                    continue;
                }

                p.Trait[slot] = (ushort)trait;
                p.Exp[slot] = RpMath.ExpOf(depth);
                p.Basis[slot] = (byte)basis;
                slot++;
            }
        }

        private static void Random3(World w, PersonalityRow p, CharacterId c)
        {
            Rng rng = Rng.For(w.Seed, Rp.StreamStart, c.Packed);
            TraitCatalog cat = w.RpContent.Traits;
            int n = cat.Personality.Count;
            if (n == 0)
            {
                return;
            }

            for (int s = 0; s < 3; s++)
            {
                for (int tries = 0; tries < 20; tries++)
                {
                    int t = rng.NextInt(n);
                    if (p.SlotOf(t) < 0 && p.SlotOf(cat.PairOf(t)) < 0)
                    {
                        p.Trait[s] = (ushort)t;
                        p.Exp[s] = 5;
                        p.Basis[s] = (byte)RpBasis.Role;
                        break;
                    }
                }
            }
        }

        private static void ExtraTraits(World w, CharacterId c, PersonalityDef def, bool atLoad)
        {
            foreach ((int bit, GameDate? from, GameDate? until, int level, string? _) in def.Extra)
            {
                bool started = from == null || from.Value <= w.Date;
                bool ended = until != null && until.Value < w.Date;
                if (atLoad || from == null || (from.Value <= w.Date && from.Value.AddDays(31) > w.Date))
                {
                    if (started && !ended)
                    {
                        Rp.SetBit(w, c, bit, true);
                        if (level > 0)
                        {
                            PersonalityRow p = w.Roleplay.EnsurePersonality(c);
                            string id = w.RpContent.Traits.All[bit].Id;
                            int focus = Array.IndexOf(Focuses, id.StartsWith("tr.edu_", StringComparison.Ordinal) ? id.Substring(7) : string.Empty);
                            if (focus >= 0)
                            {
                                p.Edu = (byte)(focus * 4 + Math.Max(0, Math.Min(3, level - 1)));
                            }
                        }
                    }
                }

                if (until != null && until.Value < w.Date && until.Value.AddDays(31) >= w.Date)
                {
                    Rp.SetBit(w, c, bit, false);
                }
            }
        }

        /// <summary>
        /// R6 (monthly): personalities for new people, childhood trait at 3 (house children get a weights row), adult traits at 16,
        /// dated extra traits and starting threads of the data.
        /// </summary>
        public static void Monthly(World w)
        {
            CharacterId ruler = Rp.Ruler(w);
            RpCircle? circle = null;
            foreach (CharacterId c in w.Characters)
            {
                ref CharacterRow r = ref w.Characters.Get(c);
                if (!r.IsAlive || (r.Flags & CharacterFlags.Hidden) != 0)
                {
                    continue;
                }

                PersonalityRow? p = w.Roleplay.PersonalityOf(c);
                if (p == null)
                {
                    Create(w, c, false);
                    continue;
                }

                int age = w.Date.YearsSince(r.Birth);
                if (age < 16)
                {
                    if (p.Child == 0 && age >= 3)
                    {
                        p.Child = (byte)(1 + Rng.For(w.Seed, Rp.StreamTrait, c.Packed, 3).NextInt(4));
                    }

                    if (p.Child != 0 && age >= 3 && !ruler.IsNone && w.Roleplay.ChildOf(c) == null)
                    {
                        circle ??= RpCircle.Of(w, ruler);
                        if (circle.House.Contains(c))
                        {
                            InitWeights(w, c, p);
                        }
                    }

                    continue;
                }

                if (p.Count == 0)
                {
                    ComingOfAge(w, c, p);
                }

                PersonalityDef? def = w.RpContent.Find(r.ContentKey);
                if (def != null)
                {
                    ExtraTraits(w, c, def, false);
                }
            }

            StartingThreads(w, false);
        }

        /// <summary>Starting threads of the data (18 §5.3): at load those already begun, later in the month their date comes.</summary>
        public static void StartingThreads(World w, bool atLoad)
        {
            foreach (PersonalityDef def in w.RpContent.People)
            {
                foreach ((ulong with, string arc, int tension, GameDate? from, string _) in def.Relations)
                {
                    bool due = atLoad ? from == null || from.Value <= w.Date : from != null && from.Value <= w.Date && from.Value.AddDays(31) > w.Date;
                    if (!due)
                    {
                        continue;
                    }

                    CharacterId a = Events.EventEngine.ByKey(w, def.Character);
                    CharacterId b = Events.EventEngine.ByKey(w, with);
                    if (a.IsNone || b.IsNone)
                    {
                        continue;
                    }

                    Rp.AddBond(w, a, b, Rp.KindOfArc(arc, tension), tension, Rp.ArcIndex(arc), 1, false);
                }
            }
        }

        /// <summary>Starts the weights row of a child of the house (§9.2).</summary>
        public static ChildWeightsRow InitWeights(World w, CharacterId c, PersonalityRow p)
        {
            ChildWeightsRow cw = w.Roleplay.EnsureChild(c);
            TraitCatalog cat = w.RpContent.Traits;
            for (int i = 0; i < cw.Weight.Length; i++)
            {
                cw.Weight[i] = 10;
            }

            if (p.Child > 0 && p.Child < ChildTraits.Length)
            {
                foreach (string t in ChildTraits[p.Child])
                {
                    int i = cat.IndexOf(t);
                    if (i >= 0 && i < cw.Weight.Length)
                    {
                        cw.Weight[i] += 20;
                    }
                }

                cw.Focus = ChildFocus[p.Child];
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            AddParent(w, cw, r.Father);
            AddParent(w, cw, r.Mother);
            cw.GuardianSince = w.Date;
            return cw;
        }

        private static void AddParent(World w, ChildWeightsRow cw, CharacterId parent)
        {
            PersonalityRow? pp = parent.IsNone ? null : w.Roleplay.PersonalityOf(parent);
            if (pp == null)
            {
                return;
            }

            for (int s = 0; s < 3; s++)
            {
                int t = pp.Trait[s];
                if (t != PersonalityRow.NoTrait && t < cw.Weight.Length)
                {
                    cw.Weight[t] += (short)(pp.Depth(s) >= 3 ? 10 : 5);
                }
            }
        }

        /// <summary>Sets a guardian (command 55): a mentor bond, the guardian's traits weigh in.</summary>
        public static void SetGuardian(World w, CharacterId child, CharacterId guardian)
        {
            ChildWeightsRow cw = w.Roleplay.EnsureChild(child);
            if (Rp.Living(w, cw.Guardian) && cw.Guardian != guardian)
            {
                Rp.AddMemory(w, cw.Guardian, Rp.Ruler(w), MemoryKinds.K("passed_over"));
                Rp.RemoveBond(w, cw.Guardian, child, Rp.Mentor);
            }

            cw.Guardian = guardian;
            cw.GuardianSince = w.Date;
            Rp.AddBond(w, guardian, child, Rp.Mentor, 20, Rp.ArcIndex("mentor"), 1);
            PersonalityRow? gp = w.Roleplay.PersonalityOf(guardian);
            if (gp != null)
            {
                for (int s = 0; s < 3; s++)
                {
                    if (gp.Trait[s] != PersonalityRow.NoTrait && gp.Trait[s] < cw.Weight.Length)
                    {
                        cw.Weight[gp.Trait[s]] += 5;
                    }
                }
            }

            Rp.AddMemory(w, guardian, Rp.Ruler(w), MemoryKinds.K("trusted_child"));
        }

        /// <summary>Changes the focus (command 56): after 11 a third of the points is lost.</summary>
        public static void SetFocus(World w, CharacterId child, int focus)
        {
            ChildWeightsRow cw = w.Roleplay.EnsureChild(child);
            if (cw.Focus != focus && Rp.Age(w, child) > 11)
            {
                cw.EduPoints = (byte)(cw.EduPoints - cw.EduPoints / 3);
            }

            cw.Focus = (byte)focus;
        }

        // Coming of age (§9.3): three traits by weights (house) or at random (others), data traits for attested historical persons.
        private static void ComingOfAge(World w, CharacterId c, PersonalityRow p)
        {
            ref CharacterRow r = ref w.Characters.Get(c);
            PersonalityDef? def = w.RpContent.Find(r.ContentKey);
            ChildWeightsRow? cw = w.Roleplay.ChildOf(c);
            TraitCatalog cat = w.RpContent.Traits;
            if (cw != null)
            {
                Rng rng = Rng.For(w.Seed, Rp.StreamAdult, c.Packed, 16);
                var weights = new int[cw.Weight.Length];
                for (int i = 0; i < weights.Length; i++)
                {
                    weights[i] = cw.Weight[i];
                }

                for (int s = 0; s < 2; s++)
                {
                    int pick = Weighted(ref rng, weights);
                    if (pick < 0)
                    {
                        break;
                    }

                    Put(p, s, pick, weights[pick]);
                    weights[pick] = 0;
                    int pair = cat.PairOf(pick);
                    if (pair >= 0 && pair < weights.Length)
                    {
                        weights[pair] = 0;
                    }
                }

                // Third: the heaviest remaining (the AI's first candidate; the player may take the second via the coming-of-age view).
                int best = -1;
                for (int i = 0; i < weights.Length; i++)
                {
                    if (weights[i] > 0 && (best < 0 || weights[i] > weights[best]))
                    {
                        best = i;
                    }
                }

                if (best >= 0)
                {
                    Put(p, 2, best, weights[best]);
                }

                // Education: guardian's focus skill × 2 + event points + RPEDU % 11.
                int gskill = Rp.Living(w, cw.Guardian) ? Skill(w.Characters.Get(cw.Guardian), cw.Focus) : 4;
                int points = gskill * 2 + cw.EduPoints + (int)(Rng.For(w.Seed, Rp.StreamEdu, c.Packed, 16).NextU32() % 11);
                int level = points < 20 ? 0 : points < 35 ? 1 : points < 50 ? 2 : 3;
                p.Edu = (byte)(cw.Focus * 4 + level);
                int eb = cat.BitOf("tr.edu_" + Focuses[cw.Focus]);
                Rp.SetBit(w, c, eb, true);
                Bonus(ref r, cw.Focus, 2 * (level + 1));
                w.Roleplay.ChildWeights.Remove(cw);
            }
            else
            {
                Random3(w, p, c);
            }

            if (def != null)
            {
                bool attested = false;
                foreach ((int _, int _, RpBasis basis, string? _) in def.Traits)
                {
                    attested |= basis != RpBasis.Role;
                }

                if (attested)
                {
                    for (int s = 0; s < 3; s++)
                    {
                        p.Trait[s] = PersonalityRow.NoTrait;
                    }

                    FromData(w, p, def, true);
                }
            }

            w.RpLog.Metrics.Manifested++;
            CharacterId ruler = Rp.Ruler(w);
            if (!ruler.IsNone && (r.Father == ruler || r.Mother == ruler || cw != null))
            {
                var names = new List<string>();
                for (int s = 0; s < 3; s++)
                {
                    if (p.Trait[s] != PersonalityRow.NoTrait)
                    {
                        names.Add(cat.NameOf(p.Trait[s]));
                    }
                }

                string text = Rp.NameOf(w, c) + " вырос: " + string.Join(", ", names);
                w.RpLog.Annal(w.Date, ruler, c, text, false, false, 2, 0, Rp.ReignNo(w));
                w.RpLog.Toast(w.Date, "coming_of_age", text, c);
            }
        }

        private static void Put(PersonalityRow p, int slot, int trait, int weight)
        {
            p.Trait[slot] = (ushort)trait;
            p.Exp[slot] = (byte)(weight >= 50 ? 12 : 5);
            p.Basis[slot] = (byte)RpBasis.Grown;
        }

        private static void Bonus(ref CharacterRow r, int focus, int v)
        {
            switch (focus)
            {
                case 0: r.Diplomacy = (byte)Math.Min(30, r.Diplomacy + v); break;
                case 1: r.Martial = (byte)Math.Min(30, r.Martial + v); break;
                case 2: r.Stewardship = (byte)Math.Min(30, r.Stewardship + v); break;
                case 3: r.Intrigue = (byte)Math.Min(30, r.Intrigue + v); break;
                default: r.Learning = (byte)Math.Min(30, r.Learning + v); break;
            }
        }

        private static int Weighted(ref Rng rng, int[] weights)
        {
            int total = 0;
            foreach (int x in weights)
            {
                total += Math.Max(0, x);
            }

            if (total <= 0)
            {
                return -1;
            }

            int roll = rng.NextInt(total);
            for (int i = 0; i < weights.Length; i++)
            {
                roll -= Math.Max(0, weights[i]);
                if (roll < 0)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
