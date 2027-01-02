using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using MK.Play;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>
/// 22 §12, package 2: the battles of the world on the table of three Колонны. One war is played once (every battle on the
/// table) and looked at from all sides: the object is that of the sandbox, what the enemy hides stays hidden, the Наказ waits
/// for the day of the round, the clock stops no oftener than before.
/// </summary>
public class WorldBattleTests : IClassFixture<WorldBattleTests.War>
{
    private const int FoeIds = 1000000000;

    // A war with a closed enemy Запас, a battle led by an ally and a battle on three Колонны; found anew when the rules of war change.
    private const int Seed = 901;
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly War _war;

    public WorldBattleTests(War war)
    {
        _war = war;
    }

    /// <summary>The war of the seed up to the autumn of 871: Стычки at first, then the Great Host on three Колонны.</summary>
    public sealed class War
    {
        public War()
        {
            Session = SessionTests.NewGame(Seed);
            var p = new WarReplayTests.Play(Session, Seed) { OnStep = j => Steps.Add(JsonNode.Parse(j)!) };
            p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
            p.Advance(1);
            p.Submit("{\"kind\":\"raise_army\"}");
            p.Advance(1);
            while (!Session.GameOver && string.CompareOrdinal(Session.World.Date.ToString(), "0871-05") < 0)
            {
                Look();
                if (!p.PlayRounds())
                {
                    p.March();
                    p.Advance(1);
                }
            }
        }

        public Session Session { get; }

        public List<JsonNode> Steps { get; } = new();

        /// <summary>Every table seen, with the ids of the enemy cards and how many of them wait in the Запас.</summary>
        public List<(JsonNode Table, int[] Foes, int Waiting)> Tables { get; } = new();

        /// <summary>Every battle the player was called to: whether his side was led by another, and how it ended for him.</summary>
        public Dictionary<int, bool> LedByAnother { get; } = new();

        /// <summary>What the other answers told of a closed Запас (must be nothing), and how many closed ones were looked at.</summary>
        public List<string> Leaks { get; } = new();

        public int ClosedLooked { get; private set; }

        private void Look()
        {
            foreach (JsonNode? t in JsonNode.Parse(Session.Query("battles", "{}"))!.AsArray())
            {
                PhasedBattleRow row = Session.World.Wars.Ext.Attack.Battles.Single(b => b.Id == Int(t!["id"]));
                int me = Int(t!["me"]);
                int foe = 1 - me;
                Tables.Add((t, row.Line.Sides[foe].Cards.Select(c => c.Id).ToArray(), row.Line.ReserveCount(foe)));
                MK.Core.Entities.CharacterId lead = me == 0 ? row.Setup.A.Source.Lead : row.Setup.D.Source.Lead;
                LedByAnother[row.Id] = !WarQueries.InRealmOf(Session.World, lead, Session.Player);
                if (row.Line.ReserveCount(foe) > 0 && t["sides"]![foe]!["reserve"] == null)
                {
                    ClosedLooked++;
                    Leaks.AddRange(LeaksOf(Session, row, foe));
                }
            }
        }
    }

    // 22 §4.2 п. 4, §16 п. 5: what the answers other than the table tell of an enemy Запас closed to the player.
    private static List<string> LeaksOf(Session s, PhasedBattleRow row, int foe)
    {
        var leaks = new List<string>();
        MK.Sim.World w = s.World;
        var closed = new HashSet<int>();
        var seenMen = new Dictionary<ulong, int>();
        MK.Sim.War.LineSetupSide setup = foe == 0 ? row.Setup.A : row.Setup.D;
        for (int i = 0; i < row.Line.Sides[foe].Cards.Length; i++)
        {
            if (row.Line.Col[foe][i] == LineState.ReserveCol)
            {
                closed.Add(row.Line.Sides[foe].Cards[i].Id);
            }
        }

        // What may be counted of an army: its men without the cards that wait in the Запас (a card of an army as it stands
        // today; an army without cards fights by its class counters, whose «cards» have no id).
        foreach (BattleArmyRow ba in w.Wars.Ext.Attack.BattleArmies.Where(x => x.Battle == row.Id && setup.CardArmy.Contains(x.Army)))
        {
            int men = w.Armies.Get(ba.Army).Men;
            for (int i = 0; i < row.Line.Sides[foe].Cards.Length; i++)
            {
                LineCard c = row.Line.Sides[foe].Cards[i];
                if (row.Line.Col[foe][i] == LineState.ReserveCol && setup.CardArmy[i] == ba.Army)
                {
                    men -= c.Id > 0 ? w.Wars.Units.Single(u => u.Id == c.Id).Men : c.Men;
                }
            }

            seenMen[ba.Army.Packed] = men;
        }

        closed.Remove(0);

        string where = "battle " + row.Id + " on " + w.Date + ": ";
        string county = Text(JsonNode.Parse(s.Query("battles", "{}"))!.AsArray().Single(b => Int(b!["id"]) == row.Id)!["county"]);
        JsonNode state = JsonNode.Parse(s.State())!;
        foreach ((ulong army, int men) in seenMen)
        {
            string key = army.ToString(System.Globalization.CultureInfo.InvariantCulture);
            JsonNode q = Q(s, "army", "{\"id\":\"" + key + "\"}");
            foreach (JsonNode? u in q["units"]!.AsArray())
            {
                if (closed.Contains(Int(u!["id"])))
                {
                    leaks.Add(where + "the army sheet lists the card " + Int(u["id"]) + " «" + Text(u["nameRu"]) + "» of the closed Запас");
                }
            }

            foreach (JsonNode? n in q["nobles"]!.AsArray())
            {
                if (n!["unit"] is JsonNode led && closed.Contains(Int(led)))
                {
                    leaks.Add(where + "the army sheet names the leader of a card of the closed Запас");
                }
            }

            int hidden = w.Wars.Units.Count(u => u.Army.Packed == army && closed.Contains(u.Id));
            if (Int(q["reserveHidden"]) != hidden || (hidden > 0) != (q["reserveHiddenRu"] != null))
            {
                leaks.Add(where + "the army sheet counts " + q["reserveHidden"] + " closed cards, there are " + hidden);
            }

            if (q["vis"]!.GetValue<string>() != "exact")
            {
                continue;
            }

            void Count(string what, int said)
            {
                if (said != men)
                {
                    leaks.Add(where + what + " counts " + said + " men, in the Колонны stand " + men);
                }
            }

            void Men(string what, JsonNode? said)
            {
                if (said != null)
                {
                    Count(what, Int(said));
                }
            }

            Men("the army sheet", q["men"]);
            Men("the army sheet (total)", q["total"]);
            Count("the classes of the army sheet", new[] { "levy", "spearmen", "heavyInfantry", "archers", "lightCavalry", "heavyCavalry", "siegeEngines" }.Sum(k => Int(q[k])));
            Men("the map", state["map"]!["armies"]!.AsArray().FirstOrDefault(a => Text(a!["id"]) == key)?["men"]);
            Men("the county sheet", Q(s, "county", "{\"id\":\"" + county + "\"}")["armies"]!.AsArray().FirstOrDefault(a => Text(a!["id"]) == key)?["men"]);
            foreach (JsonNode? mine in state["map"]!["armies"]!.AsArray().Where(a => Text(a!["rel"]) == "mine"))
            {
                JsonNode? foes = Q(s, "army", "{\"id\":\"" + Text(mine!["id"]) + "\"}")["enemies"];
                Men("the enemies of our army", foes?.AsArray().FirstOrDefault(a => Text(a!["id"]) == key)?["menNow"]);
            }

            string digits = new string(Text(q["label"]).Where(char.IsDigit).ToArray());
            if (digits != men.ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                leaks.Add(where + "the label of the army sheet does not say " + men + ": " + Text(q["label"]));
            }
        }

        return leaks;
    }

    private static int Int(JsonNode? n) => n!.GetValue<int>();

    private static string Text(JsonNode? n) => n!.GetValue<string>();

    private static JsonNode Q(Session s, string view, string args = "{}") => JsonNode.Parse(s.Query(view, args))!;

    private static JsonNode Submit(Session s, JsonObject cmd) => JsonNode.Parse(s.Submit(cmd.ToJsonString()))!;

    private static IEnumerable<JsonNode> Events(JsonNode step) => step["events"]!.AsArray().Select(e => e!);

    private static IEnumerable<string> Keys(JsonNode n) => n.AsObject().Select(k => k.Key);

    // Plays on until the player's own three-column battle awaits its line.
    private static JsonNode OnThree(Session s, int seed)
    {
        JsonNode? found = null;
        var p = new WarReplayTests.Play(s, seed)
        {
            Hold = b =>
            {
                bool it = b.GetProperty("columns").GetInt32() == 3 && b.GetProperty("phase").GetString() == "deploy" && b.GetProperty("sides")[1 - b.GetProperty("me").GetInt32()].GetProperty("reserveCount").GetInt32() > 0;
                found = it ? JsonNode.Parse(b.GetRawText()) : found;
                return it;
            },
        };
        p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
        p.Advance(1);
        p.Submit("{\"kind\":\"raise_army\"}");
        p.Advance(1);
        for (int i = 0; i < 2000 && !s.GameOver; i++)
        {
            bool played = p.PlayRounds();
            if (found != null)
            {
                return found;
            }

            if (!played)
            {
                p.March();
                p.Advance(1);
            }
        }

        throw new InvalidOperationException("no battle on three columns with an enemy Запас");
    }

    [Fact]
    public void Table_HasTheShapeOfTheSandbox()
    {
        Session s = _war.Session;
        JsonNode box = Q(s, "sandbox_battle", "{\"tale\":\"trial\"}");
        JsonNode With(JsonNode t, JsonObject body)
        {
            body["state"] = t["state"]!.DeepClone();
            return Q(s, "sandbox_order", body.ToJsonString());
        }

        JsonNode order = With(box, new JsonObject { ["auto"] = true });
        JsonNode done = With(order, new JsonObject { ["order"] = "auto", ["all"] = true });
        string[] top = Keys(box).Append("world").Order().ToArray();
        Assert.Contains(_war.Tables, t => Int(t.Table["columns"]) == 3);
        Assert.Contains(_war.Tables, t => Int(t.Table["columns"]) == 1);
        foreach ((JsonNode t, _, _) in _war.Tables)
        {
            Assert.Equal(top, Keys(t).Order());
            Assert.Contains(Text(t["phase"]), new[] { "deploy", "order" });
            Assert.Equal(Int(t["columns"]), t["cols"]!.AsArray().Count);
            Assert.InRange(Int(t["chance"]), 0, 100);
            Assert.Null(t["state"]);
            Assert.Null(t["tale"]);
            Assert.Null(t["report"]);
            foreach (JsonNode? c in t["cols"]!.AsArray())
            {
                Assert.Equal(Keys(order["cols"]![0]!), Keys(c!));
                Assert.Equal(Int(c!["need"]), c["parts"]!.AsArray().Sum(p => Int(p!["dNeed"])));
                Assert.All(c["units"]!.AsArray(), u => Assert.Equal(Keys(order["cols"]![0]!["units"]![0]!), Keys(u!)));
                Assert.All(c["units"]!.AsArray(), u => Assert.DoesNotContain('{', Text(u!["nameRu"])));
            }

            for (int side = 0; side < 2; side++)
            {
                Assert.Equal(Keys(order["sides"]![side]!), Keys(t["sides"]![side]!));
                Assert.Equal(Int(t["sides"]![side]!["moraleStart"]), t["sides"]![side]!["moraleParts"]!.AsArray().Sum(p => Int(p!["v"])));
            }

            Assert.All(t["orders"]!.AsArray(), x => Assert.Equal(Keys(order["orders"]![0]!), Keys(x!)));
            Assert.All(t["hand"]!.AsArray(), x => Assert.Equal(Keys(order["hand"]![0]!), Keys(x!)));
        }

        // A past battle is the same object in the phase «done», with everything the report of the sandbox has.
        JsonNode past = Q(s, "battle_log", "{\"from\":" + Int(_war.Steps.SelectMany(Events).First(e => Text(e["kind"]) == "battle_report")["logFrom"]) + "}");
        Assert.Equal(top, Keys(past).Order());
        Assert.Equal("done", Text(past["phase"]));
        Assert.Subset(Keys(past["report"]!).ToHashSet(), Keys(done["report"]!).ToHashSet());
        Assert.Equal(Keys(done["rounds"]![0]!), Keys(past["rounds"]![0]!));
        Assert.Equal(Keys(done["rounds"]![0]!["rolls"]![0]!), Keys(past["rounds"]![0]!["rolls"]![0]!));
    }

    /// <summary>22 §12.1, §16: no Наказ of the enemy before the dice, no card of his Запас, no gap in the numbers of his cards.</summary>
    [Fact]
    public void View_HidesEnemyOrder()
    {
        int closed = 0;
        foreach ((JsonNode t, int[] foes, int waiting) in _war.Tables)
        {
            int me = Int(t["me"]);
            JsonNode foe = t["sides"]![1 - me]!;
            Assert.Equal("enemy", Text(foe["rel"]));
            Assert.Null(foe["order"]);
            Assert.Equal(waiting, Int(foe["reserveCount"]));

            // The rounds that are played name the Наказы of both; the coming one is nowhere.
            Assert.Equal(Int(t["round"]), t["rounds"]!.AsArray().Count);

            JsonNode[] seen = t["cols"]!.AsArray().SelectMany(c => c!["units"]!.AsArray()).Where(u => Int(u!["side"]) != me).Select(u => u!).ToArray();
            Assert.Equal(foes.Length - waiting, seen.Length);
            Assert.Equal(Enumerable.Range(FoeIds, seen.Length), seen.Select(u => Int(u["id"])).Order());
            string json = t.ToJsonString();
            Assert.All(foes, id => Assert.DoesNotContain("\"id\":" + id + ",", json, StringComparison.Ordinal));
            Assert.All(foes, id => Assert.DoesNotContain("\"unit\":" + id + ",", json, StringComparison.Ordinal));
            if (foe["reserve"] != null)
            {
                continue; // «Весть» has opened it
            }

            closed += waiting > 0 ? 1 : 0;
            Assert.Equal(seen.Sum(u => Int(u["men"])), Int(foe["men"]));
            Assert.True(foe["lead"] == null || !foe["lead"]!.AsObject().ContainsKey("col"));
            for (int k = 0; k < waiting; k++)
            {
                Assert.DoesNotContain((FoeIds + seen.Length + k).ToString(System.Globalization.CultureInfo.InvariantCulture), json, StringComparison.Ordinal);
            }
        }

        Assert.True(closed > 0, "no closed Запас in the whole war: take another seed");
    }

    /// <summary>
    /// 22 §4.2 п. 4, §16 п. 5: a closed Запас is closed everywhere — the sheet of the enemy army does not list its cards, and no
    /// count of that army's men (its sheet, the map, the county, the list of our enemies) tells them by subtraction.
    /// </summary>
    [Fact]
    public void ClosedReserve_IsToldByNoOtherAnswer()
    {
        Assert.True(_war.ClosedLooked > 0, "no closed Запас in the whole war: take another seed");
        Assert.True(_war.Leaks.Count == 0, _war.Leaks.Count + " leaks, the first: " + _war.Leaks.FirstOrDefault());
    }

    /// <summary>
    /// A battle the player was called to never ends in silence: it leaves its report — also when his side was led by an
    /// ally, or by his own ruler who fell in it — or the news that it broke up with nothing decided.
    /// </summary>
    [Fact]
    public void EveryBattleOfThePlayer_EndsWithItsReport_OrTheNewsThatItBrokeUp()
    {
        JsonNode[] all = _war.Steps.SelectMany(Events).ToArray();
        var reported = all.Where(e => Text(e["kind"]) == "battle_report" && e["battle"] != null).Select(e => Int(e["battle"])).ToHashSet();
        var brokeUp = all.Where(e => Text(e["kind"]) == "battle_off").Select(e => Int(e["battle"])).ToHashSet();
        var open = Q(_war.Session, "battles").AsArray().Select(b => Int(b!["id"])).ToHashSet();
        Assert.Contains(_war.LedByAnother, b => b.Value);
        foreach ((int id, bool ally) in _war.LedByAnother)
        {
            Assert.True(open.Contains(id) || reported.Contains(id) || brokeUp.Contains(id), "the battle " + id + (ally ? " under an ally" : string.Empty) + " ended without a report and without a word");
            Assert.False(reported.Contains(id) && brokeUp.Contains(id));
        }

        // The report of a battle under another's lead is ours: «we», our losses, the chronicle of the player.
        foreach (JsonNode e in all.Where(e => Text(e["kind"]) == "battle_report" && e["battle"] != null && _war.LedByAnother.TryGetValue(Int(e["battle"]), out bool a) && a))
        {
            JsonNode log = Q(_war.Session, "battle_log", "{\"from\":" + Int(e["logFrom"]) + "}");
            Assert.Equal(Int(e["me"]), Int(log["me"]));
            Assert.Equal("me", Text(log["sides"]![Int(log["me"])]!["rel"]));
            Assert.True(log["world"]!["mine"]!.GetValue<bool>());
        }

        // The news of a battle that broke up names the cause in Russian and stops no clock.
        foreach (JsonNode e in all.Where(e => Text(e["kind"]) == "battle_off"))
        {
            Assert.Equal("toast", Text(e["mode"]));
            Assert.Matches("^[А-ЯЁ].*без исхода", Text(e["text"]));
        }
    }

    /// <summary>
    /// A battle on the table whose foe is gone before the first Круг breaks up the next day, and the player is told so: a
    /// <c>battle_off</c> news with the cause in Russian (no window, the clock runs on), a line of the chronicle, the table
    /// gone from <c>battles</c>, his army free again.
    /// </summary>
    [Fact]
    public void BattleThatBreaksUp_IsToldWithItsCause()
    {
        Session s = SessionTests.NewGame(Seed);
        JsonNode t = OnThree(s, Seed);
        int id = Int(t["id"]);
        MK.Sim.World w = s.World;
        PhasedBattleRow row = w.Wars.Ext.Attack.Battles.Single(b => b.Id == id);
        int foe = 1 - Int(t["me"]);
        MK.Sim.War.LineSetupSide setup = foe == 0 ? row.Setup.A : row.Setup.D;
        foreach (MK.Core.Entities.ArmyId army in setup.Source.Armies)
        {
            ref MK.Sim.State.ArmyRow a = ref w.Armies.Get(army);
            a.LevyMen = 0;
            for (int k = 0; k < UnitClass.Count - 1; k++)
            {
                a.SetRegimentMen((MK.Sim.State.RegimentKind)k, 0);
            }

            a.RecountMen();
        }

        JsonNode step = JsonNode.Parse(s.Advance(1))!;
        JsonNode off = Events(step).Single(e => Text(e["kind"]) == "battle_off");
        Assert.Equal(id, Int(off["battle"]));
        Assert.Equal("toast", Text(off["mode"]));
        Assert.Matches("^[А-ЯЁ].*без исхода", Text(off["text"]));
        Assert.StartsWith("Битва — ", Text(off["title"]));
        Assert.DoesNotContain(Events(step), e => Text(e["kind"]) == "battle_report" || Text(e["kind"]) == "battle_round");
        Assert.DoesNotContain(Q(s, "battles").AsArray(), b => Int(b!["id"]) == id);
        Assert.Contains(Q(s, "chronicle")["entries"]!.AsArray(), e => Text(e!["text"]).Contains("без исхода", StringComparison.Ordinal));
        Assert.Equal(0, w.Wars.Ext.Attack.BattleArmies.Count(x => x.Battle == id));
    }

    /// <summary>
    /// 22 §4.13, §16 п. 12: in a Стычка the Круг after one the commander led is a news, not a stop — the clock runs on and
    /// the news itself calls to the table. A Стычка therefore stops the clock once at its start and once with its report.
    /// </summary>
    [Fact]
    public void SkirmishLedByTheCommander_DoesNotStopTheClockEveryRound()
    {
        Session s = SessionTests.NewGame(Seed);
        var steps = new List<JsonNode>();
        int skirmish = -1;
        var p = new WarReplayTests.Play(s, Seed)
        {
            OnStep = j => steps.Add(JsonNode.Parse(j)!),
            Hold = b =>
            {
                bool it = b.GetProperty("columns").GetInt32() == 1 && b.GetProperty("phase").GetString() == "deploy";
                skirmish = it && skirmish < 0 ? b.GetProperty("id").GetInt32() : skirmish;
                return it;
            },
        };
        p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
        p.Advance(1);
        p.Submit("{\"kind\":\"raise_army\"}");
        p.Advance(1);
        for (int i = 0; i < 2000 && !s.GameOver && skirmish < 0; i++)
        {
            if (!p.PlayRounds())
            {
                p.March();
                p.Advance(1);
            }
        }

        Assert.True(skirmish >= 0, "no Стычка in the whole war: take another seed");
        steps.Clear();

        // The player leaves the Стычка to his commander: he sets no line and gives no Наказ, the days just go by.
        int id = skirmish;
        for (int i = 0; i < 60 && Q(s, "battles").AsArray().Any(b => Int(b!["id"]) == id); i++)
        {
            steps.Add(JsonNode.Parse(s.Advance(1))!);
        }

        JsonNode[] own = steps.SelectMany(Events).Where(e => e["battle"] is JsonNode n && Int(n) == id).ToArray();
        JsonNode[] rounds = own.Where(e => Text(e["kind"]) == "battle_round").ToArray();
        Assert.Contains(own, e => Text(e["kind"]) == "battle_report" || Text(e["kind"]) == "battle_off");
        Assert.All(rounds, e =>
        {
            Assert.Equal("toast", Text(e["mode"]));
            Assert.StartsWith("Стычка — ", Text(e["title"]));
            Assert.Contains("вёл воевода", Text(e["text"]), StringComparison.Ordinal);
        });
        Assert.True(own.Count(e => Text(e["mode"]) == "pause") <= 1, "a Стычка under the commander stopped the clock more than once after its start");
    }

    /// <summary>22 §4.13, §16: a battle stops the clock once at its start, once for every further round, once with its report.</summary>
    [Fact]
    public void Autopauses_PerBattle_NotMore()
    {
        JsonNode[] all = _war.Steps.SelectMany(Events).Where(e => Text(e["kind"]).StartsWith("battle", StringComparison.Ordinal)).ToArray();
        Assert.All(all, e => Assert.Contains(Text(e["kind"]), new[] { "battle_start", "battle_round", "battle_report", "battle_off" }));
        int[] ids = all.Where(e => Text(e["kind"]) == "battle_start").Select(e => Int(e["battle"])).ToArray();
        Assert.True(ids.Length >= 10);
        Assert.Equal(ids.Length, ids.Distinct().Count());
        foreach (int id in ids)
        {
            JsonNode[] own = all.Where(e => e["battle"] is JsonNode n && Int(n) == id).ToArray();
            Assert.True(own.Count(e => Text(e["kind"]) == "battle_round") <= 2);
            Assert.True(own.Count(e => Text(e["kind"]) == "battle_report") <= 1);
            Assert.Equal(own.Length, own.Select(e => Text(e["kind"]) + (e["round"]?.ToJsonString() ?? string.Empty)).Distinct().Count());
        }
    }

    [Fact]
    public void Report_AgreesWithTheLogAndTheLosses()
    {
        JsonNode[] reports = _war.Steps.SelectMany(Events).Where(e => Text(e["kind"]) == "battle_report" && e["battle"] != null).ToArray();
        Assert.NotEmpty(reports);
        foreach (JsonNode e in reports)
        {
            JsonNode log = Q(_war.Session, "battle_log", "{\"from\":" + Int(e["logFrom"]) + "}");
            JsonNode r = log["report"]!;
            BattleReport was = _war.Session.World.Wars.Log.Battles[Int(e["logFrom"])];

            // Who «we» were does not change when the beaten become vassals.
            Assert.Equal(Int(e["me"]), Int(log["me"]));
            Assert.Equal(e["won"]!.GetValue<bool>(), Int(log["winner"]) == Int(log["me"]));
            Assert.Equal(e["textRu"]!.ToJsonString(), r["textRu"]!.ToJsonString());
            Assert.Equal(e["rounds"]!.ToJsonString(), log["rounds"]!.ToJsonString());
            Assert.Matches(@"Битва шла \d+ (дн|день)", Text(e["text"]));
            int[] lost = { was.AttackerLosses, was.DefenderLosses };
            for (int side = 0; side < 2; side++)
            {
                JsonNode s = r["sides"]![side]!;
                Assert.Equal(Int(s["lost"]), s["units"]!.AsArray().Sum(u => Int(u!["lost"])));
                Assert.Equal(lost[side], Int(s["lost"]));
            }

            Assert.NotNull(r["pursuit"]);
        }

        Assert.Contains(reports, e => e["fates"]!.AsArray().Count > 0);

        Assert.NotNull(Q(_war.Session, "battle_log", "{\"from\":99999}")["error"]);
    }

    /// <summary>24 §4.3: the cell of a work tells the chance without it, and the report tells what the work did by the dice of the battle.</summary>
    [Fact]
    public void Work_IsWeighedAtTheTable_AndInTheReport()
    {
        Session s = SessionTests.NewGame(Seed);
        JsonNode t = OnThree(s, Seed);
        int id = Int(t["id"]);
        PhasedBattleRow row = s.World.Wars.Ext.Attack.Battles.Single(b => b.Id == id);
        Assert.All(t["tiles"]!.AsArray().Where(x => x!["work"] == null), x => Assert.Null(x!["withoutRu"]));
        for (int c = 0; c < 3; c++)
        {
            row.Line.Works[c] = (byte)s.Balance.War!.Line!.Ground.WorkIndex("ditch");
        }

        row.Line.Works[1] = LineField.NoWork;
        t = Q(s, "battles").AsArray().Single(b => Int(b!["id"]) == id)!;
        Assert.Matches("^Без этой работы: \\d+ из 100, с ней " + Int(t["chance"]) + "$", Text(t["tiles"]![0]!["withoutRu"]));
        Assert.Null(t["tiles"]![1]!["withoutRu"]);

        Submit(s, new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["auto"] = true });
        JsonNode? report = null;
        for (int i = 0; i < 60 && report == null; i++)
        {
            report = Events(JsonNode.Parse(s.Advance(1))!).FirstOrDefault(e => Text(e["kind"]) == "battle_report" && e["battle"] != null && Int(e["battle"]) == id);
        }

        Assert.NotNull(report);
        string[] did = report!["worksRu"]!.AsArray().Select(x => Text(x)).ToArray();
        Assert.Equal(2, did.Length);
        Assert.All(did, x => Assert.Matches("^Ров через дорогу (слева|справа): (решено Бросков — \\d+|смягчено ударов — \\d+|Бросков не решено)$", x));
    }

    /// <summary>The whole of a battle by hand: preview, the line, a Наказ that waits for its day, the refusals in Russian, the end.</summary>
    [Fact]
    public void Order_IsPlayedOnTheRoundDay_AndRefusalsAreRussian()
    {
        Session s = SessionTests.NewGame(Seed);
        JsonNode t = OnThree(s, Seed);
        int id = Int(t["id"]);
        JsonNode Table() => Q(s, "battles").AsArray().Single(b => Int(b!["id"]) == id)!;
        void Refused(JsonObject cmd)
        {
            JsonNode r = Submit(s, cmd);
            Assert.Equal("rejected", Text(r["status"]));
            Assert.Matches("^[А-ЯЁ]", Text(r["reason"]));
            Assert.NotEqual("Сейчас нельзя", Text(r["reason"]));
            Assert.NotEqual("Неверная команда", Text(r["reason"]));
        }

        JsonObject Order(int round, string order, int? col = null, int? unit = null, string? card = null)
        {
            var o = new JsonObject { ["kind"] = "battle_order", ["battle"] = id, ["round"] = round, ["order"] = order };
            if (col != null)
            {
                o["col"] = col;
            }

            if (unit != null)
            {
                o["unit"] = unit;
            }

            if (card != null)
            {
                o["card"] = card;
            }

            return o;
        }

        Refused(Order(0, "none"));
        var bad = new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["cols"] = new JsonArray(new JsonArray(), new JsonArray(), new JsonArray()), ["reserve"] = new JsonArray() };
        Refused(bad);
        JsonNode auto = t["deploy"]!["auto"]!;
        JsonArray cols = auto["cols"]!.DeepClone().AsArray();
        int a = Int(cols[0]![0]);
        cols[0]!.AsArray()[0] = Int(cols[2]![0]);
        cols[2]!.AsArray()[0] = a;
        ulong before = s.World.ComputeHash();
        JsonNode p = JsonNode.Parse(s.Forecast("deploy_preview", new JsonObject { ["battle"] = id, ["cols"] = cols.DeepClone(), ["reserve"] = auto["reserve"]!.DeepClone() }.ToJsonString()))!;
        Assert.True(p["ok"]!.GetValue<bool>());
        JsonNode no = JsonNode.Parse(s.Forecast("deploy_preview", bad.ToJsonString()))!;
        Assert.False(no["ok"]!.GetValue<bool>());
        Assert.Equal(before, s.World.ComputeHash());

        Assert.Equal("queued", Text(Submit(s, new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["cols"] = cols, ["reserve"] = auto["reserve"]!.DeepClone() })["status"]));
        s.Advance(1);
        t = Table();
        Assert.Equal("order", Text(t["phase"]));
        Assert.Equal(Int(p["chance"]), Int(t["chance"]));
        Assert.Equal(p["cols"]!.AsArray().Select(c => Int(c!["need"])), t["cols"]!.AsArray().Select(c => Int(c!["need"])));
        Assert.NotEmpty(t["hand"]!.AsArray());
        Assert.Equal("Бой не ждёт расстановки: строй уже стоит", Text(Submit(s, new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["auto"] = true })["reason"]));

        Refused(Order(1, "none"));
        Refused(Order(0, "retreat"));
        Refused(Order(0, "press", 7));
        Refused(Order(0, "unit", 0, 999999));
        Refused(Order(0, "card", 0, null, "no_such"));
        Refused(Order(0, "dance"));
        Refused(new JsonObject { ["kind"] = "battle_order", ["battle"] = 99999, ["round"] = 0, ["order"] = "none" });
        Refused(new JsonObject { ["kind"] = "set_battle_step", ["step"] = 9 });

        int need = Int(t["orders"]!.AsArray().Single(x => Text(x!["kind"]) == "press")!["ifCol"]![1]!["needs"]![1]);
        Assert.Equal("queued", Text(Submit(s, Order(0, "press", 1))["status"]));
        s.Advance(1);
        t = Table();
        Assert.True(t["world"]!["orderGiven"]!.GetValue<bool>());
        JsonNode given = t["sides"]![Int(t["me"])]!["order"]!;
        Assert.Equal("press", Text(given["kind"]));
        Assert.Equal("Вы: Навалиться в Середине", Text(given["textRu"]));
        Assert.Empty(t["rounds"]!.AsArray());
        string day = Text(t["roundEnds"]);
        for (int i = 0; i < 10 && t["rounds"]!.AsArray().Count == 0; i++)
        {
            Assert.True(string.CompareOrdinal(s.World.Date.ToString(), day) < 0);
            s.Advance(1);
            t = Table();
        }

        Assert.Equal(day, s.World.Date.ToString());
        Assert.False(t["world"]!["orderGiven"]!.GetValue<bool>());
        JsonNode round = t["rounds"]![0]!;
        Assert.Equal("press", Text(round["orders"]![Int(t["me"])]!["kind"]));

        // The enemy may have changed the number since: his own Наказ is in it, and it is named among the parts.
        JsonNode roll = round["rolls"]![1]!;
        Assert.Contains(roll["parts"]!.AsArray(), x => Text(x!["id"]) == "press" && Int(x["side"]) == Int(t["me"]));
        int others = roll["parts"]!.AsArray().Where(x => x!["side"] is JsonNode n && Int(n) != Int(t["me"]) && Text(x["id"]) is "press" or "card" or "fresh").Sum(x => Int(x!["dNeed"]));
        Assert.True(others != 0 || Text(round["orders"]![1 - Int(t["me"])]!["kind"]) == "unit" || need == Int(roll["need"]));

        // The old command of the saves hands the round to the commander.
        Assert.Equal("queued", Text(Submit(s, new JsonObject { ["kind"] = "battle_card", ["battle"] = id, ["phase"] = 1, ["card"] = "shield_wall" })["status"]));
    }

    /// <summary>
    /// A battle step below the full one (23 §4.1 п. 10): the line is the player's from the first battle, the closed Наказы are neither
    /// offered nor taken.
    /// </summary>
    [Fact]
    public void LowStep_OpensTheLine_AndClosesTheOrders()
    {
        Session s = SessionTests.NewGame(Seed);
        Assert.Equal("queued", Text(Submit(s, new JsonObject { ["kind"] = "set_battle_step", ["step"] = 1 })["status"]));
        s.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
        s.Submit("{\"kind\":\"raise_army\"}");
        var p = new WarReplayTests.Play(s, Seed);
        JsonArray list = new();
        for (int i = 0; i < 200 && list.Count == 0; i++)
        {
            p.March();
            p.Advance(1);
            list = Q(s, "battles").AsArray();
        }

        JsonNode t = list[0]!;
        int id = Int(t["id"]);
        Assert.Equal(1, Int(t["step"]));
        Assert.Equal("deploy", Text(t["phase"]));
        Assert.True(t["deploy"]!["canEdit"]!.GetValue<bool>());
        JsonNode mine = t["deploy"]!["mine"]!;
        Assert.Equal("queued", Text(Submit(s, new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["cols"] = mine["cols"]!.DeepClone(), ["reserve"] = mine["reserve"]!.DeepClone() })["status"]));
        s.Advance(1);
        t = Q(s, "battles").AsArray().Single(b => Int(b!["id"]) == id)!;
        Assert.Equal("order", Text(t["phase"]));
        Assert.Empty(t["hand"]!.AsArray());
        Assert.DoesNotContain(t["orders"]!.AsArray(), x => Text(x!["kind"]) is "press" or "brace");
        Assert.Equal("Этот Наказ ещё не открыт на вашей ступени боя", Text(Submit(s, new JsonObject { ["kind"] = "battle_order", ["battle"] = id, ["round"] = 0, ["order"] = "brace", ["col"] = 0 })["reason"]));
    }

    /// <summary>22 §9.1, §12.3: the button of the march shows the number of the battle sheet, for an army and for its county.</summary>
    [Fact]
    public void BattleOdds_IsTheOneForecast()
    {
        Session s = SessionTests.NewGame(Seed);
        s.Submit("{\"kind\":\"declare_war\",\"cb\":\"" + Cb(s, out string target) + "\",\"target\":\"" + target + "\"}");
        s.Submit("{\"kind\":\"raise_army\"}");
        int asked = 0;
        for (int day = 0; day < 60 && asked == 0; day++)
        {
            s.Advance(1);
            JsonNode st = JsonNode.Parse(s.State())!;
            foreach (JsonNode? a in st["map"]!["armies"]!.AsArray().Where(x => Text(x!["owner"]) == Text(st["player"])))
            {
                string id = Text(a!["id"]);
                foreach (JsonNode? e in Q(s, "army", "{\"id\":\"" + id + "\"}")["enemies"]!.AsArray())
                {
                    // an army still without men has no battle to foretell
                    if (Int(e!["days"]) < 0 || e["battleDays"] == null)
                    {
                        continue;
                    }

                    asked++;
                    ulong before = s.World.ComputeHash();
                    JsonNode odds = JsonNode.Parse(s.Forecast("battle_odds", "{\"army\":\"" + id + "\",\"target\":\"" + Text(e["id"]) + "\"}"))!;
                    Assert.True(odds["ok"]!.GetValue<bool>());
                    Assert.Equal(Int(e["chance"]), Int(odds["chance"]));
                    Assert.Matches(@"^Возьмём поле в \d+ случа(е|ях) из 100$", Text(odds["chanceTextRu"]));
                    Assert.Equal(odds["skirmish"]!.GetValue<bool>() ? 1 : 3, odds["fieldTiles"]!.AsArray().Count);
                    Assert.True(odds["partsRu"]!.AsArray().Count >= 3);
                    JsonNode there = JsonNode.Parse(s.Forecast("battle_odds", "{\"army\":\"" + id + "\",\"target\":\"" + Text(e["loc"]) + "\"}"))!;
                    Assert.True(there["ok"]!.GetValue<bool>());
                    Assert.Equal(before, s.World.ComputeHash());
                }
            }
        }

        Assert.True(asked > 0);
        JsonNode none = JsonNode.Parse(s.Forecast("battle_odds", "{\"army\":\"0\",\"target\":\"cty.winchester\"}"))!;
        Assert.False(none["ok"]!.GetValue<bool>());
        Assert.Equal("Нет такого войска", Text(none["whyNotRu"]));
    }

    private static string Cb(Session s, out string target)
    {
        target = SessionTests.FirstDeclarable(s, out string cb);
        return cb;
    }

    /// <summary>
    /// <c>sample-world-battle.json</c> is the answer of the host for a battle of the world, from the line to the report. Run with
    /// <c>MK_WRITE_SAMPLES=1</c> to write it anew after a change of the rules or of the contract.
    /// </summary>
    [Fact]
    public void Sample_IsTheAnswerOfTheHost()
    {
        Session s = SessionTests.NewGame(Seed);
        JsonNode t = OnThree(s, Seed);
        int id = Int(t["id"]);
        var steps = new JsonArray();
        JsonNode Step(string note, string call, string name, JsonObject args, string text)
        {
            JsonNode answer = JsonNode.Parse(text)!;
            if (call == "advance")
            {
                // of a day only what the table reads: the date and the events of battles
                JsonNode full = answer;
                answer = new JsonObject { ["date"] = full["date"]!.DeepClone(), ["events"] = new JsonArray(Events(full).Where(e => Text(e["kind"]).StartsWith("battle", StringComparison.Ordinal)).Select(e => e.DeepClone()).ToArray()) };
            }

            steps.Add(new JsonObject { ["noteRu"] = note, ["call"] = call, ["name"] = name, ["args"] = args.DeepClone(), ["response"] = answer.DeepClone() });
            return answer;
        }

        JsonNode Submitted(string note, JsonObject cmd) => Step(note, "submit", Text(cmd["kind"]), cmd, s.Submit(cmd.ToJsonString()));
        JsonNode? report = null;
        void Day(string note) => report = Events(Step(note, "advance", "1", new JsonObject(), s.Advance(1))).FirstOrDefault(e => Text(e["kind"]) == "battle_report" && e["battle"] is JsonNode n && Int(n) == id) ?? report;
        JsonNode? Table(string note)
        {
            JsonNode all = JsonNode.Parse(s.Query("battles", "{}"))!;
            JsonNode? one = all.AsArray().SingleOrDefault(b => Int(b!["id"]) == id);
            return one == null ? null : Step(note, "query", "battles", new JsonObject(), new JsonArray(one.DeepClone()).ToJsonString())[0];
        }

        t = Table("Бой ждёт расстановки")!;
        JsonNode auto = t["deploy"]!["auto"]!;
        var line = new JsonObject { ["battle"] = id, ["cols"] = auto["cols"]!.DeepClone(), ["reserve"] = auto["reserve"]!.DeepClone() };
        Step("Прогноз строя, пока игрок двигает карты", "forecast", "deploy_preview", line, s.Forecast("deploy_preview", line.ToJsonString()));
        line["kind"] = "battle_deploy";
        Submitted("Строй подтверждён", line);
        Day("День на исполнение приказа");
        JsonNode? now = Table("Строй стоит, рука роздана: бой ждёт Наказа на Сшибку");
        Submitted("Отказ: Наказ не к этому Кругу", new JsonObject { ["kind"] = "battle_order", ["battle"] = id, ["round"] = 2, ["order"] = "none" });
        for (int round = 0; round < 3 && report == null; round++)
        {
            Submitted(round == 0 ? "«Навалиться» в Середине" : "Круг доверен воеводе", round == 0
                ? new JsonObject { ["kind"] = "battle_order", ["battle"] = id, ["round"] = 0, ["order"] = "press", ["col"] = 1 }
                : new JsonObject { ["kind"] = "battle_order", ["battle"] = id, ["round"] = round, ["order"] = "auto" });
            for (int day = 0; day < 20 && report == null && (now == null || Int(now["round"]) == round); day++)
            {
                Day("День");
                now = JsonNode.Parse(s.Query("battles", "{}"))!.AsArray().SingleOrDefault(b => Int(b!["id"]) == id)?.DeepClone();
            }

            if (report == null && round == 0)
            {
                Table("Сшибка сыграна в день Круга: rounds[] прибавился");
            }
        }

        Assert.NotNull(report);
        var from = new JsonObject { ["from"] = Int(report["logFrom"]) };
        Step("Бой кончился: тот же объект из журнала войны, phase «done», с последним Кругом и итогом", "query", "battle_log", from, s.Query("battle_log", from.ToJsonString()));

        string path = Path.Combine(SessionTests.RepoRoot, "docs", "play", "js", "war", "line", "sample-world-battle.json");
        string text = new JsonObject { ["seed"] = Seed.ToString(System.Globalization.CultureInfo.InvariantCulture), ["steps"] = steps }.ToJsonString(Pretty).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        if (Environment.GetEnvironmentVariable("MK_WRITE_SAMPLES") == "1")
        {
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        // The sample is of the seed and of the rules it was written with; the table reads its shape, and that must be the host's.
        JsonArray was = JsonNode.Parse(File.ReadAllText(path))!["steps"]!.AsArray();
        foreach (string call in new[] { "query battles", "query battle_log", "forecast deploy_preview", "submit battle_deploy", "submit battle_order" })
        {
            Assert.Equal(Shape(was, call), Shape(steps, call));
        }
    }

    // The keys of the answers to one call: of the object itself, of its sides, Колонны and Наказы.
    private static string Shape(JsonArray steps, string call)
    {
        JsonNode[] all = steps.Where(s => Text(s!["call"]) + " " + Text(s["name"]) == call).Select(s => s!["response"]!).ToArray();
        Assert.NotEmpty(all);
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JsonNode o in all.Select(a => a is JsonArray l ? l[0]! : a))
        {
            keys.UnionWith(Keys(o));
            foreach (string part in new[] { "sides", "cols", "orders", "hand", "rounds" })
            {
                if (o[part] is JsonArray list)
                {
                    keys.UnionWith(list.Where(x => x is JsonObject).SelectMany(x => Keys(x!).Select(k => part + "." + k)));
                }
            }
        }

        return string.Join(" ", keys);
    }
}
