using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;
using MK.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Content.Loading
{
    /// <summary>
    /// Reader and checks of <c>events.yaml</c> and of the role-play <c>episodes/*.yaml</c> (rp/history: same format plus actors, chains,
    /// trait seals and the role-play vocabulary; ≤ 80 words, 2–4 options) («Вести» of the playable prototype, 17 §6.2). Rules: IDs <c>ev.snake_case</c>, unique;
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
                Kind = m.Required("kind", n => n.AsEnum(("historical", EventKind.Historical), ("system", EventKind.System), ("court", EventKind.Court)), EventKind.System),
                TitleRu = m.RequiredString("title_ru"),
                TextRu = m.RequiredString("text_ru"),
                Trigger = trigger,
                ExpiresDays = m["expires_days"].AsInt() ?? 60,
                DefaultOption = m.RequiredString("default_option"),
                Options = m["options"].AsList(ReadOption),
                Actors = m["actors"].AsList(ReadActor),
                Chain = m["chain"].AsString(),
                ChainStep = m["chain_step"].AsInt(),
                Replaces = m["replaces"].AsString(),
                Legend = m["legend"].AsBool() ?? false,
                Category = m["category"].AsString(),
                Shape = m["shape"].AsString(),
                Situation = m["situation"].AsString(),
                WarOk = m["war_ok"].AsBool() ?? false,
                TraitAffinity = m["trait_affinity"].AsStringList(),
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
                Seals = m["seals"].AsList(ReadSeal),
                OnlyTrait = m["only_trait"].AsString(),
                AsHistory = m["as_history"].AsBool() ?? false,
                Tags = m["tags"].AsStringList(),
                Size = m["size"].AsString(),
                InnerRu = m["inner_ru"].AsString(),
            };
            m.Finish();
            return o;
        }

        private static EventSeal? ReadSeal(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var seal = new EventSeal
            {
                Trait = m.RequiredString("trait"),
                Mode = m.Required("mode", n => n.AsEnum(("in", SealMode.In), ("against", SealMode.Against)), SealMode.In),
                Big = (m["weight"].AsEnum(("small", false), ("big", true))) ?? false,
            };
            m.Finish();
            return seal;
        }

        private static EventActor? ReadActor(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var actor = new EventActor
            {
                Key = m.RequiredString("key"),
                Character = m["character"].AsString(),
                Role = m["role"].AsString(),
                Trait = m["trait"].AsString(),
                NotTrait = m["not_trait"].AsString(),
                Sex = m["sex"].AsString(),
                MinAge = m["min_age"].AsInt(),
                MaxAge = m["max_age"].AsInt(),
                Thread = m["thread"].AsString(),
                MinOpinion = m["min_opinion"].AsInt(),
                MaxOpinion = m["max_opinion"].AsInt(),
                Line = node.Line,
            };
            m.Finish();
            return actor;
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
            var ctx = new Ctx(pack, sources, bag, options);
            CheckList(ctx, pack.Events, false);
            CheckList(ctx, pack.Episodes, true);
            CheckChains(ctx);
            CheckPool(ctx);
            if (ctx.AiDrafts > 0 && options.AllowAiDraft)
            {
                bag.Warning(LoadCodes.AiDraft, ctx.AiDrafts.ToString(CultureInfo.InvariantCulture) + " event(s) are AI drafts (review.state: ai_draft); a historian must verify every claim and an editor every text", pack.Manifest.Id);
            }
        }

        /// <summary>Shared lookups of one validation pass.</summary>
        private sealed class Ctx
        {
            public Ctx(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
            {
                Pack = pack;
                Sources = sources;
                Bag = bag;
                Options = options;
                foreach (CountyRecord c in pack.Counties)
                {
                    Counties.Add(c.Id);
                }

                foreach (TitleRecord ti in pack.Titles)
                {
                    Titles.Add(ti.Id);
                }

                foreach (CharacterRecord c in pack.Characters)
                {
                    Characters.Add(c.Id);
                    if (!Deaths.ContainsKey(c.Id))
                    {
                        Deaths.Add(c.Id, c.Death?.Edtf.Latest);
                    }
                }

                foreach (BirthArrivalRecord b in pack.BirthsArrivals)
                {
                    Characters.Add(b.Id);
                    if (!Deaths.ContainsKey(b.Id))
                    {
                        Deaths.Add(b.Id, b.Death?.Edtf.Latest);
                    }
                }

                foreach (TraitRecord t in pack.Traits)
                {
                    if (!Traits.ContainsKey(t.Id))
                    {
                        Traits.Add(t.Id, t.Kind);
                    }
                }

                foreach (EventRecord e in pack.Events)
                {
                    AddOptions(e);
                }

                foreach (EventRecord e in pack.Episodes)
                {
                    AddOptions(e);
                }
            }

            public ContentPack Pack { get; }

            public SourceRegistry Sources { get; }

            public DiagnosticBag Bag { get; }

            public LoadOptions Options { get; }

            public HashSet<string> Ids { get; } = new HashSet<string>(StringComparer.Ordinal);

            public HashSet<string> Counties { get; } = new HashSet<string>(StringComparer.Ordinal);

            public HashSet<string> Titles { get; } = new HashSet<string>(StringComparer.Ordinal);

            public HashSet<string> Characters { get; } = new HashSet<string>(StringComparer.Ordinal);

            public Dictionary<string, GameDate?> Deaths { get; } = new Dictionary<string, GameDate?>(StringComparer.Ordinal);

            public Dictionary<string, TraitKind> Traits { get; } = new Dictionary<string, TraitKind>(StringComparer.Ordinal);

            public Dictionary<string, List<string>> EventOptions { get; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            public int AiDrafts { get; set; }

            private void AddOptions(EventRecord e)
            {
                if (EventOptions.ContainsKey(e.Id))
                {
                    return;
                }

                var keys = new List<string>();
                foreach (EventOptionRecord o in e.Options)
                {
                    keys.Add(o.Id);
                }

                EventOptions.Add(e.Id, keys);
            }
        }

        private static void CheckList(Ctx ctx, IReadOnlyList<EventRecord> list, bool episodes)
        {
            foreach (EventRecord e in list)
            {
                void Err(string code, string message, int line = 0) => ctx.Bag.Error(code, message, e.Origin.File, line > 0 ? line : e.Origin.Line, e.Id);

                if (!e.Id.StartsWith("ev.", StringComparison.Ordinal) || e.Id.Length <= 3 || !IsSnake(e.Id.Substring(3)))
                {
                    Err(LoadCodes.BadId, "malformed id '" + e.Id + "' (expected ev.lower_snake_case)");
                }

                if (!ctx.Ids.Add(e.Id))
                {
                    Err(LoadCodes.DuplicateId, "duplicate event id '" + e.Id + "'");
                }

                int maxWords = episodes ? EventRecord.MaxWordsEpisode : EventRecord.MaxWords;
                int words = Words(e.TextRu);
                if (words > maxWords)
                {
                    Err(LoadCodes.BadValue, "text_ru has " + words.ToString(CultureInfo.InvariantCulture) + " words (≤ " + maxWords.ToString(CultureInfo.InvariantCulture) + (episodes ? ", rp/history episodes)" : ", 17 §6.2)"));
                }

                int maxOptions = episodes ? 4 : 3;
                if (e.Options.Count < 2 || e.Options.Count > maxOptions)
                {
                    Err(LoadCodes.BadValue, "a «Весть» has 2–" + maxOptions.ToString(CultureInfo.InvariantCulture) + " options (" + (episodes ? "09 A.7" : "17 §6.2") + "), got " + e.Options.Count.ToString(CultureInfo.InvariantCulture));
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

                var actors = new Dictionary<string, EventActor>(StringComparer.Ordinal);
                if (!episodes)
                {
                    if (e.Kind == EventKind.Court || e.Actors.Count > 0 || e.Chain != null || e.ChainStep != null || e.Replaces != null || e.Legend
                        || e.Category != null || e.Shape != null || e.Situation != null || e.WarOk || e.TraitAffinity.Count > 0)
                    {
                        Err(LoadCodes.BadValue, "court kind, actors, chain, replaces, legend and the director fields are role-play fields allowed only in episodes/*.yaml until the simulation runs them (docs/dev/rp-history.md)");
                    }
                }
                else
                {
                    if (e.Kind == EventKind.System)
                    {
                        Err(LoadCodes.BadValue, "episodes are historical or court «Вести»; system ones stay in events.yaml");
                    }

                    CheckActors(ctx, e, actors, Err);
                }

                bool hasPlayerIs = false;
                foreach (EventTerm c in t.Conditions)
                {
                    CheckTerm(ctx, c, EventVocabulary.Conditions, episodes ? EventVocabulary.RoleplayConditions : null, "condition", actors, Err);
                    if (c.Kind == "player_is")
                    {
                        hasPlayerIs = true;
                        string? who = c.Arg("character");
                        if (who != null && t.From != null && ctx.Deaths.TryGetValue(who, out GameDate? death) && death != null && t.From.Value > death.Value)
                        {
                            Err(LoadCodes.DateRule, "the window opens after the death of '" + who + "': the episode can never fire", c.Line);
                        }
                    }
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);
                bool hasDefault = false;
                int sealed_ = 0;
                int onlyTrait = 0;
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
                        CheckTerm(ctx, f, EventVocabulary.Effects, episodes ? EventVocabulary.RoleplayEffects : null, "effect", actors, Err);
                    }

                    if (!episodes)
                    {
                        // rp/integ: a play-stream «Весть» names its deed (tags, size) so the ruler's Нрав speaks on every Весть;
                        // explicit seals, only_trait, as_history and the inner voice stay the episodes' craft.
                        if (o.Seals.Count > 0 || o.OnlyTrait != null || o.AsHistory || o.InnerRu != null)
                        {
                            Err(LoadCodes.BadValue, "option '" + o.Id + "': seals, only_trait, as_history and inner_ru are role-play fields allowed only in episodes/*.yaml");
                        }

                        CheckDeed(o, Err);
                        continue;
                    }

                    CheckDeed(o, Err);

                    if (o.Seals.Count > 0)
                    {
                        sealed_++;
                    }

                    var sealTraits = new HashSet<string>(StringComparer.Ordinal);
                    foreach (EventSeal s in o.Seals)
                    {
                        CheckPersonalityTrait(ctx, s.Trait, "option '" + o.Id + "' seal", Err);
                        if (!sealTraits.Add(s.Trait))
                        {
                            Err(LoadCodes.DuplicateId, "option '" + o.Id + "' seals the trait '" + s.Trait + "' twice");
                        }
                    }

                    if (o.OnlyTrait != null)
                    {
                        onlyTrait++;
                        CheckPersonalityTrait(ctx, o.OnlyTrait, "option '" + o.Id + "' only_trait", Err);
                        if (o.Id == e.DefaultOption)
                        {
                            Err(LoadCodes.BadValue, "the default option '" + o.Id + "' cannot be hidden by only_trait (09 A.7: one open, safe option)");
                        }
                    }

                    CheckPlaceholders(o.LabelRu, actors, "option '" + o.Id + "' label_ru", Err);
                    CheckPlaceholders(o.HintRu, actors, "option '" + o.Id + "' hint_ru", Err);
                    CheckReferenceTerms(o.LabelRu + " " + o.HintRu, "option '" + o.Id + "'", Err);
                }

                if (!hasDefault)
                {
                    Err(LoadCodes.UnresolvedReference, "default_option '" + e.DefaultOption + "' is not an option of the event");
                }

                if (episodes)
                {
                    CheckPlaceholders(e.TitleRu, actors, "title_ru", Err);
                    CheckPlaceholders(e.TextRu, actors, "text_ru", Err);
                    CheckReferenceTerms(e.TitleRu + " " + e.TextRu, "text", Err);
                    if (onlyTrait > 2)
                    {
                        Err(LoadCodes.BadValue, "at most 2 options hidden by only_trait (09 A.7)");
                    }

                    if (e.Kind == EventKind.Historical && !hasPlayerIs)
                    {
                        Err(LoadCodes.Required, "a historical episode names whose life it is: a 'player_is' condition (rp/history)");
                    }

                    CheckDirectorFields(ctx, e, Err);
                    if (e.Kind == EventKind.Court)
                    {
                        if (!t.Once && t.CooldownYears < 1)
                        {
                            Err(LoadCodes.BadValue, "a court «Весть» needs a cooldown (trigger.cooldown_years ≥ 1) or once: true");
                        }

                        if (sealed_ == 0)
                        {
                            Err(LoadCodes.BadValue, "a court «Весть» needs at least one option with a trait seal (09 A.7)");
                        }
                    }

                    int asHistory = 0;
                    foreach (EventOptionRecord o in e.Options)
                    {
                        asHistory += o.AsHistory ? 1 : 0;
                    }

                    if (asHistory > 1)
                    {
                        Err(RoleplayCodes.OneHistory, "at most one option is the historical choice (as_history), got " + asHistory.ToString(CultureInfo.InvariantCulture));
                    }

                    if (e.Kind == EventKind.Court)
                    {
                        if (asHistory > 0)
                        {
                            Err(RoleplayCodes.CourtNamesNoOne, "a court «Весть» states no history: no option may be as_history (09 C.0.1)");
                        }

                        foreach (EventActor a in e.Actors)
                        {
                            if (a.Character != null)
                            {
                                Err(RoleplayCodes.CourtNamesNoOne, "a court «Весть» names no person: actor '" + a.Key + "' is fixed to '" + a.Character + "'; resolve it by role (09 C.0.1)");
                            }
                        }

                        foreach (EventTerm term in AllTerms(e))
                        {
                            foreach (KeyValuePair<string, string> kv in term.Args)
                            {
                                if (kv.Value.StartsWith("ch.", StringComparison.Ordinal))
                                {
                                    Err(RoleplayCodes.CourtNamesNoOne, "a court «Весть» names no person: '" + term.Kind + "' argument '" + kv.Key + "' = '" + kv.Value + "'; use an actor resolved by role (09 C.0.1)", term.Line);
                                }
                            }
                        }
                    }

                    foreach (EventTerm term in AllTerms(e))
                    {
                        foreach (TermRange r in Ranges)
                        {
                            string? v = r.Kind == term.Kind ? term.Arg(r.Arg) : null;
                            if (v != null && int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) && (n < r.Min || n > r.Max))
                            {
                                Err(RoleplayCodes.TermRanges, "'" + term.Kind + "' " + r.Arg + " = " + v + " is out of " + r.Min.ToString(CultureInfo.InvariantCulture) + ".." + r.Max.ToString(CultureInfo.InvariantCulture) + " (" + r.Why + ")", term.Line);
                            }
                        }
                    }

                    if (e.Replaces != null && !ContainsId(ctx.Pack.Events, e.Replaces))
                    {
                        Err(LoadCodes.UnresolvedReference, "replaces '" + e.Replaces + "' is not a «Весть» of events.yaml");
                    }

                    if (e.Chain != null)
                    {
                        if (!e.Chain.StartsWith("chn.", StringComparison.Ordinal) || e.Chain.Length <= 4 || !IsSnake(e.Chain.Substring(4)))
                        {
                            Err(LoadCodes.BadId, "malformed chain id '" + e.Chain + "' (expected chn.lower_snake_case)");
                        }

                        if (e.ChainStep == null || e.ChainStep.Value < 1)
                        {
                            Err(LoadCodes.Required, "a chained episode needs chain_step ≥ 1");
                        }
                    }
                    else if (e.ChainStep != null)
                    {
                        Err(LoadCodes.Required, "chain_step without chain");
                    }

                    bool legendClaim = false;
                    foreach (Claim claim in e.Claims)
                    {
                        legendClaim |= claim.Reliability == Reliability.C && claim.Field == "text_ru";
                    }

                    bool legendWords = e.TextRu.IndexOf("предани", StringComparison.OrdinalIgnoreCase) >= 0 || e.TextRu.IndexOf("легенд", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (e.Legend && (!legendClaim || !legendWords))
                    {
                        Err(LoadCodes.BadValue, "a legend episode needs a class C claim on text_ru and says «предание»/«легенда» in the text (09 C.0.2 п. 2)");
                    }

                    if (!e.Legend && legendWords)
                    {
                        ctx.Bag.Warning(LoadCodes.BadValue, "the text speaks of a legend but the episode is not marked legend: true", e.Origin.File, e.Origin.Line, e.Id);
                    }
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
                        if (!ctx.Sources.Contains(s.Src))
                        {
                            Err(LoadCodes.UnresolvedReference, "claim cites unknown source '" + s.Src + "' (not in sources.yaml)");
                        }
                    }
                }

                if (e.Review.State == ReviewState.AiDraft)
                {
                    ctx.AiDrafts++;
                    if (!ctx.Options.AllowAiDraft)
                    {
                        Err(LoadCodes.AiDraft, "record is an unreviewed AI draft (review.state: ai_draft) and cannot enter this build");
                    }
                }
            }
        }

        /// <summary>Share of court «Вести» that must hold an option «Только по нраву» (18 §8.1 п. 7): one in three.</summary>
        public const int OnlyTraitShareDivisor = 3;

        /// <summary>Maximum share of the shape «ask» in the court pool, percent (18 §8.1 п. 8).</summary>
        public const int MaxAskSharePct = 40;

        /// <summary>Minimum years between two «Надрыв» of one level (18 §4.2).</summary>
        public const int BreakingCooldownYears = 4;

        // 18 §8.1 п. 7–8, §4.2: quotas over the whole court pool of the pack (VAL-R13).
        private static void CheckPool(Ctx ctx)
        {
            var court = new List<EventRecord>();
            foreach (EventRecord e in ctx.Pack.Episodes)
            {
                if (e.Kind == EventKind.Court)
                {
                    court.Add(e);
                }
            }

            if (court.Count == 0)
            {
                return;
            }

            string file = court[0].Origin.File;
            int withOnly = 0;
            int ask = 0;
            var owned = new HashSet<string>(StringComparer.Ordinal);
            foreach (EventRecord e in court)
            {
                bool any = false;
                foreach (EventOptionRecord o in e.Options)
                {
                    if (o.OnlyTrait != null)
                    {
                        any = true;
                        owned.Add(o.OnlyTrait);
                    }
                }

                withOnly += any ? 1 : 0;
                ask += e.Shape == "ask" ? 1 : 0;
                if (e.Id.StartsWith("ev.c_breaking_", StringComparison.Ordinal))
                {
                    int open = 0;
                    int byTrait = 0;
                    foreach (EventOptionRecord o in e.Options)
                    {
                        open += o.OnlyTrait == null ? 1 : 0;
                        byTrait += o.OnlyTrait != null ? 1 : 0;
                    }

                    if (open < 2 || byTrait < 1 || (e.Trigger.CooldownYears < BreakingCooldownYears && !e.Trigger.Once))
                    {
                        ctx.Bag.Error(RoleplayCodes.Pool, "a «Надрыв» offers 2 open ways, at least one way «Только по нраву» and repeats no sooner than " + BreakingCooldownYears.ToString(CultureInfo.InvariantCulture) + " years (18 §4.2, H-11)", e.Origin.File, e.Origin.Line, e.Id);
                    }
                }
            }

            int need = (court.Count + OnlyTraitShareDivisor - 1) / OnlyTraitShareDivisor;
            if (withOnly < need)
            {
                ctx.Bag.Error(RoleplayCodes.Pool, "court pool: " + withOnly.ToString(CultureInfo.InvariantCulture) + " of " + court.Count.ToString(CultureInfo.InvariantCulture) + " «Вести» have an option «Только по нраву»; need ≥ " + need.ToString(CultureInfo.InvariantCulture) + " (18 §8.1 п. 7, H-10)", file, 0, ctx.Pack.Manifest.Id);
            }

            var missing = new List<string>();
            foreach (TraitRecord t in ctx.Pack.Traits)
            {
                if (t.Kind == TraitKind.Personality && !owned.Contains(t.Id))
                {
                    missing.Add(t.Id);
                }
            }

            if (missing.Count > 0)
            {
                missing.Sort(StringComparer.Ordinal);
                ctx.Bag.Error(RoleplayCodes.Pool, "court pool: no option «Только по нраву» for " + string.Join(", ", missing) + " (18 §8.1 п. 7: every trait owns its ways)", file, 0, ctx.Pack.Manifest.Id);
            }

            if (ask * 100 > court.Count * MaxAskSharePct)
            {
                ctx.Bag.Error(RoleplayCodes.Pool, "court pool: shape 'ask' is " + (ask * 100 / court.Count).ToString(CultureInfo.InvariantCulture) + " % (≤ " + MaxAskSharePct.ToString(CultureInfo.InvariantCulture) + " %, 18 §8.1 п. 8)", file, 0, ctx.Pack.Manifest.Id);
            }
        }

        /// <summary>Maximum words of the ruler's voice line <c>inner_ru</c> (18 §3.6, §11.1).</summary>
        public const int MaxInnerWords = 12;

        // 18 §3.6, §4.1, §11.1: deed tags (0–3, known, unique), size, the ruler's voice (≤ 12 words, only on a marked option).
        private static void CheckDeed(EventOptionRecord o, Action<string, string, int> err)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (o.Tags.Count > 3)
            {
                err(RoleplayCodes.Contract, "option '" + o.Id + "' has " + o.Tags.Count.ToString(CultureInfo.InvariantCulture) + " deed tags (0–3, 18 §3.6)", 0);
            }

            foreach (string tag in o.Tags)
            {
                if (IndexOf(EventVocabulary.ActTags, tag) < 0)
                {
                    err(RoleplayCodes.Contract, "option '" + o.Id + "': unknown deed tag '" + tag + "' (18 §3.6)", 0);
                }

                if (!seen.Add(tag))
                {
                    err(LoadCodes.DuplicateId, "option '" + o.Id + "' repeats the deed tag '" + tag + "'", 0);
                }
            }

            if (o.Size != null && IndexOf(EventVocabulary.Sizes, o.Size) < 0)
            {
                err(RoleplayCodes.Contract, "option '" + o.Id + "': size must be minor or major (18 §4.1)", 0);
            }

            if (o.InnerRu != null)
            {
                int words = Words(o.InnerRu);
                if (words < 1 || words > MaxInnerWords)
                {
                    err(RoleplayCodes.Contract, "option '" + o.Id + "': inner_ru has " + words.ToString(CultureInfo.InvariantCulture) + " words (1–" + MaxInnerWords.ToString(CultureInfo.InvariantCulture) + ", 18 §11.1)", 0);
                }

                if (o.Seals.Count == 0 && o.Tags.Count == 0)
                {
                    err(RoleplayCodes.Contract, "option '" + o.Id + "': inner_ru is the ruler's voice under a seal or a crack; the option has neither seals nor tags", 0);
                }

                CheckReferenceTerms(o.InnerRu, "option '" + o.Id + "' inner_ru", err);
            }
        }

        // 18 §8.5, §8.1 п. 8, §11.1: the director fields; a court «Весть» must carry category, shape and situation.
        private static void CheckDirectorFields(Ctx ctx, EventRecord e, Action<string, string, int> err)
        {
            if (e.Category != null && IndexOf(EventVocabulary.Categories, e.Category) < 0)
            {
                err(RoleplayCodes.Contract, "unknown category '" + e.Category + "' (expected one of " + string.Join(", ", EventVocabulary.Categories) + ")", 0);
            }

            if (e.Shape != null && IndexOf(EventVocabulary.Shapes, e.Shape) < 0)
            {
                err(RoleplayCodes.Contract, "unknown shape '" + e.Shape + "' (expected one of " + string.Join(", ", EventVocabulary.Shapes) + ")", 0);
            }

            if (e.Situation != null && (IndexOf(EventVocabulary.Situations, e.Situation) < 0 || e.Situation == "inner"))
            {
                err(RoleplayCodes.Contract, "unknown situation '" + e.Situation + "' (a reply situation of 18 §11.1 other than inner)", 0);
            }

            foreach (string tr in e.TraitAffinity)
            {
                CheckPersonalityTrait(ctx, tr, "trait_affinity", err);
            }

            if (e.Kind == EventKind.Court && (e.Category == null || e.Shape == null || e.Situation == null))
            {
                err(RoleplayCodes.Contract, "a court «Весть» needs category, shape and situation for the director and the conversation window (18 §8.5, §11.3)", 0);
            }
        }

        private static void CheckActors(Ctx ctx, EventRecord e, Dictionary<string, EventActor> actors, Action<string, string, int> err)
        {
            foreach (EventActor a in e.Actors)
            {
                if (a.Key.Length != 1 || a.Key[0] < 'a' || a.Key[0] > 'e')
                {
                    err(LoadCodes.BadId, "actor key '" + a.Key + "' must be one letter a..e", a.Line);
                }

                if (actors.ContainsKey(a.Key))
                {
                    err(LoadCodes.DuplicateId, "duplicate actor '" + a.Key + "'", a.Line);
                    continue;
                }

                actors.Add(a.Key, a);
                if ((a.Character == null) == (a.Role == null))
                {
                    err(LoadCodes.BadValue, "actor '" + a.Key + "' needs exactly one of 'character' or 'role'", a.Line);
                }

                if (a.Character != null)
                {
                    if (e.Kind == EventKind.Court)
                    {
                        err(LoadCodes.BadValue, "a court «Весть» names no person: actor '" + a.Key + "' must be resolved by role (09 C.0.1)", a.Line);
                    }

                    if (!ctx.Characters.Contains(a.Character))
                    {
                        err(LoadCodes.UnresolvedReference, "actor '" + a.Key + "': '" + a.Character + "' is not a character of the pack", a.Line);
                    }
                }

                if (a.Role != null && IndexOf(EventVocabulary.Roles, a.Role) < 0)
                {
                    err(LoadCodes.BadValue, "actor '" + a.Key + "': unknown role '" + a.Role + "' (expected one of " + string.Join(", ", EventVocabulary.Roles) + ")", a.Line);
                }

                if (a.Trait != null)
                {
                    CheckPersonalityTrait(ctx, a.Trait, "actor '" + a.Key + "' trait", err, a.Line, anyKind: true);
                }

                if (a.NotTrait != null)
                {
                    CheckPersonalityTrait(ctx, a.NotTrait, "actor '" + a.Key + "' not_trait", err, a.Line, anyKind: true);
                }

                if (a.Sex != null && a.Sex != "m" && a.Sex != "f")
                {
                    err(LoadCodes.BadValue, "actor '" + a.Key + "': sex must be m or f", a.Line);
                }

                if ((a.MinAge != null && (a.MinAge < 0 || a.MinAge > 100)) || (a.MaxAge != null && (a.MaxAge < 0 || a.MaxAge > 100)) || (a.MinAge != null && a.MaxAge != null && a.MaxAge < a.MinAge))
                {
                    err(LoadCodes.BadValue, "actor '" + a.Key + "': ages must be 0..100 with min_age ≤ max_age", a.Line);
                }

                if (a.Thread != null && IndexOf(ThreadArcs.All, a.Thread) < 0)
                {
                    err(LoadCodes.BadValue, "actor '" + a.Key + "': unknown thread arc '" + a.Thread + "'", a.Line);
                }
            }
        }

        // Words a reference localisation uses for its own systems; our texts use the terms of 09 (Разлад, Рычаг, Замысел…).
        private static readonly string[] ReferenceTerms = { "стресс", "крючок", "крючк", "образ жизни", "схема", "схему", "схемы" };

        /// <summary>Error when a player-facing text uses a term of the reference game (IP rule).</summary>
        internal static void CheckReferenceTerms(string? text, string where, Action<string, string, int> err)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            foreach (string w in ReferenceTerms)
            {
                if (text!.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    err(LoadCodes.BadValue, where + ": the term «" + w + "» belongs to the reference game; use the terms of 09 (Разлад, Рычаг, Замысел, Стезя)", 0);
                }
            }
        }

        private static void CheckPlaceholders(string? text, Dictionary<string, EventActor> actors, string where, Action<string, string, int> err)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            int i = 0;
            while ((i = text!.IndexOf('{', i)) >= 0)
            {
                int j = text.IndexOf('}', i + 1);
                if (j < 0)
                {
                    err(LoadCodes.BadValue, where + ": unclosed placeholder", 0);
                    return;
                }

                string key = text.Substring(i + 1, j - i - 1);
                if (key != "player" && !actors.ContainsKey(key))
                {
                    err(LoadCodes.UnresolvedReference, where + ": placeholder {" + key + "} is not 'player' or an actor of the «Весть»", 0);
                }

                i = j + 1;
            }
        }

        private static void CheckPersonalityTrait(Ctx ctx, string trait, string where, Action<string, string, int> err, int line = 0, bool anyKind = false)
        {
            if (!ctx.Traits.TryGetValue(trait, out TraitKind kind))
            {
                err(LoadCodes.UnresolvedReference, where + ": '" + trait + "' is not a trait of personality.yaml", line);
            }
            else if (!anyKind && kind != TraitKind.Personality)
            {
                err(LoadCodes.BadValue, where + ": '" + trait + "' is not a personality trait (нрав)", line);
            }
        }

        private static void CheckChains(Ctx ctx)
        {
            var byChain = new Dictionary<string, List<EventRecord>>(StringComparer.Ordinal);
            var chainOf = new Dictionary<string, EventRecord>(StringComparer.Ordinal);
            foreach (EventRecord e in ctx.Pack.Episodes)
            {
                if (e.Chain == null)
                {
                    continue;
                }

                if (!byChain.TryGetValue(e.Chain, out List<EventRecord>? list))
                {
                    list = new List<EventRecord>();
                    byChain.Add(e.Chain, list);
                }

                list.Add(e);
                if (!chainOf.ContainsKey(e.Id))
                {
                    chainOf.Add(e.Id, e);
                }
            }

            foreach (KeyValuePair<string, List<EventRecord>> kv in byChain)
            {
                bool opening = false;
                foreach (EventRecord e in kv.Value)
                {
                    opening |= e.ChainStep == 1;
                    if (e.ChainStep == null || e.ChainStep.Value <= 1)
                    {
                        continue;
                    }

                    bool linked = false;
                    foreach (EventTerm c in e.Trigger.Conditions)
                    {
                        if (c.Kind != "chose" && c.Kind != "fired")
                        {
                            continue;
                        }

                        string? prev = c.Arg("event");
                        if (prev != null && chainOf.TryGetValue(prev, out EventRecord? p) && p.Chain == e.Chain && p.ChainStep != null && p.ChainStep.Value < e.ChainStep.Value)
                        {
                            linked = true;
                        }
                    }

                    if (!linked)
                    {
                        ctx.Bag.Error(LoadCodes.UnresolvedReference, "chain step " + e.ChainStep.Value.ToString(CultureInfo.InvariantCulture) + " of '" + e.Chain + "' needs a 'chose' or 'fired' condition on an earlier step of the same chain", e.Origin.File, e.Origin.Line, e.Id);
                    }
                }

                if (!opening)
                {
                    ctx.Bag.Error(LoadCodes.Required, "chain '" + kv.Key + "' has no opening step (chain_step: 1)", kv.Value[0].Origin.File, kv.Value[0].Origin.Line, kv.Value[0].Id);
                }
            }
        }

        /// <summary>A bound of a numeric argument of a role-play term (VAL-R11).</summary>
        private sealed class TermRange
        {
            public TermRange(string kind, string arg, int min, int max, string why)
            {
                Kind = kind;
                Arg = arg;
                Min = min;
                Max = max;
                Why = why;
            }

            public string Kind { get; }

            public string Arg { get; }

            public int Min { get; }

            public int Max { get; }

            public string Why { get; }
        }

        // Scales of 09: Зарубка −3…+3 (A.6), Нить −100…+100 (A.5), Разлад 0–300 (A.2), Цельность 0–100 (A.3).
        private static readonly TermRange[] Ranges =
        {
            new TermRange("memory", "valence", -3, 3, "09 A.6"),
            new TermRange("memory_of", "min_valence", -3, 3, "09 A.6"),
            new TermRange("memory_of", "max_valence", -3, 3, "09 A.6"),
            new TermRange("thread", "tension", -100, 100, "09 A.5"),
            new TermRange("thread", "min_tension", -100, 100, "09 A.5"),
            new TermRange("thread", "max_tension", -100, 100, "09 A.5"),
            new TermRange("discord", "amount", -300, 300, "09 A.2"),
            new TermRange("discord_at_least", "amount", 0, 300, "09 A.2"),
            new TermRange("discord_below", "amount", 0, 300, "09 A.2"),
            new TermRange("integrity", "amount", -100, 100, "09 A.3"),
            new TermRange("integrity_at_least", "amount", 0, 100, "09 A.3"),
            new TermRange("integrity_below", "amount", 0, 100, "09 A.3"),
            new TermRange("chronicle", "weight", 1, 3, "1 — строка, 2 — абзац, 3 — Великий момент"),
            new TermRange("trait_xp", "amount", -100, 100, "опыт нрава"),
            new TermRange("has_trait", "min_depth", 1, 3, "09 A.1.2"),
        };

        private static IEnumerable<EventTerm> AllTerms(EventRecord e)
        {
            foreach (EventTerm c in e.Trigger.Conditions)
            {
                yield return c;
            }

            foreach (EventOptionRecord o in e.Options)
            {
                foreach (EventTerm f in o.Effects)
                {
                    yield return f;
                }
            }
        }

        private static bool ContainsId(IReadOnlyList<EventRecord> list, string id)
        {
            foreach (EventRecord e in list)
            {
                if (e.Id == id)
                {
                    return true;
                }
            }

            return false;
        }

        private static void CheckTerm(Ctx ctx, EventTerm term, IReadOnlyDictionary<string, EventArgSpec[]> vocabulary, IReadOnlyDictionary<string, EventArgSpec[]>? roleplay, string what, Dictionary<string, EventActor> actors, Action<string, string, int> err)
        {
            bool episodes = roleplay != null;
            EventArgSpec[]? specs;
            if (!vocabulary.TryGetValue(term.Kind, out specs) && (roleplay == null || !roleplay.TryGetValue(term.Kind, out specs)))
            {
                bool rp = EventVocabulary.RoleplayConditions.ContainsKey(term.Kind) || EventVocabulary.RoleplayEffects.ContainsKey(term.Kind);
                err(LoadCodes.BadValue, rp
                    ? what + " kind '" + term.Kind + "' is a role-play term: allowed only in episodes/*.yaml until the simulation runs it"
                    : "unknown " + what + " kind '" + term.Kind + "' (not on the white list)", term.Line);
                return;
            }

            foreach (KeyValuePair<string, string> kv in term.Args)
            {
                if (Array.Find(specs!, s => s.Name == kv.Key) == null)
                {
                    err(LoadCodes.UnknownField, what + " '" + term.Kind + "': unknown argument '" + kv.Key + "'", term.Line);
                }
            }

            foreach (EventArgSpec spec in specs!)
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
                    EventArgType.Character => ctx.Characters.Contains(v) || (episodes && actors.ContainsKey(v)) ? null : episodes ? "a character of the pack or an actor key" : "a character of the pack",
                    EventArgType.Title => ctx.Titles.Contains(v) ? null : "a title of the pack",
                    EventArgType.CountyRef => v == "capital" || v == "scope" || ctx.Counties.Contains(v) ? null : "capital, scope or a county of the pack",
                    EventArgType.Actor => v == "player" || actors.ContainsKey(v) || ctx.Characters.Contains(v) ? null : "player, an actor key of the «Весть» or a character of the pack",
                    EventArgType.Trait => ctx.Traits.ContainsKey(v) ? null : "a trait of personality.yaml",
                    EventArgType.Text => v.Trim().Length > 0 && v.Length <= 200 ? null : "a text of 1–200 characters",
                    EventArgType.EventRef => ctx.EventOptions.ContainsKey(v) ? null : "a «Весть» of the pack (events or episodes)",
                    EventArgType.OptionKey => v.Length == 1 && v[0] >= 'a' && v[0] <= 'd' ? null : "an option key a..d",
                    _ => IndexOf(spec.Choices, v) >= 0 ? null : "one of " + string.Join(", ", spec.Choices),
                };
                if (problem != null)
                {
                    err(LoadCodes.BadValue, what + " '" + term.Kind + "': argument '" + spec.Name + "' = '" + v + "' must be " + problem, term.Line);
                }

                if (spec.Type == EventArgType.Text)
                {
                    CheckPlaceholders(v, actors, what + " '" + term.Kind + "' " + spec.Name, err);
                    CheckReferenceTerms(v, what + " '" + term.Kind + "' " + spec.Name, err);
                }
            }

            if (term.Kind == "chose")
            {
                string? ev = term.Arg("event");
                string? opt = term.Arg("option");
                if (ev != null && opt != null && ctx.EventOptions.TryGetValue(ev, out List<string>? opts) && !opts.Contains(opt))
                {
                    err(LoadCodes.UnresolvedReference, "condition 'chose': '" + ev + "' has no option '" + opt + "'", term.Line);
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
