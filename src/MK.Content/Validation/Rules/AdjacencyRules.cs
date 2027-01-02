using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Validation.Rules
{
    /// <summary>Shared lookups of the adjacency rules (<c>adjacency.yaml</c>).</summary>
    internal static class AdjacencyIndex
    {
        /// <summary>Adjacency record per county ID (first record wins; lookup only, never enumerated).</summary>
        public static Dictionary<string, AdjacencyRecord> ByCounty(ContentPack pack)
        {
            var map = new Dictionary<string, AdjacencyRecord>(StringComparer.Ordinal);
            foreach (AdjacencyRecord r in pack.Adjacency)
            {
                if (r.County.Length != 0 && !map.ContainsKey(r.County))
                {
                    map.Add(r.County, r);
                }
            }

            return map;
        }

        /// <summary>File name used for pack-level reports about the adjacency file.</summary>
        public static string File(ContentPack pack) => pack.Manifest.Id + "/adjacency.yaml";

        /// <summary>Land link of <paramref name="r"/> to <paramref name="to"/>, or null.</summary>
        public static LandLink? Land(AdjacencyRecord r, string to)
        {
            foreach (LandLink l in r.Land)
            {
                if (string.Equals(l.To, to, StringComparison.Ordinal))
                {
                    return l;
                }
            }

            return null;
        }

        /// <summary>Sea link of <paramref name="r"/> to <paramref name="to"/>, or null.</summary>
        public static SeaLink? Sea(AdjacencyRecord r, string to)
        {
            foreach (SeaLink s in r.Sea)
            {
                if (string.Equals(s.To, to, StringComparison.Ordinal))
                {
                    return s;
                }
            }

            return null;
        }

        /// <summary>Coast flag of a county in the pack era (null when the county has no flag for it).</summary>
        public static bool? Coast(CountyRecord c, string era)
        {
            foreach (EraValue<bool> e in c.Coast)
            {
                if (string.Equals(e.Era, era, StringComparison.Ordinal))
                {
                    return e.Value;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// VAL-G05 (12 §4.4.5, hand-made graph until MapBaker): the adjacency graph is assembled and symmetric. One record
    /// per known county; links point to known counties, never to the county itself, at most once per neighbour; every
    /// link is listed from the other end with the same kind and attributes.
    /// </summary>
    public sealed class AdjacencySymmetryRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public AdjacencySymmetryRule()
            : base("VAL-G05", RuleLevel.Blocking, "county adjacency is symmetric and complete")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            ContentPack pack = ctx.Pack;
            if (pack.Adjacency.Count == 0)
            {
                if (pack.Counties.Count != 0)
                {
                    ctx.Report(DiagnosticSeverity.Warning, AdjacencyIndex.File(pack), pack.Manifest.Id, "pack has counties but no adjacency.yaml: armies cannot move between counties");
                }

                return;
            }

            Dictionary<string, AdjacencyRecord> byCounty = AdjacencyIndex.ByCounty(pack);
            var seenRecords = new HashSet<string>(StringComparer.Ordinal);
            foreach (AdjacencyRecord r in pack.Adjacency)
            {
                if (r.County.Length == 0)
                {
                    continue;
                }

                if (!seenRecords.Add(r.County))
                {
                    ctx.Error(r, "county", "county '" + r.County + "' has more than one adjacency record");
                    continue;
                }

                if (ctx.County(r.County) == null)
                {
                    ctx.Error(r, "county", "unknown county '" + r.County + "'");
                }

                var targets = new HashSet<string>(StringComparer.Ordinal);
                foreach (LandLink l in r.Land)
                {
                    if (CheckTarget(ctx, r, "land", l.To, targets))
                    {
                        CheckLandReverse(ctx, r, l, byCounty);
                    }
                }

                foreach (SeaLink s in r.Sea)
                {
                    if (CheckTarget(ctx, r, "sea", s.To, targets))
                    {
                        CheckSeaReverse(ctx, r, s, byCounty);
                    }
                }
            }

            foreach (CountyRecord c in pack.Counties)
            {
                if (!byCounty.ContainsKey(c.Id))
                {
                    ctx.Error(c, "adjacency", "county has no record in adjacency.yaml");
                }
            }
        }

        private static bool CheckTarget(ValidationContext ctx, AdjacencyRecord r, string list, string to, HashSet<string> targets)
        {
            if (to.Length == 0)
            {
                return false;
            }

            string field = list + "[" + to + "]";
            if (string.Equals(to, r.County, StringComparison.Ordinal))
            {
                ctx.Error(r, field, "county is listed as its own neighbour");
                return false;
            }

            if (ctx.County(to) == null)
            {
                ctx.Error(r, field, "unknown county '" + to + "'");
                return false;
            }

            if (!targets.Add(to))
            {
                ctx.Error(r, field, "neighbour '" + to + "' is listed more than once (a pair has one link: land or sea)");
                return false;
            }

            return true;
        }

        private static void CheckLandReverse(ValidationContext ctx, AdjacencyRecord r, LandLink l, Dictionary<string, AdjacencyRecord> byCounty)
        {
            if (!byCounty.TryGetValue(l.To, out AdjacencyRecord? other))
            {
                return; // reported once as a county without a record
            }

            string field = "land[" + l.To + "]";
            LandLink? back = AdjacencyIndex.Land(other, r.County);
            if (back == null)
            {
                ctx.Error(r, field, AdjacencyIndex.Sea(other, r.County) != null
                    ? "'" + l.To + "' lists this pair as a sea crossing, here it is a land link"
                    : "'" + l.To + "' does not list '" + r.County + "' as a land neighbour (links must be symmetric)");
                return;
            }

            if (string.CompareOrdinal(r.County, l.To) > 0)
            {
                return; // attributes compared once, from the smaller ID
            }

            if (back.Cost != l.Cost)
            {
                ctx.Error(r, field + ".cost", "cost " + l.Cost + " differs from the reverse link (" + back.Cost + ")");
            }

            if (back.Road != l.Road)
            {
                ctx.Error(r, field + ".road", "road flag differs from the reverse link");
            }

            if (!string.Equals(back.River, l.River, StringComparison.Ordinal))
            {
                ctx.Error(r, field + ".river", "river '" + (l.River ?? "none") + "' differs from the reverse link ('" + (back.River ?? "none") + "')");
            }
        }

        private static void CheckSeaReverse(ValidationContext ctx, AdjacencyRecord r, SeaLink s, Dictionary<string, AdjacencyRecord> byCounty)
        {
            if (!byCounty.TryGetValue(s.To, out AdjacencyRecord? other))
            {
                return;
            }

            string field = "sea[" + s.To + "]";
            SeaLink? back = AdjacencyIndex.Sea(other, r.County);
            if (back == null)
            {
                ctx.Error(r, field, AdjacencyIndex.Land(other, r.County) != null
                    ? "'" + s.To + "' lists this pair as a land link, here it is a sea crossing"
                    : "'" + s.To + "' does not list '" + r.County + "' as a sea crossing (links must be symmetric)");
                return;
            }

            if (string.CompareOrdinal(r.County, s.To) < 0 && back.Crossing != s.Crossing)
            {
                ctx.Error(r, field + ".crossing", "crossing " + s.Crossing + " differs from the reverse link (" + back.Crossing + ")");
            }
        }
    }

    /// <summary>
    /// VAL-G08 (12 §4.4.5): every county has at least one neighbour or sea crossing, and every county can be reached
    /// from every other by land and sea.
    /// </summary>
    public sealed class AdjacencyConnectedRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public AdjacencyConnectedRule()
            : base("VAL-G08", RuleLevel.Blocking, "county graph is connected by land and sea")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            ContentPack pack = ctx.Pack;
            if (pack.Adjacency.Count == 0 || pack.Counties.Count == 0)
            {
                return;
            }

            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < pack.Counties.Count; i++)
            {
                if (!index.ContainsKey(pack.Counties[i].Id))
                {
                    index.Add(pack.Counties[i].Id, i);
                }
            }

            // Undirected edges in record order: an asymmetric link still joins the pair (VAL-G05 reports it).
            var edges = new List<int>[pack.Counties.Count];
            for (int i = 0; i < edges.Length; i++)
            {
                edges[i] = new List<int>();
            }

            foreach (AdjacencyRecord r in pack.Adjacency)
            {
                if (!index.TryGetValue(r.County, out int from))
                {
                    continue;
                }

                foreach (LandLink l in r.Land)
                {
                    Join(edges, from, l.To, index);
                }

                foreach (SeaLink s in r.Sea)
                {
                    Join(edges, from, s.To, index);
                }
            }

            var reached = new bool[edges.Length];
            var queue = new Queue<int>();
            reached[0] = true;
            queue.Enqueue(0);
            while (queue.Count != 0)
            {
                int c = queue.Dequeue();
                foreach (int n in edges[c])
                {
                    if (!reached[n])
                    {
                        reached[n] = true;
                        queue.Enqueue(n);
                    }
                }
            }

            string root = pack.Counties[0].Id;
            int unreached = 0;
            for (int i = 0; i < edges.Length; i++)
            {
                CountyRecord c = pack.Counties[i];
                if (edges[i].Count == 0)
                {
                    ctx.Error(c, "adjacency", "county has no land neighbour and no sea crossing");
                }
                else if (!reached[i])
                {
                    unreached++;
                    ctx.Error(c, "adjacency", "county cannot be reached from '" + root + "' by land or sea");
                }
            }

            if (unreached > 0)
            {
                ctx.Report(DiagnosticSeverity.Error, AdjacencyIndex.File(pack), pack.Manifest.Id, unreached.ToString(CultureInfo.InvariantCulture) + " county(ies) lie outside the component of '" + root + "'");
            }
        }

        private static void Join(List<int>[] edges, int from, string to, Dictionary<string, int> index)
        {
            if (!index.TryGetValue(to, out int t) || t == from)
            {
                return;
            }

            if (!edges[from].Contains(t))
            {
                edges[from].Add(t);
            }

            if (!edges[t].Contains(from))
            {
                edges[t].Add(from);
            }
        }
    }

    /// <summary>
    /// VAL-G11 (12 §4.4.5, hand-made graph): a land link that crosses a river names one of the major rivers
    /// (<see cref="ReferenceData.MajorRivers"/>), so the battle crossing modifier (05 §14.6) is applied consistently.
    /// </summary>
    public sealed class RiverCrossingRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public RiverCrossingRule()
            : base("VAL-G11", RuleLevel.Warning, "river crossings name a known major river")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (AdjacencyRecord r in ctx.Pack.Adjacency)
            {
                foreach (LandLink l in r.Land)
                {
                    if (l.River == null)
                    {
                        continue;
                    }

                    bool known = false;
                    foreach (string river in ReferenceData.MajorRivers)
                    {
                        known |= string.Equals(river, l.River, StringComparison.Ordinal);
                    }

                    if (!known)
                    {
                        ctx.Warning(r, "land[" + l.To + "].river", "river '" + l.River + "' is not in the major river list (" + string.Join(", ", ReferenceData.MajorRivers) + ")");
                    }
                }
            }
        }
    }

    /// <summary>
    /// VAL-N01 (MK extension): sea crossings join coastal counties only (11 §4.3 «Побережье» allows the sea crossing).
    /// </summary>
    public sealed class SeaCrossingCoastRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public SeaCrossingCoastRule()
            : base("VAL-N01", RuleLevel.Blocking, "sea crossings join coastal counties")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (AdjacencyRecord r in ctx.Pack.Adjacency)
            {
                if (r.Sea.Count == 0)
                {
                    continue;
                }

                CountyRecord? c = ctx.County(r.County);
                if (c == null)
                {
                    continue; // VAL-G05
                }

                bool? coast = AdjacencyIndex.Coast(c, ctx.Era);
                if (coast != true)
                {
                    ctx.Error(r, "sea", "county '" + r.County + "' has sea crossings but is not coastal in era " + ctx.Era + (coast == null ? " (no coast flag)" : string.Empty));
                }
            }
        }
    }

    /// <summary>
    /// VAL-N02 (MK extension, distance sanity): the class of a land step matches the harder terrain of its two counties
    /// (11 §4.3 → 05 §14.5), unless the link carries a note explaining the exception.
    /// </summary>
    public sealed class LandCostTerrainRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public LandCostTerrainRule()
            : base("VAL-N02", RuleLevel.Warning, "land step class matches terrain")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (AdjacencyRecord r in ctx.Pack.Adjacency)
            {
                LandCostClass? own = ReferenceData.TerrainCostClass(ctx.County(r.County)?.Terrain);
                foreach (LandLink l in r.Land)
                {
                    if (string.CompareOrdinal(r.County, l.To) > 0 || (l.Note != null && l.Note.Trim().Length != 0))
                    {
                        continue;
                    }

                    LandCostClass? other = ReferenceData.TerrainCostClass(ctx.County(l.To)?.Terrain);
                    if (own == null || other == null)
                    {
                        continue;
                    }

                    LandCostClass expected = (int)own.Value >= (int)other.Value ? own.Value : other.Value;
                    if (l.Cost != expected)
                    {
                        ctx.Warning(r, "land[" + l.To + "].cost", "cost " + l.Cost + " differs from the terrain class " + expected + " (harder terrain of the pair); add a note if intended");
                    }
                }
            }
        }
    }
}
