using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MK.Content.Loading;
using MK.Sim.Balance;
using MK.Sim.Life;
using MK.Sim.Loading;

namespace MK.Tools.Export;

/// <summary>
/// mk-export: writes the JSON snapshot of a content pack after N simulated years for the web prototype
/// (docs/prototype). Exit codes: 0 — ok; 1 — content or balance refused; 2 — usage error.
/// </summary>
public static class Program
{
    private const string Usage = """
        usage: mk-export --pack <pack> --out <file.json> [options]

          --pack <pack>       content pack, e.g. bi-867
          --content <dir>     content root (default: content)
          --balance <dir>     balance tables incl. start_<era>.yaml (default: balance)
          --lonlat <file>     placeholder coordinates (default: tools/mk-export/data/place-lonlat.csv)
          --seed <n>          world seed (default: 42)
          --years <n>         simulated years, 1..50 (default: 10)
          --life <mode>       chronicle (default) | free | off | none (none: economy only, no births, deaths, succession)
          --no-historical-deaths  switch off the «исторические смерти» option of the chronicle mode (on by default here)
          --out <file>        output JSON (default: docs/prototype/data/<pack>.json)
          -h, --help          this help
        """;

    /// <summary>Entry point.</summary>
    public static int Main(string[] args)
    {
        string? pack = null;
        string content = "content";
        string balanceDir = "balance";
        string lonlat = Path.Combine("tools", "mk-export", "data", "place-lonlat.csv");
        string? outFile = null;
        var options = new ExportOptions();
        string life = "chronicle";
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
                    case "--pack": pack = Next(); break;
                    case "--content": content = Next(); break;
                    case "--balance": balanceDir = Next(); break;
                    case "--lonlat": lonlat = Next(); break;
                    case "--out": outFile = Next(); break;
                    case "--seed": options.Seed = ulong.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--life": life = Next(); break;
                    case "--no-historical-deaths": options.HistoricalDeaths = false; break;
                    case "--years": options.Years = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    default: return Fail("unknown argument " + a);
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException)
            {
                return Fail(ex.Message);
            }
        }

        if (pack == null)
        {
            return Fail("--pack is required");
        }

        if (options.Years < 1 || options.Years > 50)
        {
            return Fail("--years must be 1..50");
        }

        if (life != "chronicle" && life != "free" && life != "off" && life != "none")
        {
            return Fail("--life must be chronicle, free, off or none");
        }

        options.LifeMode = life;
        outFile ??= Path.Combine("docs", "prototype", "data", pack + ".json");
        LoadResult load = ContentLoader.Load(content, pack, new LoadOptions());
        if (load.HasErrors || load.Pack == null)
        {
            foreach (var d in load.Diagnostics.Items)
            {
                Console.Error.WriteLine(d);
            }

            Console.Error.WriteLine("mk-export: content pack refused");
            return 1;
        }

        string json;
        try
        {
            BalanceTables balance = BalanceLoader.LoadDirectory(balanceDir);
            StartRules start = BalanceLoader.LoadStartRules(balanceDir, load.Pack.Manifest.Era);
            options.Demography = life == "none" ? null : DemographyLoader.LoadDirectory(balanceDir);
            options.MapPoints = SnapshotExporter.LoadMapPoints(lonlat);
            json = SnapshotExporter.Export(load, balance, start, options);
        }
        catch (Exception ex) when (ex is BalanceLoadException || ex is DemographyLoadException || ex is IOException || ex is WorldLoadException || ex is InvalidOperationException || ex is FormatException)
        {
            Console.Error.WriteLine("mk-export: " + ex.Message);
            return 1;
        }

        string? dir = Path.GetDirectoryName(outFile);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(outFile, json, new UTF8Encoding(false));
        Console.WriteLine("mk-export: " + pack + ", seed " + options.Seed.ToString(CultureInfo.InvariantCulture) + ", "
            + options.Years.ToString(CultureInfo.InvariantCulture) + " years → " + outFile + " (" + (Encoding.UTF8.GetByteCount(json) / 1024).ToString(CultureInfo.InvariantCulture) + " KiB)");
        return 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("mk-export: " + message);
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
