using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MK.Content.Loading;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Tools.Sim;

/// <summary>
/// «Силы игрока в войне» (23 §6.6, <c>mk-sim forces</c>): the slice bi-867, the player is the king of Wessex, 867–878,
/// difficulty normal. A bot plays the wars of the player by commands (<see cref="PlayerWar"/>: none, all, lazy, late30), one
/// more run goes without a player (<c>world</c>) and one plays the game itself through the host for ten years to count
/// the stops of the clock (<c>pace</c>). Every game leaves one line of counters in <c>forces_raw.csv</c>; the table of §6.6
/// (rows 1–10, 17, 22) is printed from all the lines of that file, so the 64 seeds may be run in parts. The numbers are
/// printed as measured: the corridors of §6.6 are not checked here. Deterministic: content, balance and seeds only.
/// </summary>
internal static class ForcesReport
{
    private const string Player = "ch.aethelred_i";
    private const string RawFile = "forces_raw.csv";
    private const int HostMen = 2500;       // row 7 of the table counts the formations of the Great Army from this size
    private const int LateFromYear = 872;   // rows 1 and 6 split the years into 867–871 and 872–878
    private const int MusteredCards = 3;    // row 5
    private const int PaceYears = 10;       // row 17
    private static readonly GameDate End = GameDate.FromYmd(879, 1, 1);

    private static readonly string[] Names =
    {
        "wars", "won", "lost", "other",
        "h1n_early", "h1pm_early", "h1n_late", "h1pm_late", "h1our_late", "h1foe_late",
        "harm_wars", "harm_late", "war_battles", "war_battles_3", "first_late", "first_late_2x",
        "host_formed", "host_wars", "host_battles", "host_wins",
        "levies", "levies_harm", "levies_ready", "home_host", "home_host_won",
        "musters", "pauses", "pause_days", "vassal_revolt_pauses",
    };

    private sealed class Threat
    {
        public WarId War;
        public bool Raid;
        public CountyId Target;
        public ArmyId Army;
        public bool WeAttack;
        public bool Harm;
        public bool HostBattle;
        public bool AnyBattle;
        public ArmyId Muster;
        public bool Marched;
    }

    public static int Execute(string content, string balanceDir, string outDir, string behaviour, int seeds, ulong seedBase, bool quiet)
    {
        string[] all = { "none", "all", "lazy", "late30", "world", "pace" };
        if (behaviour == "near")
        {
            Console.Error.WriteLine("mk-sim: forces: «near» (ближние) приходит с пакетом И2 (23 §2.3); сейчас есть none, all, lazy, late30, world, pace, table");
            return 2;
        }

        string[] run = behaviour == "table" ? all : behaviour == "print" ? Array.Empty<string>() : behaviour.Split(',');
        foreach (string b in run)
        {
            if (Array.IndexOf(all, b) < 0)
            {
                Console.Error.WriteLine("mk-sim: forces: --player-war must be none, all, lazy, late30, world, pace, table or print");
                return 2;
            }
        }

        LoadResult load = ContentLoader.Load(content, "bi-867", new LoadOptions());
        if (load.Pack == null)
        {
            Console.Error.WriteLine("mk-sim: forces: content pack bi-867 not loaded");
            return 1;
        }

        var jobs = new List<(string Behaviour, ulong Seed)>();
        foreach (string b in run)
        {
            for (int s = 0; s < seeds; s++)
            {
                jobs.Add((b, seedBase + (ulong)s));
            }
        }

        var done = new ConcurrentDictionary<string, int[]>(StringComparer.Ordinal);
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(3, Environment.ProcessorCount - 1)) }, job =>
        {
            int[] c = job.Behaviour == "pace" ? Pace(content, balanceDir, job.Seed) : Game(load, balanceDir, job.Behaviour, job.Seed);
            done[job.Behaviour + "," + job.Seed.ToString(CultureInfo.InvariantCulture)] = c;
            if (!quiet)
            {
                Console.Error.WriteLine("forces: " + job.Behaviour + " seed " + job.Seed + " done");
            }
        });

        // The raw lines: what the file already holds, with the games of this run in place of the old ones.
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, RawFile);
        var raw = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        if (File.Exists(path))
        {
            foreach (string line in File.ReadAllLines(path).Skip(1))
            {
                string[] f = line.Split(',');
                if (f.Length == Names.Length + 2)
                {
                    raw[f[0] + "," + f[1].PadLeft(6, '0')] = f.Skip(2).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                }
            }
        }

        foreach (KeyValuePair<string, int[]> kv in done)
        {
            string[] k = kv.Key.Split(',');
            raw[k[0] + "," + k[1].PadLeft(6, '0')] = kv.Value;
        }

        var csv = new StringBuilder("behaviour,seed," + string.Join(",", Names) + "\n");
        foreach (KeyValuePair<string, int[]> kv in raw)
        {
            string[] k = kv.Key.Split(',');
            csv.Append(k[0]).Append(',').Append(k[1].TrimStart('0')).Append(',').Append(string.Join(",", kv.Value.Select(x => x.ToString(CultureInfo.InvariantCulture)))).Append('\n');
        }

        File.WriteAllText(path, csv.ToString());
        string text = Table(raw, balanceDir);
        File.WriteAllText(Path.Combine(outDir, "forces.txt"), text);
        Console.Write(text);
        return 0;
    }

    private static int I(string name) => Array.IndexOf(Names, name);

    // One game of the simulation itself: 867–878, the bot of the behaviour (none for «world»).
    private static int[] Game(LoadResult load, string balanceDir, string behaviour, ulong seed)
    {
        BalanceTables balance = BalanceLoader.LoadDirectory(balanceDir);
        StartRules start = BalanceLoader.LoadStartRules(balanceDir, load.Pack?.Manifest.Era ?? string.Empty);
        DemographyTables demography = DemographyLoader.LoadDirectory(balanceDir);
        WarRules rules = balance.War ?? throw new InvalidOperationException("no war rules");
        rules.Difficulty = AiDifficulty.Normal;
        LoadedWorld lw = WorldLoader.Build(load, balance, start, new WorldLoadOptions { Seed = seed });
        World w = lw.World;
        var sim = new Simulation(w, balance, new LifeSettings(demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        bool player = behaviour != "world";
        AutoPlayer? bot = null;
        if (player)
        {
            PlayerControl.SetPlayer(w, lw.Character(Player));
            AutoPlayer.TryParseWar(behaviour, out PlayerWar war);
            bot = new AutoPlayer(sim, RpBotMode.First, war);
        }

        var c = new int[Names.Length];
        c[I("pauses")] = -1;
        c[I("pause_days")] = -1;
        c[I("vassal_revolt_pauses")] = -1;
        var open = new Dictionary<string, Threat>(StringComparer.Ordinal);
        var hostWars = new HashSet<ulong>();
        var levies = new Dictionary<ulong, Threat>();
        int eventN = 0;
        int battleN = 0;
        while (w.Date < End)
        {
            bot?.BeforeTick();
            sim.Tick();
            bot?.AfterTick();
            CharacterId me = player ? PlayerControl.Current(w) : CharacterId.None;
            var host = w.Wars.Ext.Attack.Host;
            if (host.Formed && !host.War.IsNone)
            {
                hostWars.Add(host.War.Packed);
            }

            IReadOnlyList<WarEvent> ev = w.Wars.Log.Events;
            for (; eventN < ev.Count; eventN++)
            {
                WarEvent e = ev[eventN];
                if (e.Kind == WarEventKind.Raised && host.Formed && e.War.IsNone && e.B.IsNone && e.A == host.Leader && e.Value >= Fx.FromInt(HostMen))
                {
                    c[I("host_formed")]++;
                }

                if (me.IsNone)
                {
                    continue;
                }

                if (e.Kind == WarEventKind.Occupied && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, e.County)) == me)
                {
                    foreach (Threat t in open.Values)
                    {
                        if (!t.Raid && t.War == e.War)
                        {
                            Harm(w, me, t, c);
                        }
                    }
                }

                if (e.Kind == WarEventKind.RaidPillageBegan && e.B == me)
                {
                    foreach (Threat t in open.Values)
                    {
                        if (t.Raid && t.Target == e.County)
                        {
                            Harm(w, me, t, c);
                        }
                    }
                }

                if (e.Kind == WarEventKind.Peace && open.TryGetValue("w" + e.War.Packed, out Threat? war))
                {
                    var outcome = (WarOutcome)e.Value.RoundToInt();
                    bool won = (outcome == WarOutcome.AttackerWon && war.WeAttack) || (outcome == WarOutcome.DefenderWon && !war.WeAttack);
                    bool decided = outcome == WarOutcome.AttackerWon || outcome == WarOutcome.DefenderWon;
                    c[I(won ? "won" : decided ? "lost" : "other")]++;
                    open.Remove("w" + e.War.Packed);
                }
            }

            if (!me.IsNone)
            {
                Watch(w, me, open, levies, c);
            }

            IReadOnlyList<BattleReport> log = w.Wars.Log.Battles;
            for (; battleN < log.Count; battleN++)
            {
                BattleReport b = log[battleN];
                LineBattleRecord? line = b.Line;
                if (line == null)
                {
                    continue;
                }

                if (line.A.Host || line.D.Host)
                {
                    c[I("host_battles")]++;
                    c[I("host_wins")] += b.AttackerWon == line.A.Host ? 1 : 0;
                }

                if (me.IsNone)
                {
                    continue;
                }

                bool oa = b.AttackerLead == me || line.A.Units.Exists(u => u.Owner == me);
                bool od = b.DefenderLead == me || line.D.Units.Exists(u => u.Owner == me);
                if (oa == od)
                {
                    continue;
                }

                LineSideRecord us = oa ? line.A : line.D;
                LineSideRecord them = oa ? line.D : line.A;
                Fx ours = oa ? b.AttackerPower : b.DefenderPower;
                Fx foes = oa ? b.DefenderPower : b.AttackerPower;
                bool late = b.Date.Year >= LateFromYear;
                if (!b.War.IsNone)
                {
                    c[I("war_battles")]++;
                    c[I("war_battles_3")] += us.Units.Count(u => u.Owner == me && Mustered(w, rules, u)) >= MusteredCards ? 1 : 0;
                }

                if (them.Host && !oa && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, b.County)) == me)
                {
                    c[I("home_host")]++;
                    c[I("home_host_won")] += b.AttackerWon ? 0 : 1;
                }

                foreach (Threat t in open.Values)
                {
                    bool same = t.Raid ? them.Armies.Contains(t.Army) : !b.War.IsNone && t.War == b.War;
                    if (!same)
                    {
                        continue;
                    }

                    Harm(w, me, t, c);
                    if (!t.Raid && !t.AnyBattle)
                    {
                        t.AnyBattle = true;
                        if (late)
                        {
                            c[I("first_late")]++;
                            c[I("first_late_2x")] += foes >= ours * 2 ? 1 : 0;
                        }
                    }

                    if (!t.Raid && them.Host && !t.HostBattle && foes > Fx.Zero)
                    {
                        t.HostBattle = true;
                        c[I(late ? "h1n_late" : "h1n_early")]++;
                        c[I(late ? "h1pm_late" : "h1pm_early")] += (ours * 1000 / foes).RoundToInt();
                        if (late)
                        {
                            c[I("h1our_late")] += us.Men;
                            c[I("h1foe_late")] += them.Men;
                        }
                    }
                }
            }
        }

        c[I("host_wars")] = hostWars.Count;
        c[I("musters")] = bot?.Musters ?? 0;
        return c;
    }

    // A card of the levy (called by the banners or with the levy of the land), not of the court: by the card itself while
    // it lives, by its kind when the battle was its last.
    private static bool Mustered(World w, WarRules rules, LineUnitRecord u)
    {
        foreach (ArmyUnitRow card in w.Wars.Units)
        {
            if (card.Id == u.Id)
            {
                return card.Pool == UnitClass.Levy;
            }
        }

        return u.Kind >= 0 && u.Kind < rules.Catalog.Kinds.Count && rules.Catalog.Kinds[u.Kind].Class == UnitClass.Levy;
    }

    // New wars and bands, the armies called against them and the day they may march.
    private static void Watch(World w, CharacterId me, Dictionary<string, Threat> open, Dictionary<ulong, Threat> levies, int[] c)
    {
        foreach (WarId id in w.Wars.Wars)
        {
            WarSide side = w.Wars.DirectSide(id, me);
            if (side != WarSide.None && !open.ContainsKey("w" + id.Packed))
            {
                open["w" + id.Packed] = new Threat { War = id, WeAttack = side == WarSide.Attacker };
                c[I("wars")]++;
            }
        }

        foreach (RaidRow r in w.Wars.Ext.Raids)
        {
            string key = "r" + r.Army.Packed + "@" + r.Target.Packed;
            if (r.Stage != AlertStage.None && AttackQueries.Victim(w, r) == me && !open.ContainsKey(key))
            {
                open[key] = new Threat { Raid = true, Target = r.Target, Army = r.Army };
            }
        }

        foreach (string key in open.Where(kv => kv.Value.Raid && !w.Wars.Ext.Raids.Exists(r => r.Army == kv.Value.Army && w.Armies.Contains(r.Army))).Select(kv => kv.Key).ToList())
        {
            open.Remove(key);
        }

        // The levy of the land raised against a band: one measure for each, closed by the first harm.
        foreach (LocalLevyRow l in w.Wars.Ext.Attack.LocalLevies)
        {
            if (l.Owner != me || levies.ContainsKey(l.Army.Packed))
            {
                continue;
            }

            Threat? band = open.Values.FirstOrDefault(t => t.Raid && !t.Harm && t.Muster.IsNone);
            levies[l.Army.Packed] = band ?? new Threat { Raid = true };
            c[I("levies")]++;
            if (band != null)
            {
                band.Muster = l.Army;
            }
        }

        foreach (Threat t in open.Values)
        {
            if (!t.Muster.IsNone && !t.Marched && !t.Harm)
            {
                t.Marched = !w.Armies.Contains(t.Muster) || w.Armies.Get(t.Muster).State != ArmyState.Mustering;
            }
        }
    }

    // The first harm of a war: was any called army of the player able to march by that day? Of a band: was the levy of
    // the land raised against it?
    private static void Harm(World w, CharacterId me, Threat t, int[] c)
    {
        if (t.Harm)
        {
            return;
        }

        t.Harm = true;
        if (!t.Raid)
        {
            bool inField = false;
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                inField |= a.Owner == me && a.State != ArmyState.Mustering && a.LevyMen > 0 && Shires.IsBannerArmy(w, id);
            }

            c[I("harm_wars")]++;
            c[I("harm_late")] += inField ? 0 : 1;
        }
        else if (!t.Muster.IsNone)
        {
            bool ready = t.Marched || (w.Armies.Contains(t.Muster) && w.Armies.Get(t.Muster).State != ArmyState.Mustering);
            c[I("levies_harm")]++;
            c[I("levies_ready")] += ready ? 1 : 0;
        }
    }

    // Row 17: the game itself (the host, difficulty normal) for ten years with the bot «all»; every stop of the clock is counted.
    private static int[] Pace(string content, string balanceDir, ulong seed)
    {
        var c = new int[Names.Length];
        Session s = Session.Create(content, balanceDir, new GameOptions { Seed = seed, Difficulty = "warlord", Player = Player });
        var bot = new AutoPlayer(s.Sim, RpBotMode.First, PlayerWar.All);
        int days = 0;
        for (int day = 0; day < PaceYears * 365; day++)
        {
            bot.BeforeTick();
            using JsonDocument doc = JsonDocument.Parse(s.Advance(1));
            bot.AfterTick();
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("gameOver", out JsonElement over) && over.ValueKind == JsonValueKind.True)
            {
                break;
            }

            days++;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement e in root.GetProperty("events").EnumerateArray())
            {
                string mode = e.GetProperty("mode").GetString() ?? string.Empty;
                if (mode != "pause" && mode != "window")
                {
                    continue;
                }

                c[I("pauses")]++;
                seen.Add(e.TryGetProperty("title", out JsonElement t) ? t.GetString() ?? string.Empty : string.Empty);
                string kind = e.GetProperty("kind").GetString() ?? string.Empty;
                c[I("vassal_revolt_pauses")] += kind.Contains("revolt", StringComparison.Ordinal) || kind.Contains("rebel", StringComparison.Ordinal) ? 1 : 0;
            }

            foreach (JsonElement e in root.GetProperty("rpEvents").EnumerateArray())
            {
                c[I("pauses")] += seen.Contains(e.GetProperty("titleRu").GetString() ?? string.Empty) ? 0 : 1;
            }
        }

        c[I("pause_days")] = days;
        c[I("musters")] = bot.Musters;
        return c;
    }

    private static string Table(SortedDictionary<string, int[]> raw, string balanceDir)
    {
        var sum = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var games = new Dictionary<string, int>(StringComparer.Ordinal);
        var seedsOf = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int[]> kv in raw)
        {
            string[] k = kv.Key.Split(',');
            if (!sum.TryGetValue(k[0], out int[]? acc))
            {
                acc = new int[Names.Length];
                sum[k[0]] = acc;
                games[k[0]] = 0;
                seedsOf[k[0]] = new List<int>();
            }

            games[k[0]]++;
            seedsOf[k[0]].Add(int.Parse(k[1], CultureInfo.InvariantCulture));
            for (int i = 0; i < acc.Length; i++)
            {
                acc[i] += kv.Value[i];
            }
        }

        string No(string b) => "нет прогона «" + b + "»";
        string Ratio(string b, string num, string den, string format = "0.00", double scale = 1)
            => !sum.ContainsKey(b) ? No(b) : sum[b][I(den)] == 0 ? "— (0 случаев)" : (sum[b][I(num)] * scale / sum[b][I(den)]).ToString(format, CultureInfo.InvariantCulture) + " (" + sum[b][I(den)] + ")";
        string PerGame(string b, string num, string format = "0.00")
            => !sum.ContainsKey(b) ? No(b) : (sum[b][I(num)] / (double)games[b]).ToString(format, CultureInfo.InvariantCulture);
        string Share(string b, string num, string den) => Ratio(b, num, den, "0.0", 100) + (sum.ContainsKey(b) && sum[b][I(den)] > 0 ? " %" : string.Empty);

        var t = new StringBuilder();
        t.Append("mk-sim forces — 23 §6.6, срез bi-867, Уэссекс, 867–878, сложность normal. Числа «как есть», коридоры не проверяются.\n");
        t.Append("Партий в замере: ");
        t.Append(string.Join("; ", seedsOf.Select(kv => kv.Key + " " + kv.Value.Count + " (зёрна " + kv.Value.Min() + "…" + kv.Value.Max() + ")")));
        t.Append("\nВ скобках — число случаев, по которым считан показатель.\n\n");
        t.Append(" №  Показатель — значение\n");
        t.Append("  1 Мощь наша к главному войску в первом бою с ним за войну, «всех» (all): 867–871 — ").Append(Ratio("all", "h1pm_early", "h1n_early", "0.00", 0.001))
            .Append("; 872–878 — ").Append(Ratio("all", "h1pm_late", "h1n_late", "0.00", 0.001))
            .Append("; людей в таком бою 872–878: наших ").Append(Ratio("all", "h1our_late", "h1n_late", "0")).Append(" против ").Append(Ratio("all", "h1foe_late", "h1n_late", "0")).Append('\n');
        t.Append("    то же при зове на 30-й день (late30): 867–871 — ").Append(Ratio("late30", "h1pm_early", "h1n_early", "0.00", 0.001)).Append("; 872–878 — ").Append(Ratio("late30", "h1pm_late", "h1n_late", "0.00", 0.001)).Append('\n');
        t.Append("    то же без зова (none): 867–871 — ").Append(Ratio("none", "h1pm_early", "h1n_early", "0.00", 0.001)).Append("; 872–878 — ").Append(Ratio("none", "h1pm_late", "h1n_late", "0.00", 0.001)).Append('\n');
        t.Append("  2 То же, «ближних»: — (поведение near приходит с пакетом И2)\n");
        t.Append("  3 Оборона дома от главного войска, ведёт воевода: ").Append(Lab(balanceDir))
            .Append("; в партиях бои в своей земле с Великим войском и его ватагами (любого размера) удержаны: all — ").Append(Share("all", "home_host_won", "home_host")).Append(", none — ").Append(Share("none", "home_host_won", "home_host")).Append('\n');
        t.Append("  4 К первой беде войны (бой или занятое графство) в поле не было созванного войска, готового идти: all — ").Append(Share("all", "harm_late", "harm_wars")).Append("; late30 — ").Append(Share("late30", "harm_late", "harm_wars")).Append("; lazy — ").Append(Share("lazy", "harm_late", "harm_wars")).Append('\n');
        t.Append("  5 Доля боёв игрока в войне, где у него не меньше трёх созванных карт, all: ").Append(Share("all", "war_battles_3", "war_battles")).Append("; late30 — ").Append(Share("late30", "war_battles_3", "war_battles")).Append('\n');
        t.Append("  6 Первые бои войны, где враг сильнее вдвое и более, 872–878: all — ").Append(Share("all", "first_late_2x", "first_late")).Append("; late30 — ").Append(Share("late30", "first_late_2x", "first_late")).Append("; none — ").Append(Share("none", "first_late_2x", "first_late")).Append('\n');
        t.Append("  7 Возникновений Великого войска от ").Append(HostMen).Append(" человек за партию: all — ").Append(PerGame("all", "host_formed")).Append("; мир без игрока — ").Append(PerGame("world", "host_formed")).Append('\n');
        t.Append("  8 Войн Великого войска на партию (мир без игрока): ").Append(PerGame("world", "host_wars", "0.0")).Append("; доля его побед в боях: ").Append(Share("world", "host_wins", "host_battles")).Append('\n');
        t.Append("  9 Проиграно войн на партию: all — ").Append(PerGame("all", "lost")).Append(" (выиграно ").Append(PerGame("all", "won")).Append(", войн ").Append(PerGame("all", "wars", "0.0")).Append("); none — ")
            .Append(PerGame("none", "lost")).Append(" (выиграно ").Append(PerGame("none", "won")).Append(", войн ").Append(PerGame("none", "wars", "0.0")).Append("); late30 — ")
            .Append(PerGame("late30", "lost")).Append(" (выиграно ").Append(PerGame("late30", "won")).Append(", войн ").Append(PerGame("late30", "wars", "0.0")).Append(")\n");
        t.Append(" 10 Фирд своего края, поднятый по слуху, встал до первого вреда: all — ").Append(Share("all", "levies_ready", "levies_harm")).Append("; поднято за партию ").Append(PerGame("all", "levies", "0.0")).Append('\n');
        t.Append(" 17 Автопауз за 10 лет, игра через хост, бот all: ").Append(sum.ContainsKey("pace") ? (sum["pace"][I("pauses")] * (PaceYears * 365.0) / Math.Max(1, sum["pace"][I("pause_days")])).ToString("0.0", CultureInfo.InvariantCulture) : No("pace"))
            .Append("; из них о мятежах вассалов: ").Append(sum.ContainsKey("pace") ? (sum["pace"][I("vassal_revolt_pauses")] / (double)games["pace"]).ToString("0.0", CultureInfo.InvariantCulture) : No("pace")).Append('\n');
        t.Append(" 22 Проиграно войн на партию ленивым игроком (lazy): ").Append(PerGame("lazy", "lost")).Append(" (выиграно ").Append(PerGame("lazy", "won")).Append(", войн ").Append(PerGame("lazy", "wars", "0.0")).Append(")\n");
        t.Append("\nЗовов знамён за партию: ").Append(string.Join("; ", sum.Keys.Where(k => k != "world").Select(k => k + " " + PerGame(k, "musters", "0.0")))).Append('\n');
        return t.ToString();
    }

    // Row 3, the lab part: the scene «Великое войско на Уэссекс дома» of battle_lab.yaml, both sides led by the commander.
    private static string Lab(string balanceDir)
    {
        const int Battles = 4000;
        WarRules war = BalanceLoader.LoadDirectory(balanceDir).War!;
        if (war.Line == null)
        {
            return "лаб: нет battle.yaml";
        }

        LineLabScene? home = BalanceLoader.LoadBattleLab(balanceDir, war.Line, war.Catalog).Find(x => x.Id == "home");
        if (home == null)
        {
            return "лаб: нет сцены home";
        }

        int attacker = LineLab.PerMille(war.Line, home, Battles, 42);
        return "лаб, сцена home (полный зов против полного войска, " + Battles + " боёв): оборона держится в " + ((1000 - attacker) / 10.0).ToString("0.0", CultureInfo.InvariantCulture)
            + " из 100 (сцены войска в 1 870 и «ближних»/«никого» в battle_lab.yaml нет)";
    }
}
