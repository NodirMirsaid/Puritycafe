using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MK.Core.Entities;
using MK.Play;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>
/// 23 §7.3, §9 (И1б-Play): «Строй и Круг» as the page sees it — the строй on the sheet of an army and its preview, the table that
/// opens in the строй of the player, the Готовые строи with their chances, the advice of the commander, the commands 72 and 65.
/// </summary>
public class ArrayHostTests
{
    private const int Seed = 901; // a war with allies on our side and battles on three Колонны
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static int Int(JsonNode? n) => n!.GetValue<int>();

    private static string Text(JsonNode? n) => n!.GetValue<string>();

    private static bool Flag(JsonNode? n) => n!.GetValue<bool>();

    private static JsonNode Q(Session s, string view, string args = "{}") => JsonNode.Parse(s.Query(view, args))!;

    private static JsonNode F(Session s, string kind, JsonObject args) => JsonNode.Parse(s.Forecast(kind, args.ToJsonString()))!;

    private static JsonNode Submit(Session s, JsonObject cmd) => JsonNode.Parse(s.Submit(cmd.ToJsonString()))!;

    private static JsonObject Army(ArmyId id) => new() { ["army"] = id.Packed.ToString(CultureInfo.InvariantCulture) };

    private static JsonNode Sheet(Session s, ArmyId id) => Q(s, "army", "{\"id\":\"" + id.Packed + "\"}");

    private static int[] Ids(JsonNode? list) => list!.AsArray().Select(Int).ToArray();

    private static string Line(JsonNode at) => at["cols"]!.ToJsonString() + at["reserve"]!.ToJsonString();

    private static JsonObject Cards(JsonNode at, JsonObject into)
    {
        into["cols"] = at["cols"]!.DeepClone();
        into["reserve"] = at["reserve"]!.DeepClone();
        return into;
    }

    private static List<ArmyId> Own(Session s)
    {
        var list = new List<ArmyId>();
        foreach (ArmyId id in s.World.Armies)
        {
            if (s.World.Armies.Get(id).Owner == s.Player)
            {
                list.Add(id);
            }
        }

        return list;
    }

    // Another строй of the same cards: the last card of the fullest Колонна goes to the next one; of three cards — the wings change places.
    private static JsonObject Moved(JsonNode at)
    {
        JsonObject o = Cards(at, new JsonObject());
        List<JsonArray> cols = o["cols"]!.AsArray().Select(c => c!.AsArray()).ToList();
        int from = cols.FindIndex(c => c.Count == cols.Max(x => x.Count));
        if (cols[from].Count > 1)
        {
            int card = Int(cols[from][^1]);
            cols[from].RemoveAt(cols[from].Count - 1);
            cols[(from + 1) % cols.Count].Add(card);
        }
        else
        {
            int card = Int(cols[0][0]);
            cols[0][0] = Int(cols[2][0]);
            cols[2][0] = card;
        }

        return o;
    }

    // The war of the seed; every day `look` sees the open tables before the orders go out, until it says that is enough.
    private static Session War(int seed, Func<WarReplayTests.Play, JsonNode, bool> look, bool byHand = false, int step = -1)
    {
        Session s = SessionTests.NewGame((ulong)seed);
        bool found = false;
        WarReplayTests.Play? p = null;
        p = new WarReplayTests.Play(s, seed) { Hold = b => found |= look(p!, JsonNode.Parse(b.GetRawText())!) };
        p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
        if (step >= 0)
        {
            p.Submit("{\"kind\":\"set_battle_step\",\"step\":" + step + "}");
        }

        p.Advance(1);
        p.Submit("{\"kind\":\"raise_army\"}");
        p.Advance(1);
        for (int i = 0; i < 2500 && !found && !s.GameOver; i++)
        {
            if (byHand)
            {
                foreach (ArmyId id in Own(s))
                {
                    JsonNode a = Sheet(s, id)["array"]!;
                    if (Flag(a["canEdit"]) && a["formation"] != null && a["cols"]!.AsArray().All(c => c!.AsArray().Count > 0))
                    {
                        JsonObject cmd = Army(id);
                        cmd["kind"] = "set_array";
                        Assert.Equal("queued", Text(Submit(s, Cards(Moved(a), cmd))["status"]));
                    }
                }
            }

            if (!p.PlayRounds() && !found)
            {
                p.March();
                p.Advance(1);
            }
        }

        Assert.True(found, "the scene has not come in the whole war: take another seed");
        return s;
    }

    private static bool OnThree(JsonNode b) => Int(b["columns"]) == 3 && Text(b["phase"]) == "deploy";

    private static IEnumerable<JsonNode> OwnCards(JsonNode b)
        => b["cols"]!.AsArray().SelectMany(c => c!["units"]!.AsArray()).Concat(b["reserve"]!.AsArray()).Select(u => u!).Where(u => Int(u["side"]) == Int(b["me"]));

    private static JsonNode? Table(Session s, int id) => Q(s, "battles").AsArray().SingleOrDefault(b => Int(b!["id"]) == id);

    // A fresh game with an army of several cards at home.
    private static Session Raised(out ArmyId army)
    {
        Session s = SessionTests.NewGame(Seed);
        s.Advance(1);
        s.Submit("{\"kind\":\"declare_war\",\"cb\":\"" + Cb(s, out string target) + "\",\"target\":\"" + target + "\"}");
        ArmyId found = ArmyId.None;
        bool called = false;
        for (int i = 0; i < 120 && found.IsNone; i++)
        {
            s.Advance(1);
            called = called || Text(Submit(s, new JsonObject { ["kind"] = "raise_army", ["who"] = "all" })["status"]) == "queued";
            foreach (ArmyId id in Own(s).Where(x => s.World.Wars.Units.Count(u => u.Army == x) >= 6 && s.World.Armies.Get(x).State == ArmyState.Idle))
            {
                found = id;
            }
        }

        Assert.True(called);
        Assert.False(found.IsNone);
        army = found;
        return s;
    }

    private static string Cb(Session s, out string target)
    {
        target = SessionTests.FirstDeclarable(s, out string cb);
        return cb;
    }

    // ------------------------------------------------------------------ the sheet

    /// <summary>23 §4.2: the letter of a source never stands without the words that the строй itself is a convention of the game.</summary>
    [Fact]
    public void ArrayView_HasSourceLine()
    {
        Session s = Raised(out ArmyId army);
        JsonNode a = Sheet(s, army)["array"]!;
        Assert.True(Flag(a["canEdit"]));
        Assert.Null(a["whyNotRu"]);
        Assert.Equal("even", Text(a["formation"]));
        Assert.Equal(3, a["colsPower"]!.AsArray().Count);
        int[] cards = s.World.Wars.Units.Where(u => u.Army == army).Select(u => u.Id).Order().ToArray();
        JsonArray forms = a["formations"]!.AsArray();
        Assert.Equal(s.Balance.War!.Line!.Formations.Select(f => f.Id), forms.Select(f => Text(f!["id"])));
        foreach (JsonNode? f in forms)
        {
            Assert.Contains("условность игры", Text(f!["sourceRu"]), StringComparison.Ordinal);
            Assert.Contains("[проверить]", Text(f["sourceRu"]), StringComparison.Ordinal);
            Assert.Matches("^[А-ЯЁ]", Text(f["textRu"]));
            Assert.True(Flag(f["ok"]));
            Assert.Equal(cards, f["cols"]!.AsArray().SelectMany(Ids).Concat(Ids(f["reserve"])).Order());
        }

        Assert.Equal(Line(forms[0]!), Line(a));

        // Somebody else's army has no строй to show.
        foreach (ArmyId id in s.World.Armies)
        {
            if (s.World.Armies.Get(id).Owner != s.Player)
            {
                Assert.Null(Sheet(s, id)["array"]);
            }
        }

        // The table says the same of its строи.
        War(Seed, (_, b) =>
        {
            if (!OnThree(b))
            {
                return false;
            }

            Assert.All(b["deploy"]!["formations"]!.AsArray(), f => Assert.Contains("условность игры", Text(f!["sourceRu"]), StringComparison.Ordinal));
            return true;
        });
    }

    /// <summary>23 §7.3: the preview answers what the command would do, spends nothing and says in Russian why not.</summary>
    [Fact]
    public void ArrayPreview_IsTheAnswerOfTheCommand()
    {
        Session s = Raised(out ArmyId army);
        JsonNode a = Sheet(s, army)["array"]!;
        ulong before = s.World.ComputeHash();
        JsonObject cmd = Cards(Moved(a), Army(army));
        JsonNode p = F(s, "array_preview", cmd);
        Assert.True(Flag(p["ok"]));
        Assert.Null(p["whyNotRu"]);
        Assert.NotEqual(Line(a), Line(p));
        Assert.Equal(cmd["cols"]!.AsArray().Select(c => string.Join(",", Ids(c).Order())), p["cols"]!.AsArray().Select(c => string.Join(",", Ids(c).Order())));

        JsonObject form = Army(army);
        form["formation"] = "boar";
        JsonNode boar = F(s, "array_preview", form);
        Assert.Equal(Line(a["formations"]!.AsArray().Single(f => Text(f!["id"]) == "boar")!), Line(boar));

        void No(JsonObject args, string why)
        {
            JsonNode no = F(s, "array_preview", args);
            Assert.False(Flag(no["ok"]));
            Assert.Equal(why, Text(no["whyNotRu"]));
            Assert.Null(no["cols"]);
            Assert.Null(no["reserve"]);
            Assert.Null(no["colsPower"]);
            args["kind"] = "set_array";
            JsonNode r = Submit(s, args);
            Assert.Equal("rejected", Text(r["status"]));
            Assert.Equal(why, Text(r["reason"]));
        }

        int[] all = a["cols"]!.AsArray().SelectMany(Ids).Concat(Ids(a["reserve"])).ToArray();
        JsonObject By(int[] l, int[] m, int[] r, int[] res)
        {
            JsonObject o = Army(army);
            o["cols"] = new JsonArray(new[] { l, m, r }.Select(c => (JsonNode)new JsonArray(c.Select(x => (JsonNode)x).ToArray())).ToArray());
            o["reserve"] = new JsonArray(res.Select(x => (JsonNode)x).ToArray());
            return o;
        }

        No(By(all[..1], Array.Empty<int>(), all[1..], Array.Empty<int>()), "В каждой Колонне нужна хотя бы одна карта");
        No(By(all[..1], all[1..2], new[] { all[0] }, Array.Empty<int>()), "Одна карта поставлена дважды");
        No(By(all[..1], all[1..2], new[] { 999999 }, Array.Empty<int>()), "Это карта другого войска");

        // The limits of the Запас are named by the numbers of the rules.
        LineRules line = s.Balance.War!.Line!;
        int[] weak = s.World.Wars.Units.Where(u => u.Army == army).OrderBy(u => u.Men).Select(u => u.Id).ToArray();
        int many = line.ReserveMaxCards + 1;
        Assert.True(weak.Length >= many + 3);
        No(By(new[] { weak[^1] }, new[] { weak[^2] }, weak[many..^2], weak[..many]), "В Запасе не больше " + line.ReserveMaxCards + " карт");

        JsonObject unknown = Army(army);
        unknown["formation"] = "wedge";
        No(unknown, "Такого строя нет");
        Assert.False(Flag(F(s, "array_preview", Army(army))["ok"]));
        Assert.Equal(before, s.World.ComputeHash());
    }

    /// <summary>Every refusal of the commands 72 and 65 has words of its own, and none of them carries a number the rules did not give.</summary>
    [Theory]
    [InlineData("the line is changed at the table", "Войско в бою: строй меняют на столе")]
    [InlineData("unknown formation", "Такого строя нет")]
    [InlineData("too few cards for the formation two_hosts", "Для этого строя мало карт")]
    [InlineData("the formation is for the defence", "Этот строй — для обороны")]
    [InlineData("no high ground for the formation", "На этом поле нет высоты")]
    [InlineData("no formation in a skirmish", "В Стычке строя нет")]
    [InlineData("army belongs to another ruler", "Это не ваше войско")]
    [InlineData("army does not exist", "Этого войска больше нет")]
    [InlineData("a column is empty", "В каждой Колонне нужна хотя бы одна карта")]
    [InlineData("the reserve is too strong", "В Запасе слишком много Мощи войска")]
    public void Refusals_AreRussian(string code, string ru)
    {
        Assert.Equal(ru, Ru.Reason(code));
    }

    /// <summary>A small host: «Два полка» names the number of cards it needs — the one of the rules, in words.</summary>
    [Fact]
    public void FewCards_AreNamedByTheRules()
    {
        Session s = Raised(out ArmyId army);
        int[] cards = s.World.Wars.Units.Where(u => u.Army == army).Select(u => u.Id).ToArray();
        int min = s.Balance.War!.Line!.Formations.Single(f => f.Id == "two_hosts").MinCards;
        Assert.Equal(4, min);
        s.World.Wars.Units.RemoveAll(u => u.Army == army && !cards.Take(min - 1).Contains(u.Id));
        JsonNode two = Sheet(s, army)["array"]!["formations"]!.AsArray().Single(f => Text(f!["id"]) == "two_hosts")!;
        Assert.False(Flag(two["ok"]));
        Assert.Equal("Для строя «Два полка» нужно не меньше четырёх карт", Text(two["whyNotRu"]));
        Assert.Null(two["cols"]);
        Assert.Empty(two["reserve"]!.AsArray());
        JsonObject cmd = Army(army);
        cmd["kind"] = "set_array";
        cmd["formation"] = "two_hosts";
        Assert.Equal(Text(two["whyNotRu"]), Text(Submit(s, cmd)["reason"]));
    }

    // ------------------------------------------------------------------ the commands, there and back

    /// <summary>Command 72 by hand and by name: the sheet shows it the next day, the journal of the engine and the save replay it.</summary>
    [Fact]
    public void SetArray_RoundTrips()
    {
        Session s = Raised(out ArmyId army);
        JsonObject cmd = Cards(Moved(Sheet(s, army)["array"]!), Army(army));
        JsonNode p = F(s, "array_preview", cmd);
        cmd["kind"] = "set_array";
        Assert.Equal("SetArray", Text(Submit(s, cmd)["kind"]));
        s.Advance(1);
        JsonNode a = Sheet(s, army)["array"]!;
        Assert.Null(a["formation"]);
        Assert.Equal(Line(p), Line(a));
        Assert.Equal(p["colsPower"]!.ToJsonString(), a["colsPower"]!.ToJsonString());
        Assert.Equal(ArmyRow.ManualFormation, s.World.Armies.Get(army).Formation);
        Reloads(s);

        JsonObject boar = Army(army);
        boar["kind"] = "set_array";
        boar["formation"] = "boar";
        Assert.Equal("queued", Text(Submit(s, boar)["status"]));
        s.Advance(1);
        Assert.Equal("boar", Text(Sheet(s, army)["array"]!["formation"]));
        Reloads(s);

        // The line of the engine journal is the command again.
        string[] lines = s.Sim.Journal.ToText().Split('\n').Where(l => l.Contains(" SetArray ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, lines.Length);
        Assert.Contains("cols=", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("formation=boar", lines[1], StringComparison.Ordinal);
    }

    /// <summary>Command 65 with a Готовый строй and with «Запомнить строй»: the table takes the line, the army keeps it, the save replays it.</summary>
    [Fact]
    public void BattleDeploy_FormationAndRemember_RoundTrip()
    {
        int id = -1;
        JsonNode? t = null;
        Session s = War(Seed, (_, b) =>
        {
            t = OnThree(b) ? b : t;
            id = OnThree(b) ? Int(b["id"]) : id;
            return OnThree(b);
        });
        JsonNode boar = t!["deploy"]!["formations"]!.AsArray().Single(f => Text(f!["id"]) == "boar")!;
        ArmyId[] own = OwnArmiesOf(s, id);

        // The page sends the cards along with the name: the name wins.
        var cmd = new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["formation"] = "boar", ["cols"] = boar["cols"]!.DeepClone(), ["reserve"] = boar["reserve"]!.DeepClone(), ["remember"] = true };
        Assert.Equal("queued", Text(Submit(s, cmd)["status"]));
        s.Advance(1);
        JsonNode now = Table(s, id)!;
        Assert.Equal("order", Text(now["phase"]));
        Assert.Equal(Int(boar["chance"]), Int(now["chance"]));
        for (int c = 0; c < 3; c++)
        {
            Assert.Equal(Ids(boar["cols"]![c]).Order(), now["cols"]![c]!["units"]!.AsArray().Where(u => Int(u!["side"]) == Int(now["me"])).Select(u => Int(u!["id"])).Order());
        }

        Assert.All(own, a => Assert.Equal("boar", Text(Sheet(s, a)["array"]!["formation"])));
        Assert.Contains("formation=boar remember=1", s.Sim.Journal.ToText(), StringComparison.Ordinal);
        Reloads(s);

        // While the battle goes on the строй is changed at the table.
        JsonNode sheet = Sheet(s, own[0])["array"]!;
        Assert.False(Flag(sheet["canEdit"]));
        Assert.Equal("Войско в бою: строй меняют на столе", Text(sheet["whyNotRu"]));
    }

    private static ArmyId[] OwnArmiesOf(Session s, int battle)
        => s.World.Wars.Ext.Attack.BattleArmies.Where(x => x.Battle == battle && s.World.Armies.Get(x.Army).Owner == s.Player).Select(x => x.Army).ToArray();

    private static void Reloads(Session s)
    {
        Session l = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), s.Save(), out bool ok);
        Assert.True(ok, "the save with the строй does not replay");
        Assert.False(l.LoadedOldRules);
        Assert.Equal(s.World.ComputeHash(), l.World.ComputeHash());
    }

    // ------------------------------------------------------------------ the table

    /// <summary>
    /// 23 §4.1: the table opens in the строй of the player; the number on every строй is the number of its preview and of the
    /// table that takes it; a строй much worse than the commander's says so; the allies are marked and are not remembered.
    /// </summary>
    [Fact]
    public void Deploy_OpensInTheStroyOfThePlayer_AndEveryChanceIsThePreview()
    {
        int tables = 0;
        int allies = 0;
        int warned = 0;
        War(Seed, (p, b) =>
        {
            Session s = p.A;
            JsonNode d = b["deploy"]!;
            if (Text(b["phase"]) != "deploy")
            {
                Assert.False(d.AsObject().ContainsKey("mine"));
                return false;
            }

            int id = Int(b["id"]);
            ArmyId[] own = OwnArmiesOf(s, id);
            foreach (JsonNode u in OwnCards(b))
            {
                bool mine = own.Contains(s.World.Wars.Units.Single(x => x.Id == Int(u["id"])).Army);
                Assert.Equal(!mine, Flag(u["ally"]));
                Assert.Equal(mine && Int(b["columns"]) == 3, Flag(u["canRemember"]));
                allies += mine ? 0 : 1;
            }

            Assert.Equal(Line(d["auto"]!), Line(d["adviser"]!));
            for (int c = 0; c < Int(b["columns"]); c++)
            {
                Assert.Equal(Ids(d["mine"]!["cols"]![c]).Order(), b["cols"]![c]!["units"]!.AsArray().Where(u => Int(u!["side"]) == Int(b["me"])).Select(u => Int(u!["id"])).Order());
            }

            if (Int(b["columns"]) == 1)
            {
                Assert.Empty(d["formations"]!.AsArray());
                Assert.Null(d["mine"]!["formation"]);
                Assert.Null(d["worstRu"]);
                JsonNode no = F(s, "deploy_preview", new JsonObject { ["battle"] = id, ["formation"] = "even" });
                Assert.Equal("В Стычке строя нет", Text(no["whyNotRu"]));
                return false;
            }

            tables++;
            int advised = Int(d["adviser"]!["chance"]);
            bool keep = Line(d["mine"]!) == Line(d["adviser"]!);
            Assert.Equal("Совет воеводы: " + (keep ? "оставить этот строй — " : "его строй — ") + advised + " из 100", Text(d["adviser"]!["textRu"]));
            Assert.True(advised >= Int(b["chance"]), "the advice is worse than what stands: " + advised + " < " + Int(b["chance"]));
            Assert.Equal(advised, Int(F(s, "deploy_preview", new JsonObject { ["battle"] = id, ["auto"] = true })["chance"]));
            Assert.StartsWith("Слабее всего ", Text(d["worstRu"]));
            byte formation = s.World.Armies.Get(own.OrderByDescending(a => s.World.Armies.Get(a).Men).ThenBy(a => a.Packed).First()).Formation;
            Assert.Equal(ArmyRow.ManualFormation, formation);
            Assert.Null(d["mine"]!["formation"]);
            foreach (JsonNode? f in d["formations"]!.AsArray())
            {
                JsonNode pv = F(s, "deploy_preview", new JsonObject { ["battle"] = id, ["formation"] = Text(f!["id"]) });
                Assert.Equal(Flag(f["ok"]), Flag(pv["ok"]));
                if (!Flag(f["ok"]))
                {
                    Assert.Equal(Text(f["whyNotRu"]), Text(pv["whyNotRu"]));
                    continue;
                }

                Assert.Equal(Int(f["chance"]), Int(pv["chance"]));
                Assert.Equal(3, pv["colsPower"]!.AsArray().Count);
                int worse = advised - Int(f["chance"]);
                warned += f["warnRu"] == null ? 0 : 1;
                Assert.Equal(worse > s.Balance.War!.Line!.FormationWarnPoints ? "на " + worse + " хуже, чем у воеводы" : null, f["warnRu"]?.GetValue<string>());
            }

            return tables >= 4 && allies > 0;
        }, byHand: true);
        Assert.True(tables >= 4);
    }

    /// <summary>23 §4.1 п. 10: the line is open at the first step — the строй stands, the Наказы the step has not opened stay closed.</summary>
    [Fact]
    public void Deploy_IsOpenAtStepZero()
    {
        JsonNode? t = null;
        Session s = War(Seed, (_, b) =>
        {
            t = OnThree(b) ? b : t;
            return OnThree(b);
        }, step: 0);
        Assert.Equal(0, Int(t!["step"]));
        Assert.True(Flag(t["deploy"]!["canEdit"]));
        Assert.Equal("even", Text(t["deploy"]!["mine"]!["formation"]));
        Assert.Equal(Int(t["chance"]), Int(t["deploy"]!["formations"]![0]!["chance"]));
        Assert.Null(t["advice"]);
        int id = Int(t["id"]);
        Assert.Equal("queued", Text(Submit(s, new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["formation"] = "boar" })["status"]));
        s.Advance(1);
        JsonNode now = Table(s, id)!;
        Assert.Equal("order", Text(now["phase"]));
        Assert.Empty(now["hand"]!.AsArray());
        Assert.Contains(Text(now["advice"]!["kind"]), new[] { "unit", "none" });
        Assert.True(Flag(now["advice"]!["open"]));
    }

    /// <summary>
    /// 23 §5.2: the advice of a round is the very Наказ the commander gives when the round is left to him, and what it promises
    /// («Надо» of the three Колонны) is what the table counts for it. Nothing in it is of the enemy.
    /// </summary>
    [Fact]
    public void Advice_EqualsCommanderOrder()
    {
        var kinds = new HashSet<string>();
        int rounds = 0;
        for (int seed = Seed; seed < Seed + 3; seed++)
        {
            rounds += AdviceOf(SessionTests.NewGame((ulong)seed), seed, kinds);
        }

        Assert.True(rounds >= 12, "only " + rounds + " rounds under the commander");
        Assert.True(kinds.Count >= 3, "only the Наказы " + string.Join(", ", kinds));

        // The sandbox asks the same commander.
        JsonNode t = Q(SessionTests.NewGame(), "sandbox_battle", "{\"tale\":\"trial\"}");
        Session box = SessionTests.NewGame();
        t = Q(box, "sandbox_order", new JsonObject { ["state"] = t["state"]!.DeepClone(), ["formation"] = "even" }.ToJsonString());
        Assert.Null(t["refusalRu"]);
        for (int round = 0; round < 3 && Text(t["phase"]) == "order"; round++)
        {
            JsonNode advice = t["advice"]!;
            JsonNode next = Q(box, "sandbox_order", new JsonObject { ["state"] = t["state"]!.DeepClone(), ["order"] = "auto" }.ToJsonString());
            Same(advice, next["rounds"]![round]!["orders"]![Int(t["me"])]!);
            t = next;
        }
    }

    private static int AdviceOf(Session s, int seed, HashSet<string> kinds)
    {
        int rounds = 0;
        var p = new WarReplayTests.Play(s, seed) { Hold = _ => true };
        p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
        p.Advance(1);
        p.Submit("{\"kind\":\"raise_army\"}");
        p.Advance(1);
        var told = new Dictionary<(int Battle, int Round), JsonNode>();
        for (int i = 0; i < 1700 && !s.GameOver && rounds < 40; i++)
        {
            foreach (JsonNode? b in Q(s, "battles").AsArray())
            {
                int id = Int(b!["id"]);
                if (Text(b["phase"]) == "deploy")
                {
                    Submit(s, new JsonObject { ["kind"] = "battle_deploy", ["battle"] = id, ["formation"] = "even" });
                    continue;
                }

                JsonNode advice = b["advice"]!;
                Assert.Matches("^[А-ЯЁ]", Text(advice["textRu"]));
                Assert.Equal(Int(b["step"]) <= s.Balance.War!.Line!.AdviceOpenUntilStep, Flag(advice["open"]));
                Assert.Equal(Int(b["columns"]), advice["needs"]!.AsArray().Count);
                if (Text(advice["kind"]) == "unit")
                {
                    JsonNode u = b["reserve"]!.AsArray().Single(x => Int(x!["id"]) == Int(advice["unit"]))!;
                    Assert.Equal(Int(u["ifEnter"]!.AsArray().Single(x => Int(x!["col"]) == Int(advice["col"]))!["need"]), Int(advice["needs"]![Int(advice["col"])]));
                }

                Assert.Null(b["sides"]![1 - Int(b["me"])]!["order"]);
                told[(id, Int(b["round"]))] = advice.DeepClone();
                int played = b["rounds"]!.AsArray().Count;
                if (played > 0 && told.Remove((id, played - 1), out JsonNode? was))
                {
                    Same(was, b["rounds"]![played - 1]!["orders"]![Int(b["me"])]!);
                    kinds.Add(Text(was["kind"]));
                    rounds++;
                }
            }

            p.March();
            p.Advance(1);
        }

        return rounds;
    }

    private static void Same(JsonNode advice, JsonNode order)
    {
        foreach (string key in new[] { "kind", "col", "unit", "card" })
        {
            Assert.Equal(advice[key]?.ToJsonString(), order[key]?.ToJsonString());
        }
    }

    /// <summary>
    /// 23 §4.1 п. 12: the number on the button of the march the day before is the number in the head of the table when it opens — in
    /// the строй by default and in the строй of the player's hand. Compared where the same cards came to the field.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BattleOdds_EqualsTheHeadOfTheTable(bool byHand)
    {
        int compared = 0;
        int three = 0;
        for (int seed = 867; seed < 880 && (compared < 8 || three < 3); seed++)
        {
            Session s = SessionTests.NewGame((ulong)seed);
            var p = new WarReplayTests.Play(s, seed);
            p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
            p.Advance(1);
            p.Submit("{\"kind\":\"raise_army\"}");
            p.Advance(1);
            var odds = new Dictionary<string, int>();
            var seen = new HashSet<int>();
            for (int i = 0; i < 1900 && !s.GameOver; i++)
            {
                foreach (JsonNode? b in Q(s, "battles").AsArray())
                {
                    int id = Int(b!["id"]);
                    if (!seen.Add(id) || Text(b["phase"]) != "deploy")
                    {
                        continue;
                    }

                    PhasedBattleRow row = s.World.Wars.Ext.Attack.Battles.Single(x => x.Id == id);
                    if (Int(b["me"]) == 0 && odds.TryGetValue(Sides(row.Setup), out int said))
                    {
                        Assert.True(said == Int(b["chance"]), "seed " + seed + ", " + s.World.Date + ", battle " + id + ": the button said " + said + ", the table says " + b["chance"]);
                        compared++;
                        three += Int(b["columns"]) == 3 ? 1 : 0;
                    }
                }

                odds.Clear();
                foreach (ArmyId a in Own(s))
                {
                    if (byHand && Sheet(s, a)["array"] is JsonNode sheet && Flag(sheet["canEdit"]) && sheet["formation"] != null && sheet["cols"]!.AsArray().All(c => c!.AsArray().Count > 0))
                    {
                        JsonObject cmd = Cards(Moved(sheet), Army(a));
                        cmd["kind"] = "set_array";
                        Assert.Equal("queued", Text(Submit(s, cmd)["status"]));
                        continue; // the строй comes into force tomorrow: today's number is of the old one
                    }

                    foreach (ArmyId e in s.World.Armies)
                    {
                        if (s.World.Armies.Get(e).Owner == s.Player)
                        {
                            continue;
                        }

                        LineForecast? f = WarForecasts.Battle(s.World, s.Balance, a, e, 0)?.Line;
                        JsonObject ask = Army(a);
                        ask["target"] = e.Packed.ToString(CultureInfo.InvariantCulture);
                        JsonNode said = F(s, "battle_odds", ask);
                        if (f != null && Flag(said["ok"]))
                        {
                            odds[Sides(f.Setup)] = Int(said["chance"]);
                        }
                    }
                }

                if (!p.PlayRounds())
                {
                    p.March();
                    p.Advance(1);
                }
            }
        }

        Assert.True(compared >= 8 && three >= 3, "compared only " + compared + " battles, " + three + " of three Колонны");
    }

    // The cards of both sides, the Дух and the field: the day may bring more men, and then it is another battle.
    private static string Sides(LineSetup s)
    {
        static string Of(LineSetupSide side) => string.Join(",", side.Side.Cards.Select(c => c.Id + ":" + c.Power)) + "/" + side.MoraleStart;
        return Of(s.A) + " | " + Of(s.D) + " | " + s.State.Field + string.Join(",", s.State.Tiles) + "/" + string.Join(",", s.State.Works);
    }

    // ------------------------------------------------------------------ the sample of the page

    /// <summary>
    /// <c>docs/play/js/war/line/sample-array.json</c> is the answer of the host: the строй on the sheet of an army, its preview, the
    /// table in the строй of the player, the advice. Run with <c>MK_WRITE_SAMPLES=1</c> to write it anew.
    /// </summary>
    [Fact]
    public void Sample_IsTheAnswerOfTheHost()
    {
        var steps = new List<(int Order, JsonObject Step)>();
        void Step(int order, string note, string call, string name, JsonObject args, JsonNode answer)
            => steps.Add((order, new JsonObject { ["noteRu"] = note, ["call"] = call, ["name"] = name, ["args"] = args.DeepClone(), ["response"] = answer.DeepClone() }));

        void SheetStep(int order, string note, Session s, ArmyId army)
            => Step(order, note, "query", "army", new JsonObject { ["id"] = army.Packed.ToString(CultureInfo.InvariantCulture) }, Sheet(s, army));

        // The sheet: a Готовый строй, a card moved, an empty Колонна, a строй by hand that had to be mended.
        Session s = Raised(out ArmyId army);
        SheetStep(0, "Лист войска: строй войска стоит Готовым строем", s, army);
        JsonNode a = Sheet(s, army)["array"]!;
        JsonObject moved = Cards(Moved(a), Army(army));
        Step(1, "Карта переложена: строй годен", "forecast", "array_preview", moved, F(s, "array_preview", moved));
        JsonObject empty = Cards(a, Army(army));
        JsonArray left = empty["cols"]![0]!.AsArray();
        foreach (int card in Ids(left))
        {
            empty["cols"]![1]!.AsArray().Add(card);
        }

        left.Clear();
        Step(2, "Колонна опустела: отказ словами", "forecast", "array_preview", empty, F(s, "array_preview", empty));

        int alone = Ids(a["cols"]![0])[0];
        JsonObject one = Cards(a, Army(army));
        foreach (int card in Ids(one["cols"]![0]).Skip(1))
        {
            one["cols"]![1]!.AsArray().Add(card);
        }

        one["cols"]![0] = new JsonArray(alone);
        one["kind"] = "set_array";
        Step(3, "Строй рукой: в Левом крыле одна карта", "submit", "set_array", one, Submit(s, one));
        s.Advance(1);
        JsonObject split = Army(army);
        split["kind"] = "split_army";
        split["units"] = new JsonArray(alone);
        for (int i = 0; i < 60 && Text(Submit(s, split)["status"]) != "queued"; i++)
        {
            s.Advance(1);
        }

        s.Advance(1);
        Assert.Matches("^Строй поправлен: Левое крыло стояло пустым", Text(Sheet(s, army)["array"]!["fixedRu"]));
        SheetStep(4, "Строй записан: ручной; карта ушла, ведущий его поправил", s, army);

        // The table in the строй of the player's hand, with an ally beside him.
        War(Seed, (p, b) =>
        {
            if (!OnThree(b) || !OwnCards(b).Any(u => Flag(u["ally"])) || b["deploy"]!["mine"]!["leadArmyRu"] == null)
            {
                return false;
            }

            int id = Int(b["id"]);
            SheetStep(5, "Войско в бою: строй не сменить", p.A, OwnArmiesOf(p.A, id)[0]);
            Step(6, "Бой открыт строем игрока: строй ручной, рядом союзник", "query", "battles", new JsonObject(), new JsonArray(b.DeepClone()));
            var ask = new JsonObject { ["battle"] = id, ["formation"] = "boar" };
            Step(8, "Прогноз другого строя на том же столе", "forecast", "deploy_preview", ask, F(p.A, "deploy_preview", ask));
            return true;
        }, byHand: true);

        War(Seed, (_, b) =>
        {
            if (OnThree(b))
            {
                Step(7, "Ступень 0: расстановка открыта, строй уже стоит", "query", "battles", new JsonObject(), new JsonArray(b.DeepClone()));
            }

            return OnThree(b);
        }, step: 0);

        var wanted = new Dictionary<string, (int Order, string Note)>
        {
            ["brace"] = (9, "Круг: воевода советует Наказ Колонне"),
            ["unit"] = (10, "Круг: воевода советует карту Запаса"),
            ["card"] = (12, "Круг: воевода советует Приём"),
        };
        bool Advised(JsonNode b, string kind)
        {
            if (Text(b["phase"]) == "order" && Int(b["columns"]) == 3 && Text(b["advice"]!["kind"]) == kind && wanted.Remove(kind, out (int Order, string Note) w))
            {
                Step(w.Order, w.Note, "query", "battles", new JsonObject(), new JsonArray(b.DeepClone()));
            }

            return wanted.Count == 0;
        }

        War(Seed, (_, b) => Text(b["phase"]) == "order" && Advised(b, Text(b["advice"]!["kind"])));
        wanted["none"] = (11, "Круг: воевода советует бросить без Наказа");
        War(Seed, (_, b) => Advised(b, "none"), step: 0);

        var list = new JsonArray(steps.OrderBy(x => x.Order).Select(x => (JsonNode)x.Step).ToArray());
        string path = Path.Combine(SessionTests.RepoRoot, "docs", "play", "js", "war", "line", "sample-array.json");
        if (Environment.GetEnvironmentVariable("MK_WRITE_SAMPLES") == "1")
        {
            string text = new JsonObject { ["seed"] = Seed.ToString(CultureInfo.InvariantCulture), ["steps"] = list }.ToJsonString(Pretty).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        // The sample is of the seed and of the rules it was written with; its shape must be the host's.
        JsonArray was = JsonNode.Parse(File.ReadAllText(path))!["steps"]!.AsArray();
        Assert.Equal(list.Select(x => Text(x!["name"]) + ": " + Text(x["noteRu"])), was.Select(x => Text(x!["name"]) + ": " + Text(x["noteRu"])));
        foreach (string name in list.Select(x => Text(x!["name"])).Distinct())
        {
            SortedDictionary<string, string> sample = Shape(was, name);
            SortedDictionary<string, string> host = Shape(list, name);
            Assert.Equal(Told(sample, host), Told(host, sample));
        }
    }

    // Every key of the new parts of the answers with the kinds of its values (null is not a kind: a key may be empty today).
    private static SortedDictionary<string, string> Shape(JsonArray steps, string name)
    {
        var kinds = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Walk(JsonNode? n, string at)
        {
            kinds.TryAdd(at, string.Empty);
            if (n is JsonObject o)
            {
                foreach (KeyValuePair<string, JsonNode?> k in o)
                {
                    Walk(k.Value, at + "." + k.Key);
                }
            }
            else if (n is JsonArray l)
            {
                foreach (JsonNode? x in l)
                {
                    Walk(x, at + "[]");
                }
            }
            else if (n != null)
            {
                string kind = n.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? "bool" : n.GetValueKind().ToString();
                Assert.True(kinds[at].Length == 0 || kinds[at] == kind, at + " is now " + kinds[at] + ", now " + kind);
                kinds[at] = kind;
            }
        }

        foreach (JsonNode? step in steps.Where(x => Text(x!["name"]) == name))
        {
            JsonNode r = step!["response"]!;
            if (name == "army")
            {
                Walk(r["array"], "array");
            }
            else if (name == "battles")
            {
                Walk(r[0]!["deploy"], "deploy");
                Walk(r[0]!["advice"], "advice");
                Assert.All(OwnCards(r[0]!), u => Assert.True(u["ally"] != null && u["canRemember"] != null));
            }
            else if (name == "deploy_preview")
            {
                foreach (KeyValuePair<string, JsonNode?> k in r.AsObject().Where(k => k.Key != "cols"))
                {
                    Walk(k.Value, k.Key);
                }
            }
            else
            {
                Walk(r, name);
            }
        }

        return kinds;
    }

    // The keys to compare with the other side: a list that is empty there today (a Запас without cards) says nothing of its elements,
    // and a key that is null there says nothing of its kind.
    private static string Told(SortedDictionary<string, string> mine, SortedDictionary<string, string> other)
    {
        bool Silent(string key)
        {
            for (int i = key.IndexOf("[]", StringComparison.Ordinal); i >= 0; i = key.IndexOf("[]", i + 2, StringComparison.Ordinal))
            {
                if (other.ContainsKey(key[..i]) && !other.ContainsKey(key[..(i + 2)]))
                {
                    return true;
                }
            }

            return false;
        }

        return string.Join("\n", mine.Where(k => !Silent(k.Key)).Select(k => k.Key + ": " + (other.TryGetValue(k.Key, out string? v) && v.Length == 0 ? string.Empty : k.Value)));
    }
}
