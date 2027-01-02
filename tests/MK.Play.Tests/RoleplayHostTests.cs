using System.Text.RegularExpressions;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>The role-play part of the host (18 §18.5–§18.8): rp.* views, forecasts, Submit of 49–57, Advance fields.</summary>
public class RoleplayHostTests
{
    private static readonly string[] Views =
    {
        "rp.character", "rp.opinion", "rp.act_cost", "rp.interactions", "rp.bonds", "rp.schemes", "rp.secrets", "rp.event",
        "rp.vow_offer", "rp.who_now", "rp.annals", "rp.ruler_page", "rp.memorable_deeds", "rp.occasion", "rp.court_circle",
        "rp.director_debug",
    };

    private static string Field(string json, string key)
    {
        Match m = Regex.Match(json, "\"" + key + "\":(\"[^\"]*\"|[^,}\\]]+)");
        return m.Success ? m.Groups[1].Value.Trim('"') : string.Empty;
    }

    [Fact]
    public void EveryViewAnswersJson()
    {
        Session s = SessionTests.NewGame();
        s.Advance(200);
        string player = Field(s.State(), "player");
        foreach (string v in Views)
        {
            string r = s.Query(v, "{\"id\":\"" + player + "\",\"a\":\"" + player + "\",\"target\":\"" + player + "\"}");
            Assert.StartsWith("{", r);
            Assert.DoesNotContain("roleplay off", r);
        }

        string ch = s.Query("rp.character", "{}");
        Assert.Contains("\"traits\":[{", ch);
        Assert.Contains("\"candle\":{\"level\"", ch);
        Assert.DoesNotContain("\"stress\"", ch);
        string offers = s.Query("rp.vow_offer", "{}");
        Assert.Contains("\"offers\":[{", offers);
    }

    [Fact]
    public void VowAndInteractionThroughSubmit()
    {
        Session s = SessionTests.NewGame();
        string offers = s.Query("rp.vow_offer", "{}");
        string vow = Regex.Match(offers, "\"id\":\"(vow\\.[a-z_]+)\"").Groups[1].Value;
        Assert.NotEmpty(vow);
        string r = s.Submit("{\"kind\":\"choose_vow\",\"vow\":\"" + vow + "\"}");
        Assert.Contains("queued", r);
        s.Advance(2);
        Assert.Contains("\"vow\":{\"id\":\"" + vow + "\"", s.Query("rp.character", "{}"));
        string again = s.Submit("{\"kind\":\"choose_vow\",\"vow\":\"" + vow + "\"}");
        Assert.Contains("rejected", again);
        Assert.Contains("rp.vow_active", again);

        string bad = s.Submit("{\"kind\":\"interact\",\"action\":\"no_such\",\"target\":\"1\",\"arg\":0,\"hook\":null}");
        Assert.Contains("rp.unknown_kind", bad);
        string locked = s.Submit("{\"kind\":\"interact\",\"action\":\"appoint\",\"target\":\"1\",\"arg\":0,\"hook\":null}");
        Assert.Contains("rp.locked", locked);

        string menu = s.Query("rp.interactions", "{\"target\":\"" + Field(s.State(), "player") + "\"}");
        Assert.Contains("\"groups\":[", menu);
        string feast = s.Forecast("interaction", "{\"action\":\"feast\",\"target\":\"" + Field(s.State(), "player") + "\",\"arg\":0}");
        Assert.Contains("\"verdict\":\"free\"", feast);
        string step = s.Advance(1);
        Assert.Contains("\"rpEvents\":[", step);
        Assert.Contains("\"rpToasts\":[", step);
    }

    [Fact]
    public void SaveWithRoleplayCommandsReplaysToSameHash()
    {
        Session s = SessionTests.NewGame();
        string offers = s.Query("rp.vow_offer", "{}");
        string vow = Regex.Match(offers, "\"id\":\"(vow\\.[a-z_]+)\"").Groups[1].Value;
        s.Submit("{\"kind\":\"choose_vow\",\"vow\":\"" + vow + "\"}");
        s.Advance(40);
        s.Submit("{\"kind\":\"interact\",\"action\":\"feast\",\"target\":\"" + Field(s.State(), "player") + "\",\"arg\":0,\"hook\":null}");
        s.Advance(100);
        string save = s.Save();
        Session t = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), save, out bool ok);
        Assert.True(ok);
        Assert.Equal(Field(s.State(), "hash"), Field(t.State(), "hash"));
    }
}

/// <summary>The role-play voice of rp/integ: memories in their own words, annals in prose and in date order inside a year.</summary>
public class RoleplayVoiceTests
{
    [Fact]
    public void MemoriesSpeakInTheirOwnWordsAndAnnalsReadInOrder()
    {
        Session s = SessionTests.NewGame();
        // «Второй после короля» opens in the autumn (24 §2.3); the first option names Alfred «вторым» and Alfred remembers it in his own words.
        Match first = Match.Empty;
        for (int month = 0; month < 14 && !first.Success; month++)
        {
            s.Advance(30);
            first = Regex.Match(s.Query("events", "{}"), "\"instance\":(\\d+),\"eventId\":\"ev\\.p_secundarius_867\"");
        }

        Assert.True(first.Success, "the opening Весть is open");
        Assert.Contains("queued", s.Submit("{\"kind\":\"choose_event_option\",\"instance\":" + first.Groups[1].Value + ",\"option\":0}"));
        s.Advance(30);
        Assert.Contains("\"culture\":\"anglo_saxon\"", s.Query("rp.court_circle", "{}"));

        string circle = s.Query("rp.court_circle", "{}");
        bool quoted = false;
        foreach (Match m in Regex.Matches(circle, "\"id\":\"([^\"]+)\""))
        {
            string op = s.Query("rp.opinion", "{\"a\":\"" + m.Groups[1].Value + "\"}");
            quoted |= Regex.IsMatch(op, "\"textRu\":\"Помнит: в \\d+ — «");
        }

        Assert.True(quoted, "a memory from a Весть is told by its reason_ru");

        string annals = s.Query("rp.annals", "{}");
        Assert.DoesNotContain("Второй после короля:", annals);
        Assert.Contains("\"lowerFirst\":", annals);
        foreach (Match y in Regex.Matches(annals, "\"lines\":\\[(.*?)\\]\\}"))
        {
            string last = string.Empty;
            foreach (Match d in Regex.Matches(y.Groups[1].Value, "\"date\":\"([^\"]+)\""))
            {
                Assert.True(string.CompareOrdinal(last, d.Groups[1].Value) <= 0, "lines of a year go in date order: " + last + " then " + d.Groups[1].Value);
                last = d.Groups[1].Value;
            }
        }
    }
}
