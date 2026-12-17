using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;
using MK.Core;

namespace MK.Content.Tests.Validation;

/// <summary>
/// An in-memory pack that passes every HistoryValidator rule without a single diagnostic.
/// Tests mutate one record with <c>with</c> expressions and expect exactly the rule under test to fire.
/// Layout: kingdom kgd.k (de jure duchy dch.d with counties cty.one, cty.two); king ch.king (S0) holds
/// kgd.k and cty.one; his vassal ch.count holds cty.two; parents ch.father (dead) and ch.mother (alive).
/// </summary>
internal sealed class ValidationFixture
{
    public List<SourceRecord> Sources { get; } = new()
    {
        new SourceRecord { Id = "src.a", Classes = new[] { SourceClass.P1 }, TitleRu = "Хроника A", BiasRu = "Придворная хроника", Origin = new SourceLocation("sources.yaml", 1) },
        new SourceRecord { Id = "src.b", Classes = new[] { SourceClass.S }, TitleRu = "Исследование B", BiasRu = "Современная монография", Origin = new SourceLocation("sources.yaml", 8) },
    };

    public PackManifest Manifest { get; set; } = new() { Id = "test", NameRu = "Тест", Region = "bi", Era = "867", StartDate = GameDate.FromYmd(867, 1, 1) };

    public List<CharacterRecord> Characters { get; } = new();

    public List<DynastyRecord> Dynasties { get; } = new();

    public List<HouseRecord> Houses { get; } = new();

    public List<TitleRecord> Titles { get; } = new();

    public List<CountyRecord> Counties { get; } = new();

    public List<PlaceRecord> Places { get; } = new();

    public List<AdjacencyRecord> Adjacency { get; } = new();

    public List<AssignmentRecord> Assignments { get; } = new();

    public List<BirthArrivalRecord> BirthsArrivals { get; } = new();

    public List<NameRecord> NamePools { get; } = new();

    public IdSnapshot? IdSnapshot { get; set; }

    public List<IdMigration> IdMigrations { get; } = new();

    public static ReviewInfo Draft => new() { State = ReviewState.AiDraft, AuthoredBy = "agent:test" };

    public static HistDate D(string edtf) => HistDate.FromEdtf(EdtfParser.Parse(edtf));

    public static EdtfDate E(string edtf) => EdtfParser.Parse(edtf);

    public static Claim Cl(string field, string? value = null, Reliability rel = Reliability.A, string src = "src.a", string locus = "s.a. 867")
        => new() { Field = field, Value = value, Reliability = rel, Sources = new[] { new SourceRef { Src = src, Locus = locus } } };

    public static CharacterStartState Alive(string? location = null, string? liege = null, string? court = null, params string[] titles)
        => new() { Era = "867", Alive = true, Location = location, Liege = liege, Court = court, Titles = titles.Select(t => new TitleHolding { Title = t }).ToArray() };

    public static CharacterStartState Dead => new() { Era = "867", Alive = false };

    public static ValidationFixture Valid()
    {
        var f = new ValidationFixture();
        int line = 1;
        SourceLocation At(string file) => new(file, line++);

        f.Dynasties.Add(new DynastyRecord { Id = "dyn.d", NameRu = "Род D", NameType = DynastyNameType.Conventional, Founder = "ch.father", Claims = new[] { Cl("existence") }, Review = Draft, Origin = At("dynasties.yaml") });
        f.Dynasties.Add(new DynastyRecord { Id = "dyn.e", NameRu = "Род E", NameType = DynastyNameType.Conventional, Claims = new[] { Cl("existence") }, Review = Draft, Origin = At("dynasties.yaml") });
        f.Houses.Add(new HouseRecord { Id = "house.h", Dynasty = "dyn.d", NameRu = "Дом H", Claims = new[] { Cl("existence") }, Review = Draft, Origin = At("houses.yaml") });

        f.Characters.Add(new CharacterRecord
        {
            Id = "ch.father",
            Names = new CharacterNames { Period = new LocalizedText("ang", "Fæder"), Ru = "Отец" },
            Sex = Sex.Male,
            Birth = D("0820"),
            Death = D("0858"),
            Spouses = new[] { new SpouseLink { Id = "ch.mother", From = E("0843"), Reliability = Reliability.A } },
            House = "house.h",
            Dynasty = "dyn.d",
            Culture = "anglo_saxon",
            Faith = "chr_united",
            StartStates = new[] { Dead },
            Significance = new Significance { Tier = SignificanceTier.S2 },
            Reliability = Reliability.A,
            Category = CharacterCategory.Historical,
            Claims = new[] { Cl("names"), Cl("death", "0858") },
            Review = Draft,
            Origin = At("characters.yaml"),
        });
        f.Characters.Add(new CharacterRecord
        {
            Id = "ch.mother",
            Names = new CharacterNames { Period = new LocalizedText("ang", "Mōdor"), Ru = "Мать" },
            Sex = Sex.Female,
            Birth = D("0825"),
            Death = D("0880"),
            Spouses = new[] { new SpouseLink { Id = "ch.father", From = E("0843"), Reliability = Reliability.A } },
            Culture = "anglo_saxon",
            Faith = "chr_united",
            StartStates = new[] { Alive(location: "cty.one", court: "ch.king") },
            Significance = new Significance { Tier = SignificanceTier.S2 },
            Reliability = Reliability.A,
            Category = CharacterCategory.Historical,
            Claims = new[] { Cl("names") },
            Review = Draft,
            Origin = At("characters.yaml"),
        });
        f.Characters.Add(new CharacterRecord
        {
            Id = "ch.king",
            Names = new CharacterNames { Period = new LocalizedText("ang", "Cyning"), Ru = "Король" },
            Sex = Sex.Male,
            Birth = D("0845"),
            Death = D("0890"),
            Father = "ch.father",
            Mother = "ch.mother",
            House = "house.h",
            Dynasty = "dyn.d",
            Culture = "anglo_saxon",
            Faith = "chr_united",
            StartStates = new[] { Alive("cty.one", null, null, "kgd.k") },
            Significance = new Significance { Tier = SignificanceTier.S0 },
            Reliability = Reliability.A,
            Category = CharacterCategory.Historical,
            Claims = new[] { Cl("names"), Cl("birth", "0845"), Cl("death", "0890"), Cl("father", "ch.father"), Cl("mother", "ch.mother"), Cl("start_states") },
            Review = Draft,
            Origin = At("characters.yaml"),
        });
        f.Characters.Add(new CharacterRecord
        {
            Id = "ch.count",
            Names = new CharacterNames { Period = new LocalizedText("ang", "Ealdormann"), Ru = "Элдормен" },
            Sex = Sex.Male,
            Birth = D("0840"),
            Culture = "anglo_saxon",
            Faith = "chr_united",
            StartStates = new[] { Alive("cty.two", "ch.king") },
            Significance = new Significance { Tier = SignificanceTier.S2 },
            Reliability = Reliability.B,
            Category = CharacterCategory.Historical,
            Claims = new[] { Cl("names"), Cl("start_states", rel: Reliability.B) },
            Review = Draft,
            Origin = At("characters.yaml"),
        });

        f.Titles.Add(new TitleRecord
        {
            Id = "kgd.k",
            Rank = TitleRank.Kingdom,
            NamesByEra = new[] { new EraName { Era = "867", Ru = "Королевство", Period = new LocalizedText("ang", "Rice") } },
            Exists = new[] { new EraValue<bool>("867", true) },
            DejureParent = new[] { new EraValue<string?>("867", null) },
            Capital = "cty.one",
            HolderHistory = new[]
            {
                new TitleTenure { Holder = "ch.father", From = E("0840"), To = E("0858"), Reliability = Reliability.A },
                new TitleTenure { Holder = "ch.king", From = E("0858"), Reliability = Reliability.A },
            },
            Claims = new[] { Cl("holder_history") },
            Review = Draft,
            Origin = At("titles.yaml"),
        });
        f.Titles.Add(new TitleRecord
        {
            Id = "dch.d",
            Rank = TitleRank.Duchy,
            NamesByEra = new[] { new EraName { Era = "867", Ru = "Герцогство", Period = new LocalizedText("ang", "Scir") } },
            Exists = new[] { new EraValue<bool>("867", false) },
            DejureParent = new[] { new EraValue<string?>("867", "kgd.k") },
            Capital = "cty.one",
            Claims = new[] { Cl("existence") },
            Review = Draft,
            Origin = At("titles.yaml"),
        });

        foreach (string n in new[] { "one", "two" })
        {
            string other = n == "one" ? "two" : "one";
            f.Adjacency.Add(new AdjacencyRecord
            {
                Id = "adj.cty." + n,
                County = "cty." + n,
                Land = new[] { new LandLink { To = "cty." + other, Cost = LandCostClass.Open } },
                Claims = new[] { Cl("land", rel: Reliability.B) },
                Review = Draft,
                Origin = At("adjacency.yaml"),
            });
            f.Counties.Add(new CountyRecord
            {
                Id = "cty." + n,
                Names = new[] { new PlaceName { Lang = "ang", Text = "Tun-" + n, Src = "src.a", Reliability = Reliability.A }, new PlaceName { Lang = "ru", Text = "Тун", Modern = true } },
                RuPeriod = new[] { new LocalizedText("ang", "Тун") },
                Center = new CountyCenter { Place = "plc." + n },
                Terrain = "plains",
                DensityClass = "high",
                DejureParent = new[] { new EraValue<string?>("867", "dch.d") },
                Claims = new[] { Cl("names"), Cl("center") },
                Review = Draft,
                Origin = At("counties.yaml"),
            });
            f.Places.Add(new PlaceRecord
            {
                Id = "plc." + n,
                Type = PlaceType.Settlement,
                Names = new[] { new PlaceName { Lang = "ang", Text = "Tun-" + n, Reliability = Reliability.A } },
                County = "cty." + n,
                Claims = new[] { Cl("existence") },
                Review = Draft,
                Origin = At("places.yaml"),
            });
        }

        f.Assignments.Add(Assignment("cty.one", "ch.king", null, At("assignments.yaml")));
        f.Assignments.Add(Assignment("cty.two", "ch.count", "ch.king", At("assignments.yaml")));
        return f;
    }

    public static AssignmentRecord Assignment(string county, string? holder, string? liege, SourceLocation origin) => new()
    {
        Id = "asg.867." + county,
        Era = "867",
        County = county,
        Holder = holder,
        Liege = liege,
        DejureDuchy = "dch.d",
        Culture = "anglo_saxon",
        Faith = "chr_united",
        Holdings = new[] { HoldingType.Castle, HoldingType.Town, HoldingType.Temple },
        Claims = new[] { Cl("holder", holder) },
        Review = Draft,
        Origin = origin,
    };

    // ------------------------------------------------------------------ mutation helpers

    public ValidationFixture Char(string id, Func<CharacterRecord, CharacterRecord> change) => Replace(Characters, id, change);

    public ValidationFixture Title(string id, Func<TitleRecord, TitleRecord> change) => Replace(Titles, id, change);

    public ValidationFixture County(string id, Func<CountyRecord, CountyRecord> change) => Replace(Counties, id, change);

    public ValidationFixture Place(string id, Func<PlaceRecord, PlaceRecord> change) => Replace(Places, id, change);

    public ValidationFixture Assign(string county, Func<AssignmentRecord, AssignmentRecord> change) => Replace(Assignments, "asg.867." + county, change);

    public ContentPack Build() => new()
    {
        Manifest = Manifest,
        Characters = Characters.ToArray(),
        Dynasties = Dynasties.ToArray(),
        Houses = Houses.ToArray(),
        Titles = Titles.ToArray(),
        Counties = Counties.ToArray(),
        Places = Places.ToArray(),
        Adjacency = Adjacency.ToArray(),
        Assignments = Assignments.ToArray(),
        BirthsArrivals = BirthsArrivals.ToArray(),
        NamePools = NamePools.ToArray(),
        IdSnapshot = IdSnapshot,
        IdMigrations = IdMigrations.ToArray(),
    };

    public ValidationReport Run(HistoryValidatorOptions? options = null) => HistoryValidator.Validate(Build(), new SourceRegistry(Sources.ToArray()), options);

    private ValidationFixture Replace<T>(List<T> list, string id, Func<T, T> change)
        where T : IHistoricalRecord
    {
        int i = list.FindIndex(r => r.Id == id);
        if (i < 0)
        {
            throw new ArgumentException("no record " + id);
        }

        list[i] = change(list[i]);
        return this;
    }
}
