using System;
using System.Collections.Generic;
using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;

namespace MK.Content.Validation
{
    /// <summary>
    /// Bounds and best estimate of a historical date: EDTF bounds (for definite violations) and the
    /// game date (for plausibility warnings). Any part may be unknown.
    /// </summary>
    public readonly struct DateSpan
    {
        /// <summary>Creates a span.</summary>
        public DateSpan(GameDate? earliest, GameDate? latest, GameDate? game)
        {
            Earliest = earliest;
            Latest = latest;
            Game = game;
        }

        /// <summary>Earliest possible day (EDTF lower bound) or null.</summary>
        public GameDate? Earliest { get; }

        /// <summary>Latest possible day (EDTF upper bound) or null.</summary>
        public GameDate? Latest { get; }

        /// <summary>Game date (best estimate) or null.</summary>
        public GameDate? Game { get; }

        /// <summary>True when nothing is known.</summary>
        public bool IsUnknown => Earliest == null && Latest == null && Game == null;

        /// <summary>Span of a character date; an absent date is unknown.</summary>
        public static DateSpan Of(HistDate? d) => d == null ? default : new DateSpan(d.Edtf.Earliest, d.Edtf.Latest, d.Game);

        /// <summary>Span of a bare EDTF value (tenures, marriages); game date = default rule.</summary>
        public static DateSpan Of(EdtfDate? d) => d == null ? default : new DateSpan(d.Earliest, d.Latest, d.DefaultGameDate);
    }

    /// <summary>Sex and life dates of a person from either <c>characters.yaml</c> or <c>births_arrivals.yaml</c>.</summary>
    public sealed class PersonDates
    {
        /// <summary>Creates the view.</summary>
        public PersonDates(IHistoricalRecord record, Sex sex, HistDate? birth, HistDate? death)
        {
            Record = record;
            Sex = sex;
            Birth = birth;
            Death = death;
        }

        /// <summary>The underlying record.</summary>
        public IHistoricalRecord Record { get; }

        /// <summary>Sex.</summary>
        public Sex Sex { get; }

        /// <summary>Birth (window for historical births); null when absent.</summary>
        public HistDate? Birth { get; }

        /// <summary>Death; null when absent.</summary>
        public HistDate? Death { get; }
    }

    /// <summary>Options of <see cref="HistoryValidator"/>.</summary>
    public sealed class HistoryValidatorOptions
    {
        /// <summary>Known culture IDs (VAL-P08). Defaults to <see cref="ReferenceData.Cultures"/>.</summary>
        public IReadOnlyList<string> Cultures { get; set; } = ReferenceData.Cultures;

        /// <summary>Known faith IDs (VAL-P08, VAL-P09). Defaults to <see cref="ReferenceData.Faiths"/>.</summary>
        public IReadOnlyList<string> Faiths { get; set; } = ReferenceData.Faiths;

        /// <summary>Known terrain classes (VAL-P08). Defaults to <see cref="ReferenceData.Terrains"/>.</summary>
        public IReadOnlyList<string> Terrains { get; set; } = ReferenceData.Terrains;

        /// <summary>
        /// Regions where a period name is mandatory (VAL-P06 is an error there and a warning elsewhere).
        /// 12 §4.4.3: E for the British Isles, W for other regions before 1.0.
        /// </summary>
        public IReadOnlyList<string> StrictNameRegions { get; set; } = new[] { "bi" };

        /// <summary>When non-empty, only rules with these codes run (tests, focused reports).</summary>
        public IReadOnlyList<string> OnlyRules { get; set; } = new string[0];
    }

    /// <summary>
    /// Shared state of one validation run: the pack, the registry, lookup indexes and reporting.
    /// Dictionaries are used for lookup only; every enumeration follows pack order (07 §4.4 rule 4).
    /// </summary>
    public sealed class ValidationContext
    {
        private readonly Dictionary<string, CharacterRecord> _characters;
        private readonly Dictionary<string, DynastyRecord> _dynasties;
        private readonly Dictionary<string, HouseRecord> _houses;
        private readonly Dictionary<string, TitleRecord> _titles;
        private readonly Dictionary<string, CountyRecord> _counties;
        private readonly Dictionary<string, PlaceRecord> _places;
        private readonly Dictionary<string, AssignmentRecord> _assignments;
        private readonly Dictionary<string, BirthArrivalRecord> _births;
        private readonly Dictionary<string, List<string>> _heldTitles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _titleHolder = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _cultures;
        private readonly HashSet<string> _faiths;
        private readonly HashSet<string> _terrains;
        private ValidationRule? _rule;

        /// <summary>Creates a context and builds the indexes.</summary>
        public ValidationContext(ContentPack pack, SourceRegistry sources, HistoryValidatorOptions options, DiagnosticBag bag)
        {
            Pack = pack;
            Sources = sources;
            Options = options;
            Bag = bag;
            _characters = Index(pack.Characters);
            _dynasties = Index(pack.Dynasties);
            _houses = Index(pack.Houses);
            _titles = Index(pack.Titles);
            _counties = Index(pack.Counties);
            _places = Index(pack.Places);
            _births = Index(pack.BirthsArrivals);
            _assignments = new Dictionary<string, AssignmentRecord>(StringComparer.Ordinal);
            foreach (AssignmentRecord a in pack.Assignments)
            {
                if (a.County.Length != 0 && !_assignments.ContainsKey(a.County))
                {
                    _assignments.Add(a.County, a);
                }
            }

            _cultures = new HashSet<string>(options.Cultures, StringComparer.Ordinal);
            _faiths = new HashSet<string>(options.Faiths, StringComparer.Ordinal);
            _terrains = new HashSet<string>(options.Terrains, StringComparer.Ordinal);
            BuildHoldings();
        }

        /// <summary>The pack under validation.</summary>
        public ContentPack Pack { get; }

        /// <summary>The closed source registry.</summary>
        public SourceRegistry Sources { get; }

        /// <summary>Options.</summary>
        public HistoryValidatorOptions Options { get; }

        /// <summary>Diagnostics sink.</summary>
        public DiagnosticBag Bag { get; }

        /// <summary>Era key of the pack (e.g. <c>867</c>).</summary>
        public string Era => Pack.Manifest.Era;

        /// <summary>Start date of the pack.</summary>
        public GameDate Start => Pack.Manifest.StartDate;

        // ------------------------------------------------------------------ lookup

        /// <summary>Character by ID or null.</summary>
        public CharacterRecord? Character(string? id) => Find(_characters, id);

        /// <summary>Dynasty by ID or null.</summary>
        public DynastyRecord? Dynasty(string? id) => Find(_dynasties, id);

        /// <summary>House by ID or null.</summary>
        public HouseRecord? House(string? id) => Find(_houses, id);

        /// <summary>Title (barony and above) by ID or null.</summary>
        public TitleRecord? Title(string? id) => Find(_titles, id);

        /// <summary>County by ID or null.</summary>
        public CountyRecord? County(string? id) => Find(_counties, id);

        /// <summary>Place by ID or null.</summary>
        public PlaceRecord? Place(string? id) => Find(_places, id);

        /// <summary>Historical birth or arrival (<c>births_arrivals.yaml</c>) by ID or null.</summary>
        public BirthArrivalRecord? BirthArrival(string? id) => Find(_births, id);

        /// <summary>
        /// A person by ID from <c>characters.yaml</c> or <c>births_arrivals.yaml</c> as (sex, birth, death);
        /// null when unknown. The birth of a historical birth is its window.
        /// </summary>
        public PersonDates? Person(string? id)
        {
            CharacterRecord? c = Character(id);
            if (c != null)
            {
                return new PersonDates(c, c.Sex, c.Birth, c.Death);
            }

            BirthArrivalRecord? b = BirthArrival(id);
            return b == null ? null : new PersonDates(b, b.Sex, b.BirthDate, b.Death);
        }

        /// <summary>Start assignment of a county or null.</summary>
        public AssignmentRecord? AssignmentOf(string? countyId) => Find(_assignments, countyId);

        /// <summary>True for a known culture ID.</summary>
        public bool IsKnownCulture(string id) => _cultures.Contains(id);

        /// <summary>True for a known faith ID.</summary>
        public bool IsKnownFaith(string id) => _faiths.Contains(id);

        /// <summary>True for a known terrain class.</summary>
        public bool IsKnownTerrain(string id) => _terrains.Contains(id);

        /// <summary>Rank of a title or county ID; null when unknown.</summary>
        public TitleRank? RankOf(string? id)
        {
            if (County(id) != null)
            {
                return TitleRank.County;
            }

            return Title(id)?.Rank;
        }

        /// <summary>Start state of a character for the pack era, or null.</summary>
        public CharacterStartState? StartState(CharacterRecord c)
        {
            foreach (CharacterStartState s in c.StartStates)
            {
                if (s.Era == Era)
                {
                    return s;
                }
            }

            return null;
        }

        /// <summary>True when the character is marked alive at the start date.</summary>
        public bool IsAliveAtStart(CharacterRecord c) => StartState(c)?.Alive == true;

        /// <summary>
        /// Titles held at the start: <c>start_states.titles</c> plus counties assigned to the character
        /// (in pack order, without duplicates).
        /// </summary>
        public IReadOnlyList<string> HeldTitles(string characterId)
            => _heldTitles.TryGetValue(characterId, out List<string>? list) ? list : (IReadOnlyList<string>)new string[0];

        /// <summary>Holder of a title or county at the start (first in pack order) or null.</summary>
        public string? HolderOf(string titleId) => _titleHolder.TryGetValue(titleId, out string? h) ? h : null;

        /// <summary>Highest rank held at the start, or null for the landless.</summary>
        public TitleRank? HighestRank(string characterId)
        {
            TitleRank? best = null;
            foreach (string t in HeldTitles(characterId))
            {
                TitleRank? r = RankOf(t);
                if (r != null && (best == null || r.Value > best.Value))
                {
                    best = r;
                }
            }

            return best;
        }

        /// <summary>De jure parent of a title or county for the pack era (null when none).</summary>
        public string? DejureParentOf(string id)
        {
            IReadOnlyList<EraValue<string?>>? list = County(id)?.DejureParent ?? Title(id)?.DejureParent;
            if (list == null)
            {
                return null;
            }

            foreach (EraValue<string?> e in list)
            {
                if (e.Era == Era)
                {
                    return e.Value;
                }
            }

            return null;
        }

        /// <summary>Era flag of <c>exists</c>; null when the era is not listed.</summary>
        public bool? ExistsInEra(TitleRecord t)
        {
            foreach (EraValue<bool> e in t.Exists)
            {
                if (e.Era == Era)
                {
                    return e.Value;
                }
            }

            return null;
        }

        /// <summary>True when the record has a claim about <paramref name="field"/> (or a sub-field of it).</summary>
        public static bool HasClaim(IHistoricalRecord r, string field)
        {
            foreach (Claim c in r.Claims)
            {
                if (c.Field == field || c.Field.StartsWith(field + ".", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ reporting

        /// <summary>Reports an error of the running rule.</summary>
        public void Error(IHistoricalRecord r, string field, string message) => Report(DiagnosticSeverity.Error, r.Origin, r.Id, field, message);

        /// <summary>Reports a warning of the running rule.</summary>
        public void Warning(IHistoricalRecord r, string field, string message) => Report(DiagnosticSeverity.Warning, r.Origin, r.Id, field, message);

        /// <summary>Reports a problem of the running rule with an explicit severity.</summary>
        public void Report(DiagnosticSeverity severity, IHistoricalRecord r, string field, string message) => Report(severity, r.Origin, r.Id, field, message);

        /// <summary>Reports a problem about a name pool entry.</summary>
        public void Report(DiagnosticSeverity severity, NameRecord n, string field, string message) => Report(severity, n.Origin, n.Key, field, message);

        /// <summary>Reports a problem about an ID migration entry.</summary>
        public void Report(DiagnosticSeverity severity, IdMigration m, string field, string message) => Report(severity, m.Origin, m.From, field, message);

        /// <summary>Reports a problem located in a file without a record (e.g. the ID snapshot).</summary>
        public void Report(DiagnosticSeverity severity, string file, string id, string message) => Report(severity, new SourceLocation(file, 0), id, string.Empty, message);

        /// <summary>Reports a problem about a source registry entry.</summary>
        public void Report(DiagnosticSeverity severity, SourceRecord s, string field, string message) => Report(severity, s.Origin, s.Id, field, message);

        internal void Begin(ValidationRule rule) => _rule = rule;

        private void Report(DiagnosticSeverity severity, SourceLocation origin, string id, string field, string message)
        {
            string code = _rule?.Code ?? "VAL-?";
            string label = id.Length == 0 ? "(record)" : id;
            string path = field.Length == 0 ? label : label + "." + field;
            string? file = origin.File.Length == 0 ? null : origin.File;
            if (severity == DiagnosticSeverity.Error)
            {
                Bag.Error(code, message, file, origin.Line, path);
            }
            else
            {
                Bag.Warning(code, message, file, origin.Line, path);
            }
        }

        // ------------------------------------------------------------------ helpers

        private void BuildHoldings()
        {
            foreach (CharacterRecord c in Pack.Characters)
            {
                CharacterStartState? s = StartState(c);
                if (s == null)
                {
                    continue;
                }

                foreach (TitleHolding h in s.Titles)
                {
                    AddHolding(c.Id, h.Title);
                }
            }

            foreach (AssignmentRecord a in Pack.Assignments)
            {
                if (a.Holder != null && a.County.Length != 0)
                {
                    AddHolding(a.Holder, a.County);
                }
            }
        }

        private void AddHolding(string characterId, string titleId)
        {
            if (!_heldTitles.TryGetValue(characterId, out List<string>? list))
            {
                list = new List<string>();
                _heldTitles.Add(characterId, list);
            }

            if (!list.Contains(titleId))
            {
                list.Add(titleId);
            }

            if (!_titleHolder.ContainsKey(titleId))
            {
                _titleHolder.Add(titleId, characterId);
            }
        }

        private static T? Find<T>(Dictionary<string, T> table, string? id)
            where T : class
            => id != null && table.TryGetValue(id, out T? v) ? v : null;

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
