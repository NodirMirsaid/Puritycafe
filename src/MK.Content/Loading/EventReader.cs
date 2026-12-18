using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;
using MK.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Content.Loading
{
    /// <summary>
    /// Reader and checks of <c>events.yaml</c> («Вести» of the playable prototype, 17 §6.2). Rules: IDs <c>ev.snake_case</c>, unique;
    /// title and text present, text ≤ 60 words; 2–3 options with unique keys and 1–4 effects each; the default option exists;
    /// every condition and effect is on the white list (<see cref="EventVocabulary"/>) with known arguments of the right type;
    /// characters, titles and counties exist in the pack; a historical node has claims whose sources are in <c>sources.yaml</c>
    /// (the history rule: only real people, places and events with sources); dates of the window are ordered.
    /// </summary>
    internal static class EventReader
    {
        public static EventRecord? Read(YNode node)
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

            var trigger = new EventTrigger();
            MapReader? t = m["trigger"].AsMap();
            if (t == null)
            {
                m["trigger"].Error(LoadCodes.Required, "required field 'trigger' is missing");
            }
            else
            {
                trigger = new EventTrigger
                {
                    From = t["from"].AsGameDate(),
                    Until = t["until"].AsGameDate(),
                    ChancePct = t["chance_pct"].AsInt() ?? 100,
                    Once = t["once"].AsBool() ?? false,
                    CooldownYears = t["cooldown_years"].AsInt() ?? 0,
                    Conditions = t["conditions"].AsList(ReadTerm),
                };
                t.Finish();
            }

            var record = new EventRecord
            {
                Id = id,
                Kind = m.Required("kind", n => n.AsEnum(("historical", EventKind.Historical), ("system", EventKind.System)), EventKind.System),
                TitleRu = m.RequiredString("title_ru"),
                TextRu = m.RequiredString("text_ru"),
                Trigger = trigger,
                ExpiresDays = m["expires_days"].AsInt() ?? 60,
                DefaultOption = m.RequiredString("default_option"),
                Options = m["options"].AsList(ReadOption),
                Claims = RecordReader.ReadClaims(m),
                Review = RecordReader.ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        private static EventOptionRecord? ReadOption(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var o = new EventOptionRecord
            {
                Id = m.RequiredString("id"),
                LabelRu = m.RequiredString("label_ru"),
                HintRu = m["hint_ru"].AsString(),
                Effects = m["effects"].AsList(ReadTerm),
            };
            m.Finish();
            return o;
        }

        // A term is a flat mapping { kind: ..., arg: value, ... } of scalars; arguments keep file order.
        private static EventTerm? ReadTerm(YNode node)
        {
            if (!(node.Raw is YamlMappingNode map))
            {
                node.Error(LoadCodes.BadValue, "expected a mapping { kind: ..., ... }");
                return null;
            }

            string kind = string.Empty;
            var args = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<YamlNode, YamlNode> pair in map.Children)
            {
                string key = (pair.Key as YamlScalarNode)?.Value ?? string.Empty;
                if (!(pair.Value is YamlScalarNode v) || v.Value == null)
                {
                    node.Error(LoadCodes.BadValue, "argument '" + key + "' must be a single value");
                    continue;
                }

                if (key == "kind")
                {
                    kind = v.Value;
                }
                else
                {
                    args.Add(new KeyValuePair<string, string>(key, v.Value));
                }
            }

            if (kind.Length == 0)
            {
                node.Error(LoadCodes.Required, "a term needs 'kind'");
            }

            return new EventTerm { Kind = kind, Args = args, Line = node.Line };
        }

        public static void Validate(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var counties = new HashSet<string>(StringComparer.Ordinal);
            var titles = new HashSet<string>(StringComparer.Ordinal);
            var characters = new HashSet<string>(StringComparer.Ordinal);
            foreach (CountyRecord c in pack.Counties)
            {
                counties.Add(c.Id);
            }

            foreach (TitleRecord ti in pack.Titles)
            {
                titles.Add(ti.Id);
            }

            foreach (CharacterRecord c in pack.Characters)
            {
                characters.Add(c.Id);
            }

            foreach (BirthArrivalRecord b in pack.BirthsArrivals)
            {
                characters.Add(b.Id);
            }

            int aiDrafts = 0;
            foreach (EventRecord e in pack.Events)
            {
                void Err(string code, string message, int line = 0) => bag.Error(code, message, e.Origin.File, line > 0 ? line : e.Origin.Line, e.Id);

                if (!e.Id.StartsWith("ev.", StringComparison.Ordinal) || e.Id.Length <= 3 || !IsSnake(e.Id.Substring(3)))
                {
                    Err(LoadCodes.BadId, "malformed id '" + e.Id + "' (expected ev.lower_snake_case)");
                }

                if (!ids.Add(e.Id))
                {
                    Err(LoadCodes.DuplicateId, "duplicate event id '" + e.Id + "'");
                }

                int words = Words(e.TextRu);
                if (words > EventRecord.MaxWords)
                {
                    Err(LoadCodes.BadValue, "text_ru has " + words.ToString(CultureInfo.InvariantCulture) + " words (≤ " + EventRecord.MaxWords.ToString(CultureInfo.InvariantCulture) + ", 17 §6.2)");
                }

                if (e.Options.Count < 2 || e.Options.Count > 3)
                {
                    Err(LoadCodes.BadValue, "a «Весть» has 2–3 options (17 §6.2), got " + e.Options.Count.ToString(CultureInfo.InvariantCulture));
                }

                if (e.ExpiresDays < 7 || e.ExpiresDays > 365)
                {
                    Err(LoadCodes.BadValue, "expires_days must be 7..365");
                }

                EventTrigger t = e.Trigger;
                if (t.ChancePct < 1 || t.ChancePct > 100)
                {
                    Err(LoadCodes.BadValue, "trigger.chance_pct must be 1..100");
                }

                if (t.CooldownYears < 0 || t.CooldownYears > 100)
                {
                    Err(LoadCodes.BadValue, "trigger.cooldown_years must be 0..100");
                }

                if (t.From != null && t.Until != null && t.Until.Value < t.From.Value)
                {
                    Err(LoadCodes.DateRule, "trigger.until is before trigger.from");
                }

                foreach (EventTerm c in t.Conditions)
                {
                    CheckTerm(c, EventVocabulary.Conditions, "condition", Err);
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);
                bool hasDefault = false;
                foreach (EventOptionRecord o in e.Options)
                {
                    if (!keys.Add(o.Id))
                    {
                        Err(LoadCodes.DuplicateId, "duplicate option '" + o.Id + "'");
                    }

                    hasDefault |= o.Id == e.DefaultOption;
                    if (o.Effects.Count < 1 || o.Effects.Count > 4)
                    {
                        Err(LoadCodes.BadValue, "option '" + o.Id + "' needs 1–4 effects");
                    }

                    foreach (EventTerm f in o.Effects)
                    {
                        CheckTerm(f, EventVocabulary.Effects, "effect", Err);
                    }
                }

                if (!hasDefault)
                {
                    Err(LoadCodes.UnresolvedReference, "default_option '" + e.DefaultOption + "' is not an option of the event");
                }

                if (e.Kind == EventKind.Historical && e.Claims.Count == 0)
                {
                    Err(LoadCodes.NoClaims, "a historical «Весть» needs claims with sources (12 §1.9.1)");
                }

                foreach (Claim claim in e.Claims)
                {
                    if (claim.Field != "existence" && Array.IndexOf(ToArray(ContentSchema.Event), claim.Field.Split('.')[0]) < 0)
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

                if (e.Review.State == ReviewState.AiDraft)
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
                bag.Warning(LoadCodes.AiDraft, aiDrafts.ToString(CultureInfo.InvariantCulture) + " event(s) are AI drafts (review.state: ai_draft); a historian must verify every claim and an editor every text", pack.Manifest.Id);
            }

            void CheckTerm(EventTerm term, IReadOnlyDictionary<string, EventArgSpec[]> vocabulary, string what, Action<string, string, int> err)
            {
                if (!vocabulary.TryGetValue(term.Kind, out EventArgSpec[]? specs))
                {
                    err(LoadCodes.BadValue, "unknown " + what + " kind '" + term.Kind + "' (not on the white list)", term.Line);
                    return;
                }

                foreach (KeyValuePair<string, string> kv in term.Args)
                {
                    if (Array.Find(specs, s => s.Name == kv.Key) == null)
                    {
                        err(LoadCodes.UnknownField, what + " '" + term.Kind + "': unknown argument '" + kv.Key + "'", term.Line);
                    }
                }

                foreach (EventArgSpec spec in specs)
                {
                    string? v = term.Arg(spec.Name);
                    if (v == null)
                    {
                        if (spec.Required)
                        {
                            err(LoadCodes.Required, what + " '" + term.Kind + "': missing argument '" + spec.Name + "'", term.Line);
                        }

                        continue;
                    }

                    string? problem = spec.Type switch
                    {
                        EventArgType.Int => int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ? null : "an integer",
                        EventArgType.Character => characters.Contains(v) ? null : "a character of the pack",
                        EventArgType.Title => titles.Contains(v) ? null : "a title of the pack",
                        EventArgType.CountyRef => v == "capital" || v == "scope" || counties.Contains(v) ? null : "capital, scope or a county of the pack",
                        _ => IndexOf(spec.Choices, v) >= 0 ? null : "one of " + string.Join(", ", spec.Choices),
                    };
                    if (problem != null)
                    {
                        err(LoadCodes.BadValue, what + " '" + term.Kind + "': argument '" + spec.Name + "' = '" + v + "' must be " + problem, term.Line);
                    }
                }
            }
        }

        /// <summary>Words of a Russian text: runs of letters or digits (hyphenated words count once).</summary>
        public static int Words(string text)
        {
            int n = 0;
            bool inWord = false;
            foreach (char c in text ?? string.Empty)
            {
                bool w = char.IsLetterOrDigit(c) || (inWord && (c == '-' || c == '\''));
                if (w && !inWord)
                {
                    n++;
                }

                inWord = w;
            }

            return n;
        }

        private static int IndexOf(IReadOnlyList<string> list, string v)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == v)
                {
                    return i;
                }
            }

            return -1;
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
