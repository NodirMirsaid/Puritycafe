using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;
using MK.Core;

namespace MK.Content.Loading
{
    /// <summary>Codes of the role-play content rules (rp/history): personality.yaml and its trait catalogue.</summary>
    public static class RoleplayCodes
    {
        /// <summary>Trait catalogue: id, kind, names, pairs, levels.</summary>
        public const string TraitCatalogue = "VAL-R01";

        /// <summary>Personality: the person exists and has one record.</summary>
        public const string Person = "VAL-R02";

        /// <summary>Personality: exactly 3 personality traits, no pair conflicts, depth 1–3 by basis.</summary>
        public const string ThreeTraits = "VAL-R03";

        /// <summary>Personality: basis text and the explicit interpretation line (09 A.1.1).</summary>
        public const string Interpretation = "VAL-R04";

        /// <summary>Every sourced trait, extra trait, relation and vow has a claim with registered sources.</summary>
        public const string Sourced = "VAL-R05";

        /// <summary>Extra traits (education, health, pastime…) only when attested: class A/B, right kind, level, dates.</summary>
        public const string Attested = "VAL-R06";

        /// <summary>Relations («Нити»): a real other person, a known arc, tension range, date in both lives.</summary>
        public const string Threads = "VAL-R07";

        /// <summary>Player-facing texts use our terms, not the reference game's (IP rule).</summary>
        public const string OwnTerms = "VAL-R08";

        /// <summary>Episodes: a court «Весть» names no person (no <c>ch.*</c> in any term, no historical choice; 09 C.0.1).</summary>
        public const string CourtNamesNoOne = "VAL-R09";

        /// <summary>Episodes: at most one option is the historical choice «как было» (09 C.0.2 п. 6).</summary>
        public const string OneHistory = "VAL-R10";

        /// <summary>Episodes: numbers of role-play terms are in their scales (memory −3…+3, thread −100…+100, Разлад, Цельность…).</summary>
        public const string TermRanges = "VAL-R11";

        /// <summary>
        /// Episodes: the implementation contract of 18 §18 — deed tags (0–3, known), size, the ruler's voice <c>inner_ru</c> (≤ 12 words,
        /// on a marked option), director fields (category, shape, situation; required for court «Вести»), a historical vow word.
        /// </summary>
        public const string Contract = "VAL-R12";

        /// <summary>
        /// The court pool as a whole (18 §8.1 п. 7–8): ≥ 1/3 of court «Вести» have an option «Только по нраву», every personality trait
        /// owns at least one such option, «ask» shapes ≤ 40 %; a «Надрыв» offers two open ways and ways by trait (18 §4.2).
        /// </summary>
        public const string Pool = "VAL-R13";
    }

    /// <summary>
    /// Reader and checks of <c>personality.yaml</c> (rp/history): the trait catalogue (<c>tr.*</c>, 05 §5, 09 A.1) and the
    /// personalities of historical persons (<c>pers.*</c>, 09 A.1.1: «нравы — интерпретация составителей», with
    /// <c>trait_basis</c> and sources). A record is a trait or a personality by its ID prefix.
    /// </summary>
    internal static class PersonalityReader
    {
        public static object? Read(YNode node)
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

            if (id.StartsWith("tr.", StringComparison.Ordinal))
            {
                var t = new TraitRecord
                {
                    Id = id,
                    Kind = m.Required(
                        "kind",
                        n => n.AsEnum(
                            ("personality", TraitKind.Personality),
                            ("education", TraitKind.Education),
                            ("pastime", TraitKind.Pastime),
                            ("health", TraitKind.Health),
                            ("physical", TraitKind.Physical),
                            ("fame", TraitKind.Fame),
                            ("acquired", TraitKind.Acquired),
                            ("coping", TraitKind.Coping)),
                        TraitKind.Personality),
                    NameRu = m.RequiredString("name_ru"),
                    Pair = m["pair"].AsString(),
                    LevelsRu = m["levels_ru"].AsStringList(),
                    DescRu = m.RequiredString("desc_ru"),
                    Stage = m["stage"].AsString(),
                    RefMapping = m["ref_mapping"].AsString(),
                    Review = RecordReader.ReadReview(m),
                    Origin = new SourceLocation(m.Ctx.File, m.Line),
                };
                m.Finish();
                return t;
            }

            var p = new PersonalityRecord
            {
                Id = id,
                Character = m.RequiredString("character"),
                Traits = m["traits"].AsList(ReadTrait),
                Extra = m["extra"].AsList(ReadExtra),
                TraitBasisRu = m.RequiredString("trait_basis_ru"),
                InterpretationRu = m.RequiredString("interpretation_ru"),
                HistoricalVowRu = m["historical_vow_ru"].AsString(),
                HistoricalVow = m["historical_vow"].AsString(),
                Relations = m["relations"].AsList(ReadRelation),
                Claims = RecordReader.ReadClaims(m),
                Review = RecordReader.ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return p;
        }

        private static PersonalityTrait? ReadTrait(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var t = new PersonalityTrait
            {
                Trait = m.RequiredString("trait"),
                Depth = m["depth"].AsInt() ?? 1,
                Basis = m.Required("basis", n => n.AsEnum(("source", TraitBasisKind.Source), ("inference", TraitBasisKind.Inference), ("role", TraitBasisKind.Role)), TraitBasisKind.Role),
                NoteRu = m["note_ru"].AsString(),
            };
            m.Finish();
            return t;
        }

        private static ExtraTrait? ReadExtra(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var t = new ExtraTrait
            {
                Trait = m.RequiredString("trait"),
                Level = m["level"].AsInt(),
                From = m["from"].AsEdtf(),
                Until = m["until"].AsEdtf(),
                NoteRu = m["note_ru"].AsString(),
            };
            m.Finish();
            return t;
        }

        private static PersonalityRelation? ReadRelation(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var r = new PersonalityRelation
            {
                With = m.RequiredString("with"),
                Arc = m.RequiredString("arc"),
                Tension = m["tension"].AsInt() ?? 0,
                From = m["from"].AsEdtf(),
                BasisRu = m.RequiredString("basis_ru"),
            };
            m.Finish();
            return r;
        }

        public static void Validate(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
        {
            var traits = new Dictionary<string, TraitRecord>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            int aiDrafts = 0;
            foreach (TraitRecord t in pack.Traits)
            {
                void Err(string message) => bag.Error(RoleplayCodes.TraitCatalogue, message, t.Origin.File, t.Origin.Line, t.Id);

                if (t.Id.Length <= 3 || !IsSnake(t.Id.Substring(3)))
                {
                    Err("malformed id '" + t.Id + "' (expected tr.lower_snake_case)");
                }

                if (traits.ContainsKey(t.Id))
                {
                    Err("duplicate trait id '" + t.Id + "'");
                    continue;
                }

                traits.Add(t.Id, t);
                if (!names.Add(t.Kind.ToString() + "|" + t.NameRu))
                {
                    Err("duplicate trait name «" + t.NameRu + "» within kind " + t.Kind.ToString());
                }

                if (t.Kind == TraitKind.Personality && t.LevelsRu.Count != 3)
                {
                    Err("a personality trait has 3 depth labels (09 A.1.2: Склонность → Нрав → Страсть), got " + t.LevelsRu.Count.ToString(CultureInfo.InvariantCulture));
                }

                if (t.Kind == TraitKind.Education && t.LevelsRu.Count != 4)
                {
                    Err("an education trait has 4 level labels (05 §7.1), got " + t.LevelsRu.Count.ToString(CultureInfo.InvariantCulture));
                }

                if (t.Kind != TraitKind.Personality && t.Pair != null)
                {
                    Err("only personality traits have a pair");
                }

                CheckTerms(bag, t.NameRu + " " + t.DescRu + " " + string.Join(" ", t.LevelsRu), t.Origin, t.Id);
                if (t.Review.State == ReviewState.AiDraft)
                {
                    aiDrafts++;
                }
            }

            foreach (TraitRecord t in pack.Traits)
            {
                if (t.Kind != TraitKind.Personality)
                {
                    continue;
                }

                if (t.Pair == null)
                {
                    bag.Error(RoleplayCodes.TraitCatalogue, "a personality trait needs its opposite 'pair' (05 §5.2)", t.Origin.File, t.Origin.Line, t.Id);
                }
                else if (!traits.TryGetValue(t.Pair, out TraitRecord? other) || other.Kind != TraitKind.Personality || other.Pair != t.Id)
                {
                    bag.Error(RoleplayCodes.TraitCatalogue, "pair '" + t.Pair + "' must be a personality trait whose pair is '" + t.Id + "'", t.Origin.File, t.Origin.Line, t.Id);
                }
            }

            var lives = new Dictionary<string, (GameDate? Born, GameDate? Died)>(StringComparer.Ordinal);
            foreach (CharacterRecord c in pack.Characters)
            {
                if (!lives.ContainsKey(c.Id))
                {
                    lives.Add(c.Id, (c.Birth.Edtf.Earliest, c.Death?.Edtf.Latest));
                }
            }

            foreach (BirthArrivalRecord b in pack.BirthsArrivals)
            {
                if (!lives.ContainsKey(b.Id))
                {
                    GameDate? born = b.Birth?.Edtf.Earliest ?? b.BirthWindow?.Edtf.Earliest;
                    lives.Add(b.Id, (born, b.Death?.Edtf.Latest));
                }
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var persons = new HashSet<string>(StringComparer.Ordinal);
            foreach (PersonalityRecord p in pack.Personalities)
            {
                void Err(string code, string message) => bag.Error(code, message, p.Origin.File, p.Origin.Line, p.Id);

                if (!p.Id.StartsWith("pers.", StringComparison.Ordinal) || p.Id.Length <= 5 || !IsSnake(p.Id.Substring(5)))
                {
                    Err(LoadCodes.BadId, "malformed id '" + p.Id + "' (expected tr.* for a trait or pers.* for a personality)");
                }

                if (!ids.Add(p.Id))
                {
                    Err(LoadCodes.DuplicateId, "duplicate personality id '" + p.Id + "'");
                }

                if (!lives.ContainsKey(p.Character))
                {
                    Err(RoleplayCodes.Person, "'" + p.Character + "' is not a character of the pack (characters or births_arrivals)");
                }
                else if (!persons.Add(p.Character))
                {
                    Err(RoleplayCodes.Person, "a second personality for '" + p.Character + "'");
                }

                // --- three personality traits
                if (p.Traits.Count != 3)
                {
                    Err(RoleplayCodes.ThreeTraits, "an adult has exactly 3 нрава (09 A.1.1), got " + p.Traits.Count.ToString(CultureInfo.InvariantCulture));
                }

                var own = new HashSet<string>(StringComparer.Ordinal);
                foreach (PersonalityTrait t in p.Traits)
                {
                    if (!traits.TryGetValue(t.Trait, out TraitRecord? def))
                    {
                        Err(RoleplayCodes.ThreeTraits, "unknown trait '" + t.Trait + "'");
                        continue;
                    }

                    if (def.Kind != TraitKind.Personality)
                    {
                        Err(RoleplayCodes.ThreeTraits, "'" + t.Trait + "' is not a нрав (kind personality); put it under 'extra'");
                    }

                    if (!own.Add(t.Trait))
                    {
                        Err(RoleplayCodes.ThreeTraits, "trait '" + t.Trait + "' twice");
                    }

                    if (t.Depth < 1 || t.Depth > 3)
                    {
                        Err(RoleplayCodes.ThreeTraits, "depth of '" + t.Trait + "' must be 1..3");
                    }

                    if (t.Basis == TraitBasisKind.Role && t.Depth > 1)
                    {
                        Err(RoleplayCodes.ThreeTraits, "'" + t.Trait + "' has no personal evidence (basis: role) and can only have depth 1");
                    }

                    if (t.Depth == 3 && t.Basis != TraitBasisKind.Source)
                    {
                        Err(RoleplayCodes.ThreeTraits, "depth 3 (Страсть) of '" + t.Trait + "' needs a source that describes it (basis: source)");
                    }

                    if (t.Basis != TraitBasisKind.Role && !HasClaim(p, "traits." + t.Trait))
                    {
                        Err(RoleplayCodes.Sourced, "trait '" + t.Trait + "' (basis: " + t.Basis.ToString().ToLowerInvariant() + ") needs a claim 'traits." + t.Trait + "'");
                    }
                }

                foreach (PersonalityTrait t in p.Traits)
                {
                    if (traits.TryGetValue(t.Trait, out TraitRecord? def) && def.Pair != null && own.Contains(def.Pair))
                    {
                        Err(RoleplayCodes.ThreeTraits, "'" + t.Trait + "' and its opposite '" + def.Pair + "' together (05 §5.2)");
                    }
                }

                bool anyEvidence = false;
                foreach (PersonalityTrait t in p.Traits)
                {
                    anyEvidence |= t.Basis != TraitBasisKind.Role;
                }

                // --- interpretation (09 A.1.1)
                if (p.InterpretationRu.IndexOf(PersonalityRecord.InterpretationMarker, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    Err(RoleplayCodes.Interpretation, "interpretation_ru must say «" + PersonalityRecord.InterpretationMarker + "» (09 A.1.1)");
                }

                if (!anyEvidence && p.TraitBasisRu.IndexOf("[ИГРА]", StringComparison.Ordinal) < 0)
                {
                    Err(RoleplayCodes.Interpretation, "all three traits are by role: trait_basis_ru must say so with the mark [ИГРА]");
                }

                // --- extra traits: attested only
                foreach (ExtraTrait x in p.Extra)
                {
                    if (!traits.TryGetValue(x.Trait, out TraitRecord? def))
                    {
                        Err(RoleplayCodes.Attested, "unknown trait '" + x.Trait + "'");
                        continue;
                    }

                    if (def.Kind == TraitKind.Personality || def.Kind == TraitKind.Coping)
                    {
                        Err(RoleplayCodes.Attested, "'" + x.Trait + "' (" + def.Kind.ToString().ToLowerInvariant() + ") is not an extra trait");
                    }

                    if (def.Kind == TraitKind.Education && (x.Level == null || x.Level < 1 || x.Level > 4))
                    {
                        Err(RoleplayCodes.Attested, "education '" + x.Trait + "' needs level 1..4");
                    }

                    if (def.Kind != TraitKind.Education && x.Level != null)
                    {
                        Err(RoleplayCodes.Attested, "only education has a level");
                    }

                    if (x.From != null && x.Until != null && x.Until.Latest != null && x.From.Earliest != null && x.Until.Latest.Value < x.From.Earliest.Value)
                    {
                        Err(RoleplayCodes.Attested, "'" + x.Trait + "': until is before from");
                    }

                    Claim? c = FindClaim(p, "extra." + x.Trait);
                    if (c == null)
                    {
                        Err(RoleplayCodes.Attested, "extra trait '" + x.Trait + "' is allowed only when attested: claim 'extra." + x.Trait + "' missing");
                    }
                    else if (c.Reliability == Reliability.C)
                    {
                        Err(RoleplayCodes.Attested, "extra trait '" + x.Trait + "' rests on a class C claim; a legend does not make a trait (09 A.1.1)");
                    }
                }

                // --- relations
                var withs = new HashSet<string>(StringComparer.Ordinal);
                foreach (PersonalityRelation r in p.Relations)
                {
                    if (r.With == p.Character)
                    {
                        Err(RoleplayCodes.Threads, "a thread with oneself");
                    }

                    if (!lives.TryGetValue(r.With, out (GameDate? Born, GameDate? Died) other))
                    {
                        Err(RoleplayCodes.Threads, "thread with '" + r.With + "', not a character of the pack");
                    }
                    else if (r.From?.Earliest != null && other.Died != null && r.From.Earliest.Value > other.Died.Value)
                    {
                        Err(RoleplayCodes.Threads, "thread with '" + r.With + "' starts after that person's death");
                    }

                    if (lives.TryGetValue(p.Character, out (GameDate? Born, GameDate? Died) self) && r.From?.Earliest != null && self.Died != null && r.From.Earliest.Value > self.Died.Value)
                    {
                        Err(RoleplayCodes.Threads, "thread with '" + r.With + "' starts after the death of '" + p.Character + "'");
                    }

                    if (!withs.Add(r.With + "|" + r.Arc))
                    {
                        Err(RoleplayCodes.Threads, "thread '" + r.Arc + "' with '" + r.With + "' twice");
                    }

                    if (IndexOf(ThreadArcs.All, r.Arc) < 0)
                    {
                        Err(RoleplayCodes.Threads, "unknown arc '" + r.Arc + "' (expected one of " + string.Join(", ", ThreadArcs.All) + ")");
                    }

                    if (r.Tension < -100 || r.Tension > 100)
                    {
                        Err(RoleplayCodes.Threads, "tension must be −100..100");
                    }

                    if (!HasClaim(p, "relations." + r.With))
                    {
                        Err(RoleplayCodes.Sourced, "thread with '" + r.With + "' needs a claim 'relations." + r.With + "' (only attested relations start as threads)");
                    }
                }

                if (p.HistoricalVow != null && (p.HistoricalVowRu == null || p.HistoricalVow == "historical" || !Contains(EventVocabulary.Vows, p.HistoricalVow)))
                {
                    Err(RoleplayCodes.Contract, "historical_vow '" + p.HistoricalVow + "' must be a vow word of 18 §4.4 (not 'historical') and comes with historical_vow_ru");
                }

                if (p.HistoricalVowRu != null && p.HistoricalVow == null)
                {
                    Err(RoleplayCodes.Contract, "historical_vow_ru needs historical_vow — the vow word the engine offers with the «Летопись» seal (18 §4.4, H-8)");
                }

                if (p.HistoricalVowRu != null && !HasClaim(p, "historical_vow_ru"))
                {
                    Err(RoleplayCodes.Sourced, "historical_vow_ru needs a claim");
                }

                // --- claims
                if (p.Claims.Count == 0)
                {
                    Err(LoadCodes.NoClaims, "a personality needs claims with sources (12 §1.9.1)");
                }

                foreach (Claim claim in p.Claims)
                {
                    string head = claim.Field.Split('.')[0];
                    if (claim.Field != ContentSchema.ExistenceField && IndexOf(ContentSchema.Personality, head) < 0)
                    {
                        Err(LoadCodes.UnknownClaimField, "claim refers to unknown field '" + claim.Field + "'");
                    }

                    foreach (SourceRef s in claim.Sources)
                    {
                        if (!sources.Contains(s.Src))
                        {
                            Err(LoadCodes.UnresolvedReference, "claim cites unknown source '" + s.Src + "' (not in sources.yaml)");
                        }

                        if (string.IsNullOrWhiteSpace(s.Locus))
                        {
                            Err("VAL-S03", "empty locus for '" + s.Src + "'");
                        }
                    }

                    if (claim.Reliability == Reliability.C && claim.IsAssumption == false)
                    {
                        Err("VAL-C15", "class C claim with is_assumption: false");
                    }
                }

                var texts = new List<string> { p.TraitBasisRu, p.InterpretationRu, p.HistoricalVowRu ?? string.Empty };
                foreach (PersonalityRelation r in p.Relations)
                {
                    texts.Add(r.BasisRu);
                }

                CheckTerms(bag, string.Join(" ", texts), p.Origin, p.Id);
                if (p.Review.State == ReviewState.AiDraft)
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
                bag.Warning(LoadCodes.AiDraft, aiDrafts.ToString(CultureInfo.InvariantCulture) + " personality record(s) are AI drafts (review.state: ai_draft); a historian must verify every basis and a narrative editor every trait", pack.Manifest.Id);
            }
        }

        private static void CheckTerms(DiagnosticBag bag, string text, SourceLocation origin, string id)
            => EventReader.CheckReferenceTerms(text, "text", (code, message, line) => bag.Error(RoleplayCodes.OwnTerms, message, origin.File, origin.Line, id));

        private static bool HasClaim(PersonalityRecord p, string field) => FindClaim(p, field) != null;

        private static Claim? FindClaim(PersonalityRecord p, string field)
        {
            foreach (Claim c in p.Claims)
            {
                if (c.Field == field)
                {
                    return c;
                }
            }

            return null;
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

        private static bool Contains(IReadOnlyList<string> list, string v)
        {
            foreach (string x in list)
            {
                if (x == v)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
