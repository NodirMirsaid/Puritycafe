using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MK.Play;
using Xunit.Abstractions;

namespace MK.Play.Tests;

/// <summary>24 §4, §6.3 Т2: малые работы, «Что построить дальше» and the orders of an active year, as the page sees them.</summary>
public class WorksHostTests
{
    private readonly ITestOutputHelper _out;

    public WorksHostTests(ITestOutputHelper output) => _out = output;

    internal static JsonElement Q(Session s, string view, string args = "{}") => JsonDocument.Parse(s.Query(view, args)).RootElement.Clone();

    private static JsonElement Field(Session s, string county) => Q(s, "county_sheet", "{\"id\":\"" + county + "\"}").GetProperty("field");

    private static string Order(Session s, string county, string work, int col)
        => s.Submit("{\"kind\":\"field_work\",\"county\":\"" + county + "\",\"work\":\"" + work + "\",\"col\":" + col + "}");

    // ------------------------------------------------------------------ the scripted player of 24 §4.4

    /// <summary>
    /// «Деятельный игрок» of 24 §4.4, by the answers of the host only: gives the Совет its tasks, answers a Весть without gold and
    /// without a war of others, takes the rewards; builds what «Что построить дальше» says — two buildings in 867 and one a year
    /// after, and малые работы whenever there is a place, a cell and gold; when no cell is left, buildings as gold allows.
    /// </summary>
    private sealed class ActivePlayer
    {
        private readonly Session _s;
        private int _year;
        private int _built;

        public ActivePlayer(Session s)
        {
            _s = s;
            foreach ((string seat, string task) in new[] { ("Treasurer", "Develop"), ("Marshal", "Defend"), ("Spymaster", "Watch") })
            {
                s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"" + seat + "\",\"task\":\"" + task + "\",\"county\":\"cty.winchester\"}");
            }
        }

        public SortedDictionary<int, int> Orders { get; } = new SortedDictionary<int, int>();

        public SortedSet<int> WarYears { get; } = new SortedSet<int>();

        public void Play(int untilYear)
        {
            while (_s.World.Date.Year < untilYear && !_s.GameOver)
            {
                if (_year != _s.World.Date.Year)
                {
                    _year = _s.World.Date.Year;
                    _built = 0;
                    Orders[_year] = 0;
                }

                Answer();
                Claim();
                for (int i = 0; i < 4 && BuildOne(); i++)
                {
                    Orders[_year]++;
                    SessionTests.AdvanceThrough(_s, 1);
                }

                if (_s.World.Wars.IsAtWar(_s.Player))
                {
                    WarYears.Add(_s.World.Date.Year);
                }

                SessionTests.AdvanceThrough(_s, 10);
            }
        }

        private bool BuildOne()
        {
            JsonElement works = Q(_s, "realm_works");
            bool cellsLeft = false;
            foreach (JsonElement c in works.GetProperty("counties").EnumerateArray().Where(c => c.GetProperty("tenure").GetString() == "direct"))
            {
                string county = c.GetProperty("county").GetString()!;
                foreach (JsonElement x in Field(_s, county).GetProperty("options").EnumerateArray())
                {
                    if (x.GetProperty("ok").GetBoolean())
                    {
                        Assert.Contains("queued", Order(_s, county, x.GetProperty("work").GetString()!, x.GetProperty("col").GetInt32()));
                        return true;
                    }

                    cellsLeft |= x.GetProperty("whyNotRu").GetString() is "Не хватает золота" or "Заняты оба места малых работ";
                }
            }

            JsonElement best = works.GetProperty("best");
            if (best.ValueKind == JsonValueKind.Null || best.GetProperty("kind").GetString() != "build" || (cellsLeft && _built >= (_year == 867 ? 2 : 1)))
            {
                return false;
            }

            JsonElement q = best.GetProperty("quote");
            if (!q.GetProperty("allowed").GetBoolean() || q.GetProperty("brokeOn").ValueKind != JsonValueKind.Null)
            {
                return false;
            }

            Assert.Contains("queued", _s.Submit("{\"kind\":\"start_construction\",\"holding\":\"" + best.GetProperty("holding").GetString() + "\",\"line\":" + q.GetProperty("line").GetInt32() + "}"));
            _built++;
            return true;
        }

        private void Answer()
        {
            foreach (JsonElement ev in Q(_s, "events").EnumerateArray())
            {
                JsonElement[] options = ev.GetProperty("options").EnumerateArray().ToArray();
                int pick = ev.GetProperty("defaultOption").GetInt32();
                bool Calm(int i) => !options[i].GetProperty("badges").EnumerateArray().Any(x => x.GetProperty("icon").GetString() == "war"
                    || (x.GetProperty("icon").GetString() == "gold" && x.GetProperty("textRu").GetString()!.StartsWith('−')));
                pick = Calm(pick) ? pick : Enumerable.Range(0, options.Length).Where(Calm).DefaultIfEmpty(pick).First();
                _s.Submit("{\"kind\":\"choose_event_option\",\"instance\":" + ev.GetProperty("instance").GetInt32() + ",\"option\":" + pick + "}");
            }
        }

        private void Claim()
        {
            foreach (string id in Regex.Matches(_s.Query("chapters", "{}"), "\"id\":\"(deed\\.[a-z_0-9]+)\"").Select(m => m.Groups[1].Value).Distinct())
            {
                _s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"" + id + "\"}");
            }
        }
    }

    /// <summary>
    /// 24 §4.5: an active player gives five orders and more in a year of peace. Held over the first three years, which are peace
    /// with every seed: the малые работы of his four counties (eight cells) last that long. From 870 on there is only gold for
    /// three buildings a year; «Учение» and «Щиты и копья» of Т3 are to fill those years, so they are printed, not asserted.
    /// </summary>
    [Fact]
    public void ActiveYear_FiveOrders()
    {
        foreach (ulong seed in new ulong[] { 867, 868, 869, 870 })
        {
            var player = new ActivePlayer(SessionTests.NewGame(seed));
            player.Play(873);
            _out.WriteLine(seed + ": " + string.Join(" ", player.Orders) + " война " + string.Join(",", player.WarYears) + " всего " + player.Orders.Values.Sum());
            Assert.DoesNotContain(player.WarYears, y => y < 870);
            Assert.True(player.Orders[867] >= 6, seed + ": 867");
            Assert.True(player.Orders[868] >= 5, seed + ": 868");
            Assert.True(player.Orders.Where(o => o.Key < 870).Sum(o => o.Value) >= 15, seed + ": 867–869");
            Assert.True(player.Orders.Values.Sum() >= 23, seed + ": 867–872");
        }
    }

    // ------------------------------------------------------------------ the field of a county

    [Fact]
    public void CountySheet_TellsTheField_AndFollowsAWork()
    {
        Session s = SessionTests.NewGame();
        JsonElement f = Field(s, "cty.winchester");
        Assert.Equal(new[] { "marsh", "field", "hill" }, f.GetProperty("tiles").EnumerateArray().Select(t => t.GetProperty("id").GetString()));
        Assert.Equal(new[] { "Левое крыло", "Середина", "Правое крыло" }, f.GetProperty("tiles").EnumerateArray().Select(t => t.GetProperty("colRu").GetString()));
        Assert.Contains("Холм: обороне +1", f.GetProperty("tiles")[2].GetProperty("notesRu").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("заливные луга Итчена; холм Святой Екатерины", f.GetProperty("noteRu").GetString());
        Assert.Equal("B", f.GetProperty("rel").GetString());
        Assert.False(f.GetProperty("reviewed").GetBoolean());
        Assert.False(string.IsNullOrEmpty(f.GetProperty("sourceRu").GetString()));
        Assert.DoesNotContain("src.", f.GetProperty("sourceRu").GetString());
        Assert.Equal(0, f.GetProperty("smallQueue").GetProperty("active").GetInt32());
        Assert.Equal(2, f.GetProperty("smallQueue").GetProperty("max").GetInt32());
        JsonElement ditch = f.GetProperty("options").EnumerateArray().First();
        Assert.Equal("ditch", ditch.GetProperty("work").GetString());
        Assert.True(ditch.GetProperty("ok").GetBoolean());
        Assert.Equal("Ров через дорогу в Середине: обороне +1", ditch.GetProperty("effectRu").GetString());

        ulong hash = s.World.ComputeHash();
        JsonElement q = JsonDocument.Parse(s.Forecast("field_work_quote", "{\"county\":\"cty.winchester\",\"work\":\"ditch\",\"col\":1}")).RootElement;
        Assert.Equal(hash, s.World.ComputeHash());
        Assert.True(q.GetProperty("ok").GetBoolean());
        Assert.Equal(20, q.GetProperty("cost").GetInt32());
        Assert.Equal(3, q.GetProperty("months").GetInt32());
        Assert.Equal("0867-04-01", q.GetProperty("readyOn").GetString());
        JsonElement chance = q.GetProperty("chance");
        int before = chance.GetProperty("before").GetInt32(), after = chance.GetProperty("after").GetInt32();
        Assert.InRange(before, 1, 99);
        Assert.True(after > before);
        Assert.Equal("Удержим дома: " + before + " → " + after + " из 100", chance.GetProperty("chanceRu").GetString());
        Assert.Equal("Дома у Винчестера: шанс +" + (after - before), chance.GetProperty("armyRu").GetString());
        Assert.NotEmpty(chance.GetProperty("vsRu").GetString()!);

        Assert.Contains("queued", Order(s, "cty.winchester", "ditch", 1));
        SessionTests.AdvanceThrough(s, 1);
        f = Field(s, "cty.winchester");
        Assert.Equal("Ров через дорогу", f.GetProperty("tiles")[1].GetProperty("building").GetProperty("nameRu").GetString());
        Assert.Equal(JsonValueKind.Null, f.GetProperty("tiles")[1].GetProperty("work").ValueKind);
        Assert.Equal(3, f.GetProperty("underWay").GetProperty("total").GetInt32());
        Assert.Equal(10, f.GetProperty("underWay").GetProperty("refund").GetInt32());
        Assert.All(f.GetProperty("options").EnumerateArray(), x => Assert.False(x.GetProperty("ok").GetBoolean()));
        JsonElement w = Q(s, "realm_works");
        Assert.Equal(1, w.GetProperty("smallQueue").GetProperty("active").GetInt32());
        Assert.Equal(0, w.GetProperty("queue").GetProperty("active").GetInt32());
        Assert.Equal("Винчестер", Assert.Single(w.GetProperty("fieldWorks").EnumerateArray()).GetProperty("countyRu").GetString());

        // Finished: the cell has the work, one line from above, no pause, a line in the annals.
        var told = new List<JsonElement>();
        while (s.World.Date.Days < MK.Core.GameDate.FromYmd(867, 4, 2).Days)
        {
            JsonElement day = JsonDocument.Parse(s.Advance(1)).RootElement;
            told.AddRange(day.GetProperty("events").EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "built").Select(e => e.Clone()));
        }

        JsonElement news = Assert.Single(told);
        Assert.Equal("toast", news.GetProperty("mode").GetString());
        Assert.Equal("Малая работа готова", news.GetProperty("title").GetString());
        f = Field(s, "cty.winchester");
        Assert.Equal("ditch", f.GetProperty("tiles")[1].GetProperty("work").GetProperty("id").GetString());
        Assert.Equal("Малая работа", f.GetProperty("tiles")[1].GetProperty("fromRu").GetString());
        Assert.Equal(1, f.GetProperty("worksStanding").GetInt32());
        Assert.Contains("Достроено: Ров через дорогу", s.Query("chronicle", "{}"));
    }

    [Fact]
    public void FieldWork_RefusalsAreRussian_AndTheCancelReturnsHalf()
    {
        Session s = SessionTests.NewGame();
        static string Why(string r) => JsonDocument.Parse(r).RootElement.GetProperty("reason").GetString()!;
        Assert.Equal("Это не ваш удел", Why(Order(s, "cty.london", "ditch", 1)));
        Assert.Equal("Здесь не то место для такой работы", Why(Order(s, "cty.winchester", "stakes", 1)));
        Assert.Equal("Такой работы здесь нет", Why(Order(s, "cty.winchester", "burh", 1)));
        Assert.Equal("Неверная команда", Why(s.Submit("{\"kind\":\"field_work\",\"county\":\"cty.winchester\"}")));
        const string Cancel = "{\"kind\":\"field_work\",\"county\":\"cty.winchester\",\"cancel\":true}";
        Assert.Equal("Отменять нечего: малая работа не идёт", Why(s.Submit(Cancel)));

        Assert.Contains("queued", Order(s, "cty.winchester", "stakes", 0));
        SessionTests.AdvanceThrough(s, 1);
        Assert.Equal("В этом крае уже идёт малая работа", Why(Order(s, "cty.winchester", "ditch", 1)));
        string gold = Q(s, "realm_works").GetProperty("gold").ToString();
        Assert.Contains("queued", s.Submit(Cancel));
        SessionTests.AdvanceThrough(s, 1);
        Assert.Equal(decimal.Parse(gold, System.Globalization.CultureInfo.InvariantCulture) + 7, Q(s, "realm_works").GetProperty("gold").GetDecimal());
        Assert.Equal(JsonValueKind.Null, Field(s, "cty.winchester").GetProperty("underWay").ValueKind);

        // the journal of the save carries both orders
        Session again = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), s.Save(), out bool ok);
        Assert.True(ok);
        Assert.Equal(s.World.ComputeHash(), again.World.ComputeHash());
    }

    [Fact]
    public void BuildQuote_TellsTheFieldAndTheArmy()
    {
        Session s = SessionTests.NewGame();
        int field = 0, silent = 0;
        foreach (JsonElement c in Q(s, "realm_works").GetProperty("counties").EnumerateArray())
        {
            foreach (JsonElement h in c.GetProperty("holdings").EnumerateArray())
            {
                string id = h.GetProperty("id").GetString()!;
                foreach (JsonElement o in Q(s, "holding", "{\"id\":\"" + id + "\"}").GetProperty("options").EnumerateArray())
                {
                    JsonElement q = JsonDocument.Parse(s.Forecast("build_quote", "{\"holding\":\"" + id + "\",\"line\":" + o.GetProperty("line").GetInt32() + "}")).RootElement;
                    string army = q.GetProperty("armyRu").ToString();
                    if (q.GetProperty("field").ValueKind == JsonValueKind.Null)
                    {
                        silent++;
                        Assert.DoesNotContain("обороне", army);
                        continue;
                    }

                    field++;
                    Assert.NotEmpty(q.GetProperty("field").GetProperty("tiles").EnumerateArray());
                    Assert.NotEqual(JsonValueKind.Null, q.GetProperty("field").GetProperty("chance").ValueKind);
                    string effect = q.GetProperty("field").GetProperty("effectRu").ToString();
                    Assert.StartsWith(effect, army);
                }
            }
        }

        Assert.True(field > 0);
        Assert.True(silent > 0);
    }

    /// <summary>
    /// 24 §4.6: a second building that would take the month below zero waits for the first, and meanwhile the advice is a малая работа that
    /// adds to «шанс дома»: the year is not one busy January. With nothing to start, the next building is named with its day (<c>waitOn</c>).
    /// </summary>
    [Fact]
    public void Best_TurnsToTheArmy_WhileTheIncomeBuildingIsPaidFor()
    {
        Session s = SessionTests.NewGame();
        {
            JsonElement b = Q(s, "realm_works").GetProperty("best");
            Assert.Equal("build", b.GetProperty("kind").GetString());
            Assert.False(b.GetProperty("forArmy").GetBoolean());
            Assert.Contains("queued", s.Submit("{\"kind\":\"start_construction\",\"holding\":\"" + b.GetProperty("holding").GetString() + "\",\"line\":" + b.GetProperty("quote").GetProperty("line").GetInt32() + "}"));
            SessionTests.AdvanceThrough(s, 1);
        }

        JsonElement next = Q(s, "realm_works").GetProperty("best");
        Assert.Equal("field_work", next.GetProperty("kind").GetString());
        Assert.True(next.GetProperty("forArmy").GetBoolean());
        Assert.Matches("^Дома .*: шанс \\+\\d+$", next.GetProperty("armyRu").GetString());
        Assert.Equal(JsonValueKind.Null, next.GetProperty("quote").ValueKind);
        JsonElement f = next.GetProperty("fieldWork");
        Assert.True(f.GetProperty("ok").GetBoolean());
        Assert.Contains("queued", Order(s, f.GetProperty("county").GetString()!, f.GetProperty("work").GetString()!, f.GetProperty("col").GetInt32()));
        SessionTests.AdvanceThrough(s, 1);
        JsonElement w = Q(s, "realm_works");
        Assert.Equal(1, w.GetProperty("queue").GetProperty("active").GetInt32());
        Assert.Equal(1, w.GetProperty("smallQueue").GetProperty("active").GetInt32());

        JsonElement again2 = w.GetProperty("best");
        Assert.Equal("field_work", again2.GetProperty("kind").GetString());
        JsonElement g = again2.GetProperty("fieldWork");
        Assert.Contains("queued", Order(s, g.GetProperty("county").GetString()!, g.GetProperty("work").GetString()!, g.GetProperty("col").GetInt32()));
        SessionTests.AdvanceThrough(s, 1);
        w = Q(s, "realm_works");
        Assert.Equal("build", w.GetProperty("best").GetProperty("kind").GetString());
        Assert.Matches("^0867-\\d\\d-01$", w.GetProperty("best").GetProperty("waitOn").GetString());

        // the same save advises the same
        Session again = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), s.Save(), out _);
        Assert.Equal(w.GetProperty("best").ToString(), Q(again, "realm_works").GetProperty("best").ToString());
    }

    /// <summary>
    /// 22 §3.2 rule 1: the walls come first and a field holds two works, so a wall puts a paid малая работа off the field. The quote says so
    /// before the order, and such a wall is not advised.
    /// </summary>
    [Fact]
    public void BuildQuote_NamesTheSmallWorkItErases()
    {
        Session s = SessionTests.NewGame();
        int walls = s.Balance.BuildingIndex("town_walls");
        foreach (JsonElement c in Q(s, "realm_works").GetProperty("counties").EnumerateArray().Where(x => x.GetProperty("county").GetString() == "cty.winchester"))
        {
            foreach (JsonElement h in c.GetProperty("holdings").EnumerateArray())
            {
                Assert.DoesNotContain("пропад", s.Forecast("build_quote", "{\"holding\":\"" + h.GetProperty("id").GetString() + "\",\"line\":" + walls + "}"));
            }
        }

        foreach ((string work, int col) in new[] { ("ditch", 1), ("stakes", 0) })
        {
            Assert.Contains("queued", Order(s, "cty.winchester", work, col));
            SessionTests.AdvanceThrough(s, 130);
        }

        Assert.Equal(2, Field(s, "cty.winchester").GetProperty("worksStanding").GetInt32());
        string town = Q(s, "realm_works").GetProperty("counties").EnumerateArray().First(x => x.GetProperty("county").GetString() == "cty.winchester")
            .GetProperty("holdings")[0].GetProperty("id").GetString()!;
        JsonElement q = JsonDocument.Parse(s.Forecast("build_quote", "{\"holding\":\"" + town + "\",\"line\":" + walls + "}")).RootElement;
        Assert.Matches("^(Ров через дорогу в Середине|Вешки через топь слева) пропадёт$", q.GetProperty("field").GetProperty("lostRu").GetString());
    }

    /// <summary>A work under way in a county given to an ealdorman stays the player's to stop: the page gets it, the cancel is taken.</summary>
    [Fact]
    public void UnderWay_IsToldWhileTheCountyIsThePlayers()
    {
        Session s = SessionTests.NewGame();
        Assert.Contains("queued", Order(s, "cty.dorchester", "ditch", 1));
        SessionTests.AdvanceThrough(s, 1);
        Assert.Contains("queued", s.Submit("{\"kind\":\"set_county_tenure\",\"county\":\"cty.dorchester\",\"tenure\":\"abstract\"}"));
        SessionTests.AdvanceThrough(s, 1);
        JsonElement f = Field(s, "cty.dorchester");
        Assert.False(f.GetProperty("mine").GetBoolean());
        Assert.Equal("ditch", f.GetProperty("underWay").GetProperty("work").GetString());
        Assert.Contains("queued", s.Submit("{\"kind\":\"field_work\",\"county\":\"cty.dorchester\",\"cancel\":true}"));
        SessionTests.AdvanceThrough(s, 1);
        Assert.Equal(JsonValueKind.Null, Field(s, "cty.dorchester").GetProperty("underWay").ValueKind);
    }

    [Fact]
    public void FirstWorks_CountsASmallWork()
    {
        Session s = SessionTests.NewGame();
        Assert.Contains("queued", Order(s, "cty.winchester", "stakes", 0));
        SessionTests.AdvanceThrough(s, 3);
        Assert.Contains("queued", s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.first_works\"}"));
    }

    // ------------------------------------------------------------------ the sample for the page

    /// <summary>
    /// <c>docs/play/js/menus/works-sample.json</c> is the answer of the host for a малая работа from the quote to the finished cell.
    /// Run with <c>MK_WRITE_SAMPLES=1</c> to write it anew after a change of the rules or of the contract.
    /// </summary>
    [Fact]
    public void Sample_IsTheAnswerOfTheHost()
    {
        Session s = SessionTests.NewGame();
        var steps = new JsonArray();
        void Step(string note, string call, string name, string args, string answer)
            => steps.Add(new JsonObject { ["noteRu"] = note, ["call"] = call, ["name"] = name, ["args"] = JsonNode.Parse(args), ["response"] = JsonNode.Parse(answer) });
        void Forecast(string note, string kind, string args) => Step(note, "forecast", kind, args, s.Forecast(kind, args));
        void Submit(string note, string cmd) => Step(note, "submit", JsonNode.Parse(cmd)!["kind"]!.GetValue<string>(), cmd, s.Submit(cmd));
        void Sheet(string note, string county)
            => Step(note, "query", "county_sheet.field", "{\"id\":\"" + county + "\"}", JsonNode.Parse(s.Query("county_sheet", "{\"id\":\"" + county + "\"}"))!["field"]!.ToJsonString());
        void Works(string note)
        {
            JsonObject w = JsonNode.Parse(s.Query("realm_works", "{}"))!.AsObject();
            w.Remove("counties");
            w.Remove("vassalProjects");
            Step(note, "query", "realm_works", "{}", w.ToJsonString());
        }

        const string Ditch = "\"county\":\"cty.winchester\",\"work\":\"ditch\",\"col\":1}";
        Sheet("Поле своего края: три клетки, примета места, что можно заказать", "cty.winchester");
        Sheet("Поле чужого края: заказать нечего", "cty.nottingham");
        Works("«Что построить дальше»: доходная постройка (без counties и vassalProjects)");
        Forecast("Прогноз малой работы: цена, срок, клетка, шанс дома", "field_work_quote", "{" + Ditch);
        string best = JsonNode.Parse(s.Query("realm_works", "{}"))!["best"]!["holding"]!.GetValue<string>();
        Forecast("Прогноз стены: поле края меняется", "build_quote", "{\"holding\":\"" + best + "\",\"line\":11}");
        Forecast("Прогноз Торга: поле края прежнее", "build_quote", "{\"holding\":\"" + best + "\",\"line\":0}");
        Submit("Отказ: не та клетка", "{\"kind\":\"field_work\",\"county\":\"cty.winchester\",\"work\":\"stakes\",\"col\":1}");
        Submit("Заказ малой работы", "{\"kind\":\"field_work\"," + Ditch);
        SessionTests.AdvanceThrough(s, 1);
        Sheet("Работа идёт: клетка ещё прежняя, стройка — в building", "cty.winchester");
        JsonNode b = JsonNode.Parse(s.Query("realm_works", "{}"))!["best"]!;
        s.Submit("{\"kind\":\"start_construction\",\"holding\":\"" + b["holding"]!.GetValue<string>() + "\",\"line\":" + b["quote"]!["line"]!.GetValue<int>() + "}");
        SessionTests.AdvanceThrough(s, 1);
        Works("Постройка оплачивается, на вторую месяца не хватит: совет — малая работа, полезная войску");
        JsonNode? built = null;
        while (built == null && s.World.Date.Year == 867)
        {
            built = JsonNode.Parse(s.Advance(1))!["events"]!.AsArray().FirstOrDefault(e => e!["kind"]!.GetValue<string>() == "built")?.DeepClone();
        }

        Step("Весть о готовой работе: строка сверху, без окна", "event", "built", "{}", built!.ToJsonString());
        Sheet("Готово: работа стоит на клетке", "cty.winchester");

        var sample = new JsonObject { ["seed"] = 867, ["steps"] = steps };
        string path = Path.Combine(SessionTests.RepoRoot, "docs", "play", "js", "menus", "works-sample.json");
        if (Environment.GetEnvironmentVariable("MK_WRITE_SAMPLES") == "1")
        {
            File.WriteAllText(path, sample.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n") + "\n");
        }

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(path)), JsonNode.Parse(sample.ToJsonString())), "works-sample.json is not the answer of the host: run with MK_WRITE_SAMPLES=1");
    }
}
