using System;
using System.Collections.Generic;
using System.IO;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation;

namespace MK.Tools.Validate;

/// <summary>
/// mk-validate: loads a content pack and runs HistoryValidator (12 §4.4).
/// Exit codes: 0 — no blocking errors; 1 — blocking errors; 2 — usage error.
/// </summary>
public static class Program
{
    private const string Usage = """
        usage: mk-validate <contentDir> --pack <packId> [options]

          <contentDir>        content root containing sources.yaml and pack directories
          --pack <packId>     pack directory name, e.g. bi-867 (repeatable)
          --strict            release mode: records in state ai_draft are blocking (LoadOptions.AllowAiDraft = false)
          --errors-only       print blocking errors only (summary still lists every rule)
          --rule <code>       run only this rule (repeatable), e.g. --rule VAL-C04
          --list-rules        print the rule catalogue and exit
          --update-id-snapshot
                              after validation, rewrite <pack>/.ids-snapshot with the pack's current IDs
                              (VAL-P01). Refused while VAL-P01 or VAL-M01 report errors: declare removed
                              or renamed IDs in id_migrations.yaml first
          -h, --help          this help

        exit code: 0 = no blocking errors, 1 = blocking errors, 2 = usage error
        """;

    /// <summary>Entry point.</summary>
    public static int Main(string[] args)
    {
        string? root = null;
        var packs = new List<string>();
        var rules = new List<string>();
        bool strict = false;
        bool errorsOnly = false;
        bool updateSnapshot = false;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "-h":
                case "--help":
                    Console.WriteLine(Usage);
                    return 0;
                case "--list-rules":
                    foreach (ValidationRule r in HistoryValidator.CreateRules())
                    {
                        Console.WriteLine(r);
                    }

                    return 0;
                case "--pack":
                    if (++i >= args.Length)
                    {
                        return Fail("--pack needs a value");
                    }

                    packs.Add(args[i]);
                    break;
                case "--rule":
                    if (++i >= args.Length)
                    {
                        return Fail("--rule needs a value");
                    }

                    rules.Add(args[i]);
                    break;
                case "--strict":
                    strict = true;
                    break;
                case "--errors-only":
                    errorsOnly = true;
                    break;
                case "--update-id-snapshot":
                    updateSnapshot = true;
                    break;
                default:
                    if (a.StartsWith("-", StringComparison.Ordinal))
                    {
                        return Fail("unknown option " + a);
                    }

                    if (root != null)
                    {
                        return Fail("only one content directory may be given");
                    }

                    root = a;
                    break;
            }
        }

        if (root == null || packs.Count == 0)
        {
            return Fail("content directory and --pack are required");
        }

        if (!Directory.Exists(root))
        {
            return Fail("content directory not found: " + root);
        }

        bool blocking = false;
        foreach (string pack in packs)
        {
            var options = new HistoryValidatorOptions { OnlyRules = rules };
            LoadResult load = ContentLoader.Load(root, pack, new LoadOptions { AllowAiDraft = !strict });
            ValidationReport report = HistoryValidator.Validate(load, options);
            Console.Write(report.ToText(includeWarnings: !errorsOnly));
            blocking |= report.HasBlocking;
            Console.WriteLine(report.HasBlocking ? "RESULT: FAIL (" + pack + ")" : "RESULT: OK (" + pack + ")");
            if (updateSnapshot)
            {
                blocking |= !UpdateSnapshot(Path.Combine(root, pack), load);
            }
        }

        return blocking ? 1 : 0;
    }

    /// <summary>
    /// Rewrites the VAL-P01 snapshot unless ID errors would be frozen into it; false when refused. The ID
    /// rules are run here on their own, so a <c>--rule</c> filter of the main report cannot skip them.
    /// </summary>
    private static bool UpdateSnapshot(string packDir, LoadResult load)
    {
        ContentPack? pack = load.Pack;
        if (pack == null)
        {
            Console.Error.WriteLine("mk-validate: no pack loaded, snapshot not written");
            return false;
        }

        ValidationReport report = HistoryValidator.Validate(load, new HistoryValidatorOptions { OnlyRules = new[] { "VAL-P01", "VAL-M01" } });
        int idErrors = 0;
        foreach (string code in new[] { "VAL-P01", "VAL-M01", LoadCodes.DuplicateId, LoadCodes.BadId })
        {
            foreach (var d in report.WithCode(code))
            {
                idErrors += d.Severity == DiagnosticSeverity.Error ? 1 : 0;
            }
        }

        if (idErrors > 0)
        {
            Console.Error.WriteLine("mk-validate: " + idErrors + " ID error(s) (VAL-P01/VAL-M01/LOAD-006/LOAD-007); snapshot not written. Declare removed or renamed IDs in id_migrations.yaml first.");
            return false;
        }

        string path = IdSnapshots.Write(packDir, pack);
        Console.WriteLine("ID snapshot written: " + path + " (" + pack.StableIds().Count + " IDs)");
        return true;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("mk-validate: " + message);
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
