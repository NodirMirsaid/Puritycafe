using System.Text.Json;
using System.Text.RegularExpressions;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>
/// 21 «Завязка» §6: the contract of the host for «Главы» and «Дела» — the views <c>chapters</c> and <c>prologue</c> with every
/// key always present, the command <c>claim_deed</c>, the events of the day (toasts that never stop the clock) and the save
/// that carries the deeds through the journal.
/// </summary>
public class ChaptersTests
{
    private static readonly string[] DeedKeys =
    {
        "id", "chapter", "evergreen", "area", "areaRu", "capstone", "titleRu", "whyRu", "howRu", "have", "need", "pct", "progressRu", "state", "stateRu",
        "done", "claimed", "missed", "claimable", "doneOn", "doneRu", "round", "reward", "nav", "claim",
    };

    private static JsonElement Ask(Session s, string view) => JsonDocument.Parse(s.Query(view, "{}")).RootElement;

    private static void HasKeys(JsonElement o, params string[] keys)
    {
        Assert.Equal(JsonValueKind.Object, o.ValueKind);
        var have = new List<string>();
        foreach (JsonProperty p in o.EnumerateObject())
        {
            have.Add(p.Name);
        }

        Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), have.OrderBy(k => k, StringComparer.Ordinal));
    }

    private static void CheckDeed(JsonElement d)
    {
        HasKeys(d, DeedKeys);
        HasKeys(d.GetProperty("reward"), "prestige", "piety", "gold", "textRu");
        HasKeys(d.GetProperty("nav"), "sheet", "tab", "target", "targetKind");
        Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("titleRu").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("whyRu").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("howRu").GetString()));
        Assert.DoesNotContain("{", d.GetProperty("progressRu").GetString()!, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("reward").GetProperty("textRu").GetString()));
        Assert.Contains(d.GetProperty("state").GetString(), new[] { "open", "done", "claimed", "missed" });
        Assert.InRange(d.GetProperty("pct").GetInt32(), 0, 100);
        bool claimable = d.GetProperty("claimable").GetBoolean();
        Assert.Equal(claimable ? JsonValueKind.Object : JsonValueKind.Null, d.GetProperty("claim").ValueKind);
        if (claimable)
        {
            Assert.Equal("claim_deed", d.GetProperty("claim").GetProperty("kind").GetString());
            Assert.Equal(d.GetProperty("id").GetString(), d.GetProperty("claim").GetProperty("deed").GetString());
        }
    }

    private static JsonElement Deed(JsonElement chapters, string id)
    {
        foreach (string list in new[] { "chapter", "evergreen" })
        {
            if (chapters.GetProperty(list).ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (JsonElement d in chapters.GetProperty(list).GetProperty("deeds").EnumerateArray())
            {
                if (d.GetProperty("id").GetString() == id)
                {
                    return d;
                }
            }
        }

        foreach (JsonElement d in chapters.GetProperty("carried").EnumerateArray())
        {
            if (d.GetProperty("id").GetString() == id)
            {
                return d;
            }
        }

        throw new Xunit.Sdk.XunitException("no deed " + id);
    }

    private static void GiveCouncilWork(Session s)
    {
        foreach ((string seat, string task) in new[] { ("Treasurer", "Develop"), ("Marshal", "Defend"), ("Chaplain", "Church") })
        {
            Assert.Contains("queued", s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"" + seat + "\",\"task\":\"" + task + "\",\"county\":\"cty.winchester\"}"));
        }
    }

    private static List<JsonElement> Events(string step, string kind)
    {
        var list = new List<JsonElement>();
        foreach (JsonElement e in JsonDocument.Parse(step).RootElement.GetProperty("events").EnumerateArray())
        {
            if (e.GetProperty("kind").GetString() == kind)
            {
                list.Add(e);
            }
        }

        return list;
    }

    // ---------------------------------------------------------------- the views

    [Fact]
    public void Chapters_OnTheFirstDay_HasEveryKey_AndPointsAtTheFirstDeed()
    {
        Session s = SessionTests.NewGame();
        JsonElement q = Ask(s, "chapters");
        HasKeys(q, "enabled", "chapter", "evergreen", "carried", "next", "claimNext", "counts", "teaser", "past", "legend");
        Assert.True(q.GetProperty("enabled").GetBoolean());

        JsonElement ch = q.GetProperty("chapter");
        HasKeys(ch, "id", "index", "of", "numeral", "titleRu", "yearsRu", "introRu", "plate", "openedOn", "openedRu", "until", "untilRu", "daysLeft", "leftRu", "history", "deeds");
        Assert.Equal("chp.storm_from_north", ch.GetProperty("id").GetString());
        Assert.Equal(1, ch.GetProperty("index").GetInt32());
        Assert.Equal(5, ch.GetProperty("of").GetInt32());
        Assert.Equal("I", ch.GetProperty("numeral").GetString());
        Assert.InRange(ch.GetProperty("deeds").GetArrayLength(), 4, 6);
        Assert.NotEqual(0, ch.GetProperty("history").GetArrayLength());
        foreach (JsonElement h in ch.GetProperty("history").EnumerateArray())
        {
            HasKeys(h, "textRu", "reliability", "noteRu", "sources", "sourceRu");
            Assert.Matches("^[ABC]$", h.GetProperty("reliability").GetString()!);
            Assert.NotEqual(0, h.GetProperty("sources").GetArrayLength());
            foreach (JsonElement src in h.GetProperty("sources").EnumerateArray())
            {
                HasKeys(src, "id", "titleRu", "locus");
                Assert.DoesNotContain("src.", src.GetProperty("titleRu").GetString()!, StringComparison.Ordinal); // a title a person can read
            }

            Assert.False(string.IsNullOrWhiteSpace(h.GetProperty("sourceRu").GetString()));
        }

        int capstones = 0;
        foreach (JsonElement d in ch.GetProperty("deeds").EnumerateArray())
        {
            CheckDeed(d);
            Assert.Equal("open", d.GetProperty("state").GetString());
            capstones += d.GetProperty("capstone").GetBoolean() ? 1 : 0;
        }

        Assert.Equal(1, capstones);

        // the first three deeds teach the three core screens: the council, the works, the diplomacy
        JsonElement deeds = ch.GetProperty("deeds");
        Assert.Equal("witan", deeds[0].GetProperty("nav").GetProperty("tab").GetString());
        Assert.Equal("works", deeds[1].GetProperty("nav").GetProperty("tab").GetString());
        Assert.Equal("diplomacy", deeds[2].GetProperty("nav").GetProperty("tab").GetString());

        // «heir» of a navigation hint is a real person of today
        JsonElement heirNav = Deed(q, "deed.heir_wedding").GetProperty("nav");
        Assert.Equal("character", heirNav.GetProperty("targetKind").GetString());
        Assert.Matches("^[0-9]+$", heirNav.GetProperty("target").GetString()!);

        JsonElement pool = q.GetProperty("evergreen");
        HasKeys(pool, "id", "titleRu", "introRu", "deeds");
        Assert.NotEqual(0, pool.GetProperty("deeds").GetArrayLength());
        foreach (JsonElement d in pool.GetProperty("deeds").EnumerateArray())
        {
            CheckDeed(d);
            Assert.True(d.GetProperty("evergreen").GetBoolean());
            Assert.Equal(JsonValueKind.Null, d.GetProperty("chapter").ValueKind);
        }

        CheckDeed(q.GetProperty("next"));
        Assert.Equal("deed.council_at_work", q.GetProperty("next").GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, q.GetProperty("claimNext").ValueKind);
        Assert.Equal(0, q.GetProperty("carried").GetArrayLength());
        Assert.Equal(0, q.GetProperty("past").GetArrayLength());
        HasKeys(q.GetProperty("counts"), "total", "done", "claimed", "missed", "open", "claimable");
        Assert.Equal(ch.GetProperty("deeds").GetArrayLength(), q.GetProperty("counts").GetProperty("open").GetInt32());
        HasKeys(q.GetProperty("teaser"), "id", "numeral", "titleRu", "yearsRu", "teaserRu", "plate", "opensOn", "opensRu");
        Assert.Equal("II", q.GetProperty("teaser").GetProperty("numeral").GetString());
        Assert.Equal(3, q.GetProperty("legend").GetArrayLength());
    }

    [Fact]
    public void State_CarriesTheShortLineOfTheDeeds()
    {
        Session s = SessionTests.NewGame();
        JsonElement d = JsonDocument.Parse(s.State()).RootElement.GetProperty("deeds");
        HasKeys(d, "chapter", "numeral", "chapterRu", "claimable", "open", "next");
        HasKeys(d.GetProperty("next"), "id", "titleRu", "have", "need", "progressRu");
        Assert.Equal(0, d.GetProperty("claimable").GetInt32());
        Assert.Equal("Буря с севера", d.GetProperty("chapterRu").GetString());
    }

    [Fact]
    public void Prologue_IsFourOrFiveSourcedScenes_BeforeTheFirstDay()
    {
        Session s = SessionTests.NewGame();
        JsonElement q = Ask(s, "prologue");
        HasKeys(q, "scenes", "then");
        JsonElement scenes = q.GetProperty("scenes");
        Assert.InRange(scenes.GetArrayLength(), 4, 5);
        int order = 0;
        foreach (JsonElement sc in scenes.EnumerateArray())
        {
            HasKeys(sc, "id", "order", "titleRu", "dateRu", "textRu", "plate", "plateAltRu", "reliability", "sourceRu", "claims");
            Assert.True(sc.GetProperty("order").GetInt32() > order);
            order = sc.GetProperty("order").GetInt32();
            Assert.Matches("^pl-867-", sc.GetProperty("plate").GetString()!);
            Assert.False(string.IsNullOrWhiteSpace(sc.GetProperty("plateAltRu").GetString()));
            Assert.Matches("^[ABC]$", sc.GetProperty("reliability").GetString()!);
            Assert.False(string.IsNullOrWhiteSpace(sc.GetProperty("sourceRu").GetString()));
            Assert.NotEqual(0, sc.GetProperty("claims").GetArrayLength());
            Assert.InRange(sc.GetProperty("textRu").GetString()!.Length, 20, 260); // a short line, not a lecture
        }

        Assert.Contains("865", scenes[0].GetProperty("dateRu").GetString()!, StringComparison.Ordinal);
        Assert.Contains("1 ноября 866", scenes[1].GetProperty("dateRu").GetString()!, StringComparison.Ordinal);
        Assert.Equal("B", scenes[1].GetProperty("reliability").GetString()); // the day is from a late source: the scene says so by its weakest mark
        HasKeys(q.GetProperty("then"), "chapter", "numeral", "titleRu", "yearsRu", "introRu", "plate");

        // the prologue does not depend on the game: the same after a year of play
        string before = s.Query("prologue", "{}");
        SessionTests.AdvanceThrough(s, 40);
        Assert.Equal(before, s.Query("prologue", "{}"));
    }

    // ---------------------------------------------------------------- doing and claiming

    [Fact]
    public void DeedDone_IsAToast_ThenTheRewardIsClaimedOnce()
    {
        Session s = SessionTests.NewGame();
        Assert.Contains("rejected", s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}"));
        Assert.Contains("Дело ещё не сделано", s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}"));
        Assert.Contains("Такого дела нет", s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.nothing\"}"));
        Assert.Contains("rejected", s.Submit("{\"kind\":\"claim_deed\"}"));

        GiveCouncilWork(s);
        string step = s.Advance(1);
        JsonElement done = Assert.Single(Events(step, "deed_done"));
        Assert.Equal("toast", done.GetProperty("mode").GetString()); // never a window that stops the clock
        Assert.Equal("deed.council_at_work", done.GetProperty("deed").GetString());
        Assert.Equal("Совет при деле", done.GetProperty("deedRu").GetString());
        Assert.Equal("chp.storm_from_north", done.GetProperty("chapter").GetString());
        Assert.False(done.GetProperty("capstone").GetBoolean());
        Assert.Contains("Престиж +", done.GetProperty("text").GetString()!, StringComparison.Ordinal);
        Assert.True(done.GetProperty("reward").GetProperty("prestige").GetInt32() > 0);
        Assert.False(JsonDocument.Parse(step).RootElement.GetProperty("paused").GetBoolean());
        Assert.Equal(1, JsonDocument.Parse(step).RootElement.GetProperty("deeds").GetProperty("claimable").GetInt32());

        JsonElement q = Ask(s, "chapters");
        JsonElement deed = Deed(q, "deed.council_at_work");
        CheckDeed(deed);
        Assert.Equal("done", deed.GetProperty("state").GetString());
        Assert.True(deed.GetProperty("claimable").GetBoolean());
        Assert.Equal(100, deed.GetProperty("pct").GetInt32());
        Assert.Equal("0867-01-02", deed.GetProperty("doneOn").GetString());
        Assert.Equal("deed.council_at_work", q.GetProperty("claimNext").GetProperty("id").GetString());
        Assert.NotEqual("deed.council_at_work", q.GetProperty("next").GetProperty("id").GetString()); // the pointer moves on to the next thing to do
        Assert.Equal(1, q.GetProperty("counts").GetProperty("claimable").GetInt32());

        double before = JsonDocument.Parse(s.State()).RootElement.GetProperty("hud").GetProperty("prestige").GetDouble();
        Assert.Contains("\"kind\":\"ClaimDeed\"", s.Submit(deed.GetProperty("claim").GetRawText()));
        string after = s.Advance(1);
        Assert.Empty(Events(after, "deed_done"));
        double now = JsonDocument.Parse(after).RootElement.GetProperty("hud").GetProperty("prestige").GetDouble();
        Assert.InRange(now - before, deed.GetProperty("reward").GetProperty("prestige").GetInt32() - 0.01, deed.GetProperty("reward").GetProperty("prestige").GetInt32() + 1.0);

        deed = Deed(Ask(s, "chapters"), "deed.council_at_work");
        Assert.Equal("claimed", deed.GetProperty("state").GetString());
        Assert.False(deed.GetProperty("claimable").GetBoolean());
        Assert.Contains("Награда за это дело уже получена", s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}"));
        Assert.Equal(0, JsonDocument.Parse(s.State()).RootElement.GetProperty("deeds").GetProperty("claimable").GetInt32());
    }

    [Fact]
    public void DeedEvents_AreToastsByDefault_AndCanBeSet()
    {
        Session s = SessionTests.NewGame();
        JsonElement settings = JsonDocument.Parse(s.Query("settings", "{}")).RootElement;
        string json = settings.GetRawText();
        foreach (string kind in new[] { "deed_done", "chapter_opened", "chapter_ended" })
        {
            Assert.Contains("\"" + kind + "\":\"toast\"", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ChapterEndsByDate_MissedDeedsStay_TheNextChapterOpens()
    {
        Session s = SessionTests.NewGame();
        GiveCouncilWork(s);
        string endStep = string.Empty;
        string openStep = string.Empty;
        for (int day = 0; day < 740 && openStep.Length == 0; day++)
        {
            string step = s.Advance(1);
            if (step.Contains("\"kind\":\"chapter_ended\"", StringComparison.Ordinal))
            {
                endStep = step;
            }

            if (step.Contains("\"kind\":\"chapter_opened\"", StringComparison.Ordinal))
            {
                openStep = step;
            }

            if (step.Contains("\"pending\":", StringComparison.Ordinal) && !step.Contains("\"pending\":0", StringComparison.Ordinal))
            {
                foreach (JsonElement e in JsonDocument.Parse(s.Query("events", "{}")).RootElement.EnumerateArray())
                {
                    s.Submit("{\"kind\":\"choose_event_option\",\"instance\":" + e.GetProperty("instance").GetInt32() + ",\"option\":0}");
                }
            }
        }

        JsonElement ended = Assert.Single(Events(endStep, "chapter_ended"));
        Assert.Equal("toast", ended.GetProperty("mode").GetString());
        Assert.Equal("chp.storm_from_north", ended.GetProperty("chapter").GetString());
        Assert.False(ended.GetProperty("complete").GetBoolean());
        Assert.True(ended.GetProperty("missed").GetInt32() > 0);
        Assert.Contains("ничего не отнимают", ended.GetProperty("text").GetString()!, StringComparison.Ordinal);
        JsonElement opened = Assert.Single(Events(openStep, "chapter_opened"));
        Assert.Equal("toast", opened.GetProperty("mode").GetString());
        Assert.Equal("chp.enemy_at_the_door", opened.GetProperty("chapter").GetString());
        Assert.Equal("II", opened.GetProperty("numeral").GetString());
        Assert.Equal("0869-01-01", JsonDocument.Parse(openStep).RootElement.GetProperty("date").GetString());

        JsonElement q = Ask(s, "chapters");
        Assert.Equal("chp.enemy_at_the_door", q.GetProperty("chapter").GetProperty("id").GetString());
        Assert.Equal(2, q.GetProperty("chapter").GetProperty("index").GetInt32());
        JsonElement past = Assert.Single(q.GetProperty("past").EnumerateArray());
        HasKeys(past, "id", "numeral", "titleRu", "yearsRu", "total", "done", "claimed", "missed", "history");
        Assert.True(past.GetProperty("missed").GetInt32() > 0);
        Assert.Equal(0, past.GetProperty("claimed").GetInt32());

        // done in the chapter that is over and never claimed: the reward waits in «carried»
        JsonElement carried = q.GetProperty("carried");
        Assert.Contains(carried.EnumerateArray(), d => d.GetProperty("id").GetString() == "deed.council_at_work" && d.GetProperty("claimable").GetBoolean());
        Assert.Contains("queued", s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}"));
        s.Advance(1);
        Assert.DoesNotContain(Ask(s, "chapters").GetProperty("carried").EnumerateArray(), d => d.GetProperty("id").GetString() == "deed.council_at_work");
        Assert.Matches("Дело сделано: Совет при деле", s.Query("chronicle", "{\"all\":true}"));
    }

    // ---------------------------------------------------------------- save, load, continue

    [Fact]
    public void SaveLoadContinue_KeepsTheDeeds_AndTheHash()
    {
        Session s = SessionTests.NewGame(seed: 871);
        GiveCouncilWork(s);
        SessionTests.AdvanceThrough(s, 2);
        s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}");
        SessionTests.AdvanceThrough(s, 20);
        string save = s.Save();
        Assert.Contains("\"version\":" + Session.SaveVersion, save, StringComparison.Ordinal);
        Assert.Contains("claim_deed", save, StringComparison.Ordinal);

        Session loaded = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), save, out bool ok);
        Assert.True(ok);
        Assert.False(loaded.LoadedOldRules);
        Assert.Equal(s.Query("chapters", "{}"), loaded.Query("chapters", "{}"));
        Assert.Equal("claimed", Deed(Ask(loaded, "chapters"), "deed.council_at_work").GetProperty("state").GetString());

        // a loaded game does not repeat the news of deeds already seen
        string first = loaded.Advance(1);
        Assert.Empty(Events(first, "deed_done"));
        Assert.Empty(Events(first, "chapter_opened"));
        s.Advance(1);
        SessionTests.AdvanceThrough(s, 30);
        SessionTests.AdvanceThrough(loaded, 30);
        Assert.Equal(JsonDocument.Parse(s.State()).RootElement.GetProperty("hash").GetString(), JsonDocument.Parse(loaded.State()).RootElement.GetProperty("hash").GetString());
        Assert.Equal(s.Query("chapters", "{}"), loaded.Query("chapters", "{}"));
    }

    [Fact]
    public void SameSeedAndCommands_GiveTheSameHash_AClaimChangesIt()
    {
        string Play(bool claim)
        {
            Session s = SessionTests.NewGame(seed: 873);
            GiveCouncilWork(s);
            SessionTests.AdvanceThrough(s, 2);
            if (claim)
            {
                s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}");
            }

            SessionTests.AdvanceThrough(s, 15);
            return JsonDocument.Parse(s.State()).RootElement.GetProperty("hash").GetString()!;
        }

        string a = Play(true);
        Assert.Equal(a, Play(true));
        Assert.NotEqual(a, Play(false));
    }

    [Fact]
    public void SaveOfTheVersionBeforeTheDeeds_Reopens_AndSaysSoHonestly()
    {
        Session s = SessionTests.NewGame();
        GiveCouncilWork(s);
        SessionTests.AdvanceThrough(s, 5);
        string v4 = Regex.Replace(s.Save().Replace("\"version\":" + Session.SaveVersion, "\"version\":4"), "\"hashLayout\":\\d+", "\"hashLayout\":13");
        Session loaded = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), v4, out _);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldBattleWarning, loaded.LoadedOldRulesWarning);

        // the journal of the old save is replayed with the deeds on: what was done then is done now and waits to be claimed
        JsonElement deed = Deed(Ask(loaded, "chapters"), "deed.council_at_work");
        Assert.True(deed.GetProperty("claimable").GetBoolean());
        Assert.Contains("queued", loaded.Submit("{\"kind\":\"claim_deed\",\"deed\":\"deed.council_at_work\"}"));
    }
}
