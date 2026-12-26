using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Events;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>One eligible court «Весть» with its weight (for the director and <c>rp.director_debug</c>).</summary>
    public sealed class DirectorCandidate
    {
        /// <summary>The «Весть».</summary>
        public EventDef Def { get; internal set; } = null!;

        /// <summary>Weight ×100.</summary>
        public int Weight { get; internal set; }

        /// <summary>Bound actors.</summary>
        public CharacterId[] Actors { get; internal set; } = new CharacterId[5];

        /// <summary>Why the weight is what it is.</summary>
        public List<string> Why { get; } = new List<string>();
    }

    /// <summary>
    /// The court director (18 §8.5, R8): a gap gate by the stage of the reign and war (<c>RPGATE</c>), eligibility (no repeat in a
    /// reign, not in the last 12 years, a new category, chain order, conditions, war_ok), integer weights by nature, bonds, memory,
    /// novelty, chains, echoes and petitions, a pick over templates sorted by key (<c>RPPICK</c>).
    /// </summary>
    public static class CourtEventDirector
    {
        /// <summary>[ИГРА] Least days between two court «Вести» of a reign at peace after its first two years.</summary>
        public const int MinGap = 180;

        /// <summary>[ИГРА] Days by which the gate opens for sure (peace, after the first two years).</summary>
        public const int TargetGap = 330;

        /// <summary>[ИГРА] Least days in the first two years of a reign (the new ruler meets his court).</summary>
        public const int MinGapEarly = 150;

        /// <summary>[ИГРА] Days by which the gate opens for sure in the first two years.</summary>
        public const int TargetGapEarly = 270;

        /// <summary>[ИГРА] Least days while war is at the gates.</summary>
        public const int MinGapWar = 240;

        /// <summary>[ИГРА] Days by which the gate opens for sure while war is at the gates.</summary>
        public const int TargetGapWar = 450;

        /// <summary>R8 monthly.</summary>
        public static void Monthly(World w, MK.Sim.Balance.BalanceTables balance)
        {
            CharacterId ruler = Rp.Ruler(w);
            w.Roleplay.Petitions.RemoveAll(p => p.Until < w.Date || !Rp.Living(w, p.Who));
            if (ruler.IsNone || w.EventCatalog.Defs.Count == 0)
            {
                return;
            }

            DirectorState dir = w.Roleplay.Director;
            bool war = WarAtTheGates(w, ruler);
            GameDate last = dir.LastCourtEvent.Days == 0 ? w.Roleplay.Reign.Start : dir.LastCourtEvent;
            int gap = w.Date - last;
            bool early = w.Date - w.Roleplay.Reign.Start < 730;
            // [ИГРА] The pace review (docs/dev/event-pace.md, «играть не успеваешь») lengthened all three gaps
            // (was min 150 / 60 / 120 and target 300 / 120 / 210 days: war / first two years of a reign / later).
            int min = war ? MinGapWar : early ? MinGapEarly : MinGap;
            int target = war ? TargetGapWar : early ? TargetGapEarly : TargetGap;
            if (gap < min)
            {
                return;
            }

            // Any open «Весть» of the ruler waits for its answer first, a historical one is heard alone and a system one
            // keeps its distance (EventEngine.QuietForNonHistorical); the days of waiting are not silence (AC-RP-06).
            if (!EventEngine.QuietForNonHistorical(w, ruler, w.Date))
            {
                return;
            }

            // AC-RP-06 counts the months where the gap reached its minimum; a gate roll that waits is not silence.
            w.RpLog.Metrics.DirectorMonths++;
            int p = RpMath.Clamp((gap - min) * 100 / Math.Max(1, target - min), 25, 100);
            Rng gate = Rng.For(w.Seed, Rp.StreamGate, (ulong)w.Date.Days);
            if (gate.NextInt(100) >= p)
            {
                return;
            }

            List<DirectorCandidate> e = Eligible(w, balance, ruler, war);
            if (e.Count == 0)
            {
                w.RpLog.Metrics.DirectorSilent++;
                dir.Silent++;
                return;
            }

            int total = 0;
            foreach (DirectorCandidate c in e)
            {
                total += c.Weight;
            }

            Rng pick = Rng.For(w.Seed, Rp.StreamPick, (ulong)w.Date.Days);
            int roll = pick.NextInt(Math.Max(1, total));
            DirectorCandidate chosen = e[e.Count - 1];
            foreach (DirectorCandidate c in e)
            {
                roll -= c.Weight;
                if (roll < 0)
                {
                    chosen = c;
                    break;
                }
            }

            FireCourt(w, ruler, chosen.Def, chosen.Actors);
        }

        /// <summary>
        /// War as the court director sees it (rp/integ): any war of the ruler's own, but the standing war with the Great host
        /// (<see cref="CasusBelli.GreatHost"/>, open for decades on the merged map) only while it is at the gates — an enemy
        /// siege in the ruler's realm. A standing occupation does not count: in long runs the host holds a county for decades,
        /// and a permanent host war would hold the court silent for a whole reign.
        /// </summary>
        public static bool WarAtTheGates(World w, CharacterId ruler)
        {
            bool host = false;
            foreach (WarParticipant p in w.Wars.Participants)
            {
                if (p.Character != ruler)
                {
                    continue;
                }

                if (w.Wars.Wars.Get(p.War).CasusBelli != CasusBelli.GreatHost)
                {
                    return true;
                }

                host = true;
            }

            if (!host)
            {
                return false;
            }

            foreach (CountyId c in w.Counties)
            {
                CountyWarRow r = w.Wars.PeekCounty(c.Index);
                if (!r.Besieger.IsNone && r.Besieger != ruler)
                {
                    CharacterId holder = WarQueries.CountyHolder(w, c);
                    if (!holder.IsNone && WarQueries.InRealmOf(w, holder, ruler))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Opens a court «Весть» and updates the director's memory (also used by tests).</summary>
        public static int FireCourt(World w, CharacterId ruler, EventDef d, CharacterId[] actors)
        {
            DirectorState dir = w.Roleplay.Director;
            int reign = Rp.ReignNo(w);
            int id = EventEngine.Fire(w, d, ruler, w.Date, default, actors);
            w.RpLog.RpEvents.Add(id);
            w.RpLog.Metrics.CourtFired++;
            foreach (KeyValuePair<int, ulong> kv in w.RpLog.Metrics.CourtByReign)
            {
                if (kv.Key == reign && kv.Value == d.Key)
                {
                    w.RpLog.Metrics.Repeats++;
                }
            }

            w.RpLog.Metrics.CourtByReign.Add(new KeyValuePair<int, ulong>(reign, d.Key));
            Seen(w, d.Key, reign);
            dir.LastCourtEvent = w.Date;
            dir.LastCategory = (byte)(d.Category < 0 ? 0xFF : d.Category);
            if (d.Category >= 0 && d.Category < dir.CategoryLast.Length)
            {
                dir.CategoryLast[d.Category] = w.Date;
            }

            dir.LastShapes[2] = dir.LastShapes[1];
            dir.LastShapes[1] = dir.LastShapes[0];
            dir.LastShapes[0] = (byte)(d.Shape < 0 ? 0xFF : d.Shape);
            dir.Silent = 0;
            if (!actors[0].IsNone)
            {
                dir.LastMainActors.Add(new KeyValuePair<CharacterId, GameDate>(actors[0], w.Date));
                while (dir.LastMainActors.Count > 8)
                {
                    dir.LastMainActors.RemoveAt(0);
                }

                // A petition answered by a «Весть» with the petitioner as main actor (the request itself was counted when made).
                w.Roleplay.Petitions.RemoveAll(x => x.Who == actors[0]);
            }

            return id;
        }

        private static void Seen(World w, ulong key, int reign)
        {
            List<CourtSeenRow> seen = w.Roleplay.CourtSeen;
            int i = 0;
            while (i < seen.Count && seen[i].Template < key)
            {
                i++;
            }

            if (i < seen.Count && seen[i].Template == key)
            {
                seen[i].Reign = (ushort)reign;
                seen[i].Last = w.Date;
                return;
            }

            seen.Insert(i, new CourtSeenRow { Template = key, Reign = (ushort)reign, Last = w.Date });
        }

        private static CourtSeenRow? SeenOf(World w, ulong key)
        {
            foreach (CourtSeenRow r in w.Roleplay.CourtSeen)
            {
                if (r.Template == key)
                {
                    return r;
                }
            }

            return null;
        }

        /// <summary>The eligible set E with weights, sorted by template key (18 §8.5).</summary>
        public static List<DirectorCandidate> Eligible(World w, MK.Sim.Balance.BalanceTables balance, CharacterId ruler, bool war)
        {
            var list = new List<DirectorCandidate>();
            DirectorState dir = w.Roleplay.Director;
            int reign = Rp.ReignNo(w);
            InnerRow? inner = w.Roleplay.InnerOf(ruler);
            RpCircle circle = RpCircle.Of(w, ruler);
            var defs = new List<EventDef>();
            foreach (EventDef d in w.EventCatalog.Defs)
            {
                if (d.DefKind == EventDefKind.Court && !d.Breaking)
                {
                    defs.Add(d);
                }
            }

            defs.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (EventDef d in defs)
            {
                if (war && !d.WarOk)
                {
                    continue;
                }

                CourtSeenRow? seen = SeenOf(w, d.Key);
                if (seen != null && (seen.Reign == reign || seen.Last.AddYears(12) > w.Date))
                {
                    continue;
                }

                if (d.Category >= 0 && d.Category == dir.LastCategory)
                {
                    continue;
                }

                ChainRow? chain = d.Chain != 0 ? w.Roleplay.ChainOf(d.Chain) : null;
                if (d.Chain != 0)
                {
                    int expect = chain == null || chain.Reign != reign ? 1 : chain.Step + 1;
                    if (d.ChainStep != expect)
                    {
                        continue;
                    }
                }

                if (!EventEngine.IsDue(w, d, ruler, w.Date))
                {
                    continue;
                }

                if (!RpEvents.Bind(w, d, ruler, circle, out CharacterId[] actors))
                {
                    continue;
                }

                if (!actors[0].IsNone && RecentMain(dir, actors[0], w.Date))
                {
                    continue;
                }

                if (!EventEngine.Conditions(w, balance, d, ruler, w.Date, actors, out EventScope _))
                {
                    continue;
                }

                var c = new DirectorCandidate { Def = d, Actors = actors, Weight = 100 };
                Weigh(w, ruler, d, c, inner, dir, chain);
                list.Add(c);
            }

            return list;
        }

        private static bool RecentMain(DirectorState dir, CharacterId c, GameDate date)
        {
            foreach (KeyValuePair<CharacterId, GameDate> kv in dir.LastMainActors)
            {
                if (kv.Key == c && kv.Value.AddDays(182) > date)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Weigh(World w, CharacterId ruler, EventDef d, DirectorCandidate c, InnerRow? inner, DirectorState dir, ChainRow? chain)
        {
            foreach (string t in d.TraitAffinity)
            {
                int depth = Rp.Depth(w, ruler, t);
                if (depth > 0)
                {
                    c.Weight = c.Weight * (10 + 3 * depth) / 10;
                    c.Why.Add("trait_affinity " + t);
                }
            }

            CharacterId main = c.Actors[0];
            if (!main.IsNone)
            {
                if (Rp.AnyBond(w, ruler, main) != null)
                {
                    c.Weight = c.Weight * 15 / 10;
                    c.Why.Add("bond");
                }

                if (Math.Abs(Rp.MemorySum(w, main, ruler)) >= 16)
                {
                    c.Weight = c.Weight * 13 / 10;
                    c.Why.Add("memories");
                }

                foreach (KeyValuePair<CharacterId, GameDate> e in dir.Echoes)
                {
                    if (e.Key == main && e.Value >= w.Date)
                    {
                        c.Weight *= 2;
                        c.Why.Add("echo");
                        break;
                    }
                }

                foreach (PetitionRow p in w.Roleplay.Petitions)
                {
                    if (p.Who == main && d.Shape >= 0 && EventVocabularyShape(d.Shape) == "ask")
                    {
                        c.Weight *= 3;
                        c.Why.Add("petition");
                        break;
                    }
                }
            }

            if (d.Category >= 0 && d.Category < dir.CategoryLast.Length && (dir.CategoryLast[d.Category].Days == 0 || dir.CategoryLast[d.Category].AddYears(3) <= w.Date))
            {
                c.Weight = c.Weight * 15 / 10;
                c.Why.Add("category novelty");
            }

            if (inner != null && inner.Integrity >= 60)
            {
                c.Weight = c.Weight * 13 / 10;
                c.Why.Add("integrity");
            }

            if (d.ChainStep > 1 && chain != null)
            {
                c.Weight *= 3;
                c.Why.Add("chain window");
            }

            if (d.Shape >= 0 && Array.IndexOf(dir.LastShapes, (byte)d.Shape) < 0)
            {
                c.Weight = c.Weight * 13 / 10;
                c.Why.Add("shape novelty");
            }
        }

        private static string EventVocabularyShape(int shape)
            => shape >= 0 && shape < MK.Content.Model.EventVocabulary.Shapes.Count ? MK.Content.Model.EventVocabulary.Shapes[shape] : string.Empty;
    }
}
