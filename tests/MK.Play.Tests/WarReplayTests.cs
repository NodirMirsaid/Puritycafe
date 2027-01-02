using System.Text.Json;
using System.Text.RegularExpressions;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>
/// Save → Load of a war played the way the browser plays it (17 §9.2, 19 §10): every battle on the table («Карты в бою»:
/// «Все мои»), a line of his own or the commander's, a Наказ or «Доверить воеводе» each round with the day lived at once (applyNow), the table, army and
/// forecast views asked between rounds. Saves are taken in the middle of a battle, after it and once a year; each must
/// replay to the same world, a loaded game must go on day by day exactly as the uninterrupted one, and a save of the loaded
/// game must replay too (the check's «long_save_continue» saves a game that was itself loaded).
/// </summary>
public class WarReplayTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _out;

    public WarReplayTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _out = output;
    }

    private static string Content => Path.Combine(SessionTests.RepoRoot, "content");

    private static string Balance => Path.Combine(SessionTests.RepoRoot, "balance");

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    private static string Str(string json, string key) => J(json).GetProperty(key).GetString() ?? string.Empty;

    private static bool Queued(string reply) => reply.Contains("\"status\":\"queued\"", StringComparison.Ordinal);

    /// <summary>A game driven like the shell, optionally with a twin (a loaded copy) that gets the same orders.</summary>
    internal sealed class Play
    {
        private readonly Random _r;

        public Play(Session s, int seed)
        {
            A = s;
            _r = new Random(seed);
        }

        public Session A { get; }

        public Session? Twin { get; set; }

        public int TwinDays { get; set; }

        public int Rounds { get; private set; }

        public int Orders { get; private set; }

        public int Lines { get; private set; }

        public int Compared { get; private set; }

        public string Submit(string json)
        {
            string ra = A.Submit(json);
            if (Twin != null)
            {
                string rb = Twin.Submit(json);
                Assert.True(Queued(ra) == Queued(rb), "the loaded game answers the order " + json + " otherwise: " + ra + " / " + rb);
            }

            return ra;
        }

        /// <summary>Told of every answer of the clock.</summary>
        public Action<string>? OnStep { get; set; }

        /// <summary>Asked before the orders of a battle; true — it is left alone today.</summary>
        public Func<JsonElement, bool>? Hold { get; set; }

        public string Advance(int days)
        {
            string r = Live(days);
            OnStep?.Invoke(r);
            return r;
        }

        private string Live(int days)
        {
            if (Twin == null)
            {
                return A.Advance(days);
            }

            // day by day while the twin runs: the two games must stay one world every single day
            string ra = string.Empty;
            for (int i = 0; i < days; i++)
            {
                ra = A.Advance(1);
                string rb = Twin.Advance(1);
                Assert.True(Str(ra, "date") == Str(rb, "date") && Str(ra, "hash") == Str(rb, "hash"), "the loaded game drifted on " + Str(ra, "date") + ": " + Str(ra, "hash") + " / " + Str(rb, "hash"));
                Compared++;
                if (--TwinDays <= 0)
                {
                    Twin = null;
                    break;
                }
            }

            return ra;
        }

        // The views the shell asks between days and rounds: none may change the world.
        public void Views(bool all)
        {
            string st = A.State();
            string h0 = Str(st, "hash");
            string me = Str(st, "player");
            A.Query("battles", "{}");
            A.Query("threats", "{}");
            A.Query("offers", "{}");
            A.Query("events", "{}");
            A.Query("muster_plan", "{}");
            for (int f = 0; f < 4; f++)
            {
                A.Query("battle_log", "{\"from\":" + f + "}");
            }

            Same(h0, "the table");
            if (all)
            {
                foreach (string v in new[] { "character", "treasury", "ifidie", "advice", "realm", "council", "chronicle", "accession", "treasury_sheet", "burnt", "rp.character", "rp.court_circle", "rp.ruler_page", "rp.bonds", "rp.schemes", "rp.secrets" })
                {
                    A.Query(v, "{}");
                }

                A.Query("matchmaker", "{}");
                A.Query("matchmaker", "{\"id\":\"" + me + "\"}");
                Same(h0, "the sheets");
            }

            foreach (JsonElement a in J(st).GetProperty("map").GetProperty("armies").EnumerateArray())
            {
                string id = a.GetProperty("id").GetString()!;
                JsonElement q = J(A.Query("army", "{\"id\":\"" + id + "\"}"));
                if (a.GetProperty("owner").GetString() != me || !q.TryGetProperty("enemies", out JsonElement en))
                {
                    continue;
                }

                foreach (JsonElement e in en.EnumerateArray())
                {
                    string t = e.GetProperty("id").GetString()!;
                    A.Forecast("battle", "{\"army\":\"" + id + "\",\"target\":\"" + t + "\"}");
                    A.Forecast("battle2", "{\"army\":\"" + id + "\",\"target\":\"" + t + "\"}");
                    A.Query("path", "{\"army\":\"" + id + "\",\"county\":\"" + e.GetProperty("loc").GetString() + "\"}");
                }
            }

            Same(h0, "the army sheets and forecasts");
        }

        private void Same(string h0, string what)
        {
            Assert.True(Str(A.State(), "hash") == h0, what + " changed the world");
        }

        /// <summary>Open battles of the player (the <c>battles</c> view), undecided ones only.</summary>
        public List<JsonElement> OpenBattles() => J(A.Query("battles", "{}")).EnumerateArray().Where((b) => !b.GetProperty("decided").GetBoolean()).ToList();

        /// <summary>One order in every open battle that waits for the player: the line, then a Наказ a round; each lives its day at once.</summary>
        public bool PlayRounds()
        {
            bool any = false;
            foreach (JsonElement b in OpenBattles())
            {
                if (b.GetProperty("world").GetProperty("orderGiven").GetBoolean() || (_auto.TryGetValue(b.GetProperty("id").GetInt32(), out int left) && left == b.GetProperty("round").GetInt32()))
                {
                    continue;
                }

                if (Hold != null && Hold(b))
                {
                    continue;
                }

                int id = b.GetProperty("id").GetInt32();
                bool deploy = b.GetProperty("phase").GetString() == "deploy";
                string body = deploy ? Line(b) : Order(b);
                if (Queued(Submit(body)))
                {
                    Rounds += deploy ? 0 : 1;
                    Lines += deploy ? 1 : 0;
                    Orders += deploy || body.Contains("\"auto\"", StringComparison.Ordinal) ? 0 : 1;
                    any = true;
                    Views(false);
                    Advance(1); // applyNow: an order at stopped clocks lives its day at once
                    _auto.Remove(id);
                    if (body.Contains("\"order\":\"auto\"", StringComparison.Ordinal))
                    {
                        _auto[id] = b.GetProperty("round").GetInt32();
                    }
                }
            }

            return any;
        }

        // The rounds left to the commander: the table does not ask again before they are played.
        private readonly Dictionary<int, int> _auto = new();

        // The line of the commander, or the same with the first cards of the wings changed places.
        private string Line(JsonElement b)
        {
            string head = "{\"kind\":\"battle_deploy\",\"battle\":" + b.GetProperty("id").GetInt32();
            JsonElement auto = b.GetProperty("deploy").GetProperty("auto");
            List<List<int>> cols = auto.GetProperty("cols").EnumerateArray().Select((c) => c.EnumerateArray().Select((x) => x.GetInt32()).ToList()).ToList();
            if (cols.Count < 3 || _r.Next(3) == 0)
            {
                return head + ",\"auto\":true}";
            }

            (cols[0][0], cols[2][0]) = (cols[2][0], cols[0][0]);
            return head + ",\"cols\":" + JsonSerializer.Serialize(cols) + ",\"reserve\":" + auto.GetProperty("reserve").GetRawText() + "}";
        }

        // Whatever the table offers: a Приём, a card of the Запас, «Навалиться», «Упереться», none or the commander's.
        private string Order(JsonElement b)
        {
            string head = "{\"kind\":\"battle_order\",\"battle\":" + b.GetProperty("id").GetInt32() + ",\"round\":" + b.GetProperty("round").GetInt32() + ",\"order\":";
            JsonElement hand = b.GetProperty("hand");
            JsonElement reserve = b.GetProperty("reserve");
            int col = _r.Next(b.GetProperty("columns").GetInt32());
            switch (_r.Next(6))
            {
                case 0:
                case 1:
                    foreach (JsonElement c in hand.EnumerateArray().Where((x) => x.GetProperty("ok").GetBoolean()))
                    {
                        JsonElement where = c.GetProperty("cols");
                        return head + "\"card\",\"card\":\"" + c.GetProperty("id").GetString() + "\",\"col\":" + (where.GetArrayLength() > 0 ? where[0].GetInt32() : col) + "}";
                    }

                    return head + "\"brace\",\"col\":" + col + "}";
                case 2:
                    return reserve.GetArrayLength() > 0 ? head + "\"unit\",\"unit\":" + reserve[0].GetProperty("id").GetInt32() + ",\"col\":" + col + "}" : head + "\"none\"}";
                case 3:
                    return b.GetProperty("columns").GetInt32() == 3 ? head + "\"press\",\"col\":" + col + "}" : head + "\"none\"}";
                case 4:
                    return b.GetProperty("canRetreat").GetBoolean() && _r.Next(4) == 0 ? head + "\"retreat\"}" : head + "\"none\"}";
                default:
                    return head + "\"auto\"}";
            }
        }

        /// <summary>Orders of a busy war lord: march on enemies or besiege, raise a new host when none is left; answer the court.</summary>
        public void March()
        {
            string st = A.State();
            string me = Str(st, "player");
            bool mine = false;
            foreach (JsonElement a in J(st).GetProperty("map").GetProperty("armies").EnumerateArray())
            {
                if (a.GetProperty("owner").GetString() != me)
                {
                    continue;
                }

                mine = true;
                string id = a.GetProperty("id").GetString()!;
                JsonElement q = J(A.Query("army", "{\"id\":\"" + id + "\"}"));
                if (q.TryGetProperty("dest", out _) || (q.TryGetProperty("inBattle", out JsonElement ib) && ib.GetBoolean()) || _r.Next(3) != 0)
                {
                    continue;
                }

                JsonElement en = q.GetProperty("enemies");
                JsonElement sg = q.GetProperty("siegeTargets");
                if (en.GetArrayLength() > 0 && _r.Next(3) > 0)
                {
                    string t = en[_r.Next(en.GetArrayLength())].GetProperty("id").GetString()!;
                    Submit("{\"kind\":\"move_army\",\"army\":\"" + id + "\",\"order\":\"Attack\",\"target\":\"" + t + "\"}");
                }
                else if (sg.GetArrayLength() > 0)
                {
                    string c = sg[_r.Next(sg.GetArrayLength())].GetProperty("id").GetString()!;
                    Submit("{\"kind\":\"move_army\",\"army\":\"" + id + "\",\"order\":\"Siege\",\"county\":\"" + c + "\"}");
                }
            }

            if (!mine && _r.Next(4) == 0)
            {
                Submit("{\"kind\":\"raise_army\"}");
            }

            foreach (JsonElement e in J(A.Query("events", "{}")).EnumerateArray())
            {
                int opt = e.TryGetProperty("defaultOption", out JsonElement d) ? d.GetInt32() : 0;
                Submit("{\"kind\":\"choose_event_option\",\"instance\":" + e.GetProperty("instance").GetInt32() + ",\"option\":" + opt + "}");
            }

            foreach (JsonElement o in J(A.Query("offers", "{}")).EnumerateArray())
            {
                Submit("{\"kind\":\"respond_peace\",\"from\":\"" + o.GetProperty("from").GetString() + "\",\"war\":\"" + o.GetProperty("war").GetString() + "\",\"accept\":" + (_r.Next(2) == 0 ? "true" : "false") + "}");
            }

            if (!J(st).GetProperty("map").GetProperty("wars").EnumerateArray().Any((w) => w.GetProperty("mine").GetBoolean()))
            {
                Match cb = Regex.Match(A.Query("county", "{\"id\":\"cty.gwent\"}"), "\\{\"cb\":\"(\\w+)\",\"cbName\":\"[^\"]*\",\"target\":\"([^\"]+)\",\"targetName\":\"[^\"]*\",\"ok\":true");
                if (cb.Success)
                {
                    Submit("{\"kind\":\"declare_war\",\"cb\":\"" + cb.Groups[1].Value + "\",\"target\":\"" + cb.Groups[2].Value + "\"}");
                }
            }
        }
    }

    // Save, load, and the loaded world is the saved one; returns the loaded game.
    private static Session SaveLoad(Session s, string label)
    {
        string save = s.Save();
        string hash = Str(s.State(), "hash");
        Assert.Equal(hash, Str(save, "hash"));
        Session l = Session.Load(Content, Balance, save, out bool ok);
        Assert.True(ok, label + " on " + Str(s.State(), "date") + ": the replayed hash differs from the save");
        Assert.Equal(hash, Str(l.State(), "hash"));
        Assert.Equal(Str(s.State(), "date"), Str(l.State(), "date"));
        Assert.False(l.LoadedOldRules);
        return l;
    }

    [Theory]
    [InlineData(867UL, "0874")]
    [InlineData(868UL, "0874")]
    [InlineData(874UL, "0874")] // was 869: by the rules of волна M2 (20 §8.1) its war has no round left open between days; 874 has 35 rounds
    public void TableWar_SavesInAndAfterBattles_ReplayAndGoOnAsTheSameWorld(ulong seed, string until)
    {
        Session s = SessionTests.NewGame(seed);
        var p = new Play(s, (int)seed);
        Assert.True(Queued(p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}")));
        p.Advance(1);
        p.Submit("{\"kind\":\"raise_army\"}");
        p.Advance(1);
        int mid = 0;
        int after = 0;
        int reloaded = 0;
        var seen = new HashSet<int>();
        int lastYear = 0;
        int lastViews = 0;
        while (!s.GameOver && string.CompareOrdinal(Str(s.State(), "date"), until) < 0)
        {
            List<JsonElement> open = p.OpenBattles();
            var ids = new HashSet<int>(open.Select((b) => b.GetProperty("id").GetInt32()));

            // after a battle: a battle we played is gone from the table
            if (after < 3 && p.Twin == null && seen.Any((id) => !ids.Contains(id)))
            {
                SaveLoad(s, "after a battle");
                after++;
            }

            seen.IntersectWith(ids);
            foreach (JsonElement b in open)
            {
                seen.Add(b.GetProperty("id").GetInt32());
                // in the middle of a battle: a round rolled, the next one open
                if (mid < 3 && p.Twin == null && b.GetProperty("rounds").GetArrayLength() > 0)
                {
                    Session l = SaveLoad(s, "in a battle");
                    mid++;
                    if (mid == 1)
                    {
                        p.Twin = l;
                        p.TwinDays = 90;
                    }
                }
            }

            if (p.PlayRounds())
            {
                continue;
            }

            int day = J(s.State()).GetProperty("day").GetInt32();
            if (day - lastViews >= 30)
            {
                lastViews = day;
                p.Views(true);
            }

            p.March();
            p.Advance(p.Twin != null || open.Count > 0 ? 1 : 7);
            int year = int.Parse(Str(s.State(), "date").Substring(0, 4));
            if (year != lastYear && p.Twin == null)
            {
                lastYear = year;
                // a save of a game that was itself loaded (the browser after «Продолжить») replays as well
                Session l = SaveLoad(s, "a yearly save");
                SessionTests.AdvanceThrough(l, 20);
                SessionTests.AdvanceThrough(s, 20);
                Assert.Equal(Str(s.State(), "hash"), Str(l.State(), "hash"));
                SaveLoad(l, "a save of the loaded game");
                reloaded++;
            }
        }

        _out.WriteLine("seed " + seed + ": " + p.Rounds + " rounds, " + p.Orders + " orders, " + p.Lines + " lines, saves in battles " + mid + ", after " + after + ", reloaded " + reloaded + ", twin days " + p.Compared);
        Assert.True(p.Rounds >= 6 && p.Orders >= 3, "too few rounds on the table: " + p.Rounds + " rounds, " + p.Orders + " orders");
        Assert.True(mid >= 1, "no save in the middle of a battle");
        Assert.True(p.Compared >= 30, "the loaded game was compared for " + p.Compared + " days only");
        Assert.True(reloaded >= 3);
    }
}
