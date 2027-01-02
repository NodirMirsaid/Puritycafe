using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MK.Content.Loading;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Tools.Sim;

/// <summary>
/// mk-sim v0 (ECO-10, 11 §13.2): headless run of a content scenario for N years and M seeds, with the life
/// cycle (DYN-01: aging, death, births, succession) unless --life none. Writes per-seed CSV of yearly treasury
/// and income by ruler, a demography report (living, births and deaths, dynasties, titles changing hands) and a
/// summary with world hashes per seed. Output is a pure function of (content, balance, scenario, options, years,
/// seeds): no timestamps, no host data.
/// Exit codes: 0 — ok; 1 — content refused or run failed; 2 — usage error; 3 — determinism check failed (--verify);
/// 4 — demography out of the sanity corridor (--require-sane); 5 — invariant violation or crash (--check-invariants).
/// </summary>
public static class Program
{
    private const string Usage = """
        usage: mk-sim --scenario <pack> [options]

          --scenario <pack>   content pack, e.g. bi-867 (aliases: 867-bi, 867) or bi-1066 (1066-bi, 1066)
          --content <dir>     content root (default: content)
          --balance <dir>     balance tables incl. start_<era>.yaml (default: balance)
          --years <n>         years to simulate, 1..587 (default: 10)
          --seeds <n>         number of seeds (default: 1)
          --seed-base <n>     first seed; seeds are base, base+1, ... (default: 42)
          --out <dir>         output directory (default: out)
          --life <mode>       chronicle (default) | free | off | none (none: economy only, no life cycle)
          --historical-deaths enable the "historical deaths" option of the chronicle mode (12 §1.6.3)
          --verify            run every seed twice and compare hashes (exit 3 on mismatch)
          --require-sane      exit 4 when a seed leaves the demography sanity corridor
          --war-script <name> scripted test war declared by command on day 1 ([ИГРА] test scenario, not history):
                              mercia-deira (bi-867: Burgred of Mercia, holy war for the duchy of Deira held
                              by Ívarr); writes war_<seed>.csv (events) and battles_<seed>.csv
          --difficulty <d>    AI war threshold: soft (1.6) | normal (1.3, default) | cruel (1.1) (05 §23)
          --no-ai-wars        switch the AI war declarations of war-ext off (raids and claims stay)
          --check-invariants  check the world invariants every 1 January; the first violations and any crash
                              (with its date) go to the summary; exit 5 when one is found
          --player <ch.id>    give the player flag to this character on day 0 (17 §7.1: the flag passes to the
                              main heir on death; the AI matchmaker and budget skip the player)
          --autoplay          with --player: a deterministic bot plays the player's choices through the command
                              bus (chooses the first open option of every Весть, takes a Зарок, makes a personal
                              action every 3 months, marries the unmarried heir)
          --rp-bot <mode>     with --player: --autoplay choosing options by nature (18 §14.9): in_trait | against |
                              mixed | history | random | first; the summary gets the role-play metrics (AC-RP)
          --watch             «наблюдатель»: the settings of the game itself (player ch.aethelred_i without commands, historical
                              deaths, the player's too, soft AI) and <out>/watch.csv — realms, treasuries, wars, revolts of
                              vassals, the fate of Wessex and of Cornwall by seed (20 §4.3)
          --pace              «темп первого часа» (21 «Завязка» §8): plays the game itself (the host, its commands and events) for
                              --years (default 3 with --pace) on --seeds seeds with three players — passive, deeds, conquest — and
                              writes <out>/pace.txt (moments the player sees and decides, the longest gap in game days and in
                              seconds at 0.6 s a day), pace.csv and pace_hashes.csv; needs no --scenario
          battle-lab          the battle of three Колонны (22 §9.3): replays rows 1–18 of the table with the real rules and
                              commanders, --battles per scene (default 20000), and prints model / code / difference; writes
                              <out>/battle_lab.txt; needs no --scenario
          --formations        with battle-lab: the Готовые строи against the line of the commander (23 §6.6, row 11): every строй
                              on either side of the scenes marked formations: 1, --battles per pair; writes
                              <out>/formations.txt
          --scene <id>        with --formations: only this scene (<out>/formations_<id>.txt)
          forces              «силы игрока в войне» (23 §6.6): bi-867, the king of Wessex, 867–878, difficulty normal, --seeds
                              games from --seed-base (default 16 from 42) for --player-war; adds the games to
                              <out>/forces_raw.csv and prints rows 1–10, 15, 17 and 19–23 of the table from all of its lines
                              (<out>/forces.txt); needs no --scenario
          --player-war <b>    the wars of the player's bot: none | all | lazy | late30 | near. With forces
                              also world (no player), pace (the host, ten years, stops of the clock), table (all seven,
                              the default) and print (only the table from the file); with --player --autoplay: the bot
                              of a long run plays its wars this way
          --quiet             do not print the treasury table
          -h, --help          this help

        output: <out>/seed_<seed>.csv          yearly treasury & income by ruler
                <out>/economy_<seed>.csv       yearly income/expense breakdown by ruler + check vs 11 §10.2–§10.4 corridors
                <out>/hashes.csv               world hash per seed and year
                <out>/demography.csv           per seed and year: living, births, deaths, dynasties, titles changing hands
                <out>/demography_decades.csv   per seed and decade: births, deaths, successions
                <out>/summary.txt              hashes, demography per seed, treasury table and balance check of day-0 realms (first seed)
        """;

    private static readonly string[] TierNames = { "landless", "count", "duke", "king", "emperor" };

    /// <summary>Entry point.</summary>
    public static int Main(string[] args)
    {
        string? scenario = null;
        string content = "content";
        string balanceDir = "balance";
        string outDir = "out";
        int years = 10;
        int seeds = 1;
        ulong seedBase = 42;
        bool verify = false;
        bool quiet = false;
        bool requireSane = false;
        string lifeMode = "chronicle";
        bool historicalDeaths = false;
        string? warScript = null;
        string? difficulty = null;
        bool noAiWars = false;
        bool checkInvariants = false;
        string? player = null;
        bool autoplay = false;
        bool watch = false;
        bool pace = false;
        bool seedsGiven = false;
        bool battleLab = false;
        bool formations = false;
        string? scene = null;
        bool forces = false;
        string? playerWar = null;
        int battles = 20000;
        bool yearsGiven = false;
        RpBotMode rpMode = RpBotMode.First;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next()
            {
                if (++i >= args.Length)
                {
                    throw new ArgumentException(a + " needs a value");
                }

                return args[i];
            }

            try
            {
                switch (a)
                {
                    case "-h":
                    case "--help":
                        Console.WriteLine(Usage);
                        return 0;
                    case "--scenario": scenario = Next(); break;
                    case "--content": content = Next(); break;
                    case "--balance": balanceDir = Next(); break;
                    case "--out": outDir = Next(); break;
                    case "--years": years = int.Parse(Next(), CultureInfo.InvariantCulture); yearsGiven = true; break;
                    case "--pace": pace = true; break;
                    case "battle-lab":
                    case "--battle-lab": battleLab = true; break;
                    case "--formations": formations = true; break;
                    case "--scene": scene = Next(); break;
                    case "forces":
                    case "--forces": forces = true; break;
                    case "--player-war": playerWar = Next(); break;
                    case "--battles": battles = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--seeds": seeds = int.Parse(Next(), CultureInfo.InvariantCulture); seedsGiven = true; break;
                    case "--seed-base": seedBase = ulong.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--verify": verify = true; break;
                    case "--require-sane": requireSane = true; break;
                    case "--life": lifeMode = Next(); break;
                    case "--historical-deaths": historicalDeaths = true; break;
                    case "--quiet": quiet = true; break;
                    case "--watch": watch = true; break;
                    case "--difficulty": difficulty = Next(); break;
                    case "--no-ai-wars": noAiWars = true; break;
                    case "--check-invariants": checkInvariants = true; break;
                    case "--player": player = Next(); break;
                    case "--autoplay": autoplay = true; break;
                    case "--rp-bot": autoplay = true; rpMode = RpBot.Parse(Next()); break;
                    case "--war-script": warScript = Next(); break;
                    default: return Fail("unknown argument " + a);
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException)
            {
                return Fail(ex.Message);
            }
        }

        if (battleLab)
        {
            return battles < 1 || battles > 1000000 ? Fail("--battles must be 1..1000000") : formations ? BattleLab.ExecuteFormations(balanceDir, outDir, battles, seedBase, scene)
                : scene != null ? Fail("--scene goes with battle-lab --formations") : BattleLab.Execute(balanceDir, outDir, battles, seedBase);
        }

        if (formations || scene != null)
        {
            return Fail("--formations and --scene go with battle-lab");
        }

        if (forces)
        {
            if (seeds < 1 || seeds > 64)
            {
                return Fail("forces takes --seeds 1..64 (the 64 seeds go in parts of 16)");
            }

            return ForcesReport.Execute(content, balanceDir, outDir, playerWar ?? "table", seedsGiven ? seeds : 16, seedBase, quiet);
        }

        PlayerWar war = PlayerWar.Off;
        if (playerWar != null && !AutoPlayer.TryParseWar(playerWar, out war))
        {
            return Fail("--player-war must be none, all, lazy, late30 or near");
        }

        if (pace)
        {
            if (seeds < 1 || seeds > 1000 || (yearsGiven && (years < 1 || years > 40)))
            {
                return Fail("--pace takes --seeds 1..1000 and --years 1..40");
            }

            return PaceReport.Execute(content, balanceDir, outDir, yearsGiven ? years : 3, seeds, seedBase, quiet);
        }

        if (watch)
        {
            player ??= "ch.aethelred_i";
            difficulty ??= "soft";
            historicalDeaths = true;
        }

        if (scenario == null)
        {
            return Fail("--scenario is required");
        }

        if (years < 1 || years > 587 || seeds < 1 || seeds > 10000)
        {
            return Fail("--years must be 1..587 and --seeds 1..10000");
        }

        if (warScript != null && warScript != WarScripts.MerciaDeira)
        {
            return Fail("--war-script must be " + WarScripts.MerciaDeira);
        }

        if (lifeMode != "chronicle" && lifeMode != "free" && lifeMode != "off" && lifeMode != "none")
        {
            return Fail("--life must be chronicle, free, off or none");
        }

        string pack = scenario switch
        {
            "867-bi" or "867" => "bi-867",
            "1066-bi" or "1066" => "bi-1066",
            _ => scenario,
        };

        LoadResult load = ContentLoader.Load(content, pack, new LoadOptions());
        BalanceTables balance;
        StartRules start;
        DemographyTables? demography = null;
        try
        {
            balance = BalanceLoader.LoadDirectory(balanceDir);
            string era = load.Pack?.Manifest.Era ?? string.Empty;
            start = BalanceLoader.LoadStartRules(balanceDir, era);
            if (lifeMode != "none")
            {
                demography = DemographyLoader.LoadDirectory(balanceDir);
            }
        }
        catch (Exception ex) when (ex is BalanceLoadException || ex is DemographyLoadException || ex is SuccessionLoadException || ex is IOException)
        {
            Console.Error.WriteLine("mk-sim: balance: " + ex.Message);
            return 1;
        }

        BalanceCorridors? corridors = null;
        if (File.Exists(Path.Combine(balanceDir, BalanceCorridors.FileName)))
        {
            try
            {
                corridors = BalanceCorridors.LoadDirectory(balanceDir);
            }
            catch (BalanceLoadException ex)
            {
                Console.Error.WriteLine("mk-sim: balance: " + ex.Message);
                return 1;
            }
        }

        LifeOptions? lifeOptions = demography == null ? null : new LifeOptions
        {
            Mode = lifeMode == "free" ? HistoryMode.Free : lifeMode == "off" ? HistoryMode.Off : HistoryMode.Chronicle,
            HistoricalDeaths = historicalDeaths,
            PlayerHistoricalDeath = watch,
        };
        if (balance.War != null)
        {
            if (difficulty != null)
            {
                switch (difficulty)
                {
                    case "soft": balance.War.Difficulty = AiDifficulty.Soft; break;
                    case "normal": balance.War.Difficulty = AiDifficulty.Normal; break;
                    case "cruel": balance.War.Difficulty = AiDifficulty.Cruel; break;
                    default: return Fail("--difficulty must be soft, normal or cruel");
                }
            }

            if (noAiWars)
            {
                balance.War.Ext.AiWarEnabled = false;
            }
        }

        if (warScript != null && balance.War == null)
        {
            return Fail("--war-script needs war.yaml in the balance directory");
        }

        var cfg = new RunConfig(balance, start, corridors, demography, lifeOptions, years, warScript, checkInvariants, player, autoplay, rpMode, war);

        Directory.CreateDirectory(outDir);
        var summary = new StringBuilder();
        var hashes = new StringBuilder("seed,year,date,hash\n");
        var demo = new StringBuilder("seed,year,date,living,births,deaths,historical_births,arrivals,marriages,pregnancies,dynasties_alive,unnamed_born,title_transfers,successions,landed_rulers,vacant_titles,remarriages,time_persons,married_adults,unmarried_adults\n");
        var decades = new StringBuilder("seed,decade,births,deaths,historical_births,arrivals,marriages,title_transfers,successions,remarriages,time_persons,by_partition,by_primogeniture,by_seniority,via_dynasty,via_liege,via_dejure_above,via_election,via_female_line,vacated\n");
        var warExt = new StringBuilder();
        var watchCsv = new StringBuilder(WatchReport.Header);
        var demoSummary = new StringBuilder();
        var warSummary = new StringBuilder();
        bool insane = false;
        var invSummary = new StringBuilder();
        var rpSummary = new StringBuilder();
        bool rpOut = false;
        bool invFailed = false;
        summary.Append("mk-sim v0: scenario ").Append(pack).Append(", years ").Append(Inv(years)).Append(", seeds ").Append(Inv(seeds))
            .Append(" (base ").Append(Inv(seedBase)).Append("), life ").Append(lifeMode).Append(historicalDeaths ? " + historical deaths" : string.Empty).Append("\n\n");
        summary.Append("seed  day0_hash           final_hash          final_date\n");

        RunResult? first = null;
        bool mismatch = false;
        var allSeeds = new List<RunResult>();
        for (int s = 0; s < seeds; s++)
        {
            ulong seed = seedBase + (ulong)s;
            RunResult r;
            try
            {
                r = RunSeed(load, cfg, seed);
            }
            catch (WorldLoadException ex)
            {
                Console.Error.WriteLine("mk-sim: content refused: " + ex.Message);
                return 1;
            }

            if (verify)
            {
                RunResult again = RunSeed(load, cfg, seed);
                if (again.FinalHash != r.FinalHash || again.Csv != r.Csv || again.Demography != r.Demography || again.EconomyCsv != r.EconomyCsv || again.WarCsv != r.WarCsv || again.WarExtCsv != r.WarExtCsv || again.BattlesCsv != r.BattlesCsv)
                {
                    Console.Error.WriteLine("mk-sim: determinism check failed for seed " + Inv(seed));
                    mismatch = true;
                }
            }

            File.WriteAllText(Path.Combine(outDir, "seed_" + Inv(seed) + ".csv"), r.Csv, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "economy_" + Inv(seed) + ".csv"), r.EconomyCsv, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "wars_" + Inv(seed) + ".csv"), r.WarExtCsv, new UTF8Encoding(false));
            warExt.Append(r.WarExtSummary);
            if (cfg.WarScript != null)
            {
                File.WriteAllText(Path.Combine(outDir, "war_" + Inv(seed) + ".csv"), r.WarCsv, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(outDir, "battles_" + Inv(seed) + ".csv"), r.BattlesCsv, new UTF8Encoding(false));
                warSummary.Append(r.WarSummary);
            }

            hashes.Append(Inv(seed)).Append(",day0,").Append(r.StartDate).Append(",0x").Append(Hex(r.Day0Hash)).Append('\n');
            foreach (var kv in r.YearHashes)
            {
                hashes.Append(Inv(seed)).Append(',').Append(Inv(kv.Key)).Append(',').Append(GameDate.FromYmd(kv.Key, 1, 1)).Append(",0x").Append(Hex(kv.Value)).Append('\n');
            }

            summary.Append(Inv(seed).PadRight(6)).Append("0x").Append(Hex(r.Day0Hash)).Append("  0x").Append(Hex(r.FinalHash)).Append("  ").Append(r.EndDate).Append('\n');
            watchCsv.Append(r.WatchCsv);
            demo.Append(r.Demography);
            decades.Append(r.Decades);
            demoSummary.Append(r.DemographySummary);
            invSummary.Append(r.InvariantReport);
            rpSummary.Append(r.RpSummary);
            rpOut |= !r.RpWithin;
            invFailed |= r.InvariantsFailed;
            insane |= !r.Sane;
            first ??= r;
            allSeeds.Add(r);
        }

        if (demography != null)
        {
            summary.Append("\nDemography (living: day 0 → min / max → final; dynasties alive: day 0 → final):\n").Append(demoSummary);
        }

        if (checkInvariants || player != null)
        {
            summary.Append("\nInvariants and the player's line (--check-invariants / --player):\n").Append(invSummary);
        }

        summary.Append("\nRole-play (18 §16; mode ").Append(rpMode.ToString()).Append(rpOut ? "; some corridor OUT" : "; all corridors ok").Append("):\n").Append(rpSummary);
        summary.Append(CrossSeedEconomy(allSeeds, seedBase));
        if (balance.War != null)
        {
            summary.Append("\nWar extension (AI wars ").Append(balance.War.Ext.AiWarEnabled ? "on" : "off").Append(", difficulty ").Append(balance.War.Difficulty).Append("):\n").Append(warExt);
        }

        if (warScript != null)
        {
            summary.Append("\nWar script ").Append(warScript).Append(" ([ИГРА] test scenario):\n").Append(warSummary);
        }

        summary.Append('\n').Append(first!.Table).Append(first.Check);
        if (watch)
        {
            File.WriteAllText(Path.Combine(outDir, "watch.csv"), watchCsv.ToString(), new UTF8Encoding(false));
        }

        File.WriteAllText(Path.Combine(outDir, "hashes.csv"), hashes.ToString(), new UTF8Encoding(false));
        if (demography != null)
        {
            File.WriteAllText(Path.Combine(outDir, "demography.csv"), demo.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "demography_decades.csv"), decades.ToString(), new UTF8Encoding(false));
        }

        File.WriteAllText(Path.Combine(outDir, "summary.txt"), summary.ToString(), new UTF8Encoding(false));
        Console.Write(quiet ? summary.ToString().Substring(0, summary.ToString().IndexOf(first.Table, StringComparison.Ordinal)) : summary.ToString());
        Console.WriteLine("written: " + Path.Combine(outDir, "summary.txt") + ", hashes.csv, seed_*.csv, economy_*.csv" + (demography != null ? ", demography.csv, demography_decades.csv" : string.Empty) + (warScript != null ? ", war_*.csv, battles_*.csv" : string.Empty));
        if (mismatch)
        {
            return 3;
        }

        if (invFailed)
        {
            Console.Error.WriteLine("mk-sim: invariant violation or crash (see summary.txt)");
            return 5;
        }

        if (requireSane && insane)
        {
            Console.Error.WriteLine("mk-sim: demography out of the sanity corridor (see summary.txt)");
            return 4;
        }

        return 0;
    }

    /// <summary>
    /// Cross-seed balance section (11 §10.3–§10.4, BAL-052): medians over the realm-years of the day-0 independent
    /// realms of all seeds by bench rank, and the world accumulation index by seed at the decade checkpoints.
    /// </summary>
    private static string CrossSeedEconomy(List<RunResult> runs, ulong seedBase)
    {
        var sb = new StringBuilder();
        if (runs.Count == 0 || runs[0].Years.Count == 0)
        {
            return string.Empty;
        }

        string[] ranks = { "-", "Г", "Гц", "К", "И" };
        sb.Append("\nEconomy across ").Append(Inv(runs.Count)).Append(" seeds (day-0 independent realms, all realm-years by bench rank): ")
            .Append("n, median treasury МД12 (p25 / p75), median build% / savings% / court% / army% of gross, mean deeds% (feasts)\n");
        for (int rank = 1; rank <= 4; rank++)
        {
            var tr = new List<Fx>();
            var build = new List<Fx>();
            var save = new List<Fx>();
            var court = new List<Fx>();
            var army = new List<Fx>();
            var deeds = new List<Fx>();
            foreach (RunResult r in runs)
            {
                foreach (var kv in r.RealmYears)
                {
                    if ((int)kv.Key == rank)
                    {
                        tr.Add(kv.Value.TreasuryMd12);
                        build.Add(kv.Value.ConstructionShare);
                        save.Add(kv.Value.SavingsShare);
                        court.Add(kv.Value.CourtShare);
                        army.Add(kv.Value.ArmyShare);
                        deeds.Add(kv.Value.DeedsShare);
                    }
                }
            }

            if (tr.Count == 0)
            {
                continue;
            }

            tr.Sort();
            build.Sort();
            save.Sort();
            court.Sort();
            army.Sort();
            deeds.Sort();
            Fx deedsMean = Fx.Zero;
            foreach (Fx d in deeds)
            {
                deedsMean += d;
            }

            deedsMean /= deeds.Count;
            sb.Append("  ").Append(ranks[rank].PadRight(3)).Append(" n=").Append(Inv(tr.Count).PadRight(6))
                .Append(" treasury ").Append(tr[tr.Count / 2].ToString(1)).Append(" (").Append(tr[tr.Count / 4].ToString(1)).Append(" / ").Append(tr[tr.Count * 3 / 4].ToString(1)).Append(')')
                .Append("  build ").Append((build[build.Count / 2] * 100).ToString(1))
                .Append("  savings ").Append((save[save.Count / 2] * 100).ToString(1))
                .Append("  court ").Append((court[court.Count / 2] * 100).ToString(1))
                .Append("  army ").Append((army[army.Count / 2] * 100).ToString(1))
                .Append("  deeds (mean) ").Append((deedsMean * 100).ToString(1)).Append('\n');
        }

        sb.Append("World accumulation index Σ gold / Σ МД12 by seed (BAL-052: 6–18):\n");
        sb.Append("seed  ");
        List<int> years = runs[0].Years;
        var cols = new List<int>();
        for (int k = 0; k < years.Count; k++)
        {
            if (k == 0 || k == years.Count - 1 || (years[k] - years[0]) % 10 == 9)
            {
                cols.Add(k);
                sb.Append(Inv(years[k]).PadLeft(7));
            }
        }

        sb.Append('\n');
        for (int i = 0; i < runs.Count; i++)
        {
            sb.Append(Inv(seedBase + (ulong)i).PadRight(6));
            foreach (int k in cols)
            {
                sb.Append((k < runs[i].Accumulation.Count ? runs[i].Accumulation[k].ToString(1) : "-").PadLeft(7));
            }

            sb.Append('\n');
        }

        sb.Append("median");
        foreach (int k in cols)
        {
            var v = new List<Fx>();
            foreach (RunResult r in runs)
            {
                if (k < r.Accumulation.Count)
                {
                    v.Add(r.Accumulation[k]);
                }
            }

            v.Sort();
            sb.Append(v[v.Count / 2].ToString(1).PadLeft(7));
        }

        sb.Append('\n');
        return sb.ToString();
    }

    private sealed record RunConfig(BalanceTables Balance, StartRules Start, BalanceCorridors? Corridors, DemographyTables? Demography, LifeOptions? LifeOptions, int Years, string? WarScript, bool CheckInvariants, string? Player, bool Autoplay, RpBotMode RpMode, PlayerWar War);

    private sealed class RunResult
    {
        public string Demography = string.Empty;
        public string Decades = string.Empty;
        public string DemographySummary = string.Empty;
        public bool Sane = true;
        public ulong Day0Hash;
        public ulong FinalHash;
        public GameDate StartDate;
        public GameDate EndDate;
        public List<KeyValuePair<int, ulong>> YearHashes = new();
        public string Csv = string.Empty;
        public string Table = string.Empty;
        public string EconomyCsv = string.Empty;
        public string Check = string.Empty;
        public List<KeyValuePair<TitleTier, BalanceVerdict>> RealmYears = new();
        public List<int> Years = new();
        public List<Fx> Accumulation = new();
        public string WarCsv = string.Empty;
        public string BattlesCsv = string.Empty;
        public string WarSummary = string.Empty;
        public string WarExtCsv = string.Empty;
        public string WatchCsv = string.Empty;
        public string WarExtSummary = string.Empty;
        public int MaxSharePct;
        public string InvariantReport = string.Empty;
        public bool InvariantsFailed;
        public string RpSummary = string.Empty;
        public bool RpWithin = true;
    }

    private struct Acc
    {
        public Fx Gross;
        public Fx Domain;
        public Fx Vassal;
        public Fx Liege;
        public Fx Expenses;
        public Fx Net;
    }

    private static RunResult RunSeed(LoadResult load, RunConfig cfg, ulong seed)
    {
        LoadedWorld lw = WorldLoader.Build(load, cfg.Balance, cfg.Start, new WorldLoadOptions { Seed = seed });
        World w = lw.World;
        var r = new RunResult { Day0Hash = w.ComputeHash(), StartDate = w.Date };
        LifeSettings? life = cfg.Demography == null ? null : new LifeSettings(cfg.Demography, cfg.LifeOptions, lw.Life);
        var sim = new Simulation(w, cfg.Balance, life);
        if (cfg.Player != null)
        {
            CharacterId pc = lw.Character(cfg.Player);
            if (pc.IsNone || !w.Characters.Get(pc).IsAlive)
            {
                throw new WorldLoadException("--player: no living character '" + cfg.Player + "' on day 0");
            }

            PlayerControl.SetPlayer(w, pc);
        }

        var inv = new InvariantWatch(lw, cfg.CheckInvariants);
        var bot = cfg.Autoplay ? new AutoPlayer(sim, cfg.RpMode, cfg.War) : null;
        MK.Sim.Views.Chronicle? chronicle = cfg.Player != null ? MK.Sim.Views.Chronicle.Attach(sim, new MK.Sim.Views.ViewNamer(w, id => lw.Name(id), id => lw.Name(id))) : null;
        if (cfg.WarScript != null)
        {
            WarScripts.Submit(lw, sim, cfg.WarScript);
        }
        GameDate end = GameDate.FromYmd(w.Date.Year + cfg.Years, 1, 1);
        var acc = new Acc[w.Characters.SlotCount];
        var eco = new EconomyReport(lw, cfg.Corridors, seed);
        var csv = new StringBuilder("seed,date,ruler,ruler_name,primary_title,title_name,tier,liege,independent,domain_counties,realm_counties,gold,income_12m,domain_income_12m,vassal_income_12m,paid_to_liege_12m,expenses_12m,net_12m,prestige,piety\n");

        // Treasury table: the primary titles of the day-0 independent realms, gold of their holder at each 1 January.
        var realms = new List<TitleId>();
        foreach (CharacterId id in w.Rulers)
        {
            if (w.Characters.Get(id).Liege.IsNone && !w.Characters.Get(id).PrimaryTitle.IsNone)
            {
                realms.Add(w.Characters.Get(id).PrimaryTitle);
            }
        }

        var demo = new Demography(seed, w);
        var warReport = new WarReport(seed, w);
        var watcher = new WatchReport(lw, seed);
        var gold = new List<string[]>();
        var dates = new List<string>();
        Snapshot(lw, seed, acc, csv, realms, gold, dates);
        while (w.Date < end && !inv.Crashed)
        {
            bot?.BeforeTick();
            if (!inv.Tick(sim))
            {
                break;
            }

            bot?.AfterTick();
            if (w.Date.Day == 1 && w.Date.Month == 1)
            {
                inv.Year(w);
            }

            if (w.Date.Day == 1)
            {
                watcher.Month(w);
                if (acc.Length < w.Characters.SlotCount)
                {
                    Array.Resize(ref acc, Math.Max(w.Characters.SlotCount, acc.Length * 2));
                }

                foreach (CharacterId id in w.Rulers)
                {
                    if (sim.Economy.TryGetLedger(id, out RealmLedger l))
                    {
                        eco.Add(id, l, sim.BudgetAi.HireSpend(id), sim.BudgetAi.DeedSpend(id));
                        ref Acc a = ref acc[id.Index];
                        a.Gross += l.Gross;
                        a.Domain += l.DomainIncome;
                        a.Vassal += l.VassalIncome;
                        a.Liege += l.PaidToLiege;
                        a.Expenses += l.Expenses;
                        a.Net += l.NetWithWar; // gold change of the month: the pulse plus the war flows booked once by Treasury
                    }
                }

                if (w.Date.Month == 1)
                {
                    Snapshot(lw, seed, acc, csv, realms, gold, dates);
                    Array.Clear(acc);
                    eco.CloseYear(realms);
                    demo.Year(w, sim.Life);
                    warReport.Year(w);
                }
            }
        }

        r.InvariantReport = inv.Report(w, bot);
        if (chronicle != null)
        {
            var ch = new StringBuilder();
            ch.Append("  chronicle: ").Append(chronicle.Entries.Count.ToString(CultureInfo.InvariantCulture)).Append(" entries, ")
                .Append(chronicle.Years.Count.ToString(CultureInfo.InvariantCulture)).Append(" year cards\n");
            for (int i = Math.Max(0, chronicle.Years.Count - 3); i < chronicle.Years.Count; i++)
            {
                ch.Append("    ").Append(MK.Sim.Views.Chronicle.Format(chronicle.Years[i])).Append('\n');
            }

            r.InvariantReport += ch.ToString();
        }
        r.InvariantsFailed = inv.Failed;
        r.RpSummary = RpReport.Seed(seed, w, cfg.Years);
        r.RpWithin = RpReport.Within(w, cfg.Years);
        r.FinalHash = w.ComputeHash();
        r.EndDate = w.Date;
        r.YearHashes = sim.YearHashes.ToList();
        r.Csv = csv.ToString();
        r.Table = Table(lw, seed, realms, gold, dates);
        r.EconomyCsv = eco.Csv;
        r.Check = eco.Summary(realms);
        eco.CollectRealmYears(realms, r.RealmYears);
        r.Years = eco.Years.ToList();
        r.Accumulation = eco.Accumulation.ToList();
        r.Demography = demo.Csv.ToString();
        r.Decades = demo.DecadesCsv();
        r.WarExtCsv = warReport.Csv;
        r.WatchCsv = watcher.Line(w);
        r.WarExtSummary = warReport.Summary() + WarReport.GoldSummary(w);
        r.MaxSharePct = warReport.MaxSharePct;
        r.Sane = demo.Sane(out string verdict);
        r.DemographySummary = verdict;
        if (cfg.WarScript != null)
        {
            r.WarCsv = WarScripts.EventsCsv(lw, seed);
            r.BattlesCsv = WarScripts.BattlesCsv(lw, seed);
            r.WarSummary = WarScripts.Summary(lw, sim, seed);
        }

        return r;
    }

    /// <summary>Per-year demography counters from the life log (13 §? / 08 Sp3 "50 лет headless").</summary>
    private sealed class Demography
    {
        private readonly ulong _seed;
        private readonly int _day0Living;
        private readonly int _day0Dynasties;
        private readonly SortedDictionary<int, int[]> _decades = new();
        private int _logPos;
        private int _minLiving = int.MaxValue;
        private int _maxLiving;
        private int _lastLiving;
        private int _lastDynasties;
        private int _successions;
        private int _vacated;
        private int _elected;
        private int _femaleLine;
        private int _timePersons;
        private int _remarriages;

        public Demography(ulong seed, World w)
        {
            _seed = seed;
            _day0Living = Living(w);
            _day0Dynasties = DynastiesAlive(w);
            _lastLiving = _day0Living;
            _lastDynasties = _day0Dynasties;
            _minLiving = _maxLiving = _day0Living;
            Csv.Append(Inv(seed)).Append(',').Append(w.Date.Year.ToString(CultureInfo.InvariantCulture)).Append(',').Append(w.Date).Append(',')
                .Append(Inv(_day0Living)).Append(",0,0,0,0,0,").Append(Inv(w.Pregnancies.Count)).Append(',').Append(Inv(_day0Dynasties)).Append(",0,0,0,").Append(Inv(Landed(w))).Append(',').Append(Inv(Vacant(w)))
                .Append(",0,0,").Append(Inv(Adults(w, true))).Append(',').Append(Inv(Adults(w, false))).Append('\n');
        }

        public StringBuilder Csv { get; } = new();

        public void Year(World w, LifeSystem? life)
        {
            // Events of the year that just ended: [1 Jan previous year, 1 Jan this year).
            int births = 0, deaths = 0, hist = 0, arrivals = 0, marriages = 0, transfers = 0, successions = 0, unnamed = 0, remarriages = 0, timePersons = 0;
            var byLaw = new int[3];
            var byRoute = new int[7];
            if (life != null)
            {
                IReadOnlyList<LifeEvent> ev = life.Log.Events;
                for (; _logPos < ev.Count; _logPos++)
                {
                    LifeEvent e = ev[_logPos];
                    if (e.Date >= w.Date)
                    {
                        break; // 1 January belongs to the new year (the yearly marriages, the deaths of its bucket)
                    }

                    switch (e.Kind)
                    {
                        case LifeEventKind.Birth:
                            births++;
                            unnamed += w.Characters.Get(e.Subject).Name == 0 ? 1 : 0;
                            break;
                        case LifeEventKind.HistoricalBirth: births++; hist++; break;
                        case LifeEventKind.Arrival: arrivals++; break;
                        case LifeEventKind.Death:
                        case LifeEventKind.HistoricalDeath: deaths++; break;
                        case LifeEventKind.Marriage:
                            marriages++;
                            remarriages += e.Detail;
                            break;
                        case LifeEventKind.HistoricalMarriage: marriages++; break;
                        case LifeEventKind.TimePerson: timePersons++; break;
                        case LifeEventKind.TitleTransfer: transfers++; break;
                        case LifeEventKind.Succession:
                            successions++;
                            byLaw[Math.Min(2, e.Detail & 0xF)]++;
                            byRoute[Math.Min(6, e.Detail >> 4)]++;
                            break;
                    }
                }
            }

            int living = Living(w);
            int dyn = DynastiesAlive(w);
            _lastLiving = living;
            _lastDynasties = dyn;
            _minLiving = Math.Min(_minLiving, living);
            _maxLiving = Math.Max(_maxLiving, living);
            int year = w.Date.Year - 1;
            Csv.Append(Inv(_seed)).Append(',').Append(Inv(w.Date.Year)).Append(',').Append(w.Date).Append(',').Append(Inv(living)).Append(',')
                .Append(Inv(births)).Append(',').Append(Inv(deaths)).Append(',').Append(Inv(hist)).Append(',').Append(Inv(arrivals)).Append(',')
                .Append(Inv(marriages)).Append(',').Append(Inv(w.Pregnancies.Count)).Append(',').Append(Inv(dyn)).Append(',').Append(Inv(unnamed)).Append(',')
                .Append(Inv(transfers)).Append(',').Append(Inv(successions)).Append(',').Append(Inv(Landed(w))).Append(',').Append(Inv(Vacant(w))).Append(',')
                .Append(Inv(remarriages)).Append(',').Append(Inv(timePersons)).Append(',').Append(Inv(Adults(w, true))).Append(',').Append(Inv(Adults(w, false))).Append('\n');
            int decade = year / 10 * 10;
            if (!_decades.TryGetValue(decade, out int[]? d))
            {
                d = new int[19];
                _decades.Add(decade, d);
            }

            d[7] += remarriages;
            d[8] += timePersons;
            for (int i = 0; i < 3; i++)
            {
                d[9 + i] += byLaw[i];
            }

            for (int i = 1; i < 7; i++)
            {
                d[11 + i] += byRoute[i];
            }

            _successions += successions;
            _vacated += byRoute[6];
            _femaleLine += byRoute[5];
            _elected += byRoute[4];
            _timePersons += timePersons;
            _remarriages += remarriages;

            d[0] += births;
            d[1] += deaths;
            d[2] += hist;
            d[3] += arrivals;
            d[4] += marriages;
            d[5] += transfers;
            d[6] += successions;
        }

        public string DecadesCsv()
        {
            var sb = new StringBuilder();
            foreach (var kv in _decades)
            {
                sb.Append(Inv(_seed)).Append(',').Append(Inv(kv.Key)).Append("s");
                foreach (int v in kv.Value)
                {
                    sb.Append(',').Append(Inv(v));
                }

                sb.Append('\n');
            }

            return sb.ToString();
        }

        // Sanity corridor of the 50-year run (08 Sp3): nobody left or more than the 07 §16.2 limit, the population
        // more than halved or grown over 5× (the interim rule marries everyone: about 2,5 %/year growth with the
        // 05 §5.6 rates), fewer than a third of the day-0 dynasties alive. Corridor values are [оценка] of this tool.
        public bool Sane(out string verdict)
        {
            bool ok = _minLiving > 0 && _maxLiving <= WorldInvariants.MaxLivingCharacters
                && _lastLiving * 2 >= _day0Living && _lastLiving <= _day0Living * 5
                && _lastDynasties * 3 >= _day0Dynasties;
            verdict = Inv(_seed).PadRight(6) + Inv(_day0Living) + " → " + Inv(_minLiving) + " / " + Inv(_maxLiving) + " → " + Inv(_lastLiving)
                + "; dynasties " + Inv(_day0Dynasties) + " → " + Inv(_lastDynasties) + (ok ? "  ok" : "  OUT OF CORRIDOR")
                + "; successions " + Inv(_successions) + " (elected " + Inv(_elected) + ", female line " + Inv(_femaleLine) + ", vacated " + Inv(_vacated) + "); time persons " + Inv(_timePersons)
                + "; remarriages " + Inv(_remarriages) + "\n";
            return ok;
        }

        private static int Living(World w)
        {
            int n = 0;
            foreach (CharacterId id in w.Characters)
            {
                n += w.Characters.Get(id).IsAlive ? 1 : 0;
            }

            return n;
        }

        private static int Adults(World w, bool married)
        {
            int n = 0;
            foreach (CharacterId id in w.Characters)
            {
                ref CharacterRow c = ref w.Characters.Get(id);
                if (c.IsAlive && LifeRules.Age(c, w.Date) >= 16 && (c.Flags & CharacterFlags.Clergy) == 0 && LifeRules.IsLiving(w, c.PrimarySpouse) == married)
                {
                    n++;
                }
            }

            return n;
        }

        private static int Landed(World w)
        {
            int n = 0;
            foreach (CharacterId id in w.Characters)
            {
                n += w.Characters.Get(id).IsAlive && w.Indexes.TitlesOf(w, id).Length > 0 ? 1 : 0;
            }

            return n;
        }

        private static int Vacant(World w)
        {
            int n = 0;
            foreach (TitleId id in w.Titles)
            {
                n += w.Titles.Get(id).Holder.IsNone ? 1 : 0;
            }

            return n;
        }

        private static int DynastiesAlive(World w)
        {
            int n = 0;
            foreach (DynastyId id in w.Dynasties)
            {
                n += w.Dynasties.Get(id).MemberCountAlive > 0 ? 1 : 0;
            }

            return n;
        }
    }

    private static void Snapshot(LoadedWorld lw, ulong seed, Acc[] acc, StringBuilder csv, List<TitleId> realms, List<string[]> gold, List<string> dates)
    {
        World w = lw.World;
        var domain = new int[w.Characters.SlotCount];
        var realm = new int[w.Characters.SlotCount];
        foreach (CountyId c in w.Counties)
        {
            CharacterId h = w.Titles.Get(w.Counties.Get(c).Title).Holder;
            if (h.IsNone)
            {
                continue;
            }

            domain[h.Index]++;
            for (int steps = 0; !h.IsNone && steps <= w.Characters.Count; steps++)
            {
                realm[h.Index]++;
                h = w.Characters.Get(h).Liege;
            }
        }

        foreach (CharacterId id in w.Rulers)
        {
            ref RulerRow ru = ref w.Rulers.Get(id);
            ref CharacterRow ch = ref w.Characters.Get(id);
            Acc a = id.Index < acc.Length ? acc[id.Index] : default;
            TitleId pt = ch.PrimaryTitle;
            csv.Append(Inv(seed)).Append(',').Append(w.Date).Append(',')
                .Append(Cell(lw.ContentId(id))).Append(',').Append(Cell(lw.Name(id))).Append(',')
                .Append(Cell(pt.IsNone ? string.Empty : lw.ContentId(pt))).Append(',').Append(Cell(pt.IsNone ? string.Empty : lw.Name(pt))).Append(',')
                .Append(TierNames[(int)w.TopTier(id)]).Append(',')
                .Append(Cell(ch.Liege.IsNone ? string.Empty : lw.ContentId(ch.Liege))).Append(',')
                .Append(ch.Liege.IsNone ? "1" : "0").Append(',')
                .Append(Inv(domain[id.Index])).Append(',').Append(Inv(realm[id.Index])).Append(',')
                .Append(Money(ru.Gold)).Append(',').Append(Money(a.Gross)).Append(',').Append(Money(a.Domain)).Append(',')
                .Append(Money(a.Vassal)).Append(',').Append(Money(a.Liege)).Append(',').Append(Money(a.Expenses)).Append(',')
                .Append(Money(a.Net)).Append(',').Append(Money(ru.Prestige)).Append(',').Append(Money(ru.Piety)).Append('\n');
        }

        var row = new string[realms.Count];
        for (int i = 0; i < realms.Count; i++)
        {
            CharacterId holder = w.Titles.Get(realms[i]).Holder;
            row[i] = w.Rulers.Contains(holder) ? w.Rulers.Get(holder).Gold.ToString(1) : "—";
        }

        gold.Add(row);
        dates.Add(w.Date.ToString());
    }

    private static string Table(LoadedWorld lw, ulong seed, List<TitleId> realms, List<string[]> gold, List<string> dates)
    {
        var sb = new StringBuilder();
        sb.Append("Treasury of the day-0 independent realms on 1 January (gold of the holder that year; name = holder at the end), seed ").Append(Inv(seed)).Append(" (gold):\n");
        sb.Append("realm".PadRight(44));
        foreach (string d in dates)
        {
            sb.Append(d.Substring(0, 4).TrimStart('0').PadLeft(8));
        }

        sb.Append('\n');
        for (int i = 0; i < realms.Count; i++)
        {
            CharacterId holder = lw.World.Titles.Get(realms[i]).Holder;
            string label = lw.Name(realms[i]) + " — " + (holder.IsNone ? "(вакантен)" : lw.Name(holder));
            sb.Append(label.Length > 43 ? label.Substring(0, 43) : label.PadRight(44));
            foreach (string[] row in gold)
            {
                sb.Append(row[i].PadLeft(8));
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    private static string Money(Fx v) => v.ToString(2);

    private static string Hex(ulong v) => v.ToString("X16", CultureInfo.InvariantCulture);

    private static string Inv(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Inv(ulong v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Cell(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";

    private static int Fail(string message)
    {
        Console.Error.WriteLine("mk-sim: " + message);
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
