using System.Text.RegularExpressions;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>
/// 22 §10: <c>battle.yaml</c>, <c>ground.yaml</c>, <c>statuses.yaml</c>, the table fields of <c>units.yaml</c> and
/// <c>content/bi-867/fields.yaml</c> load through the common balance loader; a mistake in the data is a clear error.
/// </summary>
public class LineDataTests
{
    private static string Battle => File.ReadAllText(Path.Combine(TestPaths.BalanceDir, BalanceLoader.BattleFile));

    private static string Ground => File.ReadAllText(Path.Combine(TestPaths.BalanceDir, BalanceLoader.GroundFile));

    private static string Statuses => File.ReadAllText(Path.Combine(TestPaths.BalanceDir, BalanceLoader.StatusesFile));

    private static string Units => File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "units.yaml"));

    private static string Replace(string text, string old, string with)
    {
        Assert.Contains(old, text);
        int at = text.IndexOf(old, StringComparison.Ordinal);
        return text.Substring(0, at) + with + text.Substring(at + old.Length);
    }

    private static string Fails(string battle, string ground, string statuses)
        => Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseLine(battle, ground, statuses)).Message;

    [Fact]
    public void RealFiles_Load_WithTheCommonBalance()
    {
        LineRules rules = LineKit.Rules;
        Assert.NotNull(rules);
        Assert.Equal(1, rules.Version);
        Assert.Equal(1, rules.Release);
        Assert.Equal(3, rules.Columns);
        Assert.Equal(new[] { "Левое крыло", "Середина", "Правое крыло" }, rules.ColumnNamesRu);
        Assert.Equal(new[] { "Сшибка", "Сеча", "Перелом" }, rules.RoundNamesRu);
        Assert.Equal((11, 2, 20), (rules.NeedBase, rules.NeedMin, rules.NeedMax));
        Assert.Equal(new[] { 1189, 1682, 2378, 3364, 4757 }, rules.NumbersThresholds);
        Assert.Equal(-2, rules.Shaken);
        Assert.Equal(new[] { 1, 2, 3 }, rules.FreshByRound);
        Assert.Equal((2, -1, 1), (rules.PressValue, rules.PressOthers, rules.BraceSoften));
        Assert.Equal((2, 33), (rules.ReserveMaxCards, rules.ReserveMaxPowerPct));
        Assert.Equal((8, 2, 2), (rules.MoraleBase, rules.MoralePlusCap, rules.MoraleMinusCap));
        Assert.Equal(new[] { "spears", "household", "shooters", "riders", "engines" }, rules.Suits.ConvertAll(s => s.Id));
        Assert.Equal(6, rules.TableTraits.Count);
        Assert.Equal(8, rules.Cards.Count);
        Assert.All(rules.Cards, c => Assert.Equal(1, c.Release));
        Assert.Equal(6, rules.Statuses.Count);
        Assert.Equal("Дрогнула", rules.Status("shaken")!.NameRu);
        Assert.Equal(10, rules.Parts.Length);
        Assert.All(rules.Parts, p => Assert.False(string.IsNullOrEmpty(p.NameRu)));
        Assert.Equal("Упереться", rules.OrderText("brace")!.NameRu);
        Assert.Equal(3, rules.StormWalls.Count);

        // The ground: seven tiles and nine works of 22 §3, with the rules of the same_as works resolved.
        LineGround ground = rules.Ground;
        Assert.Equal(new[] { "field", "hill", "steep", "wood", "marsh", "ford", "shore" }, ground.Tiles.ConvertAll(t => t.Id));
        Assert.Equal(new[] { "ditch", "stakes", "abatis", "rampart", "burh", "old_wall", "patched_wall", "camp", "bridge" }, ground.Works.ConvertAll(w => w.Id));
        Assert.Equal((2, 2), (ground.WorksPerField, ground.PlaceCap));
        LineWorkDef burh = ground.Works[ground.WorkIndex("burh")];
        Assert.Equal(1, LineField.Rule(ground, burh).TightCap);
        Assert.Equal(2, burh.TileCount);
        Assert.True(burh.Wall);
        Assert.True(ground.Works[ground.WorkIndex("old_wall")].Wall);
        Assert.False(ground.Works[ground.WorkIndex("ditch")].Wall);
        Assert.Equal(rules.CardIndex("slope"), rules.CardIndex(ground.Tiles[ground.TileIndex("hill")].OpensCard));

        // units.yaml: every kind has its род and table traits; the three new kinds of 22 §2.2 are there.
        UnitCatalog catalog = LineKit.War.Catalog;
        Assert.Equal(20, catalog.Kinds.Count);
        Assert.All(catalog.Kinds, k => Assert.True(k.LineSuit >= 0 && k.Art.Length > 0, k.Id));
        UnitKindDef scouts = catalog.Kinds[catalog.IndexOf("u.scouts")];
        Assert.Equal("riders", rules.Suits[scouts.LineSuit].Id);
        Assert.Equal(LineTrait.MountedScouts, scouts.LineTraits);
        Assert.Equal((16, 16, 1, 100), (scouts.Attack, scouts.Defense, scouts.MaxPerArmy, scouts.MaxMen));
        Assert.Equal(("stables", 1, 60, 100), (scouts.FromBuildingLine, scouts.FromBuildingLevel, scouts.FromBuildingMen, scouts.FromBuildingMenLevel2));
        UnitKindDef daneRiders = catalog.Kinds[catalog.IndexOf("u.dane_riders")];
        Assert.Equal("riders", rules.Suits[daneRiders.LineSuit].Id);
        Assert.Equal((1, 120, 868), (daneRiders.MaxPerArmy, daneRiders.MaxMen, daneRiders.From));
        UnitKindDef guard = catalog.Kinds[catalog.IndexOf("u.guard")];
        Assert.Equal("spears", rules.Suits[guard.LineSuit].Id);
        Assert.Equal(LineTrait.OnWalls, guard.LineTraits);
        Assert.Equal((12, 22), (guard.Attack, guard.Defense));
        Assert.Equal(LineTrait.ShieldWall | LineTrait.Armor | LineTrait.Steady, catalog.Kinds[catalog.IndexOf("u.hired")].LineTraits);
        Assert.Equal("household", rules.Suits[catalog.Kinds[catalog.IndexOf("u.retinue")].LineSuit].Id);
        Assert.Equal("shooters", rules.Suits[catalog.Kinds[catalog.IndexOf("u.bow")].LineSuit].Id);
        Assert.Equal(LineTrait.Volley, catalog.Kinds[catalog.IndexOf("u.n_bow")].LineTraits);
        Assert.Equal("engines", rules.Suits[catalog.Kinds[catalog.IndexOf("u.engines")].LineSuit].Id);

        // The same texts parse on their own, too.
        LineRules parsed = BalanceLoader.ParseLine(Battle, Ground, Statuses);
        Assert.Equal(rules.Cards.Count, parsed.Cards.Count);
    }

    [Fact]
    public void BrokenData_IsAClearErrorAtLoad()
    {
        string battle = Battle;
        string ground = Ground;
        string statuses = Statuses;

        // A behaviour outside the eight templates cannot be in the data (22 §4.8).
        string m = Fails(Replace(battle, "template: guard", "template: magic"), ground, statuses);
        Assert.Contains("battle.yaml:", m);
        Assert.Contains("template", m);
        Assert.Contains("magic", m);

        m = Fails(Replace(battle, "where: \"trait:shield_wall\"", "where: \"trait:iron_will\""), ground, statuses);
        Assert.Contains("iron_will", m);
        m = Fails(Replace(battle, "where: \"tile:hill|steep\"", "where: \"tile:hill|moon\""), ground, statuses);
        Assert.Contains("moon", m);
        m = Fails(Replace(battle, "rounds: [clash, melee]", "rounds: [clash, dusk]"), ground, statuses);
        Assert.Contains("dusk", m);
        m = Fails(Replace(battle, "flags: [fate_on_1]", "flags: [fate_on_7]"), ground, statuses);
        Assert.Contains("fate_on_7", m);
        m = Fails(Replace(battle, "source: src.asser", "source: Asser"), ground, statuses);
        Assert.Contains("source", m);

        // Numbers: a missing key, an unknown key, a value out of range, thresholds out of order.
        m = Fails(Replace(battle, "retreat: {from_round: 2}", "retreat: {from_round: 9}"), ground, statuses);
        Assert.Contains("from_round", m);
        m = Fails(Replace(battle, "nat20_extra: 1", "nat20_bonus: 1"), ground, statuses);
        Assert.Contains("nat20", m);
        m = Fails(Replace(battle, "thresholds: [1189, 1682, 2378, 3364, 4757]", "thresholds: [1189, 1682, 1500, 3364, 4757]"), ground, statuses);
        Assert.Contains("thresholds", m);
        m = Fails(Replace(battle, "thresholds: [1189, 1682, 2378, 3364, 4757]", "thresholds: [1189, 1682]"), ground, statuses);
        Assert.Contains("thresholds", m);
        m = Fails(Replace(battle, "need: {base: 11, min: 2, max: 20}", "need: {base: 11, min: 2, max: 40}"), ground, statuses);
        Assert.Contains("need", m);
        m = Fails(Replace(battle, "reserve: {max_cards: 2, max_power_pct: 33}", "reserve: {max_cards: 2, max_power_pct: 33, spare: 1}"), ground, statuses);
        Assert.Contains("spare", m);
        m = Fails(Replace(battle, "- {upto: 10, id: crushed,", "- {upto: 4, id: crushed,"), ground, statuses);
        Assert.Contains("rungs", m);

        // The files are checked against each other.
        m = Fails(battle, ground, Replace(statuses, "value: -2", "value: -3"));
        Assert.Contains("statuses.yaml:", m);
        Assert.Contains("Дрогнула", m);
        m = Fails(battle, Replace(ground, "opens_card: slope}", "opens_card: avalanche}"), statuses);
        Assert.Contains("ground.yaml:", m);
        Assert.Contains("avalanche", m);
        m = Fails(battle, Replace(ground, "same_as: rampart, from_camp_days", "same_as: palisade, from_camp_days"), statuses);
        Assert.Contains("palisade", m);
        m = Fails(battle, Replace(ground, "hills: [hill, field, field]", "hills: [hill, field, meadow]"), statuses);
        Assert.Contains("meadow", m);
        m = Fails(battle, Replace(ground, "no_arrow_for: [riders], no_arrow_side: attacker", "no_arrow_for: [camels], no_arrow_side: attacker"), statuses);
        Assert.Contains("camels", m);
        m = Fails(Replace(battle, "on_walls: {value: 1, works: [rampart, old_wall]}", "on_walls: {value: 1, works: [rampart, glacis]}"), ground, statuses);
        Assert.Contains("glacis", m);
        m = Fails(battle, ground, Replace(statuses, "- {id: tight,", "- {id: cramped,"));
        Assert.Contains("cramped", m);
    }

    [Fact]
    public void Units_MustAgreeWithTheRuleOfSuits()
    {
        // 22 §2.1: the suit is written in units.yaml for the reader; the loader checks it against the rule and fails on a mismatch.
        LineRules rules = BalanceLoader.ParseLine(Battle, Ground, Statuses);
        string units = Units;
        rules.Bind(BalanceLoader.ParseUnits(units, "units.yaml"), "units.yaml");

        string Bad(string text) => Assert.Throws<BalanceLoadException>(() => rules.Bind(BalanceLoader.ParseUnits(text, "units.yaml"), "units.yaml")).Message;
        string fyrd = units.Substring(units.IndexOf("  - id: u.fyrd", StringComparison.Ordinal));
        string head = units.Substring(0, units.Length - fyrd.Length);

        string m = Bad(head + Replace(fyrd, "suit: spears", "suit: riders"));
        Assert.Contains("units.yaml", m);
        Assert.Contains("u.fyrd", m);
        Assert.Contains("riders", m);
        Assert.Contains("spears", m);

        m = Bad(head + Replace(fyrd, "suit: spears", "suit: pikes"));
        Assert.Contains("pikes", m);
        m = Bad(head + Replace(fyrd, "table_traits: [shield_wall]", "table_traits: [shield_wall, wings]"));
        Assert.Contains("wings", m);
        m = Bad(head + Replace(fyrd, "table_traits: [shield_wall]", "table_traits: [shield_wall, shield_wall]"));
        Assert.Contains("twice", m);

        // «Верхом» is what makes a card of spearmen a card of Конные: without the trait the suit contradicts the class.
        string scouts = units.Substring(units.IndexOf("  - id: u.scouts", StringComparison.Ordinal));
        m = Bad(units.Substring(0, units.Length - scouts.Length) + Replace(scouts, "table_traits: [mounted_scouts]", "table_traits: []"));
        Assert.Contains("u.scouts", m);

        // A kind without a suit cannot stand on the table.
        m = Bad(head + Replace(fyrd, "    suit: spears\n", string.Empty));
        Assert.Contains("suit is missing", m);
    }

    [Fact]
    public void Fields_OfThePack_Load_AndNameRealSources()
    {
        LineGround ground = LineKit.Rules.Ground;
        string pack = Path.Combine(TestPaths.ContentDir, "bi-867");
        LineFields fields = BalanceLoader.LoadFields(pack, ground);

        // 22 §3.3: Винчестер — Болото, Поле, Холм.
        LineFieldRecord winchester = fields.OfCounty("cty.winchester")!;
        Assert.NotNull(winchester);
        Assert.Equal(new[] { "marsh", "field", "hill" }, Array.ConvertAll(winchester.Tiles, t => ground.Tiles[t].Id));
        Assert.Null(fields.OfCounty("cty.nowhere"));
        LineFieldRecord ashdown = fields.OfBattle("gb.ashdown_871")!;
        Assert.Equal(new[] { "hill", "hill", "field" }, Array.ConvertAll(ashdown.Tiles, t => ground.Tiles[t].Id));

        // Every record is a draft with a source key that exists; the county is a county of the pack.
        var sources = new HashSet<string>();
        foreach (Match match in Regex.Matches(File.ReadAllText(Path.Combine(TestPaths.ContentDir, "sources.yaml")), @"(?m)^- id: (src\.[\w.]+)\s*$"))
        {
            sources.Add(match.Groups[1].Value);
        }

        Assert.True(sources.Count > 10);
        string counties = File.ReadAllText(Path.Combine(pack, "counties.yaml"));
        foreach (LineFieldRecord f in fields.Counties)
        {
            Assert.Contains(f.Source, sources);
            Assert.Equal("ai_draft", f.ReviewState);
            Assert.Matches(@"(?m)^- id: " + Regex.Escape(f.Id) + @"\s*$", counties);
        }

        foreach (LineFieldRecord f in fields.Battles)
        {
            Assert.Contains(f.Source, sources);
            Assert.Equal("ai_draft", f.ReviewState);
        }

        // The Приёмы name real sources too (or say plainly that they are the game's).
        foreach (LineCardDef card in LineKit.Rules.Cards)
        {
            Assert.True(card.Source == "[ИГРА]" || sources.Contains(card.Source), card.Id + ": " + card.Source);
        }

        // A pack without the file has no hand-written fields; a bad record is an error with the file and the key.
        Assert.Empty(BalanceLoader.LoadFields(Path.Combine(TestPaths.ContentDir, "no-such-pack"), ground).Counties);
        string text = File.ReadAllText(Path.Combine(pack, LineField.FieldsFile));
        string m = Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseFields(Replace(text, "tiles: [marsh, field, hill]", "tiles: [marsh, field, lake]"), "fields.yaml", ground)).Message;
        Assert.Contains("fields.yaml:", m);
        Assert.Contains("lake", m);
        m = Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseFields(Replace(text, "tiles: [marsh, field, hill]", "tiles: [marsh, field]"), "fields.yaml", ground)).Message;
        Assert.Contains("tiles", m);
        m = Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseFields(Replace(text, "source: src.hill1981", "source: atlas"), "fields.yaml", ground)).Message;
        Assert.Contains("source", m);
    }

    [Fact]
    public void Field_IsDerivedFromTheTerrain_AndWorksKnowTheirTiles()
    {
        // 22 §3.3: a county without a record gets its field from the terrain, the river and the sea; an odd county number
        // swaps the wings. No state, no dice.
        LineGround ground = LineKit.Rules.Ground;
        var tiles = new int[3];
        string[] Ids() => Array.ConvertAll(tiles, t => ground.Tiles[t].Id);

        Assert.True(LineField.TryDerive(ground, "plains", false, false, 2, tiles));
        Assert.Equal(new[] { "field", "field", "field" }, Ids());
        Assert.True(LineField.TryDerive(ground, "hills", false, false, 2, tiles));
        Assert.Equal(new[] { "hill", "field", "field" }, Ids());
        Assert.True(LineField.TryDerive(ground, "hills", false, false, 3, tiles));
        Assert.Equal(new[] { "field", "field", "hill" }, Ids());
        Assert.True(LineField.TryDerive(ground, "mountains", false, false, 0, tiles));
        Assert.Equal(new[] { "steep", "hill", "field" }, Ids());
        Assert.True(LineField.TryDerive(ground, "forest", true, false, 0, tiles));
        Assert.Equal(new[] { "wood", "field", "wood" }, Ids());                   // no wing is a Поле: the river changes nothing
        Assert.True(LineField.TryDerive(ground, "hills", true, false, 0, tiles));
        Assert.Equal(new[] { "hill", "field", "ford" }, Ids());
        Assert.True(LineField.TryDerive(ground, "plains", true, true, 0, tiles));
        Assert.Equal(new[] { "shore", "field", "ford" }, Ids());
        Assert.True(LineField.TryDerive(ground, "plains", true, true, 1, tiles));
        Assert.Equal(new[] { "ford", "field", "shore" }, Ids());
        Assert.False(LineField.TryDerive(ground, "tundra", false, false, 0, tiles));

        // 22 §3.2 rule 1: one work a tile, two a field, each on its kinds of tiles.
        byte[] field = { LineKit.Tile("marsh"), LineKit.Tile("field"), LineKit.Tile("hill") };
        byte[] works = { LineField.NoWork, LineField.NoWork, LineField.NoWork };
        Assert.Equal(LineWorkRefusal.None, LineField.CheckWork(ground, field, works, LineKit.Work("stakes"), 0));
        Assert.Equal(LineWorkRefusal.WrongTile, LineField.CheckWork(ground, field, works, LineKit.Work("stakes"), 1));
        Assert.Equal(LineWorkRefusal.WrongTile, LineField.CheckWork(ground, field, works, LineKit.Work("ditch"), 2));
        Assert.Equal(LineWorkRefusal.None, LineField.CheckWork(ground, field, works, LineKit.Work("camp"), 2));          // as a rampart
        Assert.Equal(LineWorkRefusal.Unknown, LineField.CheckWork(ground, field, works, LineKit.Work("ditch"), 5));
        works[0] = LineKit.Work("stakes");
        Assert.Equal(LineWorkRefusal.Occupied, LineField.CheckWork(ground, field, works, LineKit.Work("rampart"), 0));
        works[1] = LineKit.Work("old_wall");
        Assert.Equal(LineWorkRefusal.FieldFull, LineField.CheckWork(ground, field, works, LineKit.Work("rampart"), 2));
        Assert.Equal(LineWorkRefusal.None, LineField.CheckWork(ground, field, works, LineKit.Work("patched_wall"), 1));  // replaces the old wall
    }
}
