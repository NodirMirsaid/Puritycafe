// mk-replay: повтор сохранения браузера на десктопе (AC-P-28) и проверка инвариантов каждый день (AC-P-27).
//   dotnet run -c Release --project tools/mk-web/replay -- <save.json>... [--root <repo>]
// Для каждого файла: 1) Session.Load — тот же хеш, что записан в сохранении; 2) независимый повтор журнала
// (приказ на свой день, затем один день) с WorldInvariants после каждого дня; хеш снова сравнивается.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MK.Play;
using MK.Sim;

internal static class Program
{
    private static int Main(string[] args)
    {
        string root = Directory.GetCurrentDirectory();
        var files = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Length) { root = args[++i]; }
            else { files.Add(args[i]); }
        }

        string content = Path.Combine(root, "content"), balance = Path.Combine(root, "balance");
        int bad = 0;
        foreach (string f in files)
        {
            string json = File.ReadAllText(f);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement v = doc.RootElement;
            string savedHash = v.GetProperty("hash").GetString() ?? string.Empty;
            int target = v.GetProperty("day").GetInt32();
            var t0 = DateTime.UtcNow;
            Session loaded = Session.Load(content, balance, json, out bool ok);
            string loadHash = "0x" + loaded.World.ComputeHash().ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
            double loadSec = (DateTime.UtcNow - t0).TotalSeconds;

            var opts = new GameOptions
            {
                Pack = v.GetProperty("pack").GetString() ?? "bi-867",
                Seed = ulong.Parse(v.GetProperty("seed").GetString() ?? "867", System.Globalization.CultureInfo.InvariantCulture),
                Mode = v.GetProperty("mode").GetString() ?? "chronicle",
                Difficulty = v.GetProperty("difficulty").GetString() ?? "chronicler",
                Player = v.GetProperty("player0").GetString() ?? "ch.aethelred_i",
            };
            Session s = Session.Create(content, balance, opts);
            s.Sim.CheckInvariantsEveryTick = true;
            JsonElement journal = v.GetProperty("journal");
            int next = 0, n = journal.GetArrayLength(), checkedDays = 0;
            string? violation = null;
            try
            {
                while (true)
                {
                    while (next < n && journal[next].GetProperty("day").GetInt32() == s.World.Date.Days)
                    {
                        s.Submit(journal[next].GetProperty("cmd").GetRawText());
                        next++;
                    }

                    if (s.World.Date.Days >= target) { break; }
                    s.Advance(1);
                    checkedDays++;
                }
            }
            catch (InvariantException e)
            {
                violation = e.Message;
            }

            string replayHash = "0x" + s.World.ComputeHash().ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
            bool pass = ok && loadHash == savedHash && violation == null && replayHash == savedHash;
            if (!pass) { bad++; }
            Console.WriteLine("{0}: date {1}, commands {2}, saved {3}, Load {4} ({5}, {6:0.0} s), replay {7} ({8} days with invariants{9}) — {10}",
                Path.GetFileName(f), v.GetProperty("date").GetString(), n, savedHash, loadHash, ok ? "match" : "MISMATCH", loadSec,
                replayHash, checkedDays, violation == null ? ", no violations" : ", VIOLATION: " + violation, pass ? "OK" : "FAIL");
        }

        return bad == 0 ? 0 : 1;
    }
}
