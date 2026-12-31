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
            "roundEnds", "chance", "chanceTextRu", "tiles", "sides", "cols", "reserve", "orders", "hand", "deploy", "rounds", "canRetreat", "decided", "winner", "report", "tale", "help", "state",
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
            AddsUp(c!, me);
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
                AddsUp(roll!, me);
                int kept = Int(roll!["kept"]);
                bool won = kept == 20 || (kept != 1 && kept >= Int(roll["need"]));
                Assert.Equal(won, Int(roll["winner"]) == me);
            }
        }
    }

    // The base first; the dNeed of all the lines add up to «Надо»; the line of a side shifts it by its own v, ours down; the bound is named.
    private static void AddsUp(JsonNode at, int me)
    {
        JsonArray parts = at["parts"]!.AsArray();
        Assert.Equal("base", Text(parts[0]!["id"]));
        Assert.Null(parts[0]!["side"]);
        Assert.Equal(11, Int(parts[0]!["v"]));
        Assert.Equal(Int(at["need"]), parts.Sum(p => Int(p!["dNeed"])));
        int free = 0;
        foreach (JsonNode? p in parts)
        {
            int v = Int(p!["v"]);
            bool clamp = Text(p["id"]) == "clamp";
            Assert.Equal(p["side"] == null ? v : Int(p["side"]) == me ? -v : v, Int(p["dNeed"]));
            Assert.True(!clamp || (p["side"] == null && v != 0));
            free += clamp ? 0 : Int(p["dNeed"]);
        }

        Assert.Equal(Math.Clamp(free, 2, 20), Int(at["need"]));
    }

    /// <summary>
    /// The lines of a roll are those of the moment of the roll — with the Наказы of both sides; over many battles «Надо» meets its
    /// bound somewhere and says so, and nat has its three values.
    /// </summary>
    [Fact]
    public void Rolls_CarryTheirOwnLines()
    {
        var ids = new HashSet<string>();
        var nats = new HashSet<int>();
        for (int seed = 1; seed <= 60; seed++)
        {
            JsonNode t = Ask("sandbox_battle", new JsonObject { ["tale"] = "trial", ["seed"] = seed });
            int me = Int(t["me"]);

            // In every other battle a lone weak card stands on each wing and the centre presses: there «Надо» goes beyond its bound.
            JsonNode mineAll = t["deploy"]!["auto"]!;
            int[] cards = mineAll["cols"]!.AsArray().SelectMany(c => c!.AsArray()).Concat(mineAll["reserve"]!.AsArray()).Select(Int).Order().ToArray();
            int[] alone = { cards[5], cards[6] };
            JsonArray Col(IEnumerable<int> of) => new(of.Select(i => (JsonNode)i).ToArray());
            t = Send(t, seed % 2 == 0
                ? new JsonObject { ["auto"] = true }
                : new JsonObject { ["cols"] = new JsonArray(Col(alone.Take(1)), Col(cards.Except(alone)), Col(alone.Skip(1))), ["reserve"] = new JsonArray() });
            Assert.Null(t["refusalRu"]);
            for (int round = 0; seed % 2 != 0 && round < 3 && Text(t["phase"]) == "order"; round++)
            {
                t = Send(t, new JsonObject { ["order"] = "press", ["col"] = 1 });
            }

            t = Text(t["phase"]) == "done" ? t : Send(t, new JsonObject { ["order"] = "auto", ["all"] = true });
            foreach (JsonNode? r in t["rounds"]!.AsArray())
            {
                JsonNode mine = r!["orders"]!.AsArray().Single(x => Int(x!["side"]) == me)!;
                foreach (JsonNode? roll in r["rolls"]!.AsArray())
                {
                    AddsUp(roll!, me);
                    JsonArray parts = roll!["parts"]!.AsArray();
                    ids.UnionWith(parts.Select(p => Text(p!["id"])));
                    Assert.DoesNotContain("и станет", parts.ToJsonString(Pretty), StringComparison.Ordinal);
                    bool press = Text(mine["kind"]) == "press";
                    Assert.Equal(press, parts.Any(p => Text(p!["id"]) == "press" && Int(p["side"]) == me));
                    if (roll["nat"] is JsonNode nat)
                    {
                        nats.Add(Int(nat));
                        Assert.Equal(Int(roll["kept"]), Int(nat));
                    }
                }
            }
        }

        Assert.Contains("fresh", ids);
        Assert.Contains("clamp", ids);
        Assert.Equal(new[] { 1, 20 }, nats.Order());
    }

    /// <summary>«Ещё раз»: the same seed is the same battle, another seed — other dice.</summary>
    [Fact]
    public void AnotherSeed_IsAnotherBattle()
    {
        string Dice(string tale, int seed)
        {
            JsonNode t = Ask("sandbox_battle", new JsonObject { ["tale"] = tale, ["seed"] = seed });
            if (Text(t["phase"]) == "deploy")
            {
                t = Send(t, new JsonObject { ["auto"] = true });
            }

            t = Send(t, new JsonObject { ["order"] = "auto", ["all"] = true });
            return string.Join(";", t["rounds"]!.AsArray().SelectMany(r => r!["rolls"]!.AsArray()).Select(r => r!["dice"]!.ToJsonString()));
        }

        foreach (string tale in new[] { "winchester_860", "trial" })
        {
            Assert.Equal(Dice(tale, 1), Dice(tale, 1));
            Assert.Equal(12, Enumerable.Range(1, 12).Select(i => Dice(tale, i)).Distinct().Count());
        }
    }

    /// <summary>The words of the tale and of «Как играть» come from the host: pictures that exist, a hint for every round, with the Запас and without.</summary>
    [Fact]
    public void Tale_BringsItsScenesHintsAndHelp()
    {
        string pictures = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "docs", "play", "art", "paint", "manifest.json"));
        JsonNode t = Start("winchester_860");
        JsonArray scenes = t["tale"]!["scenes"]!.AsArray();
        Assert.Equal(new[] { "t-860-ships", "t-860-fyrds" }, scenes.Select(s => Text(s!["art"])));
        Assert.All(scenes, s => Assert.Contains("\"" + Text(s!["art"]) + "\"", pictures, StringComparison.Ordinal));
        Assert.All(scenes, s => Assert.All(new[] { "titleRu", "textRu", "sourceRu" }, k => Assert.False(string.IsNullOrEmpty(Text(s![k])))));

        foreach (int enterAt in new[] { 0, 1, 9 })
        {
            // A battle that comes to the last round.
            bool full = false;
            for (int seed = 1; seed < 60 && !full; seed++)
            {
                t = Ask("sandbox_battle", new JsonObject { ["tale"] = "winchester_860", ["seed"] = seed });
                int hints = 0;
                while (Text(t["phase"]) == "order")
                {
                    Assert.False(string.IsNullOrEmpty(Text(t["tale"]!["hintRu"])));
                    hints++;
                    t = Send(t, Int(t["round"]) == enterAt ? new JsonObject { ["order"] = "unit", ["unit"] = Int(t["reserve"]![0]!["id"]), ["col"] = 0 } : Order("none"));
                }

                full = hints == 3;
            }

            Assert.True(full);
        }

        // The first step tells only what it has opened; the full battle — everything.
        string[] few = t["help"]!.AsArray().Select(h => Text(h!["id"])).ToArray();
        string[] all = Start("trial")["help"]!.AsArray().Select(h => Text(h!["id"])).ToArray();
        Assert.Contains("need", few);
        Assert.DoesNotContain("press", few);
        Assert.Contains("press", all);
        Assert.True(all.Length > few.Length);
    }

    /// <summary>22 §12.2: the result has its picture and the losses of both sides; the portrait is a person of the pack or null.</summary>
    [Fact]
    public void Report_HasPictureAndLosses()
    {
        var arts = new HashSet<string>();
        for (int seed = 1; seed <= 20; seed++)
        {
            JsonNode t = Send(Ask("sandbox_battle", new JsonObject { ["tale"] = "trial", ["seed"] = seed }), new JsonObject { ["auto"] = true });
            t = Send(t, new JsonObject { ["order"] = "auto", ["all"] = true });
            JsonNode r = t["report"]!;
            bool won = r["won"]!.GetValue<bool>();
            Assert.Equal(won ? "res-field-held" : "res-field-lost", Text(r["art"]));
            arts.Add(Text(r["art"]));
            JsonArray sides = r["sides"]!.AsArray();
            Assert.Equal(2, sides.Count);
            for (int side = 0; side < 2; side++)
            {
                JsonNode s = sides[side]!;
                Assert.Equal(side, Int(s["side"]));
                Assert.Equal(Int(s["lost"]), Int(s["before"]) - Int(s["after"]));
                Assert.Equal(Int(s["lost"]), s["units"]!.AsArray().Sum(u => Int(u!["lost"])));
                Assert.InRange(Int(s["lossPct"]), side == Int(t["winner"]) ? 6 : 20, side == Int(t["winner"]) ? 20 : 60);
            }
        }

        Assert.Equal(2, arts.Count);
        JsonNode w = Start("winchester_860");
        JsonNode osric = w["cols"]![0]!["units"]!.AsArray().Single(u => Int(u!["side"]) == 1)!["leader"]!;
        Assert.Equal("Осрик", Text(osric["nameRu"]));
        Assert.Null(osric["portrait"]);
        Assert.Equal("ch.aethelwulf_brk", Text(w["reserve"]![0]!["leader"]!["portrait"]));
        Assert.Equal("ch.imar", Text(Start("trial")["sides"]![0]!["lead"]!["portrait"]));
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

    /// <summary>A sign that a Приём has given is named in the roll with its cause; a roll of one die has neither.</summary>
    [Fact]
    public void Roll_NamesItsSignAndTheCause()
    {
        int blessed = 0;
        for (int seed = 1; seed < 80 && blessed < 3; seed++)
        {
            JsonNode t = Send(Ask("sandbox_battle", new JsonObject { ["tale"] = "trial", ["seed"] = seed }), new JsonObject { ["auto"] = true });
            t = Send(t, Order("none"));
            if (Text(t["phase"]) != "order" || !t["hand"]!.AsArray().Any(h => Text(h!["id"]) == "blessing"))
            {
                continue;
            }

            t = Send(t, new JsonObject { ["order"] = "card", ["card"] = "blessing", ["col"] = 1 });
            foreach (JsonNode? roll in t["rounds"]!.AsArray().SelectMany(r => r!["rolls"]!.AsArray()))
            {
                Assert.Equal(Int(roll!["sign"]) != 0, roll["dice"]!.AsArray().Count == 2);
                Assert.Equal(Int(roll["sign"]) == 0, roll["signRu"] == null);
                Assert.Equal(Int(roll["sign"]) == 0, roll["signWhyRu"] == null);
            }

            JsonNode mine = t["rounds"]![1]!["rolls"]![1]!;
            if (Int(mine["sign"]) == 1)
            {
                blessed++;
                Assert.Equal("Благой знак", Text(mine["signRu"]));
                Assert.Contains("Благословение епископа", Text(mine["signWhyRu"]), StringComparison.Ordinal);
            }
        }

        Assert.Equal(3, blessed);
    }

    /// <summary>22 §4.9–4.10: the report says why the battle ended so — all four ways, each true to the numbers beside it.</summary>
    [Fact]
    public void Report_SaysWhyTheBattleEnded()
    {
        var ends = new HashSet<string>();
        for (int seed = 1; seed <= 200; seed++)
        {
            JsonNode t = Send(Ask("sandbox_battle", new JsonObject { ["tale"] = "trial", ["seed"] = seed }), new JsonObject { ["auto"] = true });
            if (seed == 1)
            {
                Assert.Equal("Проба боя", Text(t["titleShortRu"]));
                Assert.Equal("Отступить можно не раньше Круга: Сеча", Text(Send(t, Order("retreat"))["refusalRu"]));
                Assert.False(t["sides"]![0]!["lead"]!.AsObject().ContainsKey("col"));
                Assert.True(t["sides"]![1]!["lead"]!.AsObject().ContainsKey("col"));
            }

            if (seed % 10 == 0)
            {
                t = Send(t, Order("none"));
                t = Text(t["phase"]) == "order" ? Send(t, Order("retreat")) : t;
            }

            t = Text(t["phase"]) == "order" ? Send(t, new JsonObject { ["order"] = "auto", ["all"] = true }) : t;
            JsonNode r = t["report"]!;
            int ours = Int(t["sides"]![1]!["morale"]);
            int theirs = Int(t["sides"]![0]!["morale"]);
            bool won = r["won"]!.GetValue<bool>();
            string end = Text(r["end"]);
            ends.Add(end);
            Assert.False(string.IsNullOrEmpty(Text(r["endRu"])));
            Assert.Equal(won, r["lossRu"] == null);
            Assert.True(end switch
            {
                "tie" => ours == theirs && ours > 0 && won,
                "morale" => ours > 0 && theirs > 0 && (won ? ours > theirs : theirs > ours),
                "broken" => won ? theirs <= 0 : ours <= 0,
                _ => !won,
            });
        }

        Assert.Equal(new[] { "broken", "morale", "retreat", "tie" }, ends.Order());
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
        Assert.Matches(@"^Удержим поле в \d+ случа(е|ях) из 100$", Text(p["chanceTextRu"]));
        Assert.All(p["cols"]!.AsArray(), c => AddsUp(c!, Int(t["me"])));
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
