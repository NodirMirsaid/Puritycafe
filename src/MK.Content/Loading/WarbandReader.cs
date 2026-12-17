using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;
using MK.Content.Validation;
using MK.Core;

namespace MK.Content.Loading
{
    /// <summary>
    /// Reader and checks of <c>warbands.yaml</c> (war-ext: historical mercenary companies, 05 §14.9, 11 §7.3). The file has its own
    /// small rule set because a warband is a group, not an entity of the world: sources exist, dates and regiments are sane,
    /// the base county and the leader (if any) exist in the pack, every claim names a field of the record.
    /// </summary>
    internal static class WarbandReader
    {
        /// <summary>Simulation unit types of a composition (<c>war.yaml</c> men_at_arms).</summary>
        internal static readonly string[] UnitKinds = { "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };

        public static WarbandRecord? Read(YNode node)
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

            var composition = new List<KeyValuePair<string, int>>();
            MapReader? comp = m["composition"].AsMap();
            if (comp == null)
            {
                m["composition"].Error(LoadCodes.Required, "required field 'composition' is missing");
            }
            else
            {
                foreach (string kind in UnitKinds)
                {
                    int? n = comp[kind].AsInt();
                    if (n != null)
                    {
                        composition.Add(new KeyValuePair<string, int>(kind, n.Value));
                    }
                }

                comp.Finish();
            }

            WarbandHirers hirers = new WarbandHirers();
            MapReader? h = m["hirers"].AsMap();
            if (h != null)
            {
                hirers = new WarbandHirers { Cultures = h["cultures"].AsStringList(), Faiths = h["faiths"].AsStringList() };
                h.Finish();
            }

            var record = new WarbandRecord
            {
                Id = id,
                NameRu = m.RequiredString("name_ru"),
                NamePeriod = m["name_period"].AsString(),
                Kind = m.Required("kind", n => n.AsEnum(("army", WarbandKind.Army), ("fleet", WarbandKind.Fleet), ("contingent", WarbandKind.Contingent)), WarbandKind.Army),
                Culture = m.RequiredString("culture"),
                Faith = m["faith"].AsString(),
                From = m.Required("from", n => n.AsGameDate(), default(GameDate)),
                Until = m.Required("until", n => n.AsGameDate(), default(GameDate)),
                BaseCounty = m["base_county"].AsString(),
                Composition = composition,
                Hirers = hirers,
                Leader = m["leader"].AsString(),
                Region = m.RequiredString("region"),
                Claims = RecordReader.ReadClaims(m),
                Review = RecordReader.ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public static void Validate(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var counties = new HashSet<string>(StringComparer.Ordinal);
            foreach (CountyRecord c in pack.Counties)
            {
                counties.Add(c.Id);
            }

            var characters = new HashSet<string>(StringComparer.Ordinal);
            foreach (CharacterRecord c in pack.Characters)
            {
                characters.Add(c.Id);
            }

            int aiDrafts = 0;
            foreach (WarbandRecord w in pack.Warbands)
            {
                void Err(string code, string message) => bag.Error(code, message, w.Origin.File, w.Origin.Line, w.Id);

                if (!w.Id.StartsWith("wb.", StringComparison.Ordinal) || w.Id.Length <= 3 || !IsSnake(w.Id.Substring(3)))
                {
                    Err(LoadCodes.BadId, "malformed id '" + w.Id + "' (expected wb.lower_snake_case)");
                }

                if (!ids.Add(w.Id))
                {
                    Err(LoadCodes.DuplicateId, "duplicate warband id '" + w.Id + "'");
                }

                if (Array.IndexOf(ReferenceData.Cultures.ToArrayCopy(), w.Culture) < 0)
                {
                    Err(LoadCodes.UnresolvedReference, "unknown culture '" + w.Culture + "'");
                }

                if (w.Faith != null && Array.IndexOf(ReferenceData.Faiths.ToArrayCopy(), w.Faith) < 0)
                {
                    Err(LoadCodes.UnresolvedReference, "unknown faith '" + w.Faith + "'");
                }

                foreach (string c in w.Hirers.Cultures)
                {
                    if (Array.IndexOf(ReferenceData.Cultures.ToArrayCopy(), c) < 0)
                    {
                        Err(LoadCodes.UnresolvedReference, "unknown hirer culture '" + c + "'");
                    }
                }

                foreach (string f in w.Hirers.Faiths)
                {
                    bool known = f == "chr" || f == "isl" || f == "jud" || Array.IndexOf(ReferenceData.Faiths.ToArrayCopy(), f) >= 0;
                    if (!known)
                    {
                        Err(LoadCodes.UnresolvedReference, "unknown hirer faith '" + f + "' (a faith id or a family chr/isl/jud)");
                    }
                }

                if (w.Until < w.From)
                {
                    Err(LoadCodes.DateRule, "'until' is before 'from'");
                }

                if (w.BaseCounty != null && !counties.Contains(w.BaseCounty))
                {
                    Err(LoadCodes.UnresolvedReference, "base_county '" + w.BaseCounty + "' is not a county of the pack");
                }

                int total = 0;
                foreach (KeyValuePair<string, int> kv in w.Composition)
                {
                    if (kv.Value < 1 || kv.Value > 8)
                    {
                        Err(LoadCodes.BadValue, "composition." + kv.Key + " must be 1-8 regiments");
                    }

                    total += kv.Value;
                }

                if (total < 3 || total > 8)
                {
                    Err(LoadCodes.BadValue, "a company has 3-8 regiments (05 §14.9), got " + total.ToString(CultureInfo.InvariantCulture));
                }

                if (w.Leader != null && !characters.Contains(w.Leader))
                {
                    Err(LoadCodes.UnresolvedReference, "leader '" + w.Leader + "' is not a character of the pack (no invented commanders)");
                }

                if (w.Claims.Count == 0)
                {
                    Err(LoadCodes.NoClaims, "warband has no source claims (12 §1.9.1)");
                }

                bool leaderClaim = false;
                foreach (Claim claim in w.Claims)
                {
                    leaderClaim |= claim.Field == "leader";
                    if (claim.Field != "existence" && Array.IndexOf(ContentSchema.Warband.ToArrayCopy(), claim.Field.Split('.')[0]) < 0)
                    {
                        Err(LoadCodes.UnknownClaimField, "claim refers to unknown field '" + claim.Field + "'");
                    }

                    foreach (SourceRef s in claim.Sources)
                    {
                        if (!sources.Contains(s.Src))
                        {
                            Err(LoadCodes.UnresolvedReference, "claim cites unknown source '" + s.Src + "' (not in sources.yaml)");
                        }
                    }
                }

                if (w.Leader != null && !leaderClaim)
                {
                    Err(LoadCodes.NoClaims, "a named leader needs a claim with field 'leader' and a source");
                }

                if (w.Review.State == ReviewState.AiDraft)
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
                bag.Warning(LoadCodes.AiDraft, aiDrafts.ToString(CultureInfo.InvariantCulture) + " warband(s) are AI drafts (review.state: ai_draft); a historian must verify every claim", pack.Manifest.Id);
            }
        }

        private static string[] ToArrayCopy(this IReadOnlyList<string> list)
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
