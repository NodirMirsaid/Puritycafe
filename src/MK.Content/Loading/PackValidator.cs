using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Dates;
using MK.Content.Model;
using MK.Core;

namespace MK.Content.Loading
{
    /// <summary>
    /// Cross-record checks done by the loader: IDs, references, sources and the cheap date rules.
    /// The full rule set of 12 §4.4 belongs to <c>HistoryValidator</c> (HIS-03); rules implemented here
    /// are reported under their VAL codes so the validator can reuse them.
    /// </summary>
    internal static class PackValidator
    {
        private const string OpenCheckMarker = "[проверить]";

        public static void Validate(ContentPack pack, SourceRegistry sources, DiagnosticBag bag, LoadOptions options)
        {
            var v = new Context(pack, sources, bag);
            v.CheckIds();
            foreach (IHistoricalRecord r in pack.AllRecords())
            {
                v.CheckClaims(r);
                v.CheckReview(r, options);
            }

            foreach (CharacterRecord c in pack.Characters)
            {
                v.CheckCharacter(c);
            }

            foreach (DynastyRecord d in pack.Dynasties)
            {
                v.Ref(d, "founder", d.Founder, v.Characters, "character", optionalIfMissing: d.FounderLegendary);
            }

            foreach (HouseRecord h in pack.Houses)
            {
                v.Ref(h, "dynasty", h.Dynasty, v.Dynasties, "dynasty");
                v.Ref(h, "founder", h.Founder, v.Characters, "character");
                v.Ref(h, "parent_house", h.ParentHouse, v.Houses, "house");
            }

            foreach (TitleRecord t in pack.Titles)
            {
                v.CheckTitle(t);
            }

            foreach (CountyRecord c in pack.Counties)
            {
                v.CheckCounty(c);
            }

            foreach (PlaceRecord p in pack.Places)
            {
                v.Ref(p, "county", p.County, v.Counties, "county");
                v.CheckNameSources(p, p.Names);
            }

            v.CheckAssignments();
            foreach (BirthArrivalRecord b in pack.BirthsArrivals)
            {
                v.CheckBirthArrival(b);
            }

            v.CheckNamePools(options);
            v.CheckIdMigrations();
            v.Summarize(options);
        }

        private sealed class Context
        {
            private readonly ContentPack _pack;
            private readonly SourceRegistry _sources;
            private readonly DiagnosticBag _bag;
            private int _openChecks;
            private int _aiDrafts;

            public Context(ContentPack pack, SourceRegistry sources, DiagnosticBag bag)
            {
                _pack = pack;
                _sources = sources;
                _bag = bag;
                Characters = Index(pack.Characters);
                Dynasties = Index(pack.Dynasties);
                Houses = Index(pack.Houses);
                Titles = Index(pack.Titles);
                Counties = Index(pack.Counties);
                Places = Index(pack.Places);
                Births = Index(pack.BirthsArrivals);
            }

            public Dictionary<string, CharacterRecord> Characters { get; }

            public Dictionary<string, DynastyRecord> Dynasties { get; }

            public Dictionary<string, HouseRecord> Houses { get; }

            public Dictionary<string, TitleRecord> Titles { get; }

            public Dictionary<string, CountyRecord> Counties { get; }

            public Dictionary<string, PlaceRecord> Places { get; }

            public Dictionary<string, BirthArrivalRecord> Births { get; }

            private GameDate Start => _pack.Manifest.StartDate;

            private string Era => _pack.Manifest.Era;

            // -------------------------------------------------------------- ids

            public void CheckIds()
            {
                var seen = new Dictionary<string, IHistoricalRecord>(StringComparer.Ordinal);
                foreach (IHistoricalRecord r in _pack.AllRecords())
                {
                    if (r is AssignmentRecord || r is AdjacencyRecord)
                    {
                        continue;
                    }

                    if (r.Id.Length == 0)
                    {
                        continue; // already reported as missing
                    }

                    string? expected = ExpectedPrefix(r);
                    if (!IsValidId(r.Id))
                    {
                        Error(r, LoadCodes.BadId, "malformed id '" + r.Id + "' (expected prefix.lower_snake_case, e.g. ch.aethelred_i)");
                    }
                    else if (expected != null && !r.Id.StartsWith(expected, StringComparison.Ordinal))
                    {
                        Error(r, LoadCodes.BadId, "id '" + r.Id + "' must start with '" + expected + "'");
                    }

                    if (seen.TryGetValue(r.Id, out IHistoricalRecord? first))
                    {
                        Error(r, LoadCodes.DuplicateId, "duplicate id '" + r.Id + "' (first defined at " + first.Origin + ")");
                    }
                    else
                    {
                        seen.Add(r.Id, r);
                    }
                }
            }

            private static string? ExpectedPrefix(IHistoricalRecord r)
            {
                switch (r)
                {
                    case CharacterRecord _: return "ch.";
                    case BirthArrivalRecord _: return "ch.";
                    case DynastyRecord _: return "dyn.";
                    case HouseRecord _: return "house.";
                    case CountyRecord _: return "cty.";
                    case PlaceRecord _: return "plc.";
                    case TitleRecord t:
                        switch (t.Rank)
                        {
                            case TitleRank.Barony: return "bar.";
                            case TitleRank.Duchy: return "dch.";
                            case TitleRank.Kingdom: return "kgd.";
                            case TitleRank.Empire: return "emp.";
                            default: return "cty.";
                        }

                    default: return null;
                }
            }

            public static bool IsValidId(string id)
            {
                int dot = id.IndexOf('.');
                if (dot <= 0 || dot == id.Length - 1)
                {
                    return false;
                }

                foreach (char c in id)
                {
                    bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
                    if (!ok)
                    {
                        return false;
                    }
                }

                return id[0] >= 'a' && id[0] <= 'z' && id.IndexOf("..", StringComparison.Ordinal) < 0;
            }

            // -------------------------------------------------------------- claims & review

            public void CheckClaims(IHistoricalRecord r)
            {
                bool exempt = r is TitleRecord t && t.GameConstruct;
                if (r.Claims.Count == 0 && !exempt)
                {
                    Error(r, LoadCodes.NoClaims, "record has no source claims (12 §1.9.1: every record needs at least one)");
                }

                IReadOnlyList<string> fields = FieldsOf(r);
                foreach (Claim claim in r.Claims)
                {
                    string head = claim.Field;
                    int dot = head.IndexOf('.');
                    if (dot > 0)
                    {
                        head = head.Substring(0, dot);
                    }

                    if (head != ContentSchema.ExistenceField && (head == "id" || head == "claims" || head == "review" || !Contains(fields, head)))
                    {
                        Error(r, LoadCodes.UnknownClaimField, "claim refers to unknown field '" + claim.Field + "'");
                    }

                    if (claim.IsAssumption == false && claim.Reliability == Reliability.C)
                    {
                        Error(r, "VAL-C15", "claim on '" + claim.Field + "' has reliability C and is_assumption: false; class C is an assumption by definition (12 §4.2.1)");
                    }
                    else if (claim.IsAssumption == true && claim.Reliability == Reliability.A)
                    {
                        Error(r, "VAL-C15", "claim on '" + claim.Field + "' has reliability A and is_assumption: true; a reconstruction is at most class B (12 §4.2.1)");
                    }

                    CheckRefs(r, claim.Sources, claim.Note);
                    foreach (ClaimAlternative alt in claim.Alternatives)
                    {
                        CheckRefs(r, alt.Sources, alt.Note);
                    }
                }
            }

            private void CheckRefs(IHistoricalRecord r, IReadOnlyList<SourceRef> refs, string? note)
            {
                CountOpenChecks(note);
                foreach (SourceRef s in refs)
                {
                    CheckSource(r, s.Src);
                    CountOpenChecks(s.Locus);
                }
            }

            public void CheckSource(IHistoricalRecord r, string? src)
            {
                if (src != null && src.Length != 0 && !_sources.Contains(src))
                {
                    Error(r, "VAL-C14", "source '" + src + "' is not in the closed registry sources.yaml");
                }
            }

            private void CountOpenChecks(string? text)
            {
                if (text != null && text.IndexOf(OpenCheckMarker, StringComparison.Ordinal) >= 0)
                {
                    _openChecks++;
                }
            }

            public void CheckReview(IHistoricalRecord r, LoadOptions options)
            {
                if (r.Review.State != ReviewState.AiDraft)
                {
                    return;
                }

                _aiDrafts++;
                if (!options.AllowAiDraft)
                {
                    Error(r, LoadCodes.AiDraft, "record is an unreviewed AI draft (review.state: ai_draft) and cannot enter this build");
                }
            }

            public void Summarize(LoadOptions options)
            {
                if (_aiDrafts > 0 && options.AllowAiDraft)
                {
                    _bag.Warning(LoadCodes.AiDraft, _aiDrafts.ToString(CultureInfo.InvariantCulture) + " record(s) are AI drafts (review.state: ai_draft); a historian must verify every claim before 'researched'", _pack.Manifest.Id);
                }

                if (_openChecks > 0)
                {
                    _bag.Warning(LoadCodes.OpenCheck, _openChecks.ToString(CultureInfo.InvariantCulture) + " locus/note value(s) still contain " + OpenCheckMarker, _pack.Manifest.Id);
                }
            }

            // -------------------------------------------------------------- entities

            public void CheckCharacter(CharacterRecord c)
            {
                if (c.Category == CharacterCategory.Generated)
                {
                    Error(c, "VAL-C18", "generated characters are not allowed in historical data");
                }

                if (c.Reliability == Reliability.C && !c.IsAssumption)
                {
                    Error(c, "VAL-C15", "reliability C requires is_assumption: true");
                }

                foreach (Claim claim in c.Claims)
                {
                    if (claim.Reliability != Reliability.C)
                    {
                        continue;
                    }

                    HistDate? date = claim.Field == "birth" ? c.Birth : (claim.Field == "death" ? c.Death : null);
                    if (date != null && !date.IsAssumption)
                    {
                        Error(c, "VAL-C15", "claim on '" + claim.Field + "' has reliability C, so the date must have is_assumption: true");
                    }
                }

                if (c.Death != null && c.Birth.Edtf.Earliest != null && c.Death.Edtf.Latest != null && c.Birth.Edtf.Earliest.Value > c.Death.Edtf.Latest.Value)
                {
                    Error(c, "VAL-C01", "birth (" + c.Birth.Edtf + ") is after death (" + c.Death.Edtf + ")");
                }
                else if (c.Death?.Game != null && c.Birth.Game != null && c.Birth.Game.Value > c.Death.Game.Value)
                {
                    Error(c, "VAL-C01", "game birth date " + c.Birth.Game + " is after game death date " + c.Death.Game);
                }

                Ref(c, "father", c.Father, Characters, "character");
                Ref(c, "mother", c.Mother, Characters, "character");
                if (c.Father != null && Characters.TryGetValue(c.Father, out CharacterRecord? father) && father.Sex != Sex.Male)
                {
                    Error(c, "VAL-C09", "father '" + c.Father + "' is not male");
                }

                if (c.Mother != null && Characters.TryGetValue(c.Mother, out CharacterRecord? mother) && mother.Sex != Sex.Female)
                {
                    Error(c, "VAL-C09", "mother '" + c.Mother + "' is not female");
                }

                foreach (SpouseLink s in c.Spouses)
                {
                    Ref(c, "spouses", s.Id, Characters, "character");
                }

                Ref(c, "house", c.House, Houses, "house");
                Ref(c, "dynasty", c.Dynasty, Dynasties, "dynasty");
                foreach (TraitBasis t in c.TraitBasis)
                {
                    CheckSource(c, t.Src);
                    CountOpenChecks(t.Locus);
                }

                foreach (CharacterStartState s in c.StartStates)
                {
                    Ref(c, "start_states.location", s.Location, Counties, "county");
                    Ref(c, "start_states.liege", s.Liege, Characters, "character");
                    Ref(c, "start_states.court", s.Court, Characters, "character");
                    foreach (TitleHolding h in s.Titles)
                    {
                        if (!Titles.ContainsKey(h.Title) && !Counties.ContainsKey(h.Title))
                        {
                            Error(c, LoadCodes.UnresolvedReference, "start_states.titles: unknown title '" + h.Title + "'");
                        }
                    }

                    if (s.Era == Era && s.Alive)
                    {
                        if (c.Death?.Edtf.Latest != null && c.Death.Edtf.Latest.Value < Start)
                        {
                            Error(c, "VAL-C02", "marked alive at the start " + Start + " but died " + c.Death.Edtf);
                        }

                        if (c.Birth.Edtf.Earliest != null && c.Birth.Edtf.Earliest.Value > Start)
                        {
                            Error(c, "VAL-C19", "marked alive at the start " + Start + " but born " + c.Birth.Edtf);
                        }
                    }
                }
            }

            public void CheckTitle(TitleRecord t)
            {
                if (t.Rank == TitleRank.County)
                {
                    Error(t, LoadCodes.BadValue, "county-rank titles are implied by counties.yaml; titles.yaml holds barony, duchy, kingdom and empire");
                }

                foreach (EraValue<string?> parent in t.DejureParent)
                {
                    if (parent.Value == null)
                    {
                        continue;
                    }

                    if (!Titles.TryGetValue(parent.Value, out TitleRecord? p))
                    {
                        Error(t, LoadCodes.UnresolvedReference, "dejure_parent[" + parent.Era + "]: unknown title '" + parent.Value + "'");
                    }
                    else if (p.Rank <= t.Rank)
                    {
                        Error(t, "VAL-T01", "dejure_parent[" + parent.Era + "] '" + p.Id + "' must have a higher rank");
                    }
                }

                Ref(t, "capital", t.Capital, Counties, "county");
                foreach (TitleTenure h in t.HolderHistory)
                {
                    Ref(t, "holder_history", h.Holder, Characters, "character");
                }
            }

            public void CheckCounty(CountyRecord c)
            {
                foreach (EraValue<string?> parent in c.DejureParent)
                {
                    if (parent.Value == null)
                    {
                        continue;
                    }

                    if (!Titles.TryGetValue(parent.Value, out TitleRecord? p))
                    {
                        Error(c, LoadCodes.UnresolvedReference, "dejure_parent[" + parent.Era + "]: unknown title '" + parent.Value + "'");
                    }
                    else if (p.Rank <= TitleRank.County)
                    {
                        Error(c, "VAL-T01", "dejure_parent[" + parent.Era + "] '" + p.Id + "' must have a higher rank than county");
                    }
                }

                if (c.Center != null)
                {
                    Ref(c, "center.place", c.Center.Place, Places, "place");
                    CheckSource(c, c.Center.Src);
                }

                CheckNameSources(c, c.Names);
            }

            public void CheckNameSources(IHistoricalRecord r, IReadOnlyList<PlaceName> names)
            {
                foreach (PlaceName n in names)
                {
                    CheckSource(r, n.Src);
                }
            }

            public void CheckAssignments()
            {
                var counties = new HashSet<string>(StringComparer.Ordinal);
                foreach (AssignmentRecord a in _pack.Assignments)
                {
                    if (a.County.Length != 0 && !counties.Add(a.County))
                    {
                        Error(a, LoadCodes.DuplicateId, "county '" + a.County + "' is assigned twice");
                    }

                    Ref(a, "county", a.County, Counties, "county");
                    int modes = (a.Holder != null ? 1 : 0) + (a.HeldByLiege ? 1 : 0) + (a.Unorganized ? 1 : 0);
                    if (modes != 1)
                    {
                        Error(a, LoadCodes.BadValue, "exactly one of holder, held_by_liege: true, unorganized: true must be given");
                    }

                    if (a.HeldByLiege && a.Liege == null)
                    {
                        Error(a, LoadCodes.Required, "held_by_liege: true requires liege");
                    }

                    if (a.Autonomy != null && (a.Holder == null || a.Liege == null))
                    {
                        Error(a, LoadCodes.BadValue, "autonomy needs both holder and liege: it is a term between a vassal and its liege (20 §9.5)");
                    }

                    Ref(a, "holder", a.Holder, Characters, "character");
                    Ref(a, "liege", a.Liege, Characters, "character");
                    Ref(a, "dejure_duchy", a.DejureDuchy, Titles, "title");
                    if (a.Holdings.Count < 3 || a.Holdings.Count > 5)
                    {
                        Error(a, "VAL-P10", "a county has 3–5 holding slots, got " + a.Holdings.Count.ToString(CultureInfo.InvariantCulture));
                    }

                    CheckAliveAtStart(a, "holder", a.Holder);
                    CheckAliveAtStart(a, "liege", a.Liege);
                }
            }

            private void CheckAliveAtStart(AssignmentRecord a, string field, string? id)
            {
                if (id == null || !Characters.TryGetValue(id, out CharacterRecord? c))
                {
                    return;
                }

                if (c.Death?.Edtf.Latest != null && c.Death.Edtf.Latest.Value < Start)
                {
                    Error(a, "VAL-C03", field + " '" + id + "' died " + c.Death.Edtf + ", before the start " + Start);
                }

                if (c.Birth.Edtf.Earliest != null && c.Birth.Edtf.Earliest.Value > Start)
                {
                    Error(a, "VAL-C03", field + " '" + id + "' is born " + c.Birth.Edtf + ", after the start " + Start);
                }
            }

            // -------------------------------------------------------------- births & arrivals, name pools, migrations

            public void CheckBirthArrival(BirthArrivalRecord b)
            {
                if (b.Reliability == Reliability.C && !b.IsAssumption)
                {
                    Error(b, "VAL-C15", "reliability C requires is_assumption: true");
                }

                HistDate? birth = b.BirthDate;
                if (birth != null && b.Death != null && birth.Edtf.Earliest != null && b.Death.Edtf.Latest != null && birth.Edtf.Earliest.Value > b.Death.Edtf.Latest.Value)
                {
                    Error(b, "VAL-C01", "birth (" + birth.Edtf + ") is after death (" + b.Death.Edtf + ")");
                }

                CheckParent(b, "father", b.Father, Sex.Male);
                CheckParent(b, "mother", b.Mother, Sex.Female);
                Ref(b, "house", b.House, Houses, "house");
                Ref(b, "dynasty", b.Dynasty, Dynasties, "dynasty");
                Ref(b, "location", b.Location, Counties, "county");
                if (b.ArrivesWith != null)
                {
                    foreach (string companion in b.ArrivesWith.Companions)
                    {
                        if (!Births.TryGetValue(companion, out BirthArrivalRecord? other) || other.Kind != BirthArrivalKind.Arrival)
                        {
                            Error(b, LoadCodes.UnresolvedReference, "arrives_with.companions: '" + companion + "' is not an arrival in births_arrivals.yaml");
                        }
                    }
                }

                foreach (TraitBasis t in b.TraitBasis)
                {
                    CheckSource(b, t.Src);
                    CountOpenChecks(t.Locus);
                }
            }

            private void CheckParent(BirthArrivalRecord b, string field, string? id, Sex expected)
            {
                if (id == null || id.Length == 0)
                {
                    return;
                }

                Sex? sex = Characters.TryGetValue(id, out CharacterRecord? c) ? c.Sex : Births.TryGetValue(id, out BirthArrivalRecord? p) ? p.Sex : (Sex?)null;
                if (sex == null)
                {
                    Error(b, LoadCodes.UnresolvedReference, field + ": unknown character '" + id + "' (characters.yaml or births_arrivals.yaml)");
                }
                else if (sex.Value != expected)
                {
                    Error(b, "VAL-C09", field + " '" + id + "' is not " + (expected == Sex.Male ? "male" : "female"));
                }
            }

            public void CheckNamePools(LoadOptions options)
            {
                var seen = new Dictionary<string, NameRecord>(StringComparer.Ordinal);
                foreach (NameRecord n in _pack.NamePools)
                {
                    if (n.NamePeriod.Length != 0 && n.Culture.Length != 0)
                    {
                        if (seen.TryGetValue(n.Key, out NameRecord? first))
                        {
                            NameError(n, LoadCodes.DuplicateId, "duplicate pool name '" + n.NamePeriod + "' for " + n.Culture + " (first at " + first.Origin + ")");
                        }
                        else
                        {
                            seen.Add(n.Key, n);
                        }
                    }

                    foreach (SourceRef src in n.Src)
                    {
                        if (src.Src.Length != 0 && !_sources.Contains(src.Src))
                        {
                            NameError(n, "VAL-C14", "source '" + src.Src + "' is not in the closed registry sources.yaml");
                        }

                        CountOpenChecks(src.Locus);
                    }

                    CountOpenChecks(n.Note);
                    if (n.Review.State == ReviewState.AiDraft)
                    {
                        _aiDrafts++;
                        if (!options.AllowAiDraft)
                        {
                            NameError(n, LoadCodes.AiDraft, "pool name is an unreviewed AI draft (review.state: ai_draft) and cannot enter this build");
                        }
                    }
                }
            }

            public void CheckIdMigrations()
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (IdMigration mg in _pack.IdMigrations)
                {
                    if (mg.From.Length != 0 && !IdSnapshots.IsStableId(mg.From))
                    {
                        _bag.Error(LoadCodes.BadId, "malformed id '" + mg.From + "'", mg.Origin.File, mg.Origin.Line, mg.From + ".from");
                    }

                    if (mg.To != null && !IdSnapshots.IsStableId(mg.To))
                    {
                        _bag.Error(LoadCodes.BadId, "malformed id '" + mg.To + "'", mg.Origin.File, mg.Origin.Line, mg.From + ".to");
                    }

                    if (mg.From.Length != 0 && !seen.Add(mg.From))
                    {
                        _bag.Error(LoadCodes.DuplicateId, "id '" + mg.From + "' is migrated twice", mg.Origin.File, mg.Origin.Line, mg.From);
                    }
                }
            }

            private void NameError(NameRecord n, string code, string message)
                => _bag.Error(code, message, n.Origin.File, n.Origin.Line, n.Key);

            // -------------------------------------------------------------- helpers

            public void Ref<T>(IHistoricalRecord r, string field, string? id, Dictionary<string, T> table, string kind, bool optionalIfMissing = false)
            {
                if (id == null || id.Length == 0 || table.ContainsKey(id) || optionalIfMissing)
                {
                    return;
                }

                Error(r, LoadCodes.UnresolvedReference, field + ": unknown " + kind + " '" + id + "'");
            }

            private void Error(IHistoricalRecord r, string code, string message)
                => _bag.Error(code, message, r.Origin.File, r.Origin.Line, r.Id);

            private static bool Contains(IReadOnlyList<string> list, string value)
            {
                foreach (string s in list)
                {
                    if (s == value)
                    {
                        return true;
                    }
                }

                return false;
            }

            private static IReadOnlyList<string> FieldsOf(IHistoricalRecord r)
            {
                switch (r)
                {
                    case CharacterRecord _: return ContentSchema.Character;
                    case DynastyRecord _: return ContentSchema.Dynasty;
                    case HouseRecord _: return ContentSchema.House;
                    case TitleRecord _: return ContentSchema.Title;
                    case CountyRecord _: return ContentSchema.County;
                    case PlaceRecord _: return ContentSchema.Place;
                    case BirthArrivalRecord _: return ContentSchema.BirthArrival;
                    case AdjacencyRecord _: return ContentSchema.Adjacency;
                    default: return ContentSchema.Assignment;
                }
            }

            private static Dictionary<string, T> Index<T>(IReadOnlyList<T> records)
                where T : IHistoricalRecord
            {
                var d = new Dictionary<string, T>(StringComparer.Ordinal);
                foreach (T r in records)
                {
                    if (r.Id.Length != 0 && !d.ContainsKey(r.Id))
                    {
                        d.Add(r.Id, r);
                    }
                }

                return d;
            }
        }
    }
}
