using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim
{
    /// <summary>One invariant violation (07 §16.2): a stable code, the offending entity and a message.</summary>
    public sealed class InvariantViolation
    {
        /// <summary>Creates a violation.</summary>
        public InvariantViolation(string code, string entity, string message)
        {
            Code = code;
            Entity = entity;
            Message = message;
        }

        /// <summary>Stable code, e.g. <c>INV-DANGLING</c>.</summary>
        public string Code { get; }

        /// <summary>Offending entity handle as text, e.g. <c>Character#3g1</c>.</summary>
        public string Entity { get; }

        /// <summary>Human-readable message (English, for logs).</summary>
        public string Message { get; }

        /// <inheritdoc/>
        public override string ToString() => Code + " " + Entity + ": " + Message;
    }

    /// <summary>Invariant codes reported by <see cref="WorldInvariants"/>.</summary>
    public static class InvariantCodes
    {
        /// <summary>Table bookkeeping (free list, counts, generations) is inconsistent.</summary>
        public const string TableIntegrity = "INV-TABLE";

        /// <summary>A reference points to a deleted row or a reused slot (generation mismatch).</summary>
        public const string Dangling = "INV-DANGLING";

        /// <summary>A required reference is none.</summary>
        public const string MissingReference = "INV-MISSING";

        /// <summary>A title is held by a dead character.</summary>
        public const string DeadHolder = "INV-HOLDER";

        /// <summary>De jure parent is not of a higher tier, or the de jure graph has a cycle.</summary>
        public const string Dejure = "INV-DEJURE";

        /// <summary>The liege chain has a cycle.</summary>
        public const string LiegeCycle = "INV-LIEGE";

        /// <summary>County/holding back references or county title tier are inconsistent.</summary>
        public const string CountyLink = "INV-COUNTY";

        /// <summary>A bounded value is out of range (stress, health, skills, fertility, supply).</summary>
        public const string Range = "INV-RANGE";

        /// <summary>Too many living characters (07 §16.2: ≤ 15 000).</summary>
        public const string Population = "INV-POP";

        /// <summary>A derived index (children, vassals, held titles) differs from a rebuild (07 §16.2).</summary>
        public const string Index = "INV-INDEX";

        /// <summary>A holding has a building that does not fit (bad level, more buildings than slots).</summary>
        public const string Building = "INV-BUILDING";

        /// <summary>Marriage is not mutual: a living character's spouse is dead or married to someone else (DYN-01).</summary>
        public const string Spouse = "INV-SPOUSE";

        /// <summary>Something is still tied to a dead character: a living character's liege or court, a holding or army owner, an army commander, a ruler entry (the death was not processed, DYN-01).</summary>
        public const string DeadLink = "INV-DEADLINK";

        /// <summary>War state (05 §14): armies of landless owners, inconsistent army men, occupations or sieges outside a war, dead war leaders, stale participants or prisoners.</summary>
        public const string War = "INV-WAR";

        /// <summary>A pregnancy is inconsistent: mother dead or male, father dangling, due before conception (DYN-01).</summary>
        public const string Pregnancy = "INV-PREGNANCY";

        /// <summary>A dynasty's living member count or the head of a dynasty or house is wrong (DYN-01).</summary>
        public const string Dynasty = "INV-DYNASTY";
    }

    /// <summary>
    /// Debug invariant checks of 07 §16.2 (dangling IDs, titles, de jure tree, liege chain, county ↔ holding
    /// links, ranges, population, ruler entries, building slots, consistency of the derived indexes with the
    /// tables) and of the life cycle (mutual marriages, no living character tied to a dead lord, pregnancies,
    /// dynasty counters and heads). Iteration is in slot order, so the report is deterministic.
    /// </summary>
    public static class WorldInvariants
    {
        /// <summary>Maximum number of living characters (07 §16.2).</summary>
        public const int MaxLivingCharacters = 15000;

        /// <summary>Runs all checks and returns violations in a deterministic order (empty when consistent).</summary>
        public static List<InvariantViolation> Check(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var v = new List<InvariantViolation>();
            CheckTables(world, v);
            CheckCharacters(world, v);
            CheckDynastiesAndHouses(world, v);
            CheckTitles(world, v);
            CheckCounties(world, v);
            CheckArmies(world, v);
            CheckRulers(world, v);
            CheckIndexes(world, v);
            CheckLife(world, v);
            CheckWars(world, v);
            return v;
        }

        // DYN-01: mutual marriages, no living character tied to a dead lord, pregnancies, dynasty counters and heads.
        private static void CheckLife(World w, List<InvariantViolation> v)
        {
            var chars = w.Characters;
            var living = new int[w.Dynasties.SlotCount];
            foreach (CharacterId id in chars)
            {
                ref CharacterRow c = ref chars.Get(id);
                if (c.Name > w.Names.Count)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, id.ToString(), "name index " + c.Name + " beyond the name table (" + w.Names.Count + ")"));
                }

                if (!c.IsAlive)
                {
                    continue;
                }

                string e = id.ToString();
                if (!c.PrimarySpouse.IsNone && chars.Contains(c.PrimarySpouse))
                {
                    ref CharacterRow s = ref chars.Get(c.PrimarySpouse);
                    if (!s.IsAlive || s.PrimarySpouse != id)
                    {
                        v.Add(new InvariantViolation(InvariantCodes.Spouse, e, "spouse " + c.PrimarySpouse + (s.IsAlive ? " is married to " + s.PrimarySpouse : " is dead")));
                    }
                }

                if (chars.Contains(c.Liege) && !chars.Get(c.Liege).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadLink, e, "liege " + c.Liege + " is dead"));
                }

                if (chars.Contains(c.Court) && !chars.Get(c.Court).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadLink, e, "court " + c.Court + " is dead"));
                }

                if (w.Houses.Contains(c.House) && w.Dynasties.Contains(w.Houses.Get(c.House).Dynasty))
                {
                    living[w.Houses.Get(c.House).Dynasty.Index]++;
                }
            }

            for (int i = 0; i < w.Pregnancies.Count; i++)
            {
                PregnancyRow p = w.Pregnancies[i];
                string e = "Pregnancy#" + i;
                if (!chars.Contains(p.Mother) || !chars.Get(p.Mother).IsAlive || !chars.Get(p.Mother).IsFemale)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Pregnancy, e, "mother " + p.Mother + " is not a living woman"));
                }

                if (!p.Father.IsNone && !chars.Contains(p.Father))
                {
                    v.Add(new InvariantViolation(InvariantCodes.Dangling, e, "father -> " + p.Father + " is dangling"));
                }

                if (p.Due <= p.Conceived)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Pregnancy, e, "due " + p.Due + " not after conception " + p.Conceived));
                }
            }

            foreach (DynastyId id in w.Dynasties)
            {
                ref DynastyRow d = ref w.Dynasties.Get(id);
                if (d.MemberCountAlive != living[id.Index])
                {
                    v.Add(new InvariantViolation(InvariantCodes.Dynasty, id.ToString(), "living members " + d.MemberCountAlive + ", counted " + living[id.Index]));
                }

                if (chars.Contains(d.Head) && !chars.Get(d.Head).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Dynasty, id.ToString(), "head " + d.Head + " is dead"));
                }
            }

            foreach (HouseId id in w.Houses)
            {
                ref HouseRow h = ref w.Houses.Get(id);
                if (chars.Contains(h.Head) && !chars.Get(h.Head).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Dynasty, id.ToString(), "head " + h.Head + " is dead"));
                }
            }

            // Nothing a death hands over may stay with the dead: holdings, armies (owner and commander), treasuries.
            foreach (HoldingId id in w.Holdings)
            {
                CharacterId owner = w.Holdings.Get(id).Owner;
                if (chars.Contains(owner) && !chars.Get(owner).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadLink, id.ToString(), "owner " + owner + " is dead"));
                }
            }

            foreach (ArmyId id in w.Armies)
            {
                ref ArmyRow a = ref w.Armies.Get(id);
                if (chars.Contains(a.Owner) && !chars.Get(a.Owner).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadLink, id.ToString(), "owner " + a.Owner + " is dead"));
                }

                if (chars.Contains(a.Commander) && !chars.Get(a.Commander).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadLink, id.ToString(), "commander " + a.Commander + " is dead"));
                }
            }

            for (int i = 0; i < w.Rulers.Capacity; i++)
            {
                CharacterId owner = w.Rulers.OwnerAt(i);
                if (chars.Contains(owner) && !chars.Get(owner).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadLink, "Ruler#" + i, "owner " + owner + " is dead"));
                }
            }
        }

        private static void CheckRulers(World w, List<InvariantViolation> v)
        {
            for (int i = 0; i < w.Rulers.Capacity; i++)
            {
                CharacterId owner = w.Rulers.OwnerAt(i);
                if (!owner.IsNone && !w.Characters.Contains(owner))
                {
                    v.Add(new InvariantViolation(InvariantCodes.Dangling, "Ruler#" + i, "owner -> " + owner + " is dangling"));
                }
            }
        }

        private static void CheckIndexes(World w, List<InvariantViolation> v)
        {
            var fresh = new Indexes.WorldIndexes();
            fresh.Rebuild(w);
            if (!w.Indexes.Children.SameAs(fresh.Children, out int p))
            {
                v.Add(new InvariantViolation(InvariantCodes.Index, "Character#" + p, "children index differs from the tables"));
            }

            if (!w.Indexes.Vassals.SameAs(fresh.Vassals, out p))
            {
                v.Add(new InvariantViolation(InvariantCodes.Index, "Character#" + p, "vassal index differs from the tables"));
            }

            if (!w.Indexes.HeldTitles.SameAs(fresh.HeldTitles, out p))
            {
                v.Add(new InvariantViolation(InvariantCodes.Index, "Character#" + p, "held-titles index differs from the tables"));
            }
        }

        private static void CheckTables(World w, List<InvariantViolation> v)
        {
            Integrity("Characters", w.Characters.CheckIntegrity(), v);
            Integrity("Dynasties", w.Dynasties.CheckIntegrity(), v);
            Integrity("Houses", w.Houses.CheckIntegrity(), v);
            Integrity("Titles", w.Titles.CheckIntegrity(), v);
            Integrity("Counties", w.Counties.CheckIntegrity(), v);
            Integrity("Holdings", w.Holdings.CheckIntegrity(), v);
            Integrity("Armies", w.Armies.CheckIntegrity(), v);
        }

        private static void Integrity(string table, IReadOnlyList<string> problems, List<InvariantViolation> v)
        {
            for (int i = 0; i < problems.Count; i++)
            {
                v.Add(new InvariantViolation(InvariantCodes.TableIntegrity, table, problems[i]));
            }
        }

        private static void CheckCharacters(World w, List<InvariantViolation> v)
        {
            var chars = w.Characters;
            int living = 0;
            Fx16 maxHealth = Fx16.FromInt(10);
            foreach (CharacterId id in chars)
            {
                ref CharacterRow c = ref chars.Get(id);
                string e = id.ToString();
                Ref(w.Houses, c.House, e, "house", v);
                Ref(chars, c.Father, e, "father", v);
                Ref(chars, c.Mother, e, "mother", v);
                Ref(chars, c.RealFather, e, "real_father", v);
                Ref(chars, c.PrimarySpouse, e, "primary_spouse", v);
                Ref(chars, c.Liege, e, "liege", v);
                Ref(chars, c.Court, e, "court", v);
                Ref(w.Titles, c.PrimaryTitle, e, "primary_title", v);
                Ref(w.Counties, c.Location, e, "location", v);

                if (c.IsAlive)
                {
                    living++;
                }

                if (c.Stress < 0 || c.Stress > 300)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "stress out of [0, 300]: " + c.Stress));
                }

                if (c.Health < Fx16.Zero || c.Health > maxHealth)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "health out of [0, 10]: " + c.Health));
                }

                if (c.Fertility > 100)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "fertility out of [0, 100]: " + c.Fertility));
                }

                if (c.Diplomacy > 30 || c.Martial > 30 || c.Stewardship > 30 || c.Intrigue > 30 || c.Learning > 30 || c.Prowess > 30)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "skill above 30"));
                }

                if (!c.IsAlive && c.Death < c.Birth)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "death before birth"));
                }

                CheckLiegeChain(chars, id, e, v);
            }

            if (living > MaxLivingCharacters)
            {
                v.Add(new InvariantViolation(InvariantCodes.Population, "World", "living characters " + living + " > " + MaxLivingCharacters));
            }
        }

        // Floyd-free bounded walk: a chain longer than the table size must contain a cycle. Each
        // character only reports a cycle it belongs to, so a cycle of k characters yields k reports.
        private static void CheckLiegeChain(EntityTable<CharacterId, CharacterRow> chars, CharacterId start, string e, List<InvariantViolation> v)
        {
            CharacterId cur = chars.Get(start).Liege;
            int steps = 0;
            while (!cur.IsNone && chars.Contains(cur))
            {
                if (cur == start)
                {
                    v.Add(new InvariantViolation(InvariantCodes.LiegeCycle, e, "character is its own (indirect) liege"));
                    return;
                }

                if (++steps > chars.Count)
                {
                    return; // a cycle that does not include start; reported by its members
                }

                cur = chars.Get(cur).Liege;
            }
        }

        private static void CheckDynastiesAndHouses(World w, List<InvariantViolation> v)
        {
            foreach (DynastyId id in w.Dynasties)
            {
                ref DynastyRow d = ref w.Dynasties.Get(id);
                string e = id.ToString();
                Ref(w.Characters, d.Founder, e, "founder", v);
                Ref(w.Characters, d.Head, e, "head", v);
            }

            foreach (HouseId id in w.Houses)
            {
                ref HouseRow h = ref w.Houses.Get(id);
                string e = id.ToString();
                Required(w.Dynasties, h.Dynasty, e, "dynasty", v);
                Ref(w.Characters, h.Founder, e, "founder", v);
                Ref(w.Characters, h.Head, e, "head", v);
            }
        }

        private static void CheckTitles(World w, List<InvariantViolation> v)
        {
            var titles = w.Titles;
            foreach (TitleId id in titles)
            {
                ref TitleRow t = ref titles.Get(id);
                string e = id.ToString();
                if (t.Tier == TitleTier.None || t.Tier > TitleTier.Empire)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "invalid tier " + (byte)t.Tier));
                }

                if (Ref(titles, t.DejureParent, e, "dejure_parent", v) && titles.Get(t.DejureParent).Tier <= t.Tier)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Dejure, e, "de jure parent " + t.DejureParent + " is not of a higher tier"));
                }

                if (Ref(w.Characters, t.Holder, e, "holder", v) && !w.Characters.Get(t.Holder).IsAlive)
                {
                    v.Add(new InvariantViolation(InvariantCodes.DeadHolder, e, "held by dead character " + t.Holder));
                }

                Ref(w.Counties, t.Capital, e, "capital", v);

                // De jure cycle: walk up at most Count steps.
                TitleId cur = t.DejureParent;
                int steps = 0;
                while (!cur.IsNone && titles.Contains(cur))
                {
                    if (cur == id)
                    {
                        v.Add(new InvariantViolation(InvariantCodes.Dejure, e, "de jure cycle"));
                        break;
                    }

                    if (++steps > titles.Count)
                    {
                        break;
                    }

                    cur = titles.Get(cur).DejureParent;
                }
            }
        }

        private static void CheckCounties(World w, List<InvariantViolation> v)
        {
            foreach (CountyId id in w.Counties)
            {
                ref CountyRow c = ref w.Counties.Get(id);
                string e = id.ToString();
                if (Required(w.Titles, c.Title, e, "title", v) && w.Titles.Get(c.Title).Tier != TitleTier.County)
                {
                    v.Add(new InvariantViolation(InvariantCodes.CountyLink, e, "county title " + c.Title + " is not of county tier"));
                }

                if (c.Development > 100 || c.Control > 100)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "development/control above 100"));
                }

                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId h = c.GetHolding(s);
                    if (Ref(w.Holdings, h, e, "holding[" + s + "]", v) && w.Holdings.Get(h).County != id)
                    {
                        v.Add(new InvariantViolation(InvariantCodes.CountyLink, e, "holding " + h + " points to county " + w.Holdings.Get(h).County));
                    }

                    for (int t = 0; t < s; t++)
                    {
                        if (!h.IsNone && c.GetHolding(t) == h)
                        {
                            v.Add(new InvariantViolation(InvariantCodes.CountyLink, e, "holding " + h + " listed twice"));
                        }
                    }
                }
            }

            foreach (HoldingId id in w.Holdings)
            {
                ref HoldingRow h = ref w.Holdings.Get(id);
                string e = id.ToString();
                Ref(w.Characters, h.Owner, e, "owner", v);
                for (int s = 0; s < HoldingRow.BuildingSlots; s++)
                {
                    int level = h.GetBuilding(s) & 0xFF;
                    if (level > Balance.BuildingDef.MaxLevel || (h.GetBuilding(s) != 0 && level == 0))
                    {
                        v.Add(new InvariantViolation(InvariantCodes.Building, e, "building slot " + s + " has invalid level " + level));
                    }
                }
                if (Required(w.Counties, h.County, e, "county", v))
                {
                    ref CountyRow c = ref w.Counties.Get(h.County);
                    bool listed = false;
                    for (int s = 0; s < CountyRow.HoldingSlots; s++)
                    {
                        listed |= c.GetHolding(s) == id;
                    }

                    if (!listed)
                    {
                        v.Add(new InvariantViolation(InvariantCodes.CountyLink, e, "not listed in its county " + h.County));
                    }
                }
            }
        }

        // 05 §14: armies need a landed owner and consistent men; occupations and sieges exist only in a live war.
        private static void CheckWars(World w, List<InvariantViolation> v)
        {
            // war-ext: a hired company has a living employer and an army; a raid has an army; alarm and claims point at live titles.
            MK.Sim.War.WarExtState ext = w.Wars.Ext;
            for (int i = 0; i < ext.Companies.Count; i++)
            {
                MK.Sim.War.CompanyRow c = ext.Companies[i];
                if (c.State == MK.Sim.War.CompanyState.Hired && (!w.Armies.Contains(c.Army) || !w.Characters.Contains(c.Employer)))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, "company#" + i, "a hired company has no army or employer"));
                }
            }

            for (int i = 0; i < ext.Raids.Count; i++)
            {
                if (!w.Armies.Contains(ext.Raids[i].Army))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, "raid#" + i, "a raid has no army"));
                }
            }

            for (int i = 0; i < ext.Claims.Count; i++)
            {
                if (!w.Titles.Contains(ext.Claims[i].Title))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, "claim#" + i, "a claim on a missing title"));
                }
            }

            foreach (ArmyId id in w.Armies)
            {
                ref ArmyRow a = ref w.Armies.Get(id);
                string e = id.ToString();
                if (w.Characters.Contains(a.Owner) && w.Characters.Get(a.Owner).IsAlive && w.Indexes.TitlesOf(w, a.Owner).Length == 0 && !ext.IsAutonomous(id))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "owner " + a.Owner + " holds no title"));
                }

                int parts = a.LevyMen + a.MenAtArms;
                if (a.LevyMen < 0 || a.Spearmen < 0 || a.HeavyInfantry < 0 || a.Archers < 0 || a.LightCavalry < 0 || a.HeavyCavalry < 0 || a.SiegeEngines < 0)
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "negative unit men"));
                }
                else if (parts > 0 && parts != a.Men)
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "men " + a.Men + " differ from the units' sum " + parts));
                }

                if (!a.NextCounty.IsNone && !w.Counties.Contains(a.NextCounty))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "march step to a missing county " + a.NextCounty));
                }
            }

            foreach (WarId id in w.Wars.Wars)
            {
                ref MK.Sim.War.WarRow r = ref w.Wars.Wars.Get(id);
                string e = id.ToString();
                if (!IsLive(w, r.Attacker) || !IsLive(w, r.Defender) || r.Attacker == r.Defender)
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "war leaders must be two living characters"));
                }
            }

            for (int i = 0; i < w.Wars.Participants.Count; i++)
            {
                MK.Sim.War.WarParticipant p = w.Wars.Participants[i];
                if (!w.Wars.Wars.Contains(p.War) || !IsLive(w, p.Character))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, p.Character.ToString(), "stale war participant of " + p.War));
                }
            }

            for (int i = 0; i < w.Wars.Prisoners.Count; i++)
            {
                MK.Sim.War.PrisonerRecord p = w.Wars.Prisoners[i];
                if ((!p.War.IsNone && !w.Wars.Wars.Contains(p.War)) || !IsLive(w, p.Prisoner) || (w.Characters.Get(p.Prisoner).Flags & CharacterFlags.Prisoner) == 0)
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, p.Prisoner.ToString(), "stale prisoner record of " + p.War));
                }
            }

            for (int c = 0; c < w.Wars.CountySlots; c++)
            {
                MK.Sim.War.CountyWarRow r = w.Wars.PeekCounty(c);
                if (r.IsEmpty)
                {
                    continue;
                }

                string e = "county#" + c.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!r.OccupiedIn.IsNone && (!w.Wars.Wars.Contains(r.OccupiedIn) || w.Wars.DirectSide(r.OccupiedIn, r.Occupier) == MK.Sim.War.WarSide.None))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "occupied outside a war by " + r.Occupier));
                }

                if (r.OccupiedIn.IsNone != r.Occupier.IsNone)
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "occupier without a war or a war without an occupier"));
                }

                if (!r.SiegeWar.IsNone && (!w.Wars.Wars.Contains(r.SiegeWar) || w.Wars.DirectSide(r.SiegeWar, r.Besieger) == MK.Sim.War.WarSide.None))
                {
                    v.Add(new InvariantViolation(InvariantCodes.War, e, "siege outside a war by " + r.Besieger));
                }
            }
        }

        private static bool IsLive(World w, CharacterId id) => w.Characters.Contains(id) && w.Characters.Get(id).IsAlive;

        private static void CheckArmies(World w, List<InvariantViolation> v)
        {
            foreach (ArmyId id in w.Armies)
            {
                ref ArmyRow a = ref w.Armies.Get(id);
                string e = id.ToString();
                Required(w.Characters, a.Owner, e, "owner", v);
                Ref(w.Characters, a.Commander, e, "commander", v);
                Required(w.Counties, a.Location, e, "location", v);
                if (a.Men < 0)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "negative men"));
                }

                if (a.Supply < Fx16.Zero || a.Supply > Fx16.One)
                {
                    v.Add(new InvariantViolation(InvariantCodes.Range, e, "supply out of [0, 1]"));
                }
            }
        }

        // Optional reference: none is fine, otherwise it must be live. Returns true when it is live.
        private static bool Ref<TId, TRow>(EntityTable<TId, TRow> table, TId id, string entity, string field, List<InvariantViolation> v)
            where TId : struct, IEntityId<TId>
            where TRow : struct
        {
            if (id.IsNone)
            {
                return false;
            }

            if (table.Contains(id))
            {
                return true;
            }

            v.Add(new InvariantViolation(InvariantCodes.Dangling, entity, field + " -> " + id + " is dangling"));
            return false;
        }

        // Required reference: none is a violation too.
        private static bool Required<TId, TRow>(EntityTable<TId, TRow> table, TId id, string entity, string field, List<InvariantViolation> v)
            where TId : struct, IEntityId<TId>
            where TRow : struct
        {
            if (id.IsNone)
            {
                v.Add(new InvariantViolation(InvariantCodes.MissingReference, entity, field + " is required"));
                return false;
            }

            return Ref(table, id, entity, field, v);
        }
    }
}
