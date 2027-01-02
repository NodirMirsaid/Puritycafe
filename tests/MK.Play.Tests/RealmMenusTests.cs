using System.Text.Json;
using System.Text.RegularExpressions;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.Works;

namespace MK.Play.Tests;

/// <summary>The realm menus of spec 20 (§2–4, wave M1): the contract of §8.3, one truth across the screens, no trace in the world.</summary>
public class RealmMenusTests
{
    private static readonly string[] Views = { "realm_works", "domain", "vassals" };

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    private static JsonElement Q(Session s, string view, string args = "{}") => J(s.Query(view, args));

    private static decimal N(JsonElement e, string key) => e.GetProperty(key).GetDecimal();

    private static bool IsNull(JsonElement e, string key) => e.GetProperty(key).ValueKind == JsonValueKind.Null;

    private static void Run(Session s, int days)
    {
        while (days > 0)
        {
            JsonElement r = J(s.Advance(days));
            days -= r.GetProperty("days").GetInt32();
            if (r.GetProperty("gameOver").GetBoolean())
            {
                return;
            }
        }
    }

    private static void Keys(JsonElement e, string keys)
    {
        foreach (string k in keys.Split(' '))
        {
            Assert.True(e.TryGetProperty(k, out _), "no «" + k + "» in " + e);
        }
    }

    private static decimal LineOf(JsonElement treasury, string key) =>
        treasury.GetProperty("income").EnumerateArray().Single(x => x.GetProperty("key").GetString() == key).GetProperty("value").GetDecimal();

    [Fact]
    public void Shape_AllKeysOfTheContract()
    {
        Session s = SessionTests.NewGame();
        JsonElement works = Q(s, "realm_works");
        Keys(works, "queue gold monthlyNet autoBuild projects plan planSize best counties vassalProjects badge");
        Keys(works.GetProperty("queue"), "active max");
        Keys(works.GetProperty("autoBuild"), "realm counties");
        Keys(works.GetProperty("best"), "holding holdingRu countyRu quote");
        Keys(works.GetProperty("best").GetProperty("quote"), "holding planAllowed planReasonRu allowed price deposit paybackYears");
        Keys(works.GetProperty("badge"), "count dot");
        foreach (JsonElement c in works.GetProperty("counties").EnumerateArray())
        {
            Keys(c, "county nameRu tenure capital holdings freeSites lockedRu");
            bool direct = c.GetProperty("tenure").GetString() == "direct";
            Assert.Equal(direct, IsNull(c, "lockedRu"));
            Assert.Equal(direct, c.GetProperty("holdings").GetArrayLength() > 0);
            foreach (JsonElement h in c.GetProperty("holdings").EnumerateArray())
            {
                Keys(h, "id nameRu kind kindRu slots optionsAllowed best");
            }

            foreach (JsonElement f in c.GetProperty("freeSites").EnumerateArray())
            {
                Keys(f, "place nameRu type price allowed reasonRu");
                Assert.Equal(f.GetProperty("allowed").GetBoolean(), IsNull(f, "reasonRu"));
            }
        }

        JsonElement domain = Q(s, "domain");
        Keys(domain, "titlesRu counties limit direct abstract vassals grants badge");
        Keys(domain.GetProperty("limit"), "used max abs multiplier nextMultiplier overLimit formulaRu");
        foreach (JsonElement c in domain.GetProperty("direct").GetProperty("counties").EnumerateArray().Concat(domain.GetProperty("abstract").GetProperty("counties").EnumerateArray()))
        {
            Keys(c, "id nameRu tenure capital dev devLimit devPerYear control raw take holdings building freeSites treasurerHere tenureAction");
            JsonElement act = c.GetProperty("tenureAction");
            Keys(act, "to ok reasonRu availableOn availableOnRu deltaTotal forecastRu");
            Assert.Equal(c.GetProperty("tenure").GetString() == "direct" ? "abstract" : "direct", act.GetProperty("to").GetString());
            Assert.Equal(act.GetProperty("ok").GetBoolean(), IsNull(act, "reasonRu"));
        }

        foreach (JsonElement v in domain.GetProperty("vassals").EnumerateArray())
        {
            Keys(v, "id nameRu titleRu paid sharePct counties");
            Keys(v.GetProperty("counties")[0], "id nameRu dev raw");
        }

        JsonElement vassals = Q(s, "vassals");
        Keys(vassals, "summary contract vassals badge");
        Keys(vassals.GetProperty("summary"), "paid pctOfGross levyToUs pctOfLevy abstract");
        Keys(vassals.GetProperty("summary").GetProperty("abstract"), "counties income sharePct");
        Keys(vassals.GetProperty("contract"), "current options cost canChange reasonRu cooldownUntil");
        Assert.Equal(new[] { "Balance", "Treasury", "Banners" }, vassals.GetProperty("contract").GetProperty("options").EnumerateArray().Select(x => x.GetProperty("key").GetString()));
        foreach (JsonElement v in vassals.GetProperty("vassals").EnumerateArray())
        {
            Keys(v, "id nameRu titleRu age minor counties subVassals gross paid sharePct taxMult taxMultRu arrears net gold levyOwn levyToUs levyPct sendsLevy sendsLevyRu powerPct strongHand op opZone opZoneRu opWhyRu autonomy autonomyRu free noteRu noteReliability");
            Assert.Equal(v.GetProperty("op").GetInt32() < 0, v.GetProperty("arrears").GetBoolean());
            Assert.Equal(N(v, "taxMult") == 1m, IsNull(v, "taxMultRu"));
            Assert.Equal(v.GetProperty("autonomy").GetString() == "free", !IsNull(v, "free"));
            Assert.InRange(v.GetProperty("opWhyRu").GetArrayLength(), 1, 3);
        }

        Keys(J(s.Forecast("tax_level_quote", "{\"level\":\"Treasury\"}")), "ok reasonRu goldDelta menDelta prestigeCost textRu");
        Assert.True(J(s.Forecast("tax_level_quote", "{\"level\":\"1\"}")).TryGetProperty("error", out _));
    }

    [Fact]
    public void Start867_FourOwnTwoUnderEaldormenFourVassals()
    {
        Session s = SessionTests.NewGame();
        JsonElement d = Q(s, "domain");
        Assert.Equal("король Уэссекса", d.GetProperty("titlesRu")[0].GetString());
        Assert.Equal(10, d.GetProperty("counties").GetInt32());
        Assert.Equal(4, d.GetProperty("direct").GetProperty("counties").GetArrayLength());
        Assert.Equal(new[] { "Чичестер", "Эссекс" }, d.GetProperty("abstract").GetProperty("counties").EnumerateArray().Select(x => x.GetProperty("nameRu").GetString()));
        Assert.Equal(4, d.GetProperty("vassals").GetArrayLength());
        Assert.Contains(d.GetProperty("vassals").EnumerateArray(), v => v.GetProperty("titleRu").GetString() == "элдормен Уилтшира");
        Assert.Equal("3 + 0 за ваше умение «Хозяйство» (4: по одному за каждые 10) + 1 за титул короля = 4. Больше 10 не бывает", d.GetProperty("limit").GetProperty("formulaRu").GetString());
        Assert.Equal(4, Q(s, "realm").GetProperty("domain").GetInt32());

        // Every county view and the map name the tenure alike; the domain is the direct part only.
        (string Id, string Tenure)[] want = { ("cty.winchester", "direct"), ("cty.chichester", "abstract"), ("cty.wilton", "vassal") };
        JsonElement map = J(s.State()).GetProperty("map").GetProperty("counties");
        foreach ((string id, string tenure) in want)
        {
            string arg = "{\"id\":\"" + id + "\"}";
            JsonElement county = Q(s, "county", arg);
            Assert.Equal(tenure, county.GetProperty("tenure").GetString());
            Assert.Equal(tenure == "direct", county.GetProperty("domain").GetBoolean());
            Assert.Equal(tenure, Q(s, "county_sheet", arg).GetProperty("tenure").GetString());
            JsonElement onMap = map.EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);
            Assert.Equal(tenure, onMap.GetProperty("tenure").GetString());
            Assert.Equal(tenure == "direct", onMap.GetProperty("domain").GetBoolean());
        }

        Assert.True(IsNull(Q(s, "county", "{\"id\":\"cty.york\"}"), "tenure"), "a foreign county has no tenure");
        Assert.Equal(4, map.EnumerateArray().Count(x => x.GetProperty("domain").GetBoolean()));
        Assert.Equal(4, Q(s, "council").GetProperty("domain").GetArrayLength());
    }

    /// <summary>20 §8.5: one truth across the screens before the first pulse and after two years, and reading leaves no trace.</summary>
    [Fact]
    public void Invariants_AtStartAndAfterTwoYears()
    {
        Session s = SessionTests.NewGame();
        CheckInvariants(s, true);
        Run(s, 31);
        CheckInvariants(s, false);
        Run(s, 700);
        CheckInvariants(s, null);
    }

    private static void CheckInvariants(Session s, bool? preview)
    {
        ulong hash = s.World.ComputeHash();
        JsonElement t = Q(s, "treasury"), d = Q(s, "domain"), v = Q(s, "vassals"), w = Q(s, "realm_works");
        JsonElement hud = J(s.State()).GetProperty("hud");
        s.Forecast("tax_level_quote", "{\"level\":\"Banners\"}");
        Assert.Equal(hash, s.World.ComputeHash());

        if (preview.HasValue)
        {
            Assert.Equal(preview.Value, t.GetProperty("preview").GetBoolean());
            Assert.Equal(preview.Value, !t.TryGetProperty("net", out _));
        }

        string[] sources = { "domain", "vassals", "abstract" };
        Assert.Equal(N(t, "gross"), sources.Sum(k => LineOf(t, k)));
        if (!t.GetProperty("preview").GetBoolean())
        {
            Assert.True(s.Sim.Economy.TryGetLedger(s.Player, out RealmLedger l));
            Assert.Equal(N(t, "gross"), Money(l.Gross));
            Assert.InRange(LineOf(t, "vassals") + LineOf(t, "abstract") - Money(l.VassalIncome), -0.011m, 0.011m);
            decimal net = t.GetProperty("income").EnumerateArray().Sum(x => N(x, "value")) - t.GetProperty("expenses").EnumerateArray().Sum(x => N(x, "value"));
            Assert.InRange(net - N(t, "net"), -0.05m, 0.05m);
        }

        JsonElement direct = d.GetProperty("direct"), shared = d.GetProperty("abstract");
        Assert.Equal(LineOf(t, "domain"), N(direct, "income"));
        Assert.Equal(N(direct, "income"), direct.GetProperty("counties").EnumerateArray().Sum(x => N(x, "take")));
        Assert.Equal(LineOf(t, "abstract"), N(shared, "income"));
        Assert.Equal(N(shared, "income"), shared.GetProperty("counties").EnumerateArray().Sum(x => N(x, "take")));

        JsonElement sum = v.GetProperty("summary");
        Assert.Equal(LineOf(t, "vassals"), N(sum, "paid"));
        Assert.Equal(N(sum, "paid"), v.GetProperty("vassals").EnumerateArray().Sum(x => N(x, "paid")));
        Assert.Equal(N(sum, "paid"), d.GetProperty("vassals").EnumerateArray().Sum(x => N(x, "paid")));
        Assert.Equal(N(shared, "income"), N(sum.GetProperty("abstract"), "income"));
        Assert.Equal(sum.GetProperty("levyToUs").GetInt32(), v.GetProperty("vassals").EnumerateArray().Sum(x => x.GetProperty("levyToUs").GetInt32()));

        // The same counties everywhere, and the same number of them.
        string?[] own = direct.GetProperty("counties").EnumerateArray().Select(x => x.GetProperty("id").GetString()).Order().ToArray();
        Assert.Equal(own, w.GetProperty("counties").EnumerateArray().Where(x => x.GetProperty("tenure").GetString() == "direct").Select(x => x.GetProperty("county").GetString()).Order());
        Assert.Equal(own.Length, d.GetProperty("limit").GetProperty("used").GetInt32());
        Assert.Equal(own.Length, Q(s, "realm").GetProperty("domain").GetInt32());
        Assert.Equal(own.Length, t.GetProperty("domainCounties").GetInt32());
        Assert.Equal(d.GetProperty("limit").GetProperty("max").GetInt32(), t.GetProperty("domainLimit").GetInt32());
        Assert.Equal(d.GetProperty("counties").GetInt32(), own.Length + shared.GetProperty("counties").GetArrayLength() + d.GetProperty("vassals").EnumerateArray().Sum(x => x.GetProperty("counties").GetArrayLength()));
        Assert.Equal(d.GetProperty("counties").GetInt32(), w.GetProperty("counties").GetArrayLength());

        // The monthly balance of the HUD (one decimal), the Treasury and «Стройки».
        Assert.Equal(N(t, "monthly"), N(w, "monthlyNet"));
        Assert.InRange(N(hud, "goldDelta") - N(t, "monthly"), -0.06m, 0.06m);
    }

    private static decimal Money(Fx v) => decimal.Parse(v.ToString(2), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>No Latin letters in the names, reasons and notes of the menus (17 «латиница не выводится»).</summary>
    [Fact]
    public void Texts_AreRussian()
    {
        Session s = SessionTests.NewGame();
        for (int year = 0; year < 3; year++)
        {
            foreach (string v in Views)
            {
                NoLatin(v, Q(s, v));
            }

            foreach (string level in new[] { "Balance", "Treasury", "Banners" })
            {
                NoLatin(level, J(s.Forecast("tax_level_quote", "{\"level\":\"" + level + "\"}")));
            }

            // A full queue and an empty purse bring out the other refusals.
            s.World.Rulers.Get(s.Player).Gold = year == 0 ? Fx.FromInt(2000) : Fx.Zero;
            foreach (JsonElement o in Options(s).Where(o => o.GetProperty("allowed").GetBoolean()).DistinctBy(o => o.GetProperty("holding").GetString()).Take(3).ToList())
            {
                s.Submit("{\"kind\":\"start_construction\"," + Order(o) + "}");
            }

            Run(s, 200);
        }
    }

    private static void NoLatin(string path, JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty p in e.EnumerateObject())
                {
                    NoLatin(path + "." + p.Name, p.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement x in e.EnumerateArray())
                {
                    NoLatin(path, x);
                }

                break;
            case JsonValueKind.String when path.EndsWith("Ru", StringComparison.Ordinal) && !path.EndsWith("effectsRu", StringComparison.Ordinal):
                Assert.False(Regex.IsMatch(e.GetString()!, "[A-Za-z]"), path + ": " + e.GetString());
                Assert.NotEqual("Сейчас нельзя", e.GetString());
                break;
        }
    }

    private static IEnumerable<JsonElement> Options(Session s) =>
        Q(s, "county_sheet", "{\"id\":\"cty.winchester\"}").GetProperty("holdings").EnumerateArray().SelectMany(h => h.GetProperty("options").EnumerateArray());

    private static string Order(JsonElement quote) => "\"holding\":\"" + quote.GetProperty("holding").GetString() + "\",\"line\":" + quote.GetProperty("line").GetInt32();

    [Fact]
    public void Works_ProjectPlanAndRefund()
    {
        Session s = SessionTests.NewGame();
        JsonElement pick = Options(s).First(o => o.GetProperty("allowed").GetBoolean() && o.GetProperty("line").GetInt32() > 0);
        Assert.Contains("queued", s.Submit("{\"kind\":\"start_construction\"," + Order(pick) + "}"));
        Run(s, 1);
        JsonElement w = Q(s, "realm_works");
        JsonElement p = Assert.Single(w.GetProperty("projects").EnumerateArray());
        Keys(p, "id holding holdingRu county countyRu line level nameRu done total monthly stall stallRu readyOn readyOnRu paid refund");
        Assert.Equal("waiting", p.GetProperty("stall").GetString());
        Assert.Equal(0, w.GetProperty("badge").GetProperty("count").GetInt32());
        Assert.Equal(1, w.GetProperty("queue").GetProperty("active").GetInt32());
        Assert.Matches("^\\d{4}-\\d\\d-01$", p.GetProperty("readyOn").GetString());
        int slots = w.GetProperty("counties").EnumerateArray().SelectMany(c => c.GetProperty("holdings").EnumerateArray()).SelectMany(h => h.GetProperty("slots").EnumerateArray())
            .Count(x => x.ValueKind == JsonValueKind.Object && x.GetProperty("building").GetBoolean());
        Assert.Equal(1, slots);

        // The date promised on the card is the day the building stands.
        string ready = p.GetProperty("readyOn").GetString()!;

        // An empty purse: the order is refused, the plan is open, and the plan says what it waits for.
        s.World.Rulers.Get(s.Player).Gold = Fx.Zero;
        JsonElement poor = Options(s).First(o => o.GetProperty("refusal").GetString() == "NoGold");
        Assert.True(poor.GetProperty("planAllowed").GetBoolean());
        Assert.True(IsNull(poor, "planReasonRu"));
        Assert.Contains("queued", s.Submit("{\"kind\":\"plan_construction\"," + Order(poor) + "}"));
        Run(s, 1);
        JsonElement plan = Assert.Single(Q(s, "realm_works").GetProperty("plan").EnumerateArray());
        Keys(plan, "index holding holdingRu county countyRu line nameRu price waitRu");
        Assert.Equal("ждёт денег", plan.GetProperty("waitRu").GetString());
        JsonElement again = J(s.Forecast("build_quote", "{" + Order(poor) + "}"));
        Assert.False(again.GetProperty("planAllowed").GetBoolean());
        Assert.Equal("Уже в плане", again.GetProperty("planReasonRu").GetString());
        Assert.Contains("queued", s.Submit("{\"kind\":\"plan_construction\"," + Order(poor) + ",\"remove\":true}"));
        Run(s, 1);
        Assert.Empty(Q(s, "realm_works").GetProperty("plan").EnumerateArray());

        // The refund of the card is what the treasury gets; an order without the line is an error.
        Assert.Contains("rejected", s.Submit("{\"kind\":\"cancel_construction\",\"holding\":\"" + p.GetProperty("holding").GetString() + "\"}"));
        s.World.Rulers.Get(s.Player).Gold = Fx.FromInt(1000);
        while (string.CompareOrdinal(J(s.State()).GetProperty("date").GetString(), ready) < 0)
        {
            Assert.Single(Q(s, "realm_works").GetProperty("projects").EnumerateArray());
            JsonElement now = Q(s, "realm_works").GetProperty("projects")[0];
            Assert.Equal(ready, now.GetProperty("readyOn").GetString());
            Run(s, 1);
        }

        Run(s, 1);
        Assert.Empty(Q(s, "realm_works").GetProperty("projects").EnumerateArray());
    }

    [Fact]
    public void Works_CancelGivesTheRefundOfTheCard()
    {
        Session s = SessionTests.NewGame();
        JsonElement pick = Options(s).First(o => o.GetProperty("allowed").GetBoolean() && o.GetProperty("line").GetInt32() > 0);
        s.Submit("{\"kind\":\"start_construction\"," + Order(pick) + "}");
        Run(s, 1);
        JsonElement p = Q(s, "realm_works").GetProperty("projects")[0];
        Fx before = s.World.Rulers.Get(s.Player).Gold;
        Assert.Contains("queued", s.Submit("{\"kind\":\"cancel_construction\"," + Order(p) + "}"));
        Run(s, 1);
        Assert.Equal(before + p.GetProperty("refund").GetInt32(), s.World.Rulers.Get(s.Player).Gold);
        Assert.Empty(Q(s, "realm_works").GetProperty("projects").EnumerateArray());
    }

    /// <summary>A founding has no holding yet: the card names it by its site, and the same pair cancels it.</summary>
    [Fact]
    public void Works_FoundingIsCancelledByItsCard()
    {
        Session s = SessionTests.NewGame();
        s.World.Rulers.Get(s.Player).Gold = Fx.FromInt(1000);
        s.World.Counties.Get(s.County("cty.winchester")).Development = 45;
        JsonElement site = Q(s, "realm_works").GetProperty("counties").EnumerateArray().First(c => c.GetProperty("county").GetString() == "cty.winchester").GetProperty("freeSites")[0];
        Assert.True(site.GetProperty("allowed").GetBoolean(), site.ToString());
        Assert.Contains("queued", s.Submit("{\"kind\":\"found_holding\",\"county\":\"cty.winchester\",\"place\":\"" + site.GetProperty("place").GetString() + "\",\"type\":\"" + site.GetProperty("type").GetString() + "\"}"));
        Run(s, 1);
        JsonElement p = Assert.Single(Q(s, "realm_works").GetProperty("projects").EnumerateArray());
        Assert.True(IsNull(p, "holding"));
        Assert.Contains("queued", s.Submit("{\"kind\":\"cancel_construction\",\"holding\":null,\"line\":" + p.GetProperty("line").GetInt32() + "}"));
        Run(s, 1);
        Assert.Empty(Q(s, "realm_works").GetProperty("projects").EnumerateArray());
    }

    [Fact]
    public void Works_StalledProjectIsCounted()
    {
        Session s = SessionTests.NewGame();
        JsonElement pick = Options(s).First(o => o.GetProperty("allowed").GetBoolean());
        s.Submit("{\"kind\":\"start_construction\"," + Order(pick) + "}");
        Run(s, 1);
        BuildProject p = s.World.Works.Projects[0];
        p.Stall = StallReason.Gold;
        s.World.Works.Projects[0] = p;
        JsonElement w = Q(s, "realm_works");
        Assert.Equal(1, w.GetProperty("badge").GetProperty("count").GetInt32());
        Assert.Equal("gold", w.GetProperty("projects")[0].GetProperty("stall").GetString());
        Assert.Equal("в казне пусто", w.GetProperty("projects")[0].GetProperty("stallRu").GetString());
        Assert.True(IsNull(w.GetProperty("projects")[0], "readyOn"), "no promise while the work stands");
    }

    /// <summary>The forecast of a new contract is what the books show after it, and the refusals carry their numbers.</summary>
    [Fact]
    public void Contract_ForecastComesTrue()
    {
        Session s = SessionTests.NewGame();
        JsonElement q = J(s.Forecast("tax_level_quote", "{\"level\":\"Treasury\"}"));
        Assert.False(q.GetProperty("ok").GetBoolean());
        Assert.Equal("Не хватает престижа: 0 из 200", q.GetProperty("reasonRu").GetString());
        Assert.StartsWith("Налог 20 → 30 %, люди 25 → 15 %: +", q.GetProperty("textRu").GetString());

        s.World.Rulers.Get(s.Player).Prestige = Fx.FromInt(300);
        JsonElement before = Q(s, "vassals");
        Assert.True(before.GetProperty("contract").GetProperty("canChange").GetBoolean());
        Assert.True(IsNull(before.GetProperty("contract"), "reasonRu"));
        Assert.True(before.GetProperty("badge").GetProperty("dot").GetBoolean());
        JsonElement option = before.GetProperty("contract").GetProperty("options").EnumerateArray().Single(x => x.GetProperty("key").GetString() == "Treasury");
        Assert.Equal(N(q, "goldDelta"), N(option, "goldDelta"));
        Assert.Equal(q.GetProperty("menDelta").GetInt32(), option.GetProperty("menDelta").GetInt32());
        int levy = Q(s, "treasury").GetProperty("levyAvailable").GetInt32();
        decimal shared = Shared(before);

        Assert.Contains("queued", s.Submit("{\"kind\":\"set_tax_level\",\"level\":\"Treasury\"}"));
        Run(s, 1);
        JsonElement after = Q(s, "vassals");
        Assert.Equal("Treasury", after.GetProperty("contract").GetProperty("current").GetString());
        Assert.InRange(Shared(after) - shared - N(q, "goldDelta"), -0.021m, 0.021m);
        Assert.Equal(levy + q.GetProperty("menDelta").GetInt32(), Q(s, "treasury").GetProperty("levyAvailable").GetInt32());
        Assert.All(after.GetProperty("vassals").EnumerateArray(), v => Assert.Equal(v.GetProperty("autonomy").GetString() == "free" ? 10 : 30, v.GetProperty("sharePct").GetInt32())); // 20 §9.5: the Ряд does not touch a free vassal
        Assert.False(after.GetProperty("contract").GetProperty("canChange").GetBoolean());
        Assert.StartsWith("Ряд меняли недавно: снова можно с ", after.GetProperty("contract").GetProperty("reasonRu").GetString());
        Assert.StartsWith("0872-01-", after.GetProperty("contract").GetProperty("cooldownUntil").GetString());
        CheckInvariants(s, true);
        Run(s, 31);
        CheckInvariants(s, false);
    }

    private static decimal Shared(JsonElement vassals) => N(vassals.GetProperty("summary"), "paid") + N(vassals.GetProperty("summary").GetProperty("abstract"), "income");

    /// <summary>A granted county leaves the domain on every screen the next day, not after the next pulse.</summary>
    [Fact]
    public void Grant_MovesTheCountyAtOnce()
    {
        Session s = SessionTests.NewGame();
        Run(s, 31);
        JsonElement d = Q(s, "domain");
        Assert.Equal(Q(s, "realm").GetProperty("grants").ToString(), d.GetProperty("grants").ToString());
        JsonElement g = d.GetProperty("grants").EnumerateArray().First(x => d.GetProperty("direct").GetProperty("counties").EnumerateArray().Any(c => c.GetProperty("id").GetString() == x.GetProperty("title").GetString()));
        Assert.Contains("queued", s.Submit("{\"kind\":\"grant_title\",\"title\":\"" + g.GetProperty("title").GetString() + "\",\"recipient\":\"" + g.GetProperty("to")[0].GetProperty("id").GetString() + "\"}"));
        Run(s, 1);
        Assert.Equal(3, Q(s, "domain").GetProperty("limit").GetProperty("used").GetInt32());
        CheckInvariants(s, true);
        Run(s, 31);
        CheckInvariants(s, false);
    }

    [Fact]
    public void Vassals_SortedAsAsked()
    {
        Session s = SessionTests.NewGame();
        Assert.Equal("power", Q(s, "vassals").GetProperty("sort").GetString());
        int[] power = Q(s, "vassals", "{\"sort\":\"power\"}").GetProperty("vassals").EnumerateArray().Select(v => v.GetProperty("levyOwn").GetInt32()).ToArray();
        Assert.Equal(power.OrderByDescending(x => x), power);
        decimal[] paid = Q(s, "vassals", "{\"sort\":\"paid\"}").GetProperty("vassals").EnumerateArray().Select(v => N(v, "paid")).ToArray();
        Assert.Equal(paid.OrderByDescending(x => x), paid);
        int[] op = Q(s, "vassals", "{\"sort\":\"op\"}").GetProperty("vassals").EnumerateArray().Select(v => v.GetProperty("op").GetInt32()).ToArray();
        Assert.Equal(op.OrderBy(x => x), op);
        JsonElement cornwall = Q(s, "vassals").GetProperty("vassals").EnumerateArray().Single(v => v.GetProperty("counties").EnumerateArray().Any(c => c.GetProperty("id").GetString() == "cty.cornwall"));
        Assert.Equal("правитель Корнуолла", cornwall.GetProperty("titleRu").GetString());
        Assert.False(IsNull(cornwall, "noteRu"));
    }

    /// <summary>Asking for the menus every month does not change a single day of the game.</summary>
    [Fact]
    public void Reading_LeavesTheGameUnchanged()
    {
        Session read = SessionTests.NewGame();
        Session blind = SessionTests.NewGame();
        for (int m = 0; m < 14; m++)
        {
            foreach (string v in Views)
            {
                read.Query(v, "{}");
            }

            read.Forecast("tax_level_quote", "{\"level\":\"Treasury\"}");
            Run(read, 30);
            Run(blind, 30);
            Assert.Equal(blind.World.ComputeHash(), read.World.ComputeHash());
        }
    }

    [Fact]
    public void Orders_OfTheMenusAreParsed()
    {
        Session s = SessionTests.NewGame();
        CharacterId burgred = s.World.Titles.Get(s.Title("kgd.mercia")).Holder;
        MK.Sim.Commands.Command? c = CommandMapper.Map(s, JsonValue.Parse("{\"kind\":\"propose_alliance\",\"partner\":\"" + burgred.Packed + "\"}"), out string? error);
        Assert.Null(error);
        Assert.IsType<MK.Sim.Commands.ProposeAllianceCommand>(c);
        Assert.Contains("queued", s.Submit("{\"kind\":\"set_build_automation\",\"county\":null,\"on\":true}"));
        Run(s, 1);
        Assert.True(Q(s, "realm_works").GetProperty("autoBuild").GetProperty("realm").GetBoolean());
    }

    /// <summary>An order shows in the monthly balance the next day, and a cancelled one leaves it at once, on every screen.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    public void MonthlyNet_CountsTheWorksOfToday(int day)
    {
        Session s = SessionTests.NewGame();
        s.World.Rulers.Get(s.Player).Gold = Fx.FromInt(1000);
        Run(s, day);
        decimal before = N(Q(s, "treasury"), "monthly");
        for (int i = 0; i < 2; i++)
        {
            JsonElement pick = J(s.Forecast("build_quote", "{" + Order(Options(s).First(o => o.GetProperty("allowed").GetBoolean() && o.GetProperty("line").GetInt32() > 0)) + "}"));
            Assert.Equal(before, decimal.Parse(pick.GetProperty("netBefore").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
            decimal after = decimal.Parse(pick.GetProperty("netAfter").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(IsNull(pick, "brokeOn"));
            Assert.Contains("queued", s.Submit("{\"kind\":\"start_construction\"," + Order(pick) + "}"));
            Run(s, 1);
            Assert.InRange(N(Q(s, "treasury"), "monthly") - after, -0.02m, 0.02m);
            CheckInvariants(s, null);
            before = N(Q(s, "treasury"), "monthly");
        }

        JsonElement p = Q(s, "realm_works").GetProperty("projects")[0];
        s.Submit("{\"kind\":\"cancel_construction\"," + Order(p) + "}");
        Run(s, 1);
        Assert.InRange(N(Q(s, "treasury"), "monthly") - before - N(p, "monthly"), -0.02m, 0.02m);
        Run(s, 31);
        CheckInvariants(s, false);
    }

    /// <summary>The day the quote names is the day the works stop for want of gold.</summary>
    [Fact]
    public void BuildQuote_NamesTheDayTheMoneyEnds()
    {
        Session s = SessionTests.NewGame();
        s.World.Rulers.Get(s.Player).Gold = Fx.FromInt(1000);
        for (int i = 0; i < 2; i++)
        {
            s.Submit("{\"kind\":\"start_construction\"," + Order(Options(s).Where(o => o.GetProperty("allowed").GetBoolean()).MaxBy(o => o.GetProperty("price").GetInt32())) + "}");
            Run(s, 1);
        }

        Run(s, 31);
        JsonElement pick = Options(s).Where(o => o.GetProperty("allowed").GetBoolean()).MaxBy(o => o.GetProperty("price").GetInt32());
        decimal after = decimal.Parse(J(s.Forecast("build_quote", "{" + Order(pick) + "}")).GetProperty("netAfter").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(after < 0m, "the third work must eat the income: " + after);
        s.World.Rulers.Get(s.Player).Gold = Fx.FromInt(pick.GetProperty("deposit").GetInt32() + (int)(-after * 2.5m));
        JsonElement q = J(s.Forecast("build_quote", "{" + Order(pick) + "}"));
        string stop = q.GetProperty("brokeOn").GetString()!;
        Assert.False(IsNull(q, "brokeOnRu"));
        Assert.Contains("queued", s.Submit("{\"kind\":\"start_construction\"," + Order(pick) + "}"));
        while (!Q(s, "realm_works").GetProperty("projects").EnumerateArray().Any(x => x.GetProperty("stall").GetString() == "gold"))
        {
            Run(s, 1);
            Assert.True(string.CompareOrdinal(J(s.State()).GetProperty("date").GetString(), stop) <= 0, "no stop by " + stop);
        }

        Assert.Equal(stop[..7], J(s.State()).GetProperty("date").GetString()![..7]);
    }

    /// <summary>The confirmation of a grant tells the domain, the income and the balance as they will be, for every land and man on offer.</summary>
    [Fact]
    public void Grant_ForecastComesTrue_AndTheCapitalIsWarnedOf()
    {
        Session probe = SessionTests.NewGame();
        JsonElement grants = Q(probe, "domain").GetProperty("grants");
        int checkedOnes = 0;
        foreach (JsonElement g in grants.EnumerateArray())
        {
            foreach (JsonElement to in g.GetProperty("to").EnumerateArray().Take(2))
            {
                Session s = SessionTests.NewGame();
                Run(s, 31);
                string title = g.GetProperty("title").GetString()!;
                ulong hash = s.World.ComputeHash();
                JsonElement f = J(s.Forecast("grant_quote", "{\"title\":\"" + title + "\",\"to\":\"" + to.GetProperty("id").GetString() + "\"}"));
                Assert.Equal(hash, s.World.ComputeHash());
                Keys(f, "ok reasonRu title titleRu to toRu capital used usedAfter max domainDelta taxDelta netDelta warnRu rows");
                Assert.True(f.GetProperty("ok").GetBoolean());
                Assert.Equal(g.GetProperty("capital").GetBoolean(), !IsNull(f, "warnRu"));
                JsonElement before = Q(s, "treasury");
                Assert.Contains("queued", s.Submit("{\"kind\":\"grant_title\",\"title\":\"" + title + "\",\"recipient\":\"" + to.GetProperty("id").GetString() + "\"}"));
                Run(s, 1);
                JsonElement after = Q(s, "treasury");
                Assert.Equal(f.GetProperty("usedAfter").GetInt32(), after.GetProperty("domainCounties").GetInt32());
                Assert.InRange(LineOf(after, "domain") - LineOf(before, "domain") - N(f, "domainDelta"), -0.05m, 0.05m);
                Assert.InRange(LineOf(after, "vassals") + LineOf(after, "abstract") - LineOf(before, "vassals") - LineOf(before, "abstract") - N(f, "taxDelta"), -0.05m, 0.05m);
                Assert.InRange(N(after, "monthly") - N(before, "monthly") - N(f, "netDelta"), -0.1m, 0.1m);
                checkedOnes++;
            }
        }

        Assert.True(checkedOnes >= 4);
        Assert.True(J(probe.Forecast("grant_quote", "{}")).TryGetProperty("error", out _));
    }

    /// <summary>The witan says what a task gives before the order, in the words the seat shows after it.</summary>
    [Fact]
    public void Council_TaskEffectIsKnownBeforeTheOrder()
    {
        Session s = SessionTests.NewGame();
        JsonElement c = Q(s, "council");
        JsonElement e = c.GetProperty("taskEffects").EnumerateArray().First(x => x.GetProperty("task").GetString() == "Taxes");
        Assert.Contains("queued", s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Treasurer\",\"task\":\"Taxes\"}"));
        Run(s, 1);
        JsonElement seat = Q(s, "council").GetProperty("seats").EnumerateArray().Single(x => x.GetProperty("seat").GetString() == "treasurer");
        Assert.Equal(e.GetProperty("effectRu").GetString(), seat.GetProperty("effectRu").GetString());
        Assert.All(c.GetProperty("taskEffects").EnumerateArray(), x => Assert.DoesNotMatch("[A-Za-z]", x.GetProperty("effectRu").GetString()!));
    }
}
