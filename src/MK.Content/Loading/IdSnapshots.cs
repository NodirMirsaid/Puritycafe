using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MK.Content.Model;

namespace MK.Content.Loading
{
    /// <summary>
    /// Reads and writes the VAL-P01 ID snapshot <c>&lt;pack&gt;/.ids-snapshot</c>: a UTF-8 text file with one
    /// stable ID per line in ordinal order; lines starting with <c>#</c> are comments. The file is written
    /// only by tooling (<c>mk-validate --update-id-snapshot</c>) and reviewed in pull requests like data.
    /// </summary>
    public static class IdSnapshots
    {
        /// <summary>Reads a snapshot; null when the file does not exist. Malformed lines are LOAD-005 errors.</summary>
        public static IdSnapshot? Read(string path, string display, DiagnosticBag bag)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var ids = new List<string>();
            string[] lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                if (!IsStableId(line))
                {
                    bag.Error(LoadCodes.BadValue, "malformed ID in snapshot: '" + line + "'", display, i + 1);
                    continue;
                }

                ids.Add(line);
            }

            ids.Sort(StringComparer.Ordinal);
            return new IdSnapshot { Ids = ids, File = display };
        }

        /// <summary>Text of the snapshot for <paramref name="pack"/> (deterministic: ordinal order, LF line ends).</summary>
        public static string Format(ContentPack pack)
        {
            var sb = new StringBuilder();
            sb.Append("# VAL-P01 ID snapshot: pack ").Append(pack.Manifest.Id).Append(", data version ").Append(pack.Manifest.Version).Append('\n');
            sb.Append("# Written by: mk-validate <content> --pack ").Append(pack.Manifest.Id).Append(" --update-id-snapshot. Do not edit by hand;\n");
            sb.Append("# removing or renaming an ID needs an entry in id_migrations.yaml (content/README.md).\n");
            foreach (string id in pack.StableIds())
            {
                sb.Append(id).Append('\n');
            }

            return sb.ToString();
        }

        /// <summary>Writes the snapshot of <paramref name="pack"/> into <paramref name="packDir"/>; returns the file path.</summary>
        public static string Write(string packDir, ContentPack pack)
        {
            string path = Path.Combine(packDir, ContentLoader.IdSnapshotFile);
            File.WriteAllText(path, Format(pack), new UTF8Encoding(false));
            return path;
        }

        /// <summary>True for <c>prefix.lower_snake</c> IDs (the shape PackValidator accepts).</summary>
        public static bool IsStableId(string id)
        {
            int dot = id.IndexOf('.');
            if (dot <= 0 || dot == id.Length - 1)
            {
                return false;
            }

            foreach (char c in id)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
                if (!ok)
                {
                    return false;
                }
            }

            return id[0] >= 'a' && id[0] <= 'z';
        }
    }
}
