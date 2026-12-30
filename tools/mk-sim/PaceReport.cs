using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using MK.Play;

namespace MK.Tools.Sim;

/// <summary>
/// «Темп первого часа» (21 «Завязка» §8): plays the first years of the game itself (the host <see cref="Session"/>, the
/// same JSON commands and events as the page) on several seeds and prints what the player sees and decides, with the longest
/// gap between two such moments in game days and in seconds of running time at the default speed (1 game day = 0.6 s).
/// Three players: <c>passive</c> answers only what stops the clock (the game before the deeds, as a newcomer who does
/// not know what to do plays it); <c>deeds</c> follows the deed the game points at and claims every reward; <c>conquest</c>
/// declares a war of subjugation on a Welsh neighbour on the first day (the question «what is the first attack and when»).
/// Deterministic: the output depends on content, balance, seeds and years only.
/// </summary>
internal static class PaceReport
{
    private const double SecondsPerDay = 0.6;

    // What counts as «something to decide»: the clock stops and waits for the player.
    private static readonly HashSet<string> Achieve = new(StringComparer.Ordinal) { "built", "peace", "siege_ended", "occupied", "birth" };

    private sealed class Beat
    {
        public int Day;
        public string Date = string.Empty;
        public string Kind = string.Empty;
        public string Class = string.Empty; // decide | achieve | deed | see
        public string Title = string.Empty;
    }

    private sealed class Run
    {
        public ulong Seed;
        public string Bot = string.Empty;
        public List<Beat> Beats = new();
        public int StartDay;
        public string Hash = string.Empty;
        public int Claims;
        public int FirstBattleDay = -1;
        public int FirstWarDay = -1;
        public int PeaceDay = -1;
        public string PeaceText = string.Empty;
        public int RealmStart;
        public int RealmEnd;
        public int PrestigeEnd;
        public int GoldEnd;
    }

    public static int Execute(string content, string balance, string outDir, int years, int seeds, ulong seedBase, bool quiet)
    {
        var runs = new List<Run>();
        string[] bots = { "passive", "deeds", "conquest" };
        for (int s = 0; s < seeds; s++)
        {
            foreach (string bot in bots)
            {
                runs.Add(Play(content, balance, seedBase + (ulong)s, years, bot));
            }
        }

        Directory.CreateDirectory(outDir);
        var sb = new StringBuilder();
        sb.AppendLine("Темп первого часа: " + seeds + " сидов с " + seedBase + ", лет " + years + ", 1 игровой день = 0,6 с (год ≈ 3,6 мин)");
        sb.AppendLine("«Момент» = игра ждёт решения (окно) или игрок чего-то добился (постройка, мир, взятая крепость, рождение, сделанное дело, новая глава).");
        sb.AppendLine("Разрыв считается и от первого дня до первого момента, и от последнего момента до конца срока.");
        sb.AppendLine();
        sb.AppendLine("seed  игрок     год1: моментов  макс.разрыв дн (с)   год1 без дел: макс.разрыв дн (с)   все годы: макс.разрыв дн (с)   наград взято");
        foreach (Run r in runs)
        {
            if (r.Bot == "conquest")
            {
                continue;
            }

            (int n1, int g1) = Gap(r, 365, true);
            (_, int g1n) = Gap(r, 365, false);
            (_, int gAll) = Gap(r, years * 365, true);
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-5} {1,-9} {2,14}  {3,8} ({4,3})          {5,8} ({6,3})                     {7,8} ({8,3})          {9,6}",
                r.Seed, r.Bot, n1, g1, Sec(g1), g1n, Sec(g1n), gAll, Sec(gAll), r.Claims));
        }

        sb.AppendLine();
        foreach (string bot in new[] { "passive", "deeds" })
        {
            var g = new List<int>();
            var gn = new List<int>();
            var n = new List<int>();
            foreach (Run r in runs)
            {
                if (r.Bot != bot)
                {
                    continue;
                }

                (int n1, int g1) = Gap(r, 365, true);
                (_, int g1n) = Gap(r, 365, false);
                g.Add(g1);
                gn.Add(g1n);
                n.Add(n1);
            }

            g.Sort();
            gn.Sort();
            n.Sort();
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "ИТОГ {0,-8} год 1: наибольший разрыв — медиана {1} дн ({2} с), худший сид {3} дн ({4} с), лучший {5} дн ({6} с); без дел — медиана {7} дн ({8} с), худший {9} дн ({10} с); моментов за год — медиана {11}",
                bot, Med(g), Sec(Med(g)), g[^1], Sec(g[^1]), g[0], Sec(g[0]), Med(gn), Sec(Med(gn)), gn[^1], Sec(gn[^1]), Med(n)));
        }

        sb.AppendLine();
        sb.AppendLine("Первое нападение (игрок conquest: война «покорение» против Гвента в первый день, созыв ополчения, поход на Гвент):");
        sb.AppendLine("seed   война с дня   первая битва, день   мир, день   графств было→стало   престиж   золото   итог");
        foreach (Run r in runs)
        {
            if (r.Bot != "conquest")
            {
                continue;
            }

            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-6} {1,11}   {2,18}   {3,9}   {4,8}→{5,-8}   {6,7}   {7,6}   {8}",
                r.Seed, Rel(r, r.FirstWarDay), Rel(r, r.FirstBattleDay), Rel(r, r.PeaceDay), r.RealmStart, r.RealmEnd, r.PrestigeEnd, r.GoldEnd, r.PeaceText));
        }

        sb.AppendLine();
        Run sample = runs.Find(r => r.Bot == "deeds")!;
        sb.AppendLine("Лента моментов, сид " + sample.Seed + ", игрок deeds (день от начала · примерно секунд хода · что):");
        foreach (Beat b in sample.Beats)
        {
            if (b.Class == "see")
            {
                continue;
            }

            int d = b.Day - sample.StartDay;
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,5}  {1,5} с  {2,-10} {3,-8} {4}", d, Sec(d), b.Date, b.Class, b.Title));
        }

        string text = sb.ToString();
        File.WriteAllText(Path.Combine(outDir, "pace.txt"), text);
        var csv = new StringBuilder("seed,bot,day,date,class,kind,title\n");
        foreach (Run r in runs)
        {
            foreach (Beat b in r.Beats)
            {
                csv.Append(r.Seed).Append(',').Append(r.Bot).Append(',').Append(b.Day - r.StartDay).Append(',').Append(b.Date).Append(',').Append(b.Class).Append(',')
                    .Append(b.Kind).Append(",\"").Append(b.Title.Replace("\"", "'")).Append("\"\n");
            }
        }

        File.WriteAllText(Path.Combine(outDir, "pace.csv"), csv.ToString());
        var hashes = new StringBuilder("seed,bot,hash\n");
        foreach (Run r in runs)
        {
            hashes.Append(r.Seed).Append(',').Append(r.Bot).Append(',').Append(r.Hash).Append('\n');
        }

        File.WriteAllText(Path.Combine(outDir, "pace_hashes.csv"), hashes.ToString());
        if (!quiet)
        {
            Console.Write(text);
        }

        return 0;
    }

    private static string Rel(Run r, int day) => day < 0 ? "—" : (day - r.StartDay).ToString(CultureInfo.InvariantCulture);

    private static int Sec(int days) => (int)Math.Round(days * SecondsPerDay);

    private static int Med(List<int> sorted) => sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];

    // Moments in the first <days> days and the longest stretch without one; with deeds off, the deed moments are left out.
    private static (int Count, int Gap) Gap(Run r, int days, bool withDeeds)
    {
        int last = 0;
        int gap = 0;
        int count = 0;
        foreach (Beat b in r.Beats)
        {
            int d = b.Day - r.StartDay;
            if (d > days || b.Class == "see" || (!withDeeds && b.Class == "deed"))
            {
                continue;
            }

            count++;
            gap = Math.Max(gap, d - last);
            last = d;
        }

        return (count, Math.Max(gap, days - last));
    }

    private static Run Play(string content, string balance, ulong seed, int years, string bot)
    {
        Session s = Session.Create(content, balance, new GameOptions { Seed = seed });
        var run = new Run { Seed = seed, Bot = bot };
        using (JsonDocument st = JsonDocument.Parse(s.State()))
        {
            run.StartDay = st.RootElement.GetProperty("day").GetInt32();
            run.RealmStart = RealmCount(st.RootElement);
        }

        var tried = new HashSet<string>(StringComparer.Ordinal);
        bool warDeclared = false;
        int total = years * 365;
        string last = string.Empty;
        for (int day = 0; day < total; day++)
        {
            if (bot == "deeds")
            {
                DeedsBot(s, day, tried);
            }
            else if (bot == "conquest")
            {
                if (day == 0)
                {
                    warDeclared = Ok(s.Submit("{\"kind\":\"declare_war\",\"cb\":\"Subjugation\",\"target\":\"cty.gwent\"}"));
                }
                else if (warDeclared)
                {
                    ConquestBot(s, day);
                }
            }

            last = s.Advance(1);
            using JsonDocument doc = JsonDocument.Parse(last);
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("gameOver", out JsonElement over) && over.ValueKind == JsonValueKind.True)
            {
                break;
            }

            int today = root.GetProperty("day").GetInt32();
            foreach (JsonElement e in root.GetProperty("events").EnumerateArray())
            {
                string kind = e.GetProperty("kind").GetString() ?? string.Empty;
                string mode = e.GetProperty("mode").GetString() ?? string.Empty;
                string title = e.TryGetProperty("title", out JsonElement t) ? t.GetString() ?? string.Empty : string.Empty;
                if (kind == "deed_done" && e.TryGetProperty("deedRu", out JsonElement dr))
                {
                    title = "Дело сделано: " + dr.GetString();
                }

                string cls = kind == "deed_done" || kind == "chapter_opened" || kind == "chapter_ended" ? "deed"
                    : mode == "pause" || mode == "window" ? "decide"
                    : Achieve.Contains(kind) ? "achieve" : "see";
                run.Beats.Add(new Beat { Day = today, Date = root.GetProperty("date").GetString() ?? string.Empty, Kind = kind, Class = cls, Title = title });
                if ((kind == "battle" || kind == "battle_report" || kind == "battle_start") && run.FirstBattleDay < 0)
                {
                    run.FirstBattleDay = today;
                }

                if (kind == "peace" && run.PeaceDay < 0)
                {
                    run.PeaceDay = today;
                    run.PeaceText = e.TryGetProperty("text", out JsonElement pt) ? pt.GetString() ?? string.Empty : string.Empty;
                }
            }

            foreach (JsonElement e in root.GetProperty("rpEvents").EnumerateArray())
            {
                string rpTitle = e.GetProperty("titleRu").GetString() ?? string.Empty;
                if (run.Beats.Exists(b => b.Day == today && b.Title == rpTitle))
                {
                    continue; // the same Весть already came as an event of the day
                }

                run.Beats.Add(new Beat { Day = today, Date = root.GetProperty("date").GetString() ?? string.Empty, Kind = "rp_event", Class = "decide", Title = e.GetProperty("titleRu").GetString() ?? string.Empty });
            }

            if (bot == "conquest" && run.FirstWarDay < 0 && root.GetProperty("hud").GetProperty("atWar").GetBoolean())
            {
                run.FirstWarDay = today;
            }

            Answer(s, root);
            if (bot == "deeds" && root.GetProperty("deeds").ValueKind == JsonValueKind.Object && root.GetProperty("deeds").GetProperty("claimable").GetInt32() > 0)
            {
                run.Claims += ClaimAll(s);
            }
        }

        using (JsonDocument end = JsonDocument.Parse(s.State()))
        {
            run.Hash = end.RootElement.GetProperty("hash").GetString() ?? string.Empty;
            run.RealmEnd = RealmCount(end.RootElement);
            run.PrestigeEnd = (int)end.RootElement.GetProperty("hud").GetProperty("prestige").GetDouble();
            run.GoldEnd = (int)end.RootElement.GetProperty("hud").GetProperty("gold").GetDouble();
        }

        return run;
    }

    private static int RealmCount(JsonElement state)
    {
        int n = 0;
        foreach (JsonElement c in state.GetProperty("map").GetProperty("counties").EnumerateArray())
        {
            n += c.TryGetProperty("mine", out JsonElement m) && m.ValueKind == JsonValueKind.True ? 1 : 0;
        }

        return n;
    }

    private static bool Ok(string result) => result.Contains("\"status\":\"queued\"", StringComparison.Ordinal) || result.Contains("\"ok\":true", StringComparison.Ordinal);

    // Every bot answers what stops the clock: the first option of a Весть, «yes» to nothing else.
    private static void Answer(Session s, JsonElement state)
    {
        if (state.GetProperty("pending").ValueKind == JsonValueKind.Number && state.GetProperty("pending").GetInt32() == 0)
        {
            return;
        }

        using JsonDocument ev = JsonDocument.Parse(s.Query("events", "{}"));
        if (ev.RootElement.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement e in ev.RootElement.EnumerateArray())
        {
            int def = e.TryGetProperty("defaultOption", out JsonElement d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : 0;
            s.Submit("{\"kind\":\"choose_event_option\",\"instance\":" + e.GetProperty("instance").GetInt32() + ",\"option\":" + Math.Max(0, def) + "}");
        }
    }

    private static int ClaimAll(Session s)
    {
        int n = 0;
        using JsonDocument ch = JsonDocument.Parse(s.Query("chapters", "{}"));
        var ids = new List<string>();
        void Collect(JsonElement list)
        {
            foreach (JsonElement d in list.EnumerateArray())
            {
                if (d.GetProperty("claimable").GetBoolean())
                {
                    ids.Add(d.GetProperty("id").GetString()!);
                }
            }
        }

        JsonElement root = ch.RootElement;
        if (root.GetProperty("chapter").ValueKind == JsonValueKind.Object)
        {
            Collect(root.GetProperty("chapter").GetProperty("deeds"));
        }

        if (root.GetProperty("evergreen").ValueKind == JsonValueKind.Object)
        {
            Collect(root.GetProperty("evergreen").GetProperty("deeds"));
        }

        Collect(root.GetProperty("carried"));
        foreach (string id in ids)
        {
            n += Ok(s.Submit("{\"kind\":\"claim_deed\",\"deed\":\"" + id + "\"}")) ? 1 : 0;
        }

        return n;
    }

    // The player who does what the deeds ask, the way their «как» texts say, without looking further than the screens they name.
    private static void DeedsBot(Session s, int day, HashSet<string> tried)
    {
        if (day == 0)
        {
            string capital = "cty.winchester";
            s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Treasurer\",\"task\":\"Develop\",\"county\":\"" + capital + "\"}");
            s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Marshal\",\"task\":\"Defend\",\"county\":\"" + capital + "\"}");
            s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Chaplain\",\"task\":\"Church\",\"county\":\"" + capital + "\"}");
            s.Submit("{\"kind\":\"set_council_task\",\"seat\":\"Spymaster\",\"task\":\"Watch\",\"county\":\"" + capital + "\"}");
        }

        if (day % 30 != 0)
        {
            return;
        }

        using JsonDocument ch = JsonDocument.Parse(s.Query("chapters", "{}"));
        var open = new HashSet<string>(StringComparer.Ordinal);
        void Collect(JsonElement list)
        {
            foreach (JsonElement d in list.EnumerateArray())
            {
                if (d.GetProperty("state").GetString() == "open")
                {
                    open.Add(d.GetProperty("id").GetString()!);
                }
            }
        }

        if (ch.RootElement.GetProperty("chapter").ValueKind == JsonValueKind.Object)
        {
            Collect(ch.RootElement.GetProperty("chapter").GetProperty("deeds"));
        }

        if (ch.RootElement.GetProperty("evergreen").ValueKind == JsonValueKind.Object)
        {
            Collect(ch.RootElement.GetProperty("evergreen").GetProperty("deeds"));
        }

        // «Союз по договору», «Новый союзник», «Не один в поле»: the neighbours in the order of the diplomacy screen
        if (open.Contains("deed.pact_with_neighbour") || open.Contains("deed.king_allies") || open.Contains("deed.two_allies"))
        {
            using JsonDocument dip = JsonDocument.Parse(s.Query("diplomacy", "{}"));
            foreach (JsonElement r in dip.RootElement.GetProperty("rulers").EnumerateArray())
            {
                string id = r.GetProperty("id").GetString()!;
                bool treaty = r.GetProperty("alliance").ValueKind == JsonValueKind.Object && r.GetProperty("alliance").GetProperty("kind").GetString() != "marriage";
                if (treaty || r.GetProperty("host").GetBoolean() || r.GetProperty("atWarWithUs").GetBoolean() || !tried.Add("ally:" + id + ":" + (day / 360)))
                {
                    continue;
                }

                if (Ok(s.Submit("{\"kind\":\"propose_alliance\",\"partner\":\"" + id + "\"}")))
                {
                    break;
                }
            }
        }

        // «Женить наследника», «Свадьба в роду», «Род не прервётся»
        if (open.Contains("deed.heir_wedding") || open.Contains("deed.king_weds") || open.Contains("deed.line_goes_on"))
        {
            using JsonDocument st = JsonDocument.Parse(s.State());
            JsonElement map = st.RootElement.GetProperty("map");
            foreach (string who in new[] { "heir", "me" })
            {
                if (!map.TryGetProperty(who, out JsonElement w) || w.ValueKind != JsonValueKind.Object || w.GetProperty("char").ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                string id = w.GetProperty("char").GetString()!;
                using JsonDocument mm = JsonDocument.Parse(s.Query("matchmaker", "{\"id\":\"" + id + "\"}"));
                if (!mm.RootElement.TryGetProperty("recommended", out JsonElement rec) || mm.RootElement.GetProperty("subjectBlockerRu").ValueKind == JsonValueKind.String)
                {
                    continue;
                }

                foreach (JsonElement c in rec.EnumerateArray())
                {
                    if (c.GetProperty("forecast").GetProperty("accepts").GetBoolean() && Ok(s.Submit("{\"kind\":\"marry\",\"a\":\"" + id + "\",\"b\":\"" + c.GetProperty("id").GetString() + "\"}")))
                    {
                        break;
                    }
                }
            }
        }

        // «Вольный вассал за нас», «Верные люди»: a kind word once a year
        if (open.Contains("deed.cornwall_with_us") || open.Contains("deed.loyal_men"))
        {
            using JsonDocument dip = JsonDocument.Parse(s.Query("diplomacy", "{}"));
            foreach (JsonElement v in dip.RootElement.GetProperty("freeVassals").EnumerateArray())
            {
                if (v.GetProperty("ours").GetBoolean() && tried.Add("praise:" + v.GetProperty("id").GetString() + ":" + (day / 360)))
                {
                    s.Submit("{\"kind\":\"interact\",\"action\":\"praise\",\"target\":\"" + v.GetProperty("id").GetString() + "\"}");
                    s.Submit("{\"kind\":\"interact\",\"action\":\"gift\",\"target\":\"" + v.GetProperty("id").GetString() + "\",\"arg\":10}");
                }
            }
        }

        // Works: walls first while a deed asks for them, then the building the screen calls the best
        using JsonDocument works = JsonDocument.Parse(s.Query("realm_works", "{}"));
        JsonElement wr = works.RootElement;
        if (wr.GetProperty("queue").GetProperty("active").GetInt32() >= 2)
        {
            return;
        }

        bool walls = open.Contains("deed.strong_walls") || open.Contains("deed.second_wall") || open.Contains("deed.three_walls") || open.Contains("deed.ring_of_burhs");
        var wanted = new List<int>();
        if (walls)
        {
            wanted.Add(11);
            wanted.Add(6);
        }

        if (open.Contains("deed.house_of_god"))
        {
            wanted.Add(3);
        }

        if (open.Contains("deed.harbour"))
        {
            wanted.Add(5);
        }

        wanted.Add(-1); // the building the screen calls the best for the holding
        foreach (int want in wanted)
        {
            foreach (JsonElement c in wr.GetProperty("counties").EnumerateArray())
            {
                foreach (JsonElement h in c.GetProperty("holdings").EnumerateArray())
                {
                    string hid = h.GetProperty("id").GetString()!;
                    int line = want;
                    if (line < 0)
                    {
                        if (h.GetProperty("best").ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }

                        line = h.GetProperty("best").GetProperty("line").GetInt32();
                    }

                    using JsonDocument q = JsonDocument.Parse(s.Forecast("build_quote", "{\"holding\":\"" + hid + "\",\"line\":" + line + "}"));
                    if (q.RootElement.TryGetProperty("allowed", out JsonElement al) && al.ValueKind == JsonValueKind.True
                        && Ok(s.Submit("{\"kind\":\"start_construction\",\"holding\":\"" + hid + "\",\"line\":" + line + "}")))
                    {
                        return;
                    }
                }
            }
        }
    }

    // The attacker: calls the men as soon as the war is on and sends every army of his own at Gwent.
    private static void ConquestBot(Session s, int day)
    {
        using JsonDocument st = JsonDocument.Parse(s.State());
        JsonElement root = st.RootElement;
        if (!root.GetProperty("hud").GetProperty("atWar").GetBoolean())
        {
            return;
        }

        if (day == 2)
        {
            s.Submit("{\"kind\":\"raise_army\"}");
            s.Submit("{\"kind\":\"set_auto_battle\",\"on\":true}");
        }

        if (day % 5 != 0)
        {
            return;
        }

        string me = root.GetProperty("player").GetString() ?? string.Empty;
        foreach (JsonElement a in root.GetProperty("map").GetProperty("armies").EnumerateArray())
        {
            if (a.GetProperty("owner").GetString() != me || a.GetProperty("state").GetString() != "Idle" || a.GetProperty("loc").GetString() == "cty.gwent")
            {
                continue;
            }

            if (a.GetProperty("mustering").ValueKind != JsonValueKind.Null || a.GetProperty("siege").ValueKind != JsonValueKind.Null)
            {
                continue;
            }

            s.Submit("{\"kind\":\"move_army\",\"army\":\"" + a.GetProperty("id").GetString() + "\",\"order\":\"Siege\",\"county\":\"cty.gwent\"}");
        }
    }
}
