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
using MK.Sim.Economy;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Tools.Sim;

/// <summary>
/// mk-sim v0 (ECO-10, 11 §13.2): headless run of a content scenario for N years and M seeds.
/// Writes per-seed CSV of yearly treasury and income by ruler, and a summary with world hashes per seed.
/// Output is a pure function of (content, balance, scenario, years, seeds): no timestamps, no host data.
/// Exit codes: 0 — ok; 1 — content refused or run failed; 2 — usage error; 3 — determinism check failed (--verify).
/// </summary>
public static class Program
{
    private const string Usage = """
        usage: mk-sim --scenario <pack> [options]

          --scenario <pack>   content pack, e.g. bi-867 (aliases: 867-bi, 867)
          --content <dir>     content root (default: content)
          --balance <dir>     balance tables incl. start_<era>.yaml (default: balance)
          --years <n>         years to simulate, 1..587 (default: 10)
          --seeds <n>         number of seeds (default: 1)
          --seed-base <n>     first seed; seeds are base, base+1, ... (default: 42)
          --out <dir>         output directory (default: out)
          --verify            run every seed twice and compare hashes (exit 3 on mismatch)
          --quiet             do not print the treasury table
          -h, --help          this help

        output: <out>/seed_<seed>.csv     yearly treasury & income by ruler
                <out>/economy_<seed>.csv  yearly income/expense breakdown by ruler + check vs 11 §10.2–§10.4 corridors
                <out>/hashes.csv          world hash per seed and year
                <out>/summary.txt         hashes per seed + treasury table and balance check of independent realms (first seed)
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
                    case "--years": years = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--seeds": seeds = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--seed-base": seedBase = ulong.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--verify": verify = true; break;
                    case "--quiet": quiet = true; break;
                    default: return Fail("unknown argument " + a);
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException)
            {
                return Fail(ex.Message);
            }
        }

        if (scenario == null)
        {
            return Fail("--scenario is required");
        }

        if (years < 1 || years > 587 || seeds < 1 || seeds > 10000)
        {
            return Fail("--years must be 1..587 and --seeds 1..10000");
        }

        string pack = scenario switch
        {
            "867-bi" or "867" => "bi-867",
            _ => scenario,
        };

        LoadResult load = ContentLoader.Load(content, pack, new LoadOptions());
        BalanceTables balance;
        StartRules start;
        try
        {
            balance = BalanceLoader.LoadDirectory(balanceDir);
            string era = load.Pack?.Manifest.Era ?? string.Empty;
            start = BalanceLoader.LoadStartRules(balanceDir, era);
        }
        catch (Exception ex) when (ex is BalanceLoadException || ex is IOException)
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

        Directory.CreateDirectory(outDir);
        var summary = new StringBuilder();
        var hashes = new StringBuilder("seed,year,date,hash\n");
        summary.Append("mk-sim v0: scenario ").Append(pack).Append(", years ").Append(Inv(years)).Append(", seeds ").Append(Inv(seeds))
            .Append(" (base ").Append(Inv(seedBase)).Append(")\n\n");
        summary.Append("seed  day0_hash           final_hash          final_date\n");

        RunResult? first = null;
        bool mismatch = false;
        for (int s = 0; s < seeds; s++)
        {
            ulong seed = seedBase + (ulong)s;
            RunResult r;
            try
            {
                r = RunSeed(load, balance, start, corridors, seed, years);
            }
            catch (WorldLoadException ex)
            {
                Console.Error.WriteLine("mk-sim: content refused: " + ex.Message);
                return 1;
            }

            if (verify)
            {
                RunResult again = RunSeed(load, balance, start, corridors, seed, years);
                if (again.FinalHash != r.FinalHash || again.Csv != r.Csv || again.EconomyCsv != r.EconomyCsv)
                {
                    Console.Error.WriteLine("mk-sim: determinism check failed for seed " + Inv(seed));
                    mismatch = true;
                }
            }

            File.WriteAllText(Path.Combine(outDir, "seed_" + Inv(seed) + ".csv"), r.Csv, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "economy_" + Inv(seed) + ".csv"), r.EconomyCsv, new UTF8Encoding(false));
            hashes.Append(Inv(seed)).Append(",day0,").Append(r.StartDate).Append(",0x").Append(Hex(r.Day0Hash)).Append('\n');
            foreach (var kv in r.YearHashes)
            {
                hashes.Append(Inv(seed)).Append(',').Append(Inv(kv.Key)).Append(',').Append(GameDate.FromYmd(kv.Key, 1, 1)).Append(",0x").Append(Hex(kv.Value)).Append('\n');
            }

            summary.Append(Inv(seed).PadRight(6)).Append("0x").Append(Hex(r.Day0Hash)).Append("  0x").Append(Hex(r.FinalHash)).Append("  ").Append(r.EndDate).Append('\n');
            first ??= r;
        }

        summary.Append('\n').Append(first!.Table).Append(first.Check);
        File.WriteAllText(Path.Combine(outDir, "hashes.csv"), hashes.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "summary.txt"), summary.ToString(), new UTF8Encoding(false));
        Console.Write(quiet ? summary.ToString().Substring(0, summary.ToString().IndexOf(first.Table, StringComparison.Ordinal)) : summary.ToString());
        Console.WriteLine("written: " + Path.Combine(outDir, "summary.txt") + ", hashes.csv, seed_*.csv, economy_*.csv");
        return mismatch ? 3 : 0;
    }

    private sealed class RunResult
    {
        public ulong Day0Hash;
        public ulong FinalHash;
        public GameDate StartDate;
        public GameDate EndDate;
        public List<KeyValuePair<int, ulong>> YearHashes = new();
        public string Csv = string.Empty;
        public string Table = string.Empty;
        public string EconomyCsv = string.Empty;
        public string Check = string.Empty;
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

    private static RunResult RunSeed(LoadResult load, BalanceTables balance, StartRules start, BalanceCorridors? corridors, ulong seed, int years)
    {
        LoadedWorld lw = WorldLoader.Build(load, balance, start, new WorldLoadOptions { Seed = seed });
        World w = lw.World;
        var r = new RunResult { Day0Hash = w.ComputeHash(), StartDate = w.Date };
        var sim = new Simulation(w, balance);
        GameDate end = GameDate.FromYmd(w.Date.Year + years, 1, 1);
        var acc = new Acc[w.Characters.SlotCount];
        var eco = new EconomyReport(lw, corridors, seed);
        var csv = new StringBuilder("seed,date,ruler,ruler_name,primary_title,title_name,tier,liege,independent,domain_counties,realm_counties,gold,income_12m,domain_income_12m,vassal_income_12m,paid_to_liege_12m,expenses_12m,net_12m,prestige,piety\n");

        // Treasury table: independent realms (no liege) in slot order, gold at each 1 January.
        var independents = new List<CharacterId>();
        foreach (CharacterId id in w.Rulers)
        {
            if (w.Characters.Get(id).Liege.IsNone && !w.Characters.Get(id).PrimaryTitle.IsNone)
            {
                independents.Add(id);
            }
        }

        var gold = new List<string[]>();
        var dates = new List<string>();
        Snapshot(lw, seed, acc, csv, independents, gold, dates);
        while (w.Date < end)
        {
            sim.Tick();
            if (w.Date.Day == 1)
            {
                foreach (CharacterId id in w.Rulers)
                {
                    if (sim.Economy.TryGetLedger(id, out RealmLedger l))
                    {
                        eco.Add(id, l, sim.BudgetAi.HireSpend(id));
                        ref Acc a = ref acc[id.Index];
                        a.Gross += l.Gross;
                        a.Domain += l.DomainIncome;
                        a.Vassal += l.VassalIncome;
                        a.Liege += l.PaidToLiege;
                        a.Expenses += l.Expenses;
                        a.Net += l.Net;
                    }
                }

                if (w.Date.Month == 1)
                {
                    Snapshot(lw, seed, acc, csv, independents, gold, dates);
                    Array.Clear(acc);
                    eco.CloseYear(independents);
                }
            }
        }

        r.FinalHash = w.ComputeHash();
        r.EndDate = w.Date;
        r.YearHashes = sim.YearHashes.ToList();
        r.Csv = csv.ToString();
        r.Table = Table(lw, seed, independents, gold, dates);
        r.EconomyCsv = eco.Csv;
        r.Check = eco.Summary(independents);
        return r;
    }

    private static void Snapshot(LoadedWorld lw, ulong seed, Acc[] acc, StringBuilder csv, List<CharacterId> independents, List<string[]> gold, List<string> dates)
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

        var row = new string[independents.Count];
        for (int i = 0; i < independents.Count; i++)
        {
            row[i] = w.Rulers.Get(independents[i]).Gold.ToString(1);
        }

        gold.Add(row);
        dates.Add(w.Date.ToString());
    }

    private static string Table(LoadedWorld lw, ulong seed, List<CharacterId> independents, List<string[]> gold, List<string> dates)
    {
        var sb = new StringBuilder();
        sb.Append("Treasury of independent realms on 1 January, seed ").Append(Inv(seed)).Append(" (gold):\n");
        sb.Append("realm".PadRight(44));
        foreach (string d in dates)
        {
            sb.Append(d.Substring(0, 4).TrimStart('0').PadLeft(8));
        }

        sb.Append('\n');
        for (int i = 0; i < independents.Count; i++)
        {
            CharacterId id = independents[i];
            string label = lw.Name(lw.World.Characters.Get(id).PrimaryTitle) + " — " + lw.Name(id);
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
