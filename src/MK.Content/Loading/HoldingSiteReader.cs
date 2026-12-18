using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;

namespace MK.Content.Loading
{
    /// <summary>
    /// Reader and checks of <c>holdings.yaml</c> (16 §1.3, §1.12, play/sim-build): holdings of zone A on 1.1.867 and free sites.
    /// Rules: ids are <c>hld.lower_snake</c> and unique; county and place exist in the pack and the place lies in that county;
    /// every row has claims citing registered sources (AC-16-B-10), and a row with <c>burh_hides</c> has a claim on that field;
    /// a burh site needs hides (AC-16-B-04); tags come from a closed list; at most 5 holdings per county (start rows).
    /// </summary>
    internal static class HoldingSiteReader
    {
        /// <summary>Allowed tags.</summary>
        internal static readonly string[] Tags = { "roman_town", "wic", "royal_vill", "minster", "see", "capital", "burh_site", "river", "coast", "mint_site" };

        public static HoldingSiteRecord? Read(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = m.RequiredString("id");
            if (id.Length != 0)
            {
                m.Label(id);
            }

            var record = new HoldingSiteRecord
            {
                Id = id,
                County = m.RequiredString("county"),
                Place = m.RequiredString("place"),
                Type = m.Required("type", n => n.AsEnum(("castle", HoldingSiteType.Castle), ("town", HoldingSiteType.Town), ("temple", HoldingSiteType.Temple)), HoldingSiteType.Castle),
                Start = m.Required("start", n => n.AsBool(), false),
                NameRu = m.RequiredString("name_ru"),
                Tags = m["tags"].AsStringList(),
                BurhHides = m["burh_hides"].AsInt(),
                GreatWork = m["great_work"].AsBool() ?? false,
                StartBuildings = m["start_buildings"].AsStringList(),
                Claims = RecordReader.ReadClaims(m),
                Review = RecordReader.ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public static void Validate(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
        {
            var counties = new HashSet<string>(StringComparer.Ordinal);
            foreach (CountyRecord c in pack.Counties)
            {
                counties.Add(c.Id);
            }

            var places = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (PlaceRecord p in pack.Places)
            {
                places[p.Id] = p.County;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var startPerCounty = new Dictionary<string, int>(StringComparer.Ordinal);
            int aiDrafts = 0;
            foreach (HoldingSiteRecord h in pack.HoldingSites)
            {
                void Err(string code, string message) => bag.Error(code, message, h.Origin.File, h.Origin.Line, h.Id);

                if (!h.Id.StartsWith("hld.", StringComparison.Ordinal) || h.Id.Length <= 4 || !IsSnake(h.Id.Substring(4)))
                {
                    Err(LoadCodes.BadId, "malformed id '" + h.Id + "' (expected hld.lower_snake_case)");
                }

                if (!ids.Add(h.Id))
                {
                    Err(LoadCodes.DuplicateId, "duplicate holding id '" + h.Id + "'");
                }

                if (!counties.Contains(h.County))
                {
                    Err(LoadCodes.UnresolvedReference, "county '" + h.County + "' is not a county of the pack");
                }

                if (!places.TryGetValue(h.Place, out string? placeCounty))
                {
                    Err(LoadCodes.UnresolvedReference, "place '" + h.Place + "' is not a place of the pack (a holding stands on an attested place, 14 D14-03)");
                }
                else if (placeCounty != null && placeCounty != h.County)
                {
                    Err(LoadCodes.BadValue, "place '" + h.Place + "' lies in " + placeCounty + ", not in " + h.County);
                }

                bool burhSite = false;
                foreach (string t in h.Tags)
                {
                    burhSite |= t == "burh_site";
                    if (Array.IndexOf(Tags, t) < 0)
                    {
                        Err(LoadCodes.BadValue, "unknown tag '" + t + "'");
                    }
                }

                if (burhSite && (h.BurhHides == null || h.BurhHides.Value <= 0))
                {
                    Err(LoadCodes.BadValue, "a burh_site needs burh_hides of the Burghal Hidage (AC-16-B-04)");
                }

                if (h.BurhHides != null && (h.BurhHides.Value <= 0 || h.BurhHides.Value > 10000))
                {
                    Err(LoadCodes.BadValue, "burh_hides must be 1..10000");
                }

                if (h.BurhHides != null && !burhSite)
                {
                    Err(LoadCodes.BadValue, "burh_hides given but the row has no burh_site tag");
                }

                if (h.GreatWork && h.Start)
                {
                    Err(LoadCodes.BadValue, "a Great work site cannot be a starting holding");
                }

                foreach (string b in h.StartBuildings)
                {
                    int colon = b.IndexOf(':');
                    if (colon <= 0 || colon == b.Length - 1 || !int.TryParse(b.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int lvl) || lvl < 1 || lvl > 4)
                    {
                        Err(LoadCodes.BadValue, "start building '" + b + "' must be 'line:level' with level 1..4");
                    }
                }

                if (h.Start)
                {
                    startPerCounty.TryGetValue(h.County, out int n);
                    startPerCounty[h.County] = n + 1;
                    if (n + 1 > 5)
                    {
                        Err(LoadCodes.BadValue, "more than 5 starting holdings in " + h.County);
                    }
                }

                if (h.Claims.Count == 0)
                {
                    Err(LoadCodes.NoClaims, "holding has no source claims (AC-16-B-10)");
                }

                bool hidesClaim = false;
                foreach (Claim claim in h.Claims)
                {
                    hidesClaim |= claim.Field == "burh_hides";
                    if (claim.Field != "existence" && Array.IndexOf(ToArray(ContentSchema.HoldingSite), claim.Field.Split('.')[0]) < 0)
                    {
                        Err(LoadCodes.UnknownClaimField, "claim refers to unknown field '" + claim.Field + "'");
                    }

                    foreach (SourceRef s in claim.Sources)
                    {
                        if (!sources.Contains(s.Src))
                        {
                            Err(LoadCodes.UnresolvedReference, "claim cites unknown source '" + s.Src + "' (not in sources.yaml)");
                        }

                        if (string.IsNullOrEmpty(s.Locus))
                        {
                            Err(LoadCodes.NoClaims, "claim source '" + s.Src + "' has no locus (16 §1.3)");
                        }
                    }
                }

                if (h.BurhHides != null && !hidesClaim)
                {
                    Err(LoadCodes.NoClaims, "burh_hides needs a claim with field 'burh_hides' and a source");
                }

                if (h.Review.State == ReviewState.AiDraft)
                {
                    aiDrafts++;
                    if (!options.AllowAiDraft)
                    {
                        Err(LoadCodes.AiDraft, "record is an unreviewed AI draft (review.state: ai_draft) and cannot enter this build");
                    }
                }
            }

            if (aiDrafts > 0 && options.AllowAiDraft)
            {
                bag.Warning(LoadCodes.AiDraft, aiDrafts.ToString(CultureInfo.InvariantCulture) + " holding(s) are AI drafts (review.state: ai_draft); a historian must verify every claim", pack.Manifest.Id);
            }
        }

        private static string[] ToArray(IReadOnlyList<string> list)
        {
            var a = new string[list.Count];
            for (int i = 0; i < a.Length; i++)
            {
                a[i] = list[i];
            }

            return a;
        }

        private static bool IsSnake(string s)
        {
            foreach (char c in s)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                {
                    return false;
                }
            }

            return s.Length > 0;
        }
    }
}
