using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>
/// 22 §12.1–12.4, package 1: the table of three Колонны for the page — the sandbox battle by the contract: what the enemy
/// hides stays hidden, the page has nothing to count, the world does not notice the battle.
/// </summary>
public class LineTableTests
{
    private const int EnemyCards = 12;
    private const string CleanSeed = "1";

    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Lazy<Session> Game = new(() => Session.Create(Content, Balance, new GameOptions()));

    private static string Content => Path.Combine(SessionTests.RepoRoot, "content");

    private static string Balance => Path.Combine(SessionTests.RepoRoot, "balance");

    private static JsonNode Ask(string view, JsonNode args) => JsonNode.Parse(Game.Value.Query(view, args.ToJsonString()))!;

    private static JsonNode Start(string tale) => Ask("sandbox_battle", new JsonObject { ["tale"] = tale });

    private static JsonNode Send(JsonNode table, JsonObject body)
    {
        body["state"] = table["state"]!.DeepClone();
        return Ask("sandbox_order", body);
    }

    private static JsonObject Order(string kind) => new() { ["order"] = kind };

    private static int Int(JsonNode? n) => n!.GetValue<int>();

    private static string Text(JsonNode? n) => n!.GetValue<string>();

    [Fact]
    public void Contract_EveryKeyIsThere_InEveryPhase()
    {
        string[] keys =
        {
            "id", "v", "county", "placeRu", "titleRu", "date", "great", "skirmish", "columns", "me", "attacker", "step", "phase", "round", "roundNameRu",
            "roundEnds", "chance", "chanceTextRu", "tiles", "sides", "cols", "reserve", "orders", "hand", "deploy", "rounds", "canRetreat", "decided", "winner", "state",
        };
        JsonNode t = Start("trial");
        Assert.Equal("deploy", Text(t["phase"]));
        var phases = new List<JsonNode> { t };
        t = Send(t, new JsonObject { ["auto"] = true });
        Assert.Equal("order", Text(t["phase"]));
        phases.Add(t);
        t = Send(t, new JsonObject { ["order"] = "auto", ["all"] = true });
        Assert.Equal("done", Text(t["phase"]));
        phases.Add(t);
        foreach (JsonNode p in phases)
        {
            foreach (string k in keys)
            {
                Assert.True(p.AsObject().ContainsKey(k), k);
            }

            Assert.Equal(3, p["cols"]!.AsArray().Count);
            Assert.InRange(Int(p["chance"]), 0, 100);
        }

        Assert.NotNull(t["report"]);
        Assert.True(t["report"]!["helped"]!.AsArray().Count <= 3);
    }

    /// <summary>22 §12.1: of the enemy the page gets the number of cards in the Запас and in the hand — not which, and no Наказ.</summary>
    [Fact]
    public void View_HidesEnemyOrder()
    {
        JsonNode t = Send(Start("trial"), new JsonObject { ["auto"] = true });
        while (Text(t["phase"]) == "order")
        {
            JsonNode foe = t["sides"]!.AsArray()[0]!;
            Assert.Equal("enemy", Text(foe["rel"]));
            Assert.Null(foe["reserve"]);
            Assert.Null(foe["order"]);
            Assert.True(Int(foe["handCount"]) > 0);

            // Every enemy card of the line is on the table; those of the Запас are named nowhere.
            var open = new HashSet<int>();
            foreach (JsonNode? c in t["cols"]!.AsArray())
            {
                foreach (JsonNode? u in c!["units"]!.AsArray())
                {
                    open.Add(Int(u!["id"]));
                }
            }

            int seen = open.Count(id => id < 1000);
            Assert.Equal(EnemyCards - Int(foe["reserveCount"]), seen);

            // Nothing to subtract: the ids of the open cards have no gap, their men add up to the men of the side, no two names
            // differ by a number.
            Assert.Equal(Enumerable.Range(0, seen), open.Where(id => id < 1000).Order());
            JsonNode[] theirs = t["cols"]!.AsArray().SelectMany(c => c!["units"]!.AsArray()).Where(u => Int(u!["side"]) == 0).Select(u => u!).ToArray();
            Assert.Equal(theirs.Sum(u => Int(u["men"])), Int(foe["men"]));
            Assert.DoesNotContain(theirs, u => Text(u["nameRu"]).Any(char.IsDigit));
            string json = t.ToJsonString();
            for (int id = 0; id < EnemyCards; id++)
            {
                if (!open.Contains(id))
                {
                    Assert.DoesNotContain("\"id\":" + id + ",\"side\":0", json, StringComparison.Ordinal);
                    Assert.DoesNotContain("\"unit\":" + id + ",", json, StringComparison.Ordinal);
                }
            }

            // The rounds that are played show the Наказы of both sides; the coming one is not there.
            Assert.Equal(Int(t["round"]), t["rounds"]!.AsArray().Count);
            t = Send(t, Order("auto"));
        }
    }

    /// <summary>«Надо» is the player's own: 11 less his Надбавки, more the enemy's, and the dice are turned for the defence.</summary>
    [Fact]
    public void Numbers_AreOfThePlayer_AndAddUp()
    {
        JsonNode t = Send(Start("trial"), new JsonObject { ["auto"] = true });
        int me = Int(t["me"]);
        foreach (JsonNode? c in t["cols"]!.AsArray())
        {
            int need = 11;
            foreach (JsonNode? p in c!["parts"]!.AsArray())
            {
                need += Int(p!["side"]) == me ? -Int(p["v"]) : Int(p["v"]);
            }

            Assert.Equal(Math.Clamp(need, 2, 20), Int(c["need"]));
        }

        // «Навалиться»: +2 here, −1 in the two others — the smaller «Надо» is the better one for the player.
        JsonArray press = t["orders"]!.AsArray().Single(x => Text(x!["kind"]) == "press")!["ifCol"]!.AsArray();
        for (int col = 0; col < 3; col++)
        {
            for (int c = 0; c < 3; c++)
            {
                Assert.Equal(Int(t["cols"]![c]!["need"]) + (c == col ? -2 : 1), Int(press[col]!["needs"]![c]));
            }
        }

        t = Send(t, new JsonObject { ["order"] = "auto", ["all"] = true });
        foreach (JsonNode? r in t["rounds"]!.AsArray())
        {
            foreach (JsonNode? roll in r!["rolls"]!.AsArray())
            {
                int kept = Int(roll!["kept"]);
                bool won = kept == 20 || (kept != 1 && kept >= Int(roll["need"]));
                Assert.Equal(won, Int(roll["winner"]) == me);
            }
        }
    }

    /// <summary>22 §8.1 step 1: «Надо 11+», and with the Фирд Беркшира of the Запас «Надо 8+» in the second round.</summary>
    [Fact]
    public void Winchester_ShowsElevenAndThenEight()
    {
        // A seed on which the first roll leaves no mark: the number is then exactly that of the tale.
        JsonNode t = Ask("sandbox_battle", new JsonObject { ["tale"] = "winchester_860", ["seed"] = CleanSeed });
        Assert.True(t["skirmish"]!.GetValue<bool>());
        Assert.Equal(11, Int(t["cols"]![0]!["need"]));
        Assert.Empty(t["hand"]!.AsArray());
        t = Send(t, Order("none"));
        JsonNode enter = t["reserve"]![0]!["ifEnter"]![0]!;
        Assert.Empty(t["cols"]![0]!["status"]!.AsArray());
        Assert.Equal(8, Int(enter["need"]));
        Assert.True(enter["freshOk"]!.GetValue<bool>());
        Assert.Contains("Беркшира", Text(t["tale"]!["hintRu"]), StringComparison.Ordinal);

        // What the first step has not opened is refused in words, and the battle stays as it was.
        JsonNode no = Send(t, new JsonObject { ["order"] = "brace", ["col"] = 0 });
        Assert.False(string.IsNullOrEmpty(Text(no["refusalRu"])));
        Assert.Equal(t["state"]!.ToJsonString(), no["state"]!.ToJsonString());
    }

    /// <summary>22 §2.4: with the columns almost even the row «Числом» stands with 0 and tells how much Мощь is lacking.</summary>
    [Fact]
    public void Numbers_OfZero_TellWhatIsLacking()
    {
        JsonNode t = Send(Start("trial"), new JsonObject { ["auto"] = true });
        int zero = 0;
        foreach (JsonNode? c in t["cols"]!.AsArray())
        {
            JsonNode row = c!["parts"]!.AsArray().Single(p => Text(p!["id"]) == "numbers")!;
            if (Int(row["v"]) == 0)
            {
                zero++;
                Assert.Equal(Int(t["me"]), Int(row["side"]));
                Assert.Matches(@"^\d+ против \d+\. Ещё \d+ Мощи нам — и станет \+1$", Text(row["hintRu"]));
            }
        }

        Assert.True(zero > 0, "no even column in the trial battle: take another");
    }

    /// <summary>22 §4.8: a Приём without a column ignores the column a page sends along, a wild one too; the kinds of the Приёмы have their names.</summary>
    [Fact]
    public void Card_WithoutAColumn_IgnoresTheColumn()
    {
        string[] kinds = { "Нажим", "Стойка", "Знак", "Сбор", "Залп", "Погоня" };
        bool played = false;
        for (int seed = 1; seed < 40 && !played; seed++)
        {
            JsonNode t = Ask("sandbox_battle", new JsonObject { ["tale"] = "trial", ["seed"] = seed });
            t = Send(t, new JsonObject { ["auto"] = true });
            Assert.All(t["hand"]!.AsArray(), h => Assert.Contains(Text(h!["templateRu"]), kinds));
            t = Send(t, Order("none"));
            t = Send(t, Order("none"));
            if (Text(t["phase"]) != "order" || !t["hand"]!.AsArray().Any(h => Text(h!["id"]) == "rally"))
            {
                continue;
            }

            played = true;
            foreach (int col in new[] { 7, 1, -5 })
            {
                JsonNode after = Send(t, new JsonObject { ["order"] = "card", ["card"] = "rally", ["col"] = col });
                Assert.Null(after["refusalRu"]);
                JsonNode mine = after["rounds"]![2]!["orders"]![Int(t["me"])]!;
                Assert.Equal("Вы: Собраться у стяга", Text(mine["textRu"]));
                Assert.Null(mine["col"]);
            }
        }

        Assert.True(played);
    }

    [Fact]
    public void Deploy_Preview_IsWhatTheTableShowsAfterwards()
    {
        JsonNode t = Start("trial");
        JsonNode auto = t["deploy"]!["auto"]!;
        var body = new JsonObject { ["cols"] = auto["cols"]!.DeepClone(), ["reserve"] = auto["reserve"]!.DeepClone() };

        // Swap the strongest cards of the wings.
        JsonArray left = body["cols"]![0]!.AsArray();
        JsonArray right = body["cols"]![2]!.AsArray();
        int a = Int(left[0]);
        left[0] = Int(right[0]);
        right[0] = a;
        var ask = (JsonObject)body.DeepClone();
        ask["state"] = t["state"]!.DeepClone();
        JsonNode p = JsonNode.Parse(Game.Value.Forecast("deploy_preview", ask.ToJsonString()))!;
        Assert.True(p["ok"]!.GetValue<bool>());
        JsonNode after = Send(t, body);
        Assert.Equal(Int(p["chance"]), Int(after["chance"]));
        for (int c = 0; c < 3; c++)
        {
            Assert.Equal(Int(p["cols"]![c]!["need"]), Int(after["cols"]![c]!["need"]));
        }

        var empty = new JsonObject { ["cols"] = new JsonArray(new JsonArray(), new JsonArray(), new JsonArray()), ["reserve"] = new JsonArray(), ["state"] = t["state"]!.DeepClone() };
        JsonNode bad = JsonNode.Parse(Game.Value.Forecast("deploy_preview", empty.ToJsonString()))!;
        Assert.False(bad["ok"]!.GetValue<bool>());
        Assert.False(string.IsNullOrEmpty(Text(bad["whyNotRu"])));
    }

    [Fact]
    public void Sandbox_DoesNotTouchWorld()
    {
        Session s = Session.Create(Content, Balance, new GameOptions());
        ulong before = s.World.ComputeHash();
        string state = s.State();
        foreach (string tale in new[] { "winchester_860", "trial" })
        {
            JsonNode t = JsonNode.Parse(s.Query("sandbox_battle", "{\"tale\":\"" + tale + "\"}"))!;
            if (Text(t["phase"]) == "deploy")
            {
                t = JsonNode.Parse(s.Query("sandbox_order", new JsonObject { ["state"] = t["state"]!.DeepClone(), ["auto"] = true }.ToJsonString()))!;
            }

            t = JsonNode.Parse(s.Query("sandbox_order", new JsonObject { ["state"] = t["state"]!.DeepClone(), ["order"] = "auto", ["all"] = true }.ToJsonString()))!;
            Assert.True(t["decided"]!.GetValue<bool>());
        }

        Assert.Equal(before, s.World.ComputeHash());
        Assert.Equal(state, s.State());
    }

    [Fact]
    public void BrokenRequests_AreAnsweredInWords()
    {
        Assert.NotNull(Ask("sandbox_battle", new JsonObject { ["tale"] = "nowhere" })["error"]);
        Assert.NotNull(Ask("sandbox_order", Order("none"))["error"]);
        JsonNode t = Start("trial");
        Assert.NotNull(Send(t, Order("none"))["refusalRu"]);
        Assert.NotNull(Send(t, new JsonObject { ["cols"] = new JsonArray(new JsonArray(0)), ["reserve"] = new JsonArray() })["refusalRu"]);
        t = Send(t, new JsonObject { ["auto"] = true });
        Assert.NotNull(Send(t, new JsonObject { ["order"] = "none", ["round"] = 2 })["refusalRu"]);
        Assert.NotNull(Send(t, new JsonObject { ["order"] = "card", ["card"] = "no_such", ["col"] = 0 })["refusalRu"]);
        Assert.NotNull(Send(t, new JsonObject { ["order"] = "unit", ["unit"] = 3, ["col"] = 0 })["refusalRu"]);
    }

    /// <summary>
    /// <c>docs/play/js/war/line/sample-battle.json</c> is the answer of the host on the default seed, not a drawing of it. Run
    /// with <c>MK_WRITE_SAMPLES=1</c> to write it anew after a change of the rules or of the contract.
    /// </summary>
    [Fact]
    public void Sample_IsTheAnswerOfTheHost()
    {
        var steps = new JsonArray();
        JsonNode Step(string note, string call, JsonObject args)
        {
            string text = call == "deploy_preview" ? Game.Value.Forecast(call, args.ToJsonString()) : Game.Value.Query(call, args.ToJsonString());
            JsonNode answer = JsonNode.Parse(text)!;
            steps.Add(new JsonObject { ["noteRu"] = note, ["call"] = call == "deploy_preview" ? "forecast" : "query", ["name"] = call, ["args"] = args.DeepClone(), ["response"] = answer.DeepClone() });
            return answer;
        }

        JsonObject With(JsonNode table, JsonObject body)
        {
            body["state"] = table["state"]!.DeepClone();
            return body;
        }

        JsonNode t = Step("Сказание: начало, первый Круг", "sandbox_battle", new JsonObject { ["tale"] = "winchester_860" });
        t = Step("Сказание: «Бросить» без Наказа", "sandbox_order", With(t, new JsonObject { ["round"] = 0, ["order"] = "none" }));
        t = Step("Сказание: Фирд Беркшира в бой", "sandbox_order", With(t, new JsonObject { ["round"] = 1, ["order"] = "unit", ["unit"] = Int(t["reserve"]![0]!["id"]), ["col"] = 0 }));
        if (Text(t["phase"]) == "order")
        {
            Step("Сказание: последний бросок и итог", "sandbox_order", With(t, new JsonObject { ["round"] = 2, ["order"] = "none" }));
        }

        t = Step("Проба боя: расстановка", "sandbox_battle", new JsonObject { ["tale"] = "trial" });
        JsonNode auto = t["deploy"]!["auto"]!;
        Step("Прогноз строя, пока игрок двигает карты", "deploy_preview", With(t, new JsonObject { ["cols"] = auto["cols"]!.DeepClone(), ["reserve"] = auto["reserve"]!.DeepClone() }));
        t = Step("Строй подтверждён (как поставил воевода)", "sandbox_order", With(t, new JsonObject { ["auto"] = true }));
        Step("Отказ: Наказ не к этому Кругу", "sandbox_order", With(t, new JsonObject { ["round"] = 2, ["order"] = "none" }));
        t = Step("«Навалиться» в Середине", "sandbox_order", With(t, new JsonObject { ["round"] = 0, ["order"] = "press", ["col"] = 1 }));
        Step("Остальное решает воевода; итог", "sandbox_order", With(t, new JsonObject { ["order"] = "auto", ["all"] = true }));

        string path = Path.Combine(SessionTests.RepoRoot, "docs", "play", "js", "war", "line", "sample-battle.json");
        string now = new JsonObject { ["seed"] = "867", ["steps"] = steps }.ToJsonString(Pretty).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        if (Environment.GetEnvironmentVariable("MK_WRITE_SAMPLES") == "1")
        {
            File.WriteAllText(path, now, new UTF8Encoding(false));
        }

        Assert.Equal(File.ReadAllText(path), now);
    }
}
