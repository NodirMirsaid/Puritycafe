using System.Text.Json;
using System.Text.RegularExpressions;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim.Economy;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>Doc 20, wave M2, the host side of §8.3: the tenure order, the dues by opinion, the free vassal, the spymaster, АП7, the old saves.</summary>
public class PowerMenusM2HostTests
{
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    private static JsonElement Q(Session s, string view, string args = "{}") => J(s.Query(view, args));

    private static JsonElement F(Session s, string kind, string args) => J(s.Forecast(kind, args));

    private static string Hash(Session s) => J(s.State()).GetProperty("hash").GetString()!;

    private static string Id(CharacterId c) => c.Packed.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static CharacterId Holder(Session s, string county) => WarQueries.CountyHolder(s.World, s.County(county));

    private static void SetOpinion(Session s, CharacterId who, int value)
    {
        s.World.Roleplay.SetRegard(who, s.Player, RegardKind.Sway, 0, s.World.Date.AddYears(3));
        s.World.Roleplay.SetRegard(who, s.Player, RegardKind.Sway, value - RoleplayOpinion.Total(s.World, who, s.Player), s.World.Date.AddYears(3));
    }

    private static void NoLatin(JsonElement e)
    {
        foreach (Match m in Regex.Matches(e.GetRawText(), "\"(?:[a-zA-Z]*Ru|title|text)\":\"([^\"]*)\""))
        {
            Assert.DoesNotMatch("[A-Za-z]", Regex.Unescape(m.Groups[1].Value));
        }
    }

    private static JsonElement CountyOf(JsonElement domain, Func<JsonElement, bool> which)
        => domain.GetProperty("direct").GetProperty("counties").EnumerateArray().Concat(domain.GetProperty("abstract").GetProperty("counties").EnumerateArray()).First(which);

    [Fact]
    public void Tenure_ButtonForecastAndOrderAgree_AndTheJournalReplays()
    {
        Session s = SessionTests.NewGame();
        JsonElement domain = Q(s, "domain");
        JsonElement row = CountyOf(domain, c => c.GetProperty("tenureAction").GetProperty("ok").GetBoolean());
        string county = row.GetProperty("id").GetString()!;
        JsonElement act = row.GetProperty("tenureAction");
        string to = act.GetProperty("to").GetString()!;
        string args = "{\"county\":\"" + county + "\",\"tenure\":\"" + to + "\"}";
        string hash = Hash(s);
        JsonElement q = F(s, "tenure_quote", args);
        Assert.Equal(hash, Hash(s));
        Assert.True(q.GetProperty("ok").GetBoolean());
        Assert.Equal(act.GetProperty("deltaTotal").GetDecimal(), q.GetProperty("deltaTotal").GetDecimal());
        Assert.Equal(act.GetProperty("forecastRu").GetString(), q.GetProperty("textRu").GetString());
        Assert.Equal(act.GetRawText(), Q(s, "county", "{\"id\":\"" + county + "\"}").GetProperty("tenureAction").GetRawText());
        decimal parts = q.GetProperty("deltaDomain").GetDecimal() + q.GetProperty("deltaCounty").GetDecimal() + q.GetProperty("deltaOther").GetDecimal();
        Assert.InRange(q.GetProperty("deltaTotal").GetDecimal() - parts, -0.02m, 0.02m);
        NoLatin(q);

        // The capital says why not, by the check of the order itself.
        JsonElement no = CountyOf(domain, c => !c.GetProperty("tenureAction").GetProperty("ok").GetBoolean());
        string why = no.GetProperty("tenureAction").GetProperty("reasonRu").GetString()!;
        Assert.DoesNotMatch("[A-Za-z]", why);
        string refused = s.Submit("{\"kind\":\"set_county_tenure\",\"county\":\"" + no.GetProperty("id").GetString() + "\",\"tenure\":\""
            + no.GetProperty("tenureAction").GetProperty("to").GetString() + "\"}");
        Assert.Contains("rejected", refused);

        Assert.Contains("queued", s.Submit("{\"kind\":\"set_county_tenure\",\"county\":\"" + county + "\",\"tenure\":\"" + to + "\"}"));
        s.Advance(1);
        JsonElement after = CountyOf(Q(s, "domain"), c => c.GetProperty("id").GetString() == county);
        Assert.Equal(to, after.GetProperty("tenure").GetString());
        JsonElement back = after.GetProperty("tenureAction");
        Assert.False(back.GetProperty("ok").GetBoolean());
        Assert.StartsWith("Меняли недавно: снова можно с ", back.GetProperty("reasonRu").GetString());
        Assert.Equal(JsonValueKind.String, back.GetProperty("availableOnRu").ValueKind);
        Session again = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), s.Save(), out bool ok);
        Assert.True(ok);
        Assert.Equal(Hash(s), Hash(again));
    }

    [Fact]
    public void Tenure_OfAForeignCounty_AndOfNonsense()
    {
        Session s = SessionTests.NewGame();
        JsonElement q = F(s, "tenure_quote", "{\"county\":\"cty.tamworth\",\"tenure\":\"direct\"}");
        Assert.False(q.GetProperty("ok").GetBoolean());
        Assert.DoesNotMatch("[A-Za-z]", q.GetProperty("reasonRu").GetString()!);
        Assert.True(F(s, "tenure_quote", "{\"county\":\"cty.tamworth\",\"tenure\":\"x\"}").TryGetProperty("error", out _));
        Assert.Equal(JsonValueKind.Null, Q(s, "county", "{\"id\":\"cty.tamworth\"}").GetProperty("tenureAction").ValueKind);
    }

    [Theory]
    [InlineData(-60, 12, 0.60, "недоимки ×0,60", true)]
    [InlineData(-10, 17, 0.85, "недоимки ×0,85", true)]
    [InlineData(10, 20, 1.00, null, false)]
    [InlineData(55, 22, 1.10, "платит охотно ×1,10", false)]
    public void Vassals_ShowTheDuesByOpinion(int opinion, int share, double mult, string? word, bool arrears)
    {
        Session s = SessionTests.NewGame();
        CharacterId v = Holder(s, "cty.reading");
        // The rates of the Ряд are 20 % in «Равновесие»; the share is that times the opinion.
        int basePct = (VassalContracts.TaxRate(s.Balance, s.World.Rulers.Get(s.Player), false) * 100).RoundToInt();
        SetOpinion(s, v, opinion);
        JsonElement row = Q(s, "vassals").GetProperty("vassals").EnumerateArray().Single(x => x.GetProperty("id").GetString() == Id(v));
        Assert.InRange(row.GetProperty("sharePct").GetInt32() - (share * basePct / 20.0), -1.0, 1.0);
        Assert.Equal((decimal)mult, row.GetProperty("taxMult").GetDecimal());
        Assert.Equal(word, row.GetProperty("taxMultRu").GetString());
        Assert.Equal(arrears, row.GetProperty("arrears").GetBoolean());
        Assert.Equal("ordinary", row.GetProperty("autonomy").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("free").ValueKind);
    }

    [Fact]
    public void Cornwall_IsShownAsAFreeVassal_InTheVassalsAndInDiplomacy()
    {
        Session s = SessionTests.NewGame();
        CharacterId d = Holder(s, "cty.cornwall");
        SetOpinion(s, d, 10);
        JsonElement row = Q(s, "vassals").GetProperty("vassals").EnumerateArray().Single(x => x.GetProperty("id").GetString() == Id(d));
        Assert.Equal("free", row.GetProperty("autonomy").GetString());
        Assert.Equal("вольный", row.GetProperty("autonomyRu").GetString());
        Assert.Equal("B", row.GetProperty("noteReliability").GetString());
        Assert.Contains("в 867 г.", row.GetProperty("noteRu").GetString());
        JsonElement free = row.GetProperty("free");
        Assert.False(free.GetProperty("consents").GetBoolean());
        Assert.Equal(10, free.GetProperty("have").GetInt32());
        Assert.Equal(25, free.GetProperty("need").GetInt32());
        Assert.False(free.GetProperty("fights").GetBoolean());
        JsonElement terms = free.GetProperty("termsRu"); // 20 §9.5: dues, men, his own defence, war and alliances, the land, the title the terms hang on
        Assert.Equal(6, terms.GetArrayLength());
        Assert.StartsWith("Вольность держится на титуле: ", terms[5].GetString());
        Assert.Equal("людей не даёт: согласия нет", row.GetProperty("sendsLevyRu").GetString());
        Assert.Equal(0, row.GetProperty("levyToUs").GetInt32());
        NoLatin(row);

        SetOpinion(s, d, 30);
        row = Q(s, "vassals").GetProperty("vassals").EnumerateArray().Single(x => x.GetProperty("id").GetString() == Id(d));
        Assert.True(row.GetProperty("free").GetProperty("consents").GetBoolean());
        Assert.True(row.GetProperty("levyToUs").GetInt32() > 0);

        JsonElement diplomacy = Q(s, "diplomacy");
        JsonElement f = Assert.Single(diplomacy.GetProperty("freeVassals").EnumerateArray());
        Assert.Equal(Id(d), f.GetProperty("id").GetString());
        Assert.True(f.GetProperty("ours").GetBoolean());
        Assert.Equal(row.GetProperty("free").GetRawText(), f.GetProperty("free").GetRawText()); // one truth
        NoLatin(f);

        // The change of the Ряд says that it does not touch him.
        JsonElement q = F(s, "tax_level_quote", "{\"level\":\"Banners\"}");
        Assert.Equal("Вольных Ряд не касается: Дунгарт", q.GetProperty("noteRu").GetString());
    }

    // The words the screens of M2 need: the steps of the dues, the cooldown of the tenure order, the help of an ally, a seat without a task.
    [Fact]
    public void Screens_GetTheRulesFromTheHost_NotFromThePage()
    {
        Session s = SessionTests.NewGame();
        JsonElement[] steps = Q(s, "vassals").GetProperty("contract").GetProperty("opinionSteps").EnumerateArray().ToArray();
        Assert.Equal(new[] { "от +50 ×1,10", "от 0 до +49 ×1,00", "от −49 до −1 ×0,85", "−50 и ниже ×0,60" }, steps.Select(x => x.GetProperty("opinionRu").GetString() + " " + x.GetProperty("multRu").GetString()));
        Assert.Equal(12, F(s, "tenure_quote", "{\"county\":\"cty.chichester\",\"tenure\":\"direct\"}").GetProperty("cooldownMonths").GetInt32());

        JsonElement allied = Q(s, "diplomacy").GetProperty("rulers").EnumerateArray().Single(r => r.GetProperty("alliance").ValueKind != JsonValueKind.Null).GetProperty("alliance");
        Assert.Equal("marriage", allied.GetProperty("kind").GetString());
        Assert.Contains("если на вас нападут", allied.GetProperty("helpRu").GetString());
        NoLatin(allied);

        Assert.Equal("Без задачи", Q(s, "rp.intrigue").GetProperty("spymaster").GetProperty("effectRu").GetString());
        JsonElement cornwall = Q(s, "realm_works").GetProperty("counties").EnumerateArray().Single(c => c.GetProperty("county").GetString() == "cty.cornwall");
        Assert.Equal("вольный вассал Дунгарт — на его земле вы не строите", cornwall.GetProperty("lockedRu").GetString());
    }

    [Fact]
    public void Intrigue_TasksOfTheSpymaster_AndTheirOrder()
    {
        Session s = SessionTests.NewGame();
        JsonElement spy = Q(s, "rp.intrigue").GetProperty("spymaster");
        Assert.Equal(new[] { "Watch", "GuardCourt", "FindSecrets" }, spy.GetProperty("tasks").EnumerateArray().Select(t => t.GetProperty("task").GetString()));
        NoLatin(spy);
        int before = Q(s, "rp.intrigue").GetProperty("defence").GetProperty("value").GetInt32();
        Assert.Contains("queued", s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Spymaster\",\"task\":\"GuardCourt\"}"));
        s.Advance(1);
        JsonElement now = Q(s, "rp.intrigue");
        Assert.Equal("GuardCourt", now.GetProperty("spymaster").GetProperty("task").GetString());
        Assert.Equal("Беречь двор", now.GetProperty("spymaster").GetProperty("taskRu").GetString());
        Assert.Equal("GuardCourt", now.GetProperty("spymaster").GetProperty("tasks").EnumerateArray().Single(t => t.GetProperty("current").GetBoolean()).GetProperty("task").GetString());
        // the council view names every task it can be given (once it failed on the two new ones)
        foreach ((string seat, string task) in new[] { ("Spymaster", "FindSecrets"), ("Spymaster", "Watch"), ("Chaplain", "Church"), ("Treasurer", "Taxes"), ("Spymaster", "GuardCourt") })
        {
            Assert.Contains("queued", s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"" + seat + "\",\"task\":\"" + task + "\"}"));
            s.Advance(1);
            JsonElement sits = Q(s, "council").GetProperty("seats").EnumerateArray().Single(x => string.Equals(x.GetProperty("seat").GetString(), seat, System.StringComparison.OrdinalIgnoreCase));
            Assert.Equal(task, sits.GetProperty("task").GetString(), ignoreCase: true);
        }

        SchemeDefence d = SchemeSystem.DefenceOf(s.World, s.Player);
        Assert.True(d.Watch > 0);
        Assert.Equal(before + d.Watch, now.GetProperty("defence").GetProperty("value").GetInt32());
        Assert.Contains(now.GetProperty("defence").GetProperty("parts").EnumerateArray(), p => p.GetRawText().Contains("бережёт двор") || Regex.Unescape(p.GetRawText()).Contains("бережёт двор"));
        Assert.Equal("Чужих тайн вы не знаете. Поручите Соглядатаю искать их.", now.GetProperty("secretsEmptyRu").GetString());
    }

    // АП7: a plot found by the spymaster stops the clock by default, once; the midpoint is a toast that the setting makes a stop.
    [Theory]
    [InlineData("pause", true)]
    [InlineData("toast", false)]
    [InlineData("off", false)]
    public void FoundPlot_StopsTheClock_ByTheSetting(string mode, bool stops)
    {
        Session s = SessionTests.NewGame();
        Assert.Contains("plot_found", s.Configure("{}"));
        s.Configure("{\"plot_found\":\"" + mode + "\"}");
        CharacterId plotter = Holder(s, "cty.reading");
        s.World.Roleplay.Schemes.Clear();
        SchemeRow r = SchemeSystem.Draft(s.World, plotter, s.Player, CharacterId.None, SchemeKinds.Conspiracy);
        r.Id = s.World.Roleplay.NextSchemeId++;
        r.Risk = 1200; // found in the first month for sure
        s.World.Roleplay.Schemes.Add(r);
        bool seen = false;
        bool toast = false;
        for (int day = 0; day < 40; day++)
        {
            JsonElement step = J(s.Advance(1));
            foreach (JsonElement e in step.GetProperty("events").EnumerateArray())
            {
                if (e.GetProperty("kind").GetString() == "plot_found")
                {
                    Assert.False(seen);
                    seen = true;
                    Assert.Equal("pause", e.GetProperty("mode").GetString());
                    Assert.Equal(Id(plotter), e.GetProperty("who").GetString());
                    Assert.Equal("Раскрыт замысел против вас", e.GetProperty("title").GetString());
                    NoLatin(e);
                }
            }

            toast |= Regex.Unescape(step.GetProperty("rpToasts").GetRawText()).Contains("Раскрыт замысел", StringComparison.Ordinal);
        }

        Assert.Equal(stops, seen);
        Assert.Equal(mode == "toast", toast);
    }

    private static JsonElement Ruler(Session s, CharacterId who) => Q(s, "diplomacy").GetProperty("rulers").EnumerateArray().Single(r => r.GetProperty("id").GetString() == Id(who));

    // 20 §9.5: a free vassal with a war of his own keeps his men; the rows and the terms say so.
    [Fact]
    public void Cornwall_AtWarHimself_KeepsHisMen()
    {
        Session s = SessionTests.NewGame();
        CharacterId d = Holder(s, "cty.cornwall");
        SetOpinion(s, d, 40);
        CharacterId far = s.Loaded.Character("ch.rhodri_mawr");
        WarDiplomacy.Declare(s.World, s.Balance, s.Balance.War!, d, CasusBelli.Claim, s.World.Characters.Get(far).PrimaryTitle, far);
        JsonElement row = Q(s, "vassals").GetProperty("vassals").EnumerateArray().Single(x => x.GetProperty("id").GetString() == Id(d));
        Assert.True(row.GetProperty("free").GetProperty("fights").GetBoolean());
        Assert.False(row.GetProperty("free").GetProperty("consents").GetBoolean());
        Assert.Equal("не шлёт: воюет сам, люди при нём", row.GetProperty("sendsLevyRu").GetString());
        Assert.Equal(0, row.GetProperty("levyToUs").GetInt32());
        NoLatin(row);
        SetOpinion(s, far, 90);
        Assert.Equal("С ним воюет ваш вольный вассал", F(s, "alliance_quote", "{\"partner\":\"" + Id(far) + "\"}").GetProperty("reasonRu").GetString());
    }

    // 20 §3.4: what the picker says before the order is what the seat gives after it.
    [Fact]
    public void Appoint_TheForecastIsWhatTheSeatGivesAfterwards()
    {
        Session s = SessionTests.NewGame();
        foreach (string task in new[] { "Taxes", "Develop" })
        {
            Assert.Contains("queued", s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Treasurer\",\"task\":\"" + task + "\"" + (task == "Develop" ? ",\"county\":\"cty.winchester\"" : string.Empty) + "}"));
            s.Advance(1);
            JsonElement council = Q(s, "council");
            string who = council.GetProperty("candidates").EnumerateArray().First(c => c.GetProperty("seat").ValueKind == JsonValueKind.Null
                && F(s, "appoint_quote", "{\"seat\":\"Treasurer\",\"character\":\"" + c.GetProperty("id").GetString() + "\"}").GetProperty("ok").GetBoolean()).GetProperty("id").GetString()!;
            string hash = Hash(s);
            JsonElement q = F(s, "appoint_quote", "{\"seat\":\"Treasurer\",\"character\":\"" + who + "\"}");
            Assert.Equal(hash, Hash(s));
            NoLatin(q);
            string Gives() => Q(s, "council").GetProperty("taskEffects").EnumerateArray().Single(x => x.GetProperty("task").GetString() == task
                && (task != "Develop" || x.GetProperty("county").GetString() == "cty.winchester")).GetProperty("effectRu").GetString()!;
            Assert.Equal(Gives(), q.GetProperty("nowRu").GetString());
            Assert.Contains("queued", s.Submit("{\"kind\":\"appoint_council\",\"seat\":\"Treasurer\",\"character\":\"" + who + "\"}"));
            s.Advance(1);
            Assert.Equal(q.GetProperty("thenRu").GetString(), Gives());
        }

        JsonElement no = F(s, "appoint_quote", "{\"seat\":\"Treasurer\",\"character\":\"" + Id(Holder(s, "cty.tamworth")) + "\"}");
        Assert.False(no.GetProperty("ok").GetBoolean());
        NoLatin(no);
        Assert.True(F(s, "appoint_quote", "{\"seat\":\"x\",\"character\":\"1\"}").TryGetProperty("error", out _));
    }

    // 20 §5.3: the wars of the others are seen in Diplomacy, and an attack on an ally comes as a toast by default.
    [Fact]
    public void WarOfAnAlly_IsToldOnce_AndStandsInDiplomacy()
    {
        Session s = SessionTests.NewGame();
        CharacterId ally = s.Loaded.Character("ch.burgred");
        CharacterId foe = s.Loaded.Character("ch.edmund_ea");
        Assert.NotEqual(JsonValueKind.Null, Ruler(s, ally).GetProperty("alliance").ValueKind);
        Assert.Equal(0, Ruler(s, foe).GetProperty("wars").GetArrayLength());
        WarDiplomacy.Declare(s.World, s.Balance, s.Balance.War!, foe, CasusBelli.Retaliation, s.World.Characters.Get(ally).PrimaryTitle, ally);
        JsonElement his = Assert.Single(Ruler(s, ally).GetProperty("wars").EnumerateArray());
        Assert.Equal("defender", his.GetProperty("side").GetString());
        Assert.EndsWith("(обороняется)", his.GetProperty("textRu").GetString());
        Assert.False(his.GetProperty("withUs").GetBoolean());
        Assert.EndsWith("(нападает)", Assert.Single(Ruler(s, foe).GetProperty("wars").EnumerateArray()).GetProperty("textRu").GetString());
        NoLatin(his);
        int told = 0;
        for (int day = 0; day < 5; day++)
        {
            foreach (JsonElement e in J(s.Advance(1)).GetProperty("events").EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "ally_war"))
            {
                told++;
                Assert.Equal("toast", e.GetProperty("mode").GetString());
                Assert.Equal(Id(ally), e.GetProperty("ally").GetString());
                Assert.Contains("не обязаны", e.GetProperty("text").GetString());
                NoLatin(e);
            }
        }

        Assert.Equal(1, told);
    }

    // The forecast of the alliance tells its two limits; the death of the ruler says which alliances ended with him.
    [Fact]
    public void Alliance_SaysHowLongItLives_AndTheHandoverSaysWhatEnded()
    {
        Session s = SessionTests.NewGame();
        CharacterId partner = s.Loaded.Character("ch.rhodri_mawr");
        JsonElement q = F(s, "alliance_quote", "{\"partner\":\"" + Id(partner) + "\"}");
        Assert.Contains("Вы вступаться за него не обязаны", q.GetProperty("textRu").GetString());
        Assert.Contains("пока живы оба государя", q.GetProperty("textRu").GetString());
        s.World.Wars.Ext.Alliances.Add(new AllianceRecord(s.Player, partner, false, s.World.Date));
        s.Advance(1);
        MK.Sim.Life.LifeRules.Kill(s.World, s.Player, s.World.Date, MK.Sim.Life.LifeEventKind.Death, s.World.LifeLog, s.Balance);
        JsonElement? death = null;
        for (int day = 0; day < 3 && death == null; day++)
        {
            foreach (JsonElement e in J(s.Advance(1)).GetProperty("events").EnumerateArray())
            {
                death = e.GetProperty("kind").GetString() == "death" && e.TryGetProperty("handover", out _) ? e : death;
            }
        }

        Assert.NotNull(death);
        Assert.Contains(death.Value.GetProperty("endedAlliances").EnumerateArray(), a => a.GetProperty("id").GetString() == Id(partner));
        Assert.StartsWith("Союзы были у покойного", death.Value.GetProperty("endedRu").GetString());
        NoLatin(death.Value);
    }

    [Fact]
    public void Diplomacy_TellsWhoIsAcrossTheSea()
    {
        Session s = SessionTests.NewGame();
        Assert.False(Ruler(s, s.Loaded.Character("ch.burgred")).GetProperty("bySea").GetBoolean());
        JsonElement[] all = Q(s, "diplomacy").GetProperty("rulers").EnumerateArray().ToArray();
        Assert.Contains(all, r => r.GetProperty("bySea").GetBoolean());
        Assert.DoesNotContain(all, r => r.GetProperty("bySea").GetBoolean() && !r.GetProperty("borders").GetBoolean());
    }

    // 20 §6.4: the find of the spymaster is told, and a member of the council caught in a plot against the ruler is marked on every screen.
    [Fact]
    public void Spymaster_TellsWhatHeFound_AndThePlotterIsMarked()
    {
        Session s = SessionTests.NewGame();
        Assert.Contains("queued", s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Spymaster\",\"task\":\"FindSecrets\"}"));
        s.Advance(1);
        Assert.Contains("пока ничего не нашёл", Q(s, "rp.intrigue").GetProperty("spymaster").GetProperty("lastRu").GetString());

        CharacterId spy = s.World.Rulers.Get(s.Player).GetSeat(CouncilSeatKind.Spymaster).Member;
        Assert.Equal(JsonValueKind.Null, Q(s, "council").GetProperty("opinions").GetProperty(Id(spy)).GetProperty("plottedRu").ValueKind);
        s.World.Roleplay.Schemes.Clear();
        SchemeRow plot = SchemeSystem.Draft(s.World, spy, s.Player, CharacterId.None, SchemeKinds.Conspiracy);
        plot.Id = s.World.Roleplay.NextSchemeId++;
        s.World.Roleplay.Schemes.Add(plot);
        var secret = new SecretRow { Id = s.World.Roleplay.NextSecretId++, About = spy, Kind = SecretKinds.Plot, Severity = 2, Created = s.World.Date };
        secret.AddKnower(s.Player);
        s.World.Roleplay.Secrets.Add(secret);
        JsonElement i = Q(s, "rp.intrigue");
        Assert.Equal("уличён в замысле против вас", i.GetProperty("spymaster").GetProperty("plottedRu").GetString());
        Assert.Contains(i.GetProperty("secrets").EnumerateArray(), x => x.GetProperty("againstRu").GetString() == "Против вас");
        Assert.Equal("уличён в замысле против вас", Q(s, "council").GetProperty("opinions").GetProperty(Id(spy)).GetProperty("plottedRu").GetString());
        NoLatin(i);
    }

    [Fact]
    public void V3Save_LoadsWithTheNoticeOfTheRealmRules()
    {
        Session s = SessionTests.NewGame();
        SessionTests.AdvanceThrough(s, 3);
        string v3 = s.Save().Replace("\"version\":" + Session.SaveVersion, "\"version\":3").Replace("\"hashLayout\":" + MK.Sim.World.HashLayoutVersion, "\"hashLayout\":12");
        Session loaded = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), v3, out _);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldRealmWarning, loaded.LoadedOldRulesWarning);
        Assert.Contains("летопись пересчитана", Session.OldRealmWarning);
        Assert.Equal(J(s.State()).GetProperty("date").GetString(), J(loaded.State()).GetProperty("date").GetString());
    }
}
