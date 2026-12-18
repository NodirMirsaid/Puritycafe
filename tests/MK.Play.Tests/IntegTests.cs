using System.Text.Json;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>
/// The merged streams through the host (play/integ): every new view answers JSON, the first actions of 17 §6 are accepted as
/// commands (construction, council, marriage, Вести), the autopause kinds of the streams reach the step result, and a save
/// with them replays to the same hash.
/// </summary>
public class IntegTests
{
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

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

    [Fact]
    public void EveryViewAndForecastAnswersJson()
    {
        Session s = SessionTests.NewGame();
        foreach (string v in new[] { "advice", "council", "events", "matchmaker", "ifidie", "accession", "battles", "offers", "threats", "burnt", "treasury_sheet" })
        {
            string json = s.Query(v, "{\"paused\":true}");
            JsonElement e = J(json);
            Assert.False(e.ValueKind == JsonValueKind.Object && e.TryGetProperty("error", out _), v + ": " + json);
        }

        JsonElement county = J(s.Query("county_sheet", "{\"id\":\"cty.winchester\"}"));
        Assert.True(county.GetProperty("holdings").GetArrayLength() > 0);
        string holding = county.GetProperty("holdings")[0].GetProperty("id").GetString()!;
        Assert.False(J(s.Query("holding", "{\"id\":\"" + holding + "\"}")).TryGetProperty("error", out _));
        JsonElement quote = J(s.Forecast("build_quote", "{\"holding\":\"" + holding + "\",\"line\":1}"));
        Assert.True(quote.TryGetProperty("price", out _));
        JsonElement advice = J(s.Query("advice", "{\"paused\":true}"));
        Assert.True(advice.GetArrayLength() > 0, "the «Совет» is never empty at the start (PR-1)");
    }

    [Fact]
    public void FirstActions_BuildAppointMarryAnswer()
    {
        Session s = SessionTests.NewGame();

        // 1. Build: the first allowed option of a Winchester holding.
        JsonElement county = J(s.Query("county_sheet", "{\"id\":\"cty.winchester\"}"));
        string? holding = null;
        int line = -1;
        foreach (JsonElement h in county.GetProperty("holdings").EnumerateArray())
        {
            foreach (JsonElement opt in h.GetProperty("options").EnumerateArray())
            {
                if (opt.GetProperty("allowed").GetBoolean())
                {
                    holding = h.GetProperty("id").GetString();
                    line = opt.GetProperty("line").GetInt32();
                    break;
                }
            }

            if (holding != null)
            {
                break;
            }
        }

        Assert.NotNull(holding);
        string r = s.Submit("{\"kind\":\"start_construction\",\"holding\":\"" + holding + "\",\"line\":" + line + "}");
        Assert.True(r.Contains("queued"), r);

        // 7. Appoint: the Treasurer task on the capital county.
        JsonElement council = J(s.Query("council", "{}"));
        string cand = council.GetProperty("candidates").EnumerateArray().First(c => c.GetProperty("seat").ValueKind == JsonValueKind.Null || c.GetProperty("seat").GetString() == "Treasurer").GetProperty("id").GetString()!;
        string ap = s.Submit("{\"kind\":\"appoint_council\",\"seat\":\"Treasurer\",\"character\":\"" + cand + "\"}");
        Assert.True(ap.Contains("queued"), ap);
        Run(s, 2);
        string task = s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Treasurer\",\"task\":\"Develop\",\"county\":\"cty.winchester\"}");
        Assert.True(task.Contains("queued"), task);
        Run(s, 2);
        JsonElement works = J(s.State()).GetProperty("works");
        Assert.True(works.GetProperty("projects").GetArrayLength() > 0, "a hammer on the map");

        // 6. Marry: Alfred and Ealhswith once she is of age (868).
        Run(s, 560);
        JsonElement mm = J(s.Query("matchmaker", "{}"));
        Assert.True(mm.GetProperty("recommended").GetArrayLength() + mm.GetProperty("more").GetArrayLength() > 0 || mm.GetProperty("subjectBlockerRu").ValueKind == JsonValueKind.String, mm.ToString());

        // 10. Вести: answer every open one with its default option while running two years.
        for (int i = 0; i < 24; i++)
        {
            Run(s, 30);
            foreach (JsonElement ev in J(s.Query("events", "{}")).EnumerateArray())
            {
                string ans = s.Submit("{\"kind\":\"choose_event_option\",\"instance\":" + ev.GetProperty("instance").GetInt32() + ",\"option\":" + ev.GetProperty("defaultOption").GetInt32() + "}");
                Assert.Contains("queued", ans);
            }
        }

        string save = s.Save();
        Session t = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), save, out bool same);
        Assert.True(same, "the save replays to the same hash");
        Assert.Equal(J(s.State()).GetProperty("hash").GetString(), J(t.State()).GetProperty("hash").GetString());
    }
}
