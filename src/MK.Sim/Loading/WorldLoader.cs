using System;
using System.Collections.Generic;
using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Loading
{
    /// <summary>Thrown when a content pack cannot become a day-0 world (blocking validation errors, HIST-001, broken links).</summary>
    public sealed class WorldLoadException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public WorldLoadException(string message, ValidationReport? report = null)
            : base(message)
        {
            Report = report;
        }

        /// <summary>Validation report of the pack, when the failure came from validation.</summary>
        public ValidationReport? Report { get; }
    }

    /// <summary>Options of <see cref="WorldLoader"/>.</summary>
    public sealed class WorldLoadOptions
    {
        /// <summary>World seed (first argument of every <see cref="Rng"/>).</summary>
        public ulong Seed { get; set; } = 42;

        /// <summary>Validator options (reference lists); defaults to <see cref="HistoryValidatorOptions"/> defaults.</summary>
        public HistoryValidatorOptions? Validation { get; set; }

        /// <summary>Check <see cref="WorldInvariants"/> on the built world and fail on any violation (default on).</summary>
        public bool CheckInvariants { get; set; } = true;

        /// <summary>
        /// Role-play layer (doc 18): null — on when the pack has personalities (bi-867); false — off (the world and its hash are as
        /// before the layer, episodes are not compiled); true — on.
        /// </summary>
        public bool? Roleplay { get; set; }
    }

    /// <summary>
    /// A day-0 world built from a content pack, with the mapping between content IDs and entity handles. The
    /// mapping and the display names are not part of the simulation state (not hashed).
    /// </summary>
    public sealed class LoadedWorld
    {
        private readonly Dictionary<string, CharacterId> _characters = new Dictionary<string, CharacterId>(StringComparer.Ordinal);
        private readonly Dictionary<string, TitleId> _titles = new Dictionary<string, TitleId>(StringComparer.Ordinal);
        private readonly Dictionary<string, CountyId> _counties = new Dictionary<string, CountyId>(StringComparer.Ordinal);
        private readonly Dictionary<string, DynastyId> _dynasties = new Dictionary<string, DynastyId>(StringComparer.Ordinal);
        private readonly Dictionary<string, HouseId> _houses = new Dictionary<string, HouseId>(StringComparer.Ordinal);
        private readonly List<string> _characterIds = new List<string>();
        private readonly List<string> _characterNames = new List<string>();
        private readonly List<string> _titleIds = new List<string>();
        private readonly List<string> _titleNames = new List<string>();
        private readonly List<CountyId> _abstract = new List<CountyId>();

        internal LoadedWorld(World world, PackManifest manifest, ValidationReport report)
        {
            World = world;
            Manifest = manifest;
            Report = report;
        }

        /// <summary>The world at the pack start date.</summary>
        public World World { get; }

        /// <summary>Pack manifest.</summary>
        public PackManifest Manifest { get; }

        /// <summary>Validation report of the pack (no blocking errors, warnings possible).</summary>
        public ValidationReport Report { get; }

        /// <summary>
        /// Historical births, arrivals, dated marriages, name pools and leading names prepared for the life cycle
        /// (<see cref="LifeSettings"/>); not part of the world hash.
        /// </summary>
        public LifeContent Life { get; } = new LifeContent();

        /// <summary>Character records of the pack that are not in the day-0 world (historical births and arrivals, 12 §1.5.3–1.5.4).</summary>
        public int DeferredCharacters { get; internal set; }

        /// <summary>Implicit main houses created for dynasty members without an explicit house (technical rows, no persons).</summary>
        public int ImplicitHouses { get; internal set; }

        /// <summary>
        /// Counties put into abstract tenure at day 0 (ADR-S3-01: unattested holder, liege's domain over the limit), in
        /// the order of <see cref="RealmSetup.AssignAbstractTenure"/>.
        /// </summary>
        public IReadOnlyList<CountyId> AbstractCounties => _abstract;

        /// <summary>Character handle of a content ID (none when absent).</summary>
        public CharacterId Character(string id) => _characters.TryGetValue(id, out CharacterId c) ? c : CharacterId.None;

        /// <summary>Title handle of a content ID, including county titles (<c>cty.*</c>).</summary>
        public TitleId Title(string id) => _titles.TryGetValue(id, out TitleId t) ? t : TitleId.None;

        /// <summary>County handle of a content ID.</summary>
        public CountyId County(string id) => _counties.TryGetValue(id, out CountyId c) ? c : CountyId.None;

        /// <summary>Dynasty handle of a content ID.</summary>
        public DynastyId Dynasty(string id) => _dynasties.TryGetValue(id, out DynastyId d) ? d : DynastyId.None;

        /// <summary>House handle of a content ID.</summary>
        public HouseId House(string id) => _houses.TryGetValue(id, out HouseId h) ? h : HouseId.None;

        /// <summary>Content ID of a character handle.</summary>
        public string ContentId(CharacterId id) => id.Index < _characterIds.Count ? _characterIds[id.Index] : string.Empty;

        /// <summary>Content ID of a title handle.</summary>
        public string ContentId(TitleId id) => id.Index < _titleIds.Count ? _titleIds[id.Index] : string.Empty;

        /// <summary>
        /// Russian display name of a character: the content name of a day-0 character; for a character that
        /// entered during play, the content name of a historical birth or arrival, or the given name from
        /// <see cref="World.Names"/> («Рождённый в летописи»; empty when unnamed).
        /// </summary>
        public string Name(CharacterId id)
        {
            if (id.Index < _characterNames.Count && _characterNames[id.Index].Length > 0 && World.Characters.Contains(id) && World.Characters.Get(id).ContentKey == Fnv1a64.Hash(_characterIds[id.Index]))
            {
                return _characterNames[id.Index];
            }

            if (!World.Characters.Contains(id))
            {
                return string.Empty;
            }

            ref CharacterRow c = ref World.Characters.Get(id);
            string display = c.ContentKey != 0 ? Life.DisplayName(c.ContentKey) : string.Empty;
            return display.Length > 0 ? display : World.Names[c.Name];
        }

        /// <summary>Russian display name of a title in the pack era.</summary>
        public string Name(TitleId id) => id.Index < _titleNames.Count ? _titleNames[id.Index] : string.Empty;

        internal void AddCharacter(string id, string name, CharacterId handle)
        {
            _characters.Add(id, handle);
            Put(_characterIds, handle.Index, id);
            Put(_characterNames, handle.Index, name);
        }

        internal void AddTitle(string id, string name, TitleId handle)
        {
            _titles.Add(id, handle);
            Put(_titleIds, handle.Index, id);
            Put(_titleNames, handle.Index, name);
        }

        internal void AddCounty(string id, CountyId handle) => _counties.Add(id, handle);

        internal void AddAbstractCounty(CountyId handle) => _abstract.Add(handle);

        internal void AddDynasty(string id, DynastyId handle) => _dynasties.Add(id, handle);

        internal void AddHouse(string id, HouseId handle) => _houses.Add(id, handle);

        private static void Put(List<string> list, int index, string value)
        {
            while (list.Count <= index)
            {
                list.Add(string.Empty);
            }

            list[index] = value;
        }
    }

    /// <summary>
    /// Day-0 loader (SIM-16): content pack (<see cref="ContentPack"/>, checked by <see cref="HistoryValidator"/>)
    /// → <see cref="World"/> at the pack start date. Refuses packs with blocking validation errors and packs
    /// with generated characters (HIST-001, VAL-C18). Every character in the world is a historical record
    /// (<see cref="CharacterFlags.Historical"/>); historical births and arrivals are deferred to play.
    /// Values the content does not carry (development, skills, treasury, retinue) come from <see cref="StartRules"/>.
    /// Entities are created in content order (files sorted by name, records in file order), so the world and
    /// its hash depend only on the content, the balance tables and the seed.
    /// </summary>
    public static class WorldLoader
    {
        /// <summary>Loads <paramref name="packName"/> from <paramref name="contentRoot"/>, validates it and builds the world.</summary>
        public static LoadedWorld Load(string contentRoot, string packName, BalanceTables balance, StartRules start, WorldLoadOptions? options = null)
            => Build(ContentLoader.Load(contentRoot, packName, new LoadOptions()), balance, start, options);

        /// <summary>Validates a load result and builds the world.</summary>
        public static LoadedWorld Build(LoadResult load, BalanceTables balance, StartRules start, WorldLoadOptions? options = null)
        {
            if (load is null)
            {
                throw new ArgumentNullException(nameof(load));
            }

            options ??= new WorldLoadOptions();
            ValidationReport report = HistoryValidator.Validate(load, options.Validation);
            if (load.Pack == null)
            {
                throw new WorldLoadException("Content pack could not be loaded:\n" + report.ToText(includeWarnings: false), report);
            }

            return Build(load.Pack, report, balance, start, options);
        }

        /// <summary>Validates an in-memory pack against <paramref name="sources"/> and builds the world.</summary>
        public static LoadedWorld Build(ContentPack pack, SourceRegistry sources, BalanceTables balance, StartRules start, WorldLoadOptions? options = null)
        {
            if (pack is null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            options ??= new WorldLoadOptions();
            ValidationReport report = HistoryValidator.Validate(pack, sources, options.Validation);
            return Build(pack, report, balance, start, options);
        }

        private static LoadedWorld Build(ContentPack pack, ValidationReport report, BalanceTables balance, StartRules start, WorldLoadOptions options)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            if (start is null)
            {
                throw new ArgumentNullException(nameof(start));
            }

            if (report.HasBlocking)
            {
                throw new WorldLoadException(
                    "Pack '" + pack.Manifest.Id + "' has " + report.BlockingCount + " blocking validation error(s); refusing to build a world.\n"
                    + report.ToText(includeWarnings: false),
                    report);
            }

            // HIST-001: no generated characters on day 0, independent of which validator rules ran.
            foreach (CharacterRecord c in pack.Characters)
            {
                if (c.Category == CharacterCategory.Generated)
                {
                    throw new WorldLoadException("HIST-001: character " + c.Id + " has category 'generated'; day-0 worlds may contain historical persons only", report);
                }
            }

            string era = pack.Manifest.Era;
            if (!string.Equals(start.Era, era, StringComparison.Ordinal))
            {
                throw new WorldLoadException("Start rules are for era '" + start.Era + "', pack '" + pack.Manifest.Id + "' is era '" + era + "'", report);
            }

            var builder = new Builder(pack, report, balance, start, options);
            return builder.Run();
        }

        private sealed class Builder
        {

            private readonly ContentPack _pack;
            private readonly BalanceTables _balance;
            private readonly StartRules _start;
            private readonly WorldLoadOptions _options;
            private readonly string _era;
            private readonly GameDate _date;
            private readonly World _w;
            private readonly LoadedWorld _r;
            private readonly Dictionary<string, AssignmentRecord> _assignmentByCounty = new Dictionary<string, AssignmentRecord>(StringComparer.Ordinal);
            private readonly Dictionary<string, HoldingId> _siteHoldings = new Dictionary<string, HoldingId>(StringComparer.Ordinal);
            private readonly Dictionary<string, HouseId> _mainHouseOfDynasty = new Dictionary<string, HouseId>(StringComparer.Ordinal);
            private readonly List<List<TitleId>> _heldBySlot = new List<List<TitleId>>();
            private readonly List<CountyId> _unattested = new List<CountyId>();

            public Builder(ContentPack pack, ValidationReport report, BalanceTables balance, StartRules start, WorldLoadOptions options)
            {
                _pack = pack;
                _balance = balance;
                _start = start;
                _options = options;
                _era = pack.Manifest.Era;
                _date = pack.Manifest.StartDate;
                _w = new World(options.Seed, _date) { Tables = balance };
                _r = new LoadedWorld(_w, pack.Manifest, report);
            }

            public LoadedWorld Run()
            {
                foreach (AssignmentRecord a in _pack.Assignments)
                {
                    if (string.Equals(a.Era, _era, StringComparison.Ordinal))
                    {
                        _assignmentByCounty[a.County] = a;
                    }
                }

                CreateDynastiesAndHouses();
                PrepareNames();
                CreateCharacters();
                CreateTitles();
                CreateCounties();
                _w.Adjacency = AdjacencyLoader.Build(_pack, _r);
                AssignHolders();
                LinkCharacters();
                FinishDynasties();
                _w.RebuildIndexes();
                SetUpRealms();
                SetUpAlliances();
                Life.SuccessionLoader.AssignDayZero(_w, _balance.Succession); // DYN-02: laws by realm culture
                PrepareLife();
                SetUpWarbands();
                SetUpEvents();

                if (_options.CheckInvariants)
                {
                    List<InvariantViolation> v = WorldInvariants.Check(_w);
                    if (v.Count > 0)
                    {
                        throw new WorldLoadException("Day-0 world of '" + _pack.Manifest.Id + "' breaks invariants: " + v[0] + (v.Count > 1 ? " (+" + (v.Count - 1) + " more)" : string.Empty), _r.Report);
                    }
                }

                return _r;
            }

            private static ulong Key(string id) => Fnv1a64.Hash(id);

            private WorldLoadException Fail(IHistoricalRecord record, string message)
                => new WorldLoadException(record.Origin + ": " + record.Id + ": " + message, _r.Report);

            private void CreateDynastiesAndHouses()
            {
                foreach (DynastyRecord d in _pack.Dynasties)
                {
                    _r.AddDynasty(d.Id, _w.Dynasties.Create(new DynastyRow { ContentKey = Key(d.Id) }));
                }

                foreach (HouseRecord h in _pack.Houses)
                {
                    DynastyId dyn = _r.Dynasty(h.Dynasty);
                    if (dyn.IsNone)
                    {
                        throw Fail(h, "unknown dynasty " + h.Dynasty);
                    }

                    _r.AddHouse(h.Id, _w.Houses.Create(new HouseRow { ContentKey = Key(h.Id), Dynasty = dyn }));
                }
            }

            // The world model attaches characters to houses only; members of a dynasty without an explicit house
            // go to one technical main house per dynasty (no person is created, 07 §5.2.3).
            private HouseId HouseOf(CharacterRecord c)
            {
                if (c.House != null)
                {
                    HouseId h = _r.House(c.House);
                    if (h.IsNone)
                    {
                        throw Fail(c, "unknown house " + c.House);
                    }

                    return h;
                }

                if (c.Dynasty == null)
                {
                    return HouseId.None;
                }

                if (_mainHouseOfDynasty.TryGetValue(c.Dynasty, out HouseId main))
                {
                    return main;
                }

                DynastyId dyn = _r.Dynasty(c.Dynasty);
                if (dyn.IsNone)
                {
                    throw Fail(c, "unknown dynasty " + c.Dynasty);
                }

                main = _w.Houses.Create(new HouseRow { ContentKey = Key(c.Dynasty + "#main"), Dynasty = dyn });
                _mainHouseOfDynasty.Add(c.Dynasty, main);
                _r.ImplicitHouses++;
                return main;
            }

            private CharacterStartState? StateOf(CharacterRecord c)
            {
                foreach (CharacterStartState s in c.StartStates)
                {
                    if (string.Equals(s.Era, _era, StringComparison.Ordinal))
                    {
                        return s;
                    }
                }

                return null;
            }

            /// <summary>Rng stream of the start skill spread (play/fix, AC-P-11: candidates must differ).</summary>
            public const ulong StreamSkill = 0x53544152_534B494CUL;

            /// <summary>
            /// [ИГРА] play/fix: the content carries no skills yet (RP-01), so each start character gets
            /// base ± spread in diplomacy, stewardship, intrigue and learning, drawn from Rng(seed, StreamSkill, key(id), skill) — no clocks, no order dependence.
            /// </summary>
            private byte Skill(byte basis, string id, int which)
            {
                int spread = _start.CharacterSkillSpread;
                if (spread <= 0)
                {
                    return basis;
                }

                var rng = Rng.For(_w.Seed, StreamSkill, Key(id), (ulong)which);
                int v = basis + rng.NextInt(-spread, spread + 1);
                return (byte)(v < 0 ? 0 : v);
            }

            private void CreateCharacters()
            {
                byte skill = (byte)_start.CharacterSkill;
                foreach (CharacterRecord c in _pack.Characters)
                {
                    CharacterStartState? s = StateOf(c);
                    if (c.Category == CharacterCategory.HistoricalBirth || c.Category == CharacterCategory.HistoricalArrival || s == null)
                    {
                        // Not present on day 0: enters the world during play (12 §1.5.3–1.5.4).
                        _r.DeferredCharacters++;
                        continue;
                    }

                    // Living characters need a game birth date (VAL-M GameBirthPresent). Dead genealogy records may
                    // have an unknown birth (XXXX): they keep default(GameDate) as "unknown".
                    if (c.Birth.Game == null && s.Alive)
                    {
                        throw Fail(c, "no game birth date (VAL-M rule GameBirthPresent)");
                    }

                    var row = new CharacterRow
                    {
                        ContentKey = Key(c.Id),
                        Birth = c.Birth.Game ?? default(GameDate),
                        Flags = CharacterFlags.Historical | (c.Sex == Sex.Female ? CharacterFlags.Female : CharacterFlags.None)
                            | (c.Clergy != null ? CharacterFlags.Clergy : CharacterFlags.None),
                        Name = GivenNameIndex(c.Names.Ru, c.Category, c.Dynasty, c.Culture, c.Sex),
                        House = HouseOf(c),
                        Faith = IndexOf(ReferenceData.Faiths, c.Faith),
                        Culture = IndexOf(ReferenceData.Cultures, c.Culture),
                        Diplomacy = Skill(skill, c.Id, 0),
                        Martial = skill, // martial and prowess stay equal: the war balance (AC-P-32) is tuned on them
                        Stewardship = Skill(skill, c.Id, 2),
                        Intrigue = Skill(skill, c.Id, 3),
                        Learning = Skill(skill, c.Id, 4),
                        Prowess = skill,
                    };

                    if (s.Alive)
                    {
                        row.Health = Fx16.FromInt(_start.CharacterHealth);
                        row.Fertility = (byte)_start.CharacterFertility;
                    }
                    else
                    {
                        GameDate? death = c.Death?.Game;
                        if (death == null || death.Value > _date)
                        {
                            throw Fail(c, "dead on " + _date + " without a game death date before the start");
                        }

                        row.Flags |= CharacterFlags.Dead;
                        row.Death = death.Value;
                    }

                    CharacterId id = _w.Characters.Create(row);
                    _r.AddCharacter(c.Id, c.Names.Ru, id);
                }
            }

            // Name pools by culture index and leading names by dynasty (12 §1.5.1, 09 §C.0.3).
            private void PrepareNames()
            {
                foreach (DynastyRecord d in _pack.Dynasties)
                {
                    _r.Life.SetLeitNames(_r.Dynasty(d.Id), d.LeitNames);
                }

                foreach (NameRecord n in _pack.NamePools)
                {
                    ushort culture = IndexOf(ReferenceData.Cultures, n.Culture);
                    if (culture == 0)
                    {
                        continue;
                    }

                    int band = n.FrequencyBand == FrequencyBand.High ? 0 : (n.FrequencyBand == FrequencyBand.Mid ? 1 : 2);
                    _r.Life.AddPoolName(culture, new PoolName
                    {
                        Ru = n.NameRu,
                        Female = n.Sex == Sex.Female,
                        FirstAttested = n.FirstAttested,
                        LastAttested = n.LastAttested,
                        Band = band,
                        RoyalOnly = n.RoyalOnly,
                    });
                }
            }

            // Given name of a historical person (12 §1.5.2 "имя предка"): unnamed persons have none.
            private ushort GivenNameIndex(string ru, CharacterCategory category, string? dynasty, string? culture, Sex sex)
            {
                if (category == CharacterCategory.HistoricalUnnamed)
                {
                    return 0;
                }

                string? given = GivenName(ru, dynasty, culture, sex);
                return given == null ? (ushort)0 : _w.Names.Intern(given);
            }

            private string? GivenName(string ru, string? dynasty, string? culture, Sex sex)
            {
                var known = new List<string>();
                if (dynasty != null)
                {
                    known.AddRange(_r.Life.LeitNames(_r.Dynasty(dynasty)));
                }

                foreach (PoolName p in _r.Life.Pool(IndexOf(ReferenceData.Cultures, culture)))
                {
                    if (p.Female == (sex == Sex.Female))
                    {
                        known.Add(p.Ru);
                    }
                }

                return LifeContent.ExtractGivenName(ru, known);
            }

            // Historical births, arrivals, dated marriages (12 §1.5.3–1.5.4) for the life cycle.
            private static readonly string[] WarUnitKinds = { "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };

            // war-ext: the mercenary market from warbands.yaml plus the generic types of balance/mercenaries.yaml.
            private void SetUpWarbands()
            {
                if (_balance.War is null)
                {
                    return;
                }

                var defs = new List<MK.Sim.War.WarbandDef>();
                foreach (MK.Content.Model.WarbandRecord wb in _pack.Warbands)
                {
                    var d = new MK.Sim.War.WarbandDef
                    {
                        Id = wb.Id,
                        NameRu = wb.NameRu,
                        From = wb.From,
                        Until = wb.Until,
                        Historical = true,
                    };
                    if (wb.BaseCounty != null)
                    {
                        d.Base = _r.County(wb.BaseCounty);
                    }

                    foreach (System.Collections.Generic.KeyValuePair<string, int> kv in wb.Composition)
                    {
                        int k = Array.IndexOf(WarUnitKinds, kv.Key);
                        if (k >= 0)
                        {
                            d.Composition[k] = kv.Value;
                        }
                    }

                    foreach (string c in wb.Hirers.Cultures)
                    {
                        for (int ci = 0; ci < ReferenceData.Cultures.Count; ci++)
                        {
                            if (ReferenceData.Cultures[ci] == c)
                            {
                                d.HirerCultures.Add(ci + 1);
                            }
                        }
                    }

                    d.HirerFaiths.AddRange(wb.Hirers.Faiths);
                    defs.Add(d);
                }

                MK.Sim.War.WarExt.InitMarket(_w, _balance.War, defs);
            }

            // «Вести» of the pack (17 §6.2, play/sim-life) and its coastal counties (condition coastal_county), static content.
            private void SetUpEvents()
            {
                string era = _pack.Manifest.Era;
                var coastal = new List<CountyId>();
                foreach (CountyRecord c in _pack.Counties)
                {
                    bool coast = false;
                    bool found = false;
                    foreach (EraValue<bool> v in c.Coast)
                    {
                        if (string.Equals(v.Era, era, StringComparison.Ordinal))
                        {
                            coast = v.Value;
                            found = true;
                        }
                        else if (!found)
                        {
                            coast |= v.Value;
                        }
                    }

                    CountyId id = _r.County(c.Id);
                    if (coast && !id.IsNone)
                    {
                        coastal.Add(id);
                    }
                }

                bool rp = _options.Roleplay ?? (_pack.Personalities.Count > 0 && _pack.Traits.Count > 0);
                _w.EventCatalog = rp
                    ? MK.Sim.Events.EventCatalog.Compile(_pack.Events, _pack.Episodes, id => _r.Title(id), id => _r.County(id), coastal)
                    : MK.Sim.Events.EventCatalog.Compile(_pack.Events, id => _r.Title(id), id => _r.County(id), coastal);
                if (rp)
                {
                    MK.Sim.Roleplay.RoleplaySetup.Enable(_w, MK.Sim.Roleplay.RoleplayContent.Compile(_pack.Traits, _pack.Personalities));
                }

                // «Главы» and «Дела» (21 «Завязка»): only the rules; the host switches them on for the game of a player.
                _w.DeedCatalog = MK.Sim.Deeds.DeedCatalog.Compile(_pack.Chapters);
            }

            private void PrepareLife()
            {
                LifeContent life = _r.Life;
                life.StartDate = _date;

                // Historical births kept in characters.yaml (category historical_birth, s3-pipeline compatibility):
                // deferred by CreateCharacters, they enter play like the births of births_arrivals.yaml.
                foreach (CharacterRecord c in _pack.Characters)
                {
                    if (c.Category == CharacterCategory.HistoricalBirth)
                    {
                        AddHistoricalBirth(c.Id, c.Names.Ru, c.Sex, c.Birth, c.Father, c.Mother, c.House, c.Dynasty, c.Culture, c.Faith, c.Clergy != null);
                    }
                }

                foreach (BirthArrivalRecord b in _pack.BirthsArrivals)
                {
                    bool clergy = b.Clergy != null || b.Role == ArrivalRole.Bishop || b.Role == ArrivalRole.Abbot || b.Role == ArrivalRole.Cleric;
                    if (b.Kind == BirthArrivalKind.Birth)
                    {
                        AddHistoricalBirth(b.Id, b.Names.Ru, b.Sex, b.BirthWindow, b.Father, b.Mother, b.House, b.Dynasty, b.Culture, b.Faith, clergy);
                        continue;
                    }

                    ulong key = Key(b.Id);
                    life.SetDisplayName(key, b.Names.Ru);
                    GameDate? appears = b.Appearance?.DefaultGameDate;
                    if (appears == null)
                    {
                        continue;
                    }

                    life.Arrivals.Add(new ArrivalEntry
                    {
                        Id = b.Id,
                        Key = key,
                        Female = b.Sex == Sex.Female,
                        GivenName = GivenName(b.Names.Ru, b.Dynasty, b.Culture, b.Sex),
                        DisplayRu = b.Names.Ru,
                        Birth = b.Birth?.Game,
                        Appears = appears.Value,
                        Role = b.Role,
                        House = b.House != null ? _r.House(b.House) : HouseId.None,
                        Culture = IndexOf(ReferenceData.Cultures, b.Culture),
                        Faith = IndexOf(ReferenceData.Faiths, b.Faith),
                        Location = b.Location != null ? _r.County(b.Location) : CountyId.None,
                        Clergy = clergy,
                    });
                }

                // play/fix: deaths the start rules name as historical (Æthelred I, 871): the content date, when still ahead.
                foreach (string id in _start.HistoricalDeaths)
                {
                    foreach (CharacterRecord c in _pack.Characters)
                    {
                        GameDate? on = c.Id == id ? c.Death?.Game : null;
                        if (on != null && on.Value > _date)
                        {
                            life.NaturalDeaths.Add(new HistoricalDeathEntry { Key = Key(c.Id), On = on.Value });
                        }
                    }
                }

                // Marriages attested with a start after day 0, each pair once: from the husband's record, then from
                // the wife's record when only she carries the link.
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (CharacterRecord c in _pack.Characters)
                    {
                        if (c.Sex != (pass == 0 ? Sex.Male : Sex.Female))
                        {
                            continue;
                        }

                        foreach (SpouseLink link in c.Spouses)
                        {
                            GameDate? from = link.From?.DefaultGameDate;
                            if (from == null || from.Value <= _date || !string.Equals(link.Type, "marriage", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            ulong husband = pass == 0 ? Key(c.Id) : Key(link.Id);
                            ulong wife = pass == 0 ? Key(link.Id) : Key(c.Id);
                            if (!HasMarriage(life, husband, wife))
                            {
                                life.Marriages.Add(new HistoricalMarriageEntry { Husband = husband, Wife = wife, On = from.Value });
                            }
                        }
                    }
                }
            }

            private static bool HasMarriage(LifeContent life, ulong husband, ulong wife)
            {
                foreach (HistoricalMarriageEntry e in life.Marriages)
                {
                    if (e.Husband == husband && e.Wife == wife)
                    {
                        return true;
                    }
                }

                return false;
            }

            // One historical birth (12 §1.5.3) from either source; records without a window or both parents are
            // skipped (the validator reports them: they cannot be born).
            private void AddHistoricalBirth(string id, string ru, Sex sex, HistDate? window, string? fatherId, string? motherId, string? houseId, string? dynastyId, string? cultureId, string? faithId, bool clergy)
            {
                LifeContent life = _r.Life;
                ulong key = Key(id);
                life.SetDisplayName(key, ru);
                GameDate? target = window?.Game;
                GameDate? last = window?.Edtf.Latest;
                if (target == null || last == null || fatherId == null || motherId == null)
                {
                    return;
                }

                HouseId house = houseId != null ? _r.House(houseId) : HouseId.None;
                DynastyId dyn = house.IsNone ? (dynastyId != null ? _r.Dynasty(dynastyId) : DynastyId.None) : _w.Houses.Get(house).Dynasty;
                if (dyn.IsNone)
                {
                    CharacterId father = _r.Character(fatherId);
                    dyn = father.IsNone ? DynastyId.None : LifeRules.DynastyOf(_w, father);
                }

                life.Births.Add(new HistoricalBirthEntry
                {
                    Id = id,
                    Key = key,
                    Female = sex == Sex.Female,
                    GivenName = GivenName(ru, dynastyId, cultureId, sex),
                    DisplayRu = ru,
                    FatherKey = Key(fatherId),
                    MotherKey = Key(motherId),
                    AttestedUnion = HasNonMarriageUnion(fatherId, motherId),
                    House = house,
                    Dynasty = dyn,
                    Culture = IndexOf(ReferenceData.Cultures, cultureId),
                    Faith = IndexOf(ReferenceData.Faiths, faithId),
                    Clergy = clergy,
                    Target = target.Value,
                    WindowEnd = last.Value,
                });
            }

            // A union between the parents attested in the content other than a marriage (12 §1.5.3 «засвидетельствованная связь»).
            private bool HasNonMarriageUnion(string father, string mother)
            {
                foreach (CharacterRecord c in _pack.Characters)
                {
                    if (!string.Equals(c.Id, father, StringComparison.Ordinal) && !string.Equals(c.Id, mother, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string other = string.Equals(c.Id, father, StringComparison.Ordinal) ? mother : father;
                    foreach (SpouseLink link in c.Spouses)
                    {
                        if (string.Equals(link.Id, other, StringComparison.Ordinal) && !string.Equals(link.Type, "marriage", StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }

            private static TitleTier Tier(TitleRank rank)
            {
                switch (rank)
                {
                    case TitleRank.County: return TitleTier.County;
                    case TitleRank.Duchy: return TitleTier.Duchy;
                    case TitleRank.Kingdom: return TitleTier.Kingdom;
                    case TitleRank.Empire: return TitleTier.Empire;
                    default: return TitleTier.None;
                }
            }

            private string? EraValue(IReadOnlyList<EraValue<string?>> values)
            {
                foreach (EraValue<string?> v in values)
                {
                    if (string.Equals(v.Era, _era, StringComparison.Ordinal))
                    {
                        return v.Value;
                    }
                }

                return null;
            }

            private void CreateTitles()
            {
                foreach (TitleRecord t in _pack.Titles)
                {
                    TitleTier tier = Tier(t.Rank);
                    if (tier == TitleTier.None)
                    {
                        throw Fail(t, "rank " + t.Rank + " is not supported by the simulation (baronies are abstract, 05 §10.1)");
                    }

                    string name = t.Id;
                    foreach (EraName n in t.NamesByEra)
                    {
                        if (string.Equals(n.Era, _era, StringComparison.Ordinal))
                        {
                            name = n.Ru;
                        }
                    }

                    TitleId id = _w.Titles.Create(new TitleRow
                    {
                        ContentKey = Key(t.Id),
                        Tier = tier,
                        Flags = t.GameConstruct ? TitleFlags.GameConstruct : TitleFlags.None,
                    });
                    _r.AddTitle(t.Id, name, id);
                }

                foreach (TitleRecord t in _pack.Titles)
                {
                    string? parent = EraValue(t.DejureParent);
                    if (parent != null)
                    {
                        TitleId p = _r.Title(parent);
                        if (p.IsNone)
                        {
                            throw Fail(t, "unknown de jure parent " + parent);
                        }

                        _w.Titles.Get(_r.Title(t.Id)).DejureParent = p;
                    }
                }
            }

            private void CreateCounties()
            {
                foreach (CountyRecord c in _pack.Counties)
                {
                    string? parent = EraValue(c.DejureParent);
                    TitleId parentTitle = parent == null ? TitleId.None : _r.Title(parent);
                    if (parent != null && parentTitle.IsNone)
                    {
                        throw Fail(c, "unknown de jure parent " + parent);
                    }

                    string name = c.Id;
                    foreach (PlaceName n in c.Names)
                    {
                        if (string.Equals(n.Lang, "ru", StringComparison.Ordinal))
                        {
                            name = n.Text;
                            break;
                        }
                    }

                    TitleId title = _w.Titles.Create(new TitleRow { ContentKey = Key(c.Id), Tier = TitleTier.County, DejureParent = parentTitle });
                    _r.AddTitle(c.Id, name, title);

                    if (c.Terrain == null)
                    {
                        throw Fail(c, "no terrain");
                    }

                    int terrain;
                    try
                    {
                        terrain = _balance.TerrainIndex(_start.BalanceTerrain(c.Terrain));
                    }
                    catch (KeyNotFoundException)
                    {
                        throw Fail(c, "terrain '" + c.Terrain + "' has no row in balance/terrain.csv and no alias in " + BalanceLoader.StartFile(_era));
                    }

                    int dev = _start.DevelopmentOverride(c.Id) ?? _start.DevelopmentFor(c.DensityClass ?? "medium");
                    dev = Math.Min(dev, Math.Min(100, _balance.Terrain(terrain).DevelopmentLimit));

                    _assignmentByCounty.TryGetValue(c.Id, out AssignmentRecord? a);
                    var row = new CountyRow
                    {
                        ContentKey = Key(c.Id),
                        Title = title,
                        Terrain = (byte)terrain,
                        Development = (byte)dev,
                        Control = (byte)_start.CountyControl,
                        Faith = IndexOf(ReferenceData.Faiths, a?.Faith),
                        Culture = IndexOf(ReferenceData.Cultures, a?.Culture),
                        Region = _start.RegionFor(c.Id),
                    };
                    CountyId county = _w.Counties.Create(row);
                    _r.AddCounty(c.Id, county);
                    _w.Titles.Get(title).Capital = county;

                    if (StartSites(c.Id, out List<HoldingSiteRecord> starts))
                    {
                        // 16 §1.3: the attested start holdings of the slice replace the assignment's holding list.
                        for (int i = 0; i < starts.Count && i < CountyRow.HoldingSlots; i++)
                        {
                            HoldingId h = _w.Holdings.Create(new HoldingRow { County = county, Kind = Kind(starts[i].Type), Level = 1 });
                            _w.Counties.Get(county).SetHolding(i, h);
                            _siteHoldings[starts[i].Id] = h;
                        }
                    }
                    else if (a != null)
                    {
                        if (a.Holdings.Count > CountyRow.HoldingSlots)
                        {
                            throw Fail(a, "more than " + CountyRow.HoldingSlots + " holdings");
                        }

                        for (int i = 0; i < a.Holdings.Count; i++)
                        {
                            HoldingId h = _w.Holdings.Create(new HoldingRow { County = county, Kind = Kind(a.Holdings[i]), Level = 1 });
                            _w.Counties.Get(county).SetHolding(i, h);
                        }
                    }
                }

                BuildSites();

                // Capitals of higher titles (needs the counties).
                foreach (TitleRecord t in _pack.Titles)
                {
                    if (t.Capital != null)
                    {
                        CountyId cap = _r.County(t.Capital);
                        if (cap.IsNone)
                        {
                            throw Fail(t, "unknown capital " + t.Capital);
                        }

                        _w.Titles.Get(_r.Title(t.Id)).Capital = cap;
                    }
                }
            }

            private bool StartSites(string county, out List<HoldingSiteRecord> starts)
            {
                starts = new List<HoldingSiteRecord>();
                foreach (HoldingSiteRecord site in _pack.HoldingSites)
                {
                    if (site.Start && string.Equals(site.County, county, StringComparison.Ordinal))
                    {
                        starts.Add(site);
                    }
                }

                return starts.Count > 0;
            }

            // The site catalogue (16 §1.3) in content order; start holdings get their site number and the listed burh hides
            // (the default of the «Гайды на вал» slider). County traits: coast from the county record, river from its rivers.
            private void BuildSites()
            {
                var catalog = new MK.Sim.Works.SiteCatalog();
                foreach (HoldingSiteRecord site in _pack.HoldingSites)
                {
                    CountyId county = _r.County(site.County);
                    if (county.IsNone)
                    {
                        throw Fail(site, "unknown county " + site.County);
                    }

                    MK.Sim.Works.SiteTags tags = 0;
                    foreach (string tag in site.Tags)
                    {
                        int bit = Array.IndexOf(SiteTagNames, tag);
                        if (bit >= 0)
                        {
                            tags |= (MK.Sim.Works.SiteTags)(1 << bit);
                        }
                    }

                    CountyRecord? cr = null;
                    foreach (CountyRecord c in _pack.Counties)
                    {
                        if (string.Equals(c.Id, site.County, StringComparison.Ordinal))
                        {
                            cr = c;
                            break;
                        }
                    }

                    var def = new MK.Sim.Works.SiteDef
                    {
                        Id = site.Id,
                        County = county,
                        Place = site.Place,
                        Kind = Kind(site.Type),
                        Start = site.Start,
                        NameRu = site.NameRu,
                        Tags = tags,
                        BurhHides = site.BurhHides ?? 0,
                        GreatWork = site.GreatWork,
                        IsCenter = cr?.Center?.Place != null && string.Equals(cr.Center.Place, site.Place, StringComparison.Ordinal),
                    };
                    ushort number = catalog.Add(def);
                    if (_siteHoldings.TryGetValue(site.Id, out HoldingId h))
                    {
                        ref HoldingRow row = ref _w.Holdings.Get(h);
                        row.Site = number;
                        int hides = def.BurhHides > 0 ? def.BurhHides : def.IsCenter ? _balance.Works.BurhCenterHides : 0;
                        row.BurhHides = (ushort)Math.Min(ushort.MaxValue, hides);
                    }
                }

                foreach (CountyRecord c in _pack.Counties)
                {
                    CountyId county = _r.County(c.Id);
                    if (county.IsNone)
                    {
                        continue;
                    }

                    bool coast = false;
                    foreach (EraValue<bool> v in c.Coast)
                    {
                        coast |= v.Value;
                    }

                    catalog.SetTraits(county, coast, c.Rivers.Count > 0);
                }

                _w.Sites = catalog;
                if (_pack.Directory.Length > 0 && _balance.War?.Line != null)
                {
                    // The battle fields (22 §3.3): the loader of the content does not read them, the rules of the ground do.
                    _w.Fields = MK.Sim.War.WorldFields.From(BalanceLoader.LoadFields(_pack.Directory, _balance.War.Line.Ground));
                }
            }

            private static readonly string[] SiteTagNames = { "roman_town", "wic", "royal_vill", "minster", "see", "capital", "burh_site", "river", "coast", "mint_site" };

            private static HoldingKind Kind(HoldingSiteType t)
            {
                switch (t)
                {
                    case HoldingSiteType.Castle: return HoldingKind.Castle;
                    case HoldingSiteType.Town: return HoldingKind.Town;
                    default: return HoldingKind.Temple;
                }
            }

            private static HoldingKind Kind(HoldingType t)
            {
                switch (t)
                {
                    case HoldingType.Castle: return HoldingKind.Castle;
                    case HoldingType.Town: return HoldingKind.Town;
                    default: return HoldingKind.Temple;
                }
            }

            private CharacterId Live(string? id)
            {
                if (id == null)
                {
                    return CharacterId.None;
                }

                CharacterId c = _r.Character(id);
                return !c.IsNone && _w.Characters.Get(c).IsAlive ? c : CharacterId.None;
            }

            private List<TitleId> Held(CharacterId c)
            {
                while (_heldBySlot.Count <= c.Index)
                {
                    _heldBySlot.Add(new List<TitleId>());
                }

                return _heldBySlot[c.Index];
            }

            private void Grant(IHistoricalRecord record, TitleId title, CharacterId holder)
            {
                ref TitleRow t = ref _w.Titles.Get(title);
                if (!t.Holder.IsNone && t.Holder != holder)
                {
                    throw Fail(record, "title " + _r.ContentId(title) + " is held by both " + _r.ContentId(t.Holder) + " and " + _r.ContentId(holder));
                }

                if (t.Holder.IsNone)
                {
                    t.Holder = holder;
                    Held(holder).Add(title);
                }
            }

            private void AssignHolders()
            {
                // Titles above county rank: the start state of the holder (12 §4.2.2 start_states.titles).
                foreach (CharacterRecord c in _pack.Characters)
                {
                    CharacterId id = _r.Character(c.Id);
                    CharacterStartState? s = StateOf(c);
                    if (id.IsNone || s == null || !s.Alive)
                    {
                        continue;
                    }

                    foreach (TitleHolding th in s.Titles)
                    {
                        TitleId t = _r.Title(th.Title);
                        if (t.IsNone)
                        {
                            throw Fail(c, "unknown title " + th.Title);
                        }

                        Grant(c, t, id);
                    }
                }

                // County titles: assignments (12 §4.2.6). held_by_liege → the liege holds the county in its domain.
                foreach (CountyRecord county in _pack.Counties)
                {
                    if (!_assignmentByCounty.TryGetValue(county.Id, out AssignmentRecord? a) || a.Unorganized)
                    {
                        continue;
                    }

                    string? holderId = a.HeldByLiege ? a.Liege : a.Holder;
                    CharacterId holder = Live(holderId);
                    if (holder.IsNone)
                    {
                        throw Fail(a, "holder " + (holderId ?? "(none)") + " is not a living character on " + _date);
                    }

                    Grant(a, _r.Title(county.Id), holder);
                    if (a.HeldByLiege)
                    {
                        _unattested.Add(_r.County(county.Id));
                    }
                }
            }

            private void LinkCharacters()
            {
                foreach (CharacterRecord c in _pack.Characters)
                {
                    CharacterId id = _r.Character(c.Id);
                    if (id.IsNone)
                    {
                        continue;
                    }

                    CharacterStartState s = StateOf(c)!;
                    ref CharacterRow row = ref _w.Characters.Get(id);
                    row.Father = c.Father == null ? CharacterId.None : _r.Character(c.Father);
                    row.Mother = c.Mother == null ? CharacterId.None : _r.Character(c.Mother);
                    row.RealFather = row.Father;
                    if (!row.IsAlive)
                    {
                        continue;
                    }

                    row.PrimarySpouse = CurrentSpouse(c);
                    row.Court = Live(s.Court);
                    row.Location = s.Location == null ? CountyId.None : _r.County(s.Location);

                    CharacterId liege = Live(s.Liege);
                    List<TitleId> held = Held(id);
                    if (liege.IsNone && s.Liege == null)
                    {
                        // A county holder without a liege in its start state follows the assignment (12 §4.2.6).
                        foreach (TitleId t in held)
                        {
                            if (_w.Titles.Get(t).Tier == TitleTier.County
                                && _assignmentByCounty.TryGetValue(_r.ContentId(t), out AssignmentRecord? a)
                                && !a.HeldByLiege)
                            {
                                liege = Live(a.Liege);
                                if (!liege.IsNone)
                                {
                                    break;
                                }
                            }
                        }
                    }

                    row.Liege = liege == id ? CharacterId.None : liege;

                    TitleId primary = TitleId.None;
                    TitleTier best = TitleTier.None;
                    foreach (TitleId t in held)
                    {
                        TitleTier tier = _w.Titles.Get(t).Tier;
                        if (tier > best)
                        {
                            best = tier;
                            primary = t;
                        }
                    }

                    row.PrimaryTitle = primary;
                    if (!primary.IsNone)
                    {
                        row.Flags |= CharacterFlags.Ruler;
                    }
                }
            }

            // First listed spouse who is alive on day 0 in a marriage that has begun and not ended by then. Only links of
            // type "marriage" become the primary spouse: the world keeps one mutual marriage per character (INV-SPOUSE),
            // so unions more_danico and concubinage (exempt from VAL-C10, e.g. Harold II and Edith Swan-neck in bi-1066)
            // stay in the content and the codex but are not modelled in the simulation yet [ИГРА, временно].
            private CharacterId CurrentSpouse(CharacterRecord c)
            {
                foreach (SpouseLink link in c.Spouses)
                {
                    if (!string.Equals(link.Type, "marriage", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    CharacterId s = Live(link.Id);
                    if (s.IsNone)
                    {
                        continue;
                    }

                    GameDate? from = link.From?.DefaultGameDate;
                    GameDate? to = link.To?.DefaultGameDate;
                    if ((from == null || from.Value <= _date) && (to == null || to.Value > _date))
                    {
                        return s;
                    }
                }

                return CharacterId.None;
            }

            private void FinishDynasties()
            {
                var bestTier = new Dictionary<int, TitleTier>();
                foreach (DynastyRecord d in _pack.Dynasties)
                {
                    ref DynastyRow row = ref _w.Dynasties.Get(_r.Dynasty(d.Id));
                    row.Founder = d.Founder == null ? CharacterId.None : _r.Character(d.Founder);
                }

                foreach (HouseRecord h in _pack.Houses)
                {
                    ref HouseRow row = ref _w.Houses.Get(_r.House(h.Id));
                    row.Founder = h.Founder == null ? CharacterId.None : _r.Character(h.Founder);
                }

                // Members alive and the head: the living member with the highest title, first in content order.
                foreach (CharacterRecord c in _pack.Characters)
                {
                    CharacterId id = _r.Character(c.Id);
                    if (id.IsNone || !_w.Characters.Get(id).IsAlive)
                    {
                        continue;
                    }

                    HouseId house = _w.Characters.Get(id).House;
                    if (house.IsNone)
                    {
                        continue;
                    }

                    DynastyId dyn = _w.Houses.Get(house).Dynasty;
                    ref DynastyRow d = ref _w.Dynasties.Get(dyn);
                    d.MemberCountAlive++;
                    TitleId primary = _w.Characters.Get(id).PrimaryTitle;
                    TitleTier tier = primary.IsNone ? TitleTier.None : _w.Titles.Get(primary).Tier;
                    if (d.Head.IsNone || tier > bestTier[dyn.Index])
                    {
                        d.Head = id;
                        bestTier[dyn.Index] = tier;
                    }

                    ref HouseRow h = ref _w.Houses.Get(house);
                    if (h.Head.IsNone)
                    {
                        h.Head = id;
                    }
                }
            }

            private void SetUpRealms()
            {
                EconomySystem.EnsureRulers(_w);
                foreach (CharacterId id in _w.Rulers)
                {
                    ref RulerRow r = ref _w.Rulers.Get(id);
                    ref CharacterRow c = ref _w.Characters.Get(id);
                    string faith = c.Faith == 0 ? string.Empty : ReferenceData.Faiths[c.Faith - 1];
                    string culture = c.Culture == 0 || c.Culture > ReferenceData.Cultures.Count ? string.Empty : ReferenceData.Cultures[c.Culture - 1];
                    try
                    {
                        r.Government = (byte)_balance.GovernmentIndex(_start.GovernmentFor(faith, culture));
                    }
                    catch (KeyNotFoundException ex)
                    {
                        throw new WorldLoadException(BalanceLoader.StartFile(_era) + ": " + ex.Message, _r.Report);
                    }
                }

                // The terms of a vassal with his liege (20 §9.5, assignments.yaml «autonomy»).
                foreach (AssignmentRecord a in _pack.Assignments)
                {
                    if (a.Autonomy == null || a.Autonomy == VassalAutonomyKind.Ordinary || !string.Equals(a.Era, _era, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (a.Autonomy == VassalAutonomyKind.Wide)
                    {
                        throw Fail(a, "autonomy 'wide' is reserved: the simulation has no rules for it yet (20 §9.5)");
                    }

                    CharacterId vassal = Live(a.Holder);
                    if (vassal.IsNone || !_w.Rulers.Contains(vassal) || _w.Characters.Get(vassal).Liege != Live(a.Liege))
                    {
                        throw Fail(a, "autonomy: the holder is not a direct vassal of " + a.Liege + " on " + _date);
                    }

                    TitleId terms = _r.Title(a.County);
                    _w.SetAutonomy(vassal, VassalAutonomy.Free, terms);
                }

                // Counties without an attested holder that would overload the liege's domain become abstract holdings
                // (ADR-S3-01); then the starting retinue and treasury (11 §6.6.1, §10.3, §10.4). See Economy/RealmSetup.
                foreach (CountyId c in RealmSetup.AssignAbstractTenure(_w, _balance, _unattested))
                {
                    _r.AddAbstractCounty(c);
                }

                RealmSetup.SetUpTreasuries(_w, _balance, _start, _date);
                RealmSetup.SetUpGreatWorks(_w, _balance, _r.County);
            }

            // Marriage alliances of day 0 (05 §15.3, 20 §5.4): the couples of the content bind their kin before the first monthly
            // step, with the day of the wedding from the spouse link (Æthelswith and Burgred of Mercia: 853).
            private void SetUpAlliances()
            {
                if (_balance.War == null)
                {
                    return;
                }

                var wedding = new Dictionary<CharacterId, GameDate>();
                foreach (CharacterRecord c in _pack.Characters)
                {
                    CharacterId id = _r.Character(c.Id);
                    if (id.IsNone || !_w.Characters.Get(id).IsAlive || _w.Characters.Get(id).PrimarySpouse.IsNone)
                    {
                        continue;
                    }

                    foreach (SpouseLink link in c.Spouses)
                    {
                        GameDate? from = link.From?.DefaultGameDate;
                        if (from != null && Live(link.Id) == _w.Characters.Get(id).PrimarySpouse && from.Value <= _date)
                        {
                            wedding[id] = from.Value;
                            break;
                        }
                    }
                }

                MK.Sim.War.WarExt.Of(_w, _balance, _balance.War).SeedAlliances(
                    _w,
                    (a, b) => wedding.TryGetValue(a, out GameDate d) || wedding.TryGetValue(b, out d) ? d : (GameDate?)null);
            }

            private static ushort IndexOf(IReadOnlyList<string> list, string? id)
            {
                if (id == null)
                {
                    return 0;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i], id, StringComparison.Ordinal))
                    {
                        return (ushort)(i + 1);
                    }
                }

                return 0;
            }
        }
    }
}
