using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;
using MK.Core;

namespace MK.Content.Loading
{
    /// <summary>
    /// Reader and checks of <c>chapters.yaml</c> (21 «Завязка»: «Главы», «Дела», the pool «Дела короля» and the prologue). The file has
    /// its own rule set like the warbands: ids and orders are sane, a chapter has 4–6 deeds and one capstone, every deed names a
    /// known condition, a sheet and a reward, and every historical statement (the history note of a chapter, the line of a
    /// prologue scene) is a claim with a registered source.
    /// </summary>
    internal static class ChapterReader
    {
        private const int MinDeeds = 4;
        private const int MaxDeeds = 6;

        public static ChapterRecord? Read(YNode node)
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

            var record = new ChapterRecord
            {
                Id = id,
                Kind = m.Required("kind", n => n.AsEnum(("chapter", ChapterKind.Chapter), ("evergreen", ChapterKind.Evergreen), ("prologue", ChapterKind.Prologue)), ChapterKind.Chapter),
                Order = m.Required("order", n => n.AsInt(), 0),
                Numeral = m["numeral"].AsString(),
                TitleRu = m.RequiredString("title_ru"),
                YearsRu = m["years_ru"].AsString(),
                From = m["from"].AsGameDate(),
                Until = m["until"].AsGameDate(),
                IntroRu = m["intro_ru"].AsString(),
                TeaserRu = m["teaser_ru"].AsString(),
                Plate = m["plate"].AsString(),
                DateRu = m["date_ru"].AsString(),
                TextRu = m["text_ru"].AsString(),
                Deeds = m["deeds"].AsList(ReadDeed),
                Claims = RecordReader.ReadClaims(m),
                Review = RecordReader.ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        private static DeedRecord? ReadDeed(YNode node)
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

            var nav = new DeedNav();
            MapReader? n = m["nav"].AsMap();
            if (n == null)
            {
                m["nav"].Error(LoadCodes.Required, "required field 'nav' is missing");
            }
            else
            {
                nav = new DeedNav { Sheet = n.RequiredString("sheet"), Tab = n["tab"].AsString(), Target = n["target"].AsString() };
                n.Finish();
            }

            int prestige = 0;
            int piety = 0;
            int gold = 0;
            MapReader? r = m["reward"].AsMap();
            if (r == null)
            {
                m["reward"].Error(LoadCodes.Required, "required field 'reward' is missing");
            }
            else
            {
                prestige = r["prestige"].AsInt() ?? 0;
                piety = r["piety"].AsInt() ?? 0;
                gold = r["gold"].AsInt() ?? 0;
                r.Finish();
            }

            var deed = new DeedRecord
            {
                Id = id,
                Area = m.RequiredString("area"),
                Capstone = m["capstone"].AsBool() ?? false,
                TitleRu = m.RequiredString("title_ru"),
                WhyRu = m.RequiredString("why_ru"),
                HowRu = m.RequiredString("how_ru"),
                ProgressRu = m.RequiredString("progress_ru"),
                Condition = m.RequiredString("condition"),
                Need = m.Required("need", x => x.AsInt(), 0),
                Param = m["param"].AsInt() ?? 0,
                Relative = m["relative"].AsBool() ?? false,
                Nav = nav,
                Prestige = prestige,
                Piety = piety,
                Gold = gold,
            };
            m.Finish();
            return deed;
        }

        public static void Validate(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var deedIds = new HashSet<string>(StringComparer.Ordinal);
            var orders = new HashSet<string>(StringComparer.Ordinal);
            var counties = new HashSet<string>(StringComparer.Ordinal);
            foreach (CountyRecord c in pack.Counties)
            {
                counties.Add(c.Id);
            }

            int aiDrafts = 0;
            GameDate lastUntil = default;
            bool anyChapter = false;
            foreach (ChapterRecord ch in pack.Chapters)
            {
                void Err(string code, string message) => bag.Error(code, message, ch.Origin.File, ch.Origin.Line, ch.Id);

                if (!IsId(ch.Id, "chp."))
                {
                    Err(LoadCodes.BadId, "malformed id '" + ch.Id + "' (expected chp.lower_snake_case)");
                }

                if (!ids.Add(ch.Id))
                {
                    Err(LoadCodes.DuplicateId, "duplicate chapter id '" + ch.Id + "'");
                }

                if (ch.Order < 1 || !orders.Add(ch.Kind + ":" + ch.Order.ToString(CultureInfo.InvariantCulture)))
                {
                    Err(LoadCodes.BadValue, "order must be 1 or more and unique among the records of one kind");
                }

                if (ch.Plate != null && !Has(ChapterVocabulary.Plates, ch.Plate))
                {
                    Err(LoadCodes.UnresolvedReference, "unknown plate '" + ch.Plate + "'");
                }

                switch (ch.Kind)
                {
                    case ChapterKind.Chapter:
                        if (ch.From == null || ch.Until == null || string.IsNullOrEmpty(ch.IntroRu) || string.IsNullOrEmpty(ch.Numeral) || string.IsNullOrEmpty(ch.YearsRu) || string.IsNullOrEmpty(ch.TeaserRu) || ch.Plate == null)
                        {
                            Err(LoadCodes.Required, "a chapter needs numeral, years_ru, from, until, intro_ru, teaser_ru and plate");
                        }
                        else
                        {
                            if (ch.Until.Value < ch.From.Value)
                            {
                                Err(LoadCodes.DateRule, "'until' is before 'from'");
                            }

                            if (anyChapter && ch.From.Value <= lastUntil)
                            {
                                Err(LoadCodes.DateRule, "chapters must follow each other in file order without overlap");
                            }

                            lastUntil = ch.Until.Value;
                            anyChapter = true;
                        }

                        if (ch.Deeds.Count < MinDeeds || ch.Deeds.Count > MaxDeeds)
                        {
                            Err(LoadCodes.BadValue, "a chapter has " + MinDeeds.ToString(CultureInfo.InvariantCulture) + "–" + MaxDeeds.ToString(CultureInfo.InvariantCulture) + " deeds, got " + ch.Deeds.Count.ToString(CultureInfo.InvariantCulture));
                        }

                        int capstones = 0;
                        foreach (DeedRecord d in ch.Deeds)
                        {
                            capstones += d.Capstone ? 1 : 0;
                        }

                        if (capstones != 1)
                        {
                            Err(LoadCodes.BadValue, "a chapter has exactly one capstone deed");
                        }

                        if (!HasClaim(ch, "history"))
                        {
                            Err(LoadCodes.NoClaims, "a chapter needs a history note: claims with field 'history', a source and a reliability mark");
                        }

                        break;
                    case ChapterKind.Evergreen:
                        if (ch.Deeds.Count == 0)
                        {
                            Err(LoadCodes.Required, "the evergreen pool needs deeds");
                        }

                        foreach (DeedRecord d in ch.Deeds)
                        {
                            if (!d.Relative || d.Capstone)
                            {
                                Err(LoadCodes.BadValue, "deed '" + d.Id + "' of the evergreen pool must be relative and no capstone");
                            }
                        }

                        break;
                    default:
                        if (string.IsNullOrEmpty(ch.TextRu) || string.IsNullOrEmpty(ch.DateRu) || ch.Plate == null)
                        {
                            Err(LoadCodes.Required, "a prologue scene needs date_ru, text_ru and plate");
                        }

                        if (ch.Deeds.Count != 0)
                        {
                            Err(LoadCodes.BadValue, "a prologue scene has no deeds");
                        }

                        if (!HasClaim(ch, "text_ru"))
                        {
                            Err(LoadCodes.NoClaims, "a prologue scene needs a claim with field 'text_ru', a source and a reliability mark");
                        }

                        break;
                }

                foreach (DeedRecord d in ch.Deeds)
                {
                    ValidateDeed(d, deedIds, counties, Err);
                }

                foreach (Claim claim in ch.Claims)
                {
                    if (claim.Field != "history" && claim.Field != "text_ru")
                    {
                        Err(LoadCodes.UnknownClaimField, "claim refers to unknown field '" + claim.Field + "' (history or text_ru)");
                    }

                    if (string.IsNullOrEmpty(claim.Value))
                    {
                        Err(LoadCodes.Required, "a claim of a chapter needs a value: the statement itself");
                    }

                    if (claim.Sources.Count == 0)
                    {
                        Err(LoadCodes.NoClaims, "a claim of a chapter needs at least one source");
                    }

                    foreach (SourceRef s in claim.Sources)
                    {
                        if (!sources.Contains(s.Src))
                        {
                            Err(LoadCodes.UnresolvedReference, "claim cites unknown source '" + s.Src + "' (not in sources.yaml)");
                        }
                    }
                }

                if (ch.Review.State == ReviewState.AiDraft)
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
                bag.Warning(LoadCodes.AiDraft, aiDrafts.ToString(CultureInfo.InvariantCulture) + " chapter record(s) are AI drafts (review.state: ai_draft); a historian must verify every claim", pack.Manifest.Id);
            }
        }

        private static void ValidateDeed(DeedRecord d, HashSet<string> deedIds, HashSet<string> counties, Action<string, string> err)
        {
            if (!IsId(d.Id, "deed."))
            {
                err(LoadCodes.BadId, "malformed deed id '" + d.Id + "' (expected deed.lower_snake_case)");
            }

            if (!deedIds.Add(d.Id))
            {
                err(LoadCodes.DuplicateId, "duplicate deed id '" + d.Id + "'");
            }

            if (!Has(ChapterVocabulary.Conditions, d.Condition))
            {
                err(LoadCodes.BadValue, "deed '" + d.Id + "': unknown condition '" + d.Condition + "'");
            }

            if (!Has(ChapterVocabulary.Areas, d.Area))
            {
                err(LoadCodes.BadValue, "deed '" + d.Id + "': unknown area '" + d.Area + "'");
            }

            if (!Has(ChapterVocabulary.Sheets, d.Nav.Sheet))
            {
                err(LoadCodes.BadValue, "deed '" + d.Id + "': unknown sheet '" + d.Nav.Sheet + "'");
            }

            if (d.Nav.Target != null && d.Nav.Target != "capital" && d.Nav.Target != "heir" && !counties.Contains(d.Nav.Target))
            {
                err(LoadCodes.UnresolvedReference, "deed '" + d.Id + "': nav.target must be capital, heir or a county of the pack");
            }

            if (d.Need < 1 && d.Condition != "keep_realm")
            {
                err(LoadCodes.BadValue, "deed '" + d.Id + "': need must be 1 or more");
            }

            if (d.Prestige < 0 || d.Piety < 0 || d.Gold < 0 || d.Prestige + d.Piety + d.Gold == 0)
            {
                err(LoadCodes.BadValue, "deed '" + d.Id + "': a reward is not negative and not empty");
            }

            if (d.ProgressRu.IndexOf("{have}", StringComparison.Ordinal) < 0)
            {
                err(LoadCodes.BadValue, "deed '" + d.Id + "': progress_ru must show {have}");
            }
        }

        private static bool HasClaim(ChapterRecord ch, string field)
        {
            foreach (Claim c in ch.Claims)
            {
                if (c.Field == field)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Has(IReadOnlyList<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsId(string id, string prefix)
        {
            if (!id.StartsWith(prefix, StringComparison.Ordinal) || id.Length <= prefix.Length)
            {
                return false;
            }

            for (int i = prefix.Length; i < id.Length; i++)
            {
                char c = id[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
