using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MK.Content.Loading
{
    /// <summary>Severity of a content diagnostic.</summary>
    public enum DiagnosticSeverity
    {
        /// <summary>Report only (release branches may promote selected warnings, 12 §4.4).</summary>
        Warning,

        /// <summary>Blocking: the content build is red.</summary>
        Error,
    }

    /// <summary>One problem found while loading content, with a location inside the YAML file.</summary>
    public sealed class Diagnostic
    {
        /// <summary>Creates a diagnostic.</summary>
        public Diagnostic(DiagnosticSeverity severity, string code, string message, string? file, int line, string? path)
        {
            Severity = severity;
            Code = code;
            Message = message;
            File = file;
            Line = line;
            Path = path;
        }

        /// <summary>Error or warning.</summary>
        public DiagnosticSeverity Severity { get; }

        /// <summary>Stable code: <c>LOAD-xxx</c> (loader/schema) or a <c>VAL-xxx</c> rule from 12 §4.4.</summary>
        public string Code { get; }

        /// <summary>Human-readable message (English).</summary>
        public string Message { get; }

        /// <summary>File path relative to the content root, when known.</summary>
        public string? File { get; }

        /// <summary>1-based line number, or 0 when unknown.</summary>
        public int Line { get; }

        /// <summary>Path to the field inside the file, e.g. <c>[2](ch.alfred).birth.edtf</c>.</summary>
        public string? Path { get; }

        /// <summary><c>file:line: error CODE at path: message</c>.</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            if (File != null)
            {
                sb.Append(File);
                if (Line > 0)
                {
                    sb.Append(':').Append(Line.ToString(CultureInfo.InvariantCulture));
                }

                sb.Append(": ");
            }

            sb.Append(Severity == DiagnosticSeverity.Error ? "error " : "warning ").Append(Code);
            if (!string.IsNullOrEmpty(Path))
            {
                sb.Append(" at ").Append(Path);
            }

            sb.Append(": ").Append(Message);
            return sb.ToString();
        }
    }

    /// <summary>Collects diagnostics; loading never stops at the first problem.</summary>
    public sealed class DiagnosticBag
    {
        private readonly List<Diagnostic> _items = new List<Diagnostic>();

        /// <summary>All diagnostics in the order they were reported.</summary>
        public IReadOnlyList<Diagnostic> Items => _items;

        /// <summary>True when at least one error was reported.</summary>
        public bool HasErrors
        {
            get
            {
                foreach (Diagnostic d in _items)
                {
                    if (d.Severity == DiagnosticSeverity.Error)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Number of errors.</summary>
        public int ErrorCount => Count(DiagnosticSeverity.Error);

        /// <summary>Number of warnings.</summary>
        public int WarningCount => Count(DiagnosticSeverity.Warning);

        /// <summary>Adds an error.</summary>
        public void Error(string code, string message, string? file = null, int line = 0, string? path = null)
            => _items.Add(new Diagnostic(DiagnosticSeverity.Error, code, message, file, line, path));

        /// <summary>Adds a warning.</summary>
        public void Warning(string code, string message, string? file = null, int line = 0, string? path = null)
            => _items.Add(new Diagnostic(DiagnosticSeverity.Warning, code, message, file, line, path));

        /// <summary>All diagnostics, one per line.</summary>
        public override string ToString() => string.Join("\n", _items);

        private int Count(DiagnosticSeverity severity)
        {
            int n = 0;
            foreach (Diagnostic d in _items)
            {
                if (d.Severity == severity)
                {
                    n++;
                }
            }

            return n;
        }
    }

    /// <summary>Diagnostic codes produced by the loader itself (schema-level problems).</summary>
    public static class LoadCodes
    {
        /// <summary>File missing or unreadable.</summary>
        public const string FileMissing = "LOAD-001";

        /// <summary>YAML syntax error.</summary>
        public const string YamlSyntax = "LOAD-002";

        /// <summary>Required field missing.</summary>
        public const string Required = "LOAD-003";

        /// <summary>Unknown field (schema is closed).</summary>
        public const string UnknownField = "LOAD-004";

        /// <summary>Value has the wrong type or is out of the allowed set.</summary>
        public const string BadValue = "LOAD-005";

        /// <summary>Duplicate ID.</summary>
        public const string DuplicateId = "LOAD-006";

        /// <summary>Malformed ID or wrong prefix for the entity type.</summary>
        public const string BadId = "LOAD-007";

        /// <summary>Reference to an ID that does not exist in the pack.</summary>
        public const string UnresolvedReference = "LOAD-008";

        /// <summary>Record has no source claims (12 §1.9.1).</summary>
        public const string NoClaims = "LOAD-009";

        /// <summary>Claim refers to a field the record does not have.</summary>
        public const string UnknownClaimField = "LOAD-010";

        /// <summary>Inconsistent game-date rule (12 §1.4.2).</summary>
        public const string DateRule = "LOAD-011";

        /// <summary>Record written by an AI agent awaits historian review.</summary>
        public const string AiDraft = "REV-001";

        /// <summary>Open "[проверить]" markers (12 §2.0) remain in loci or notes.</summary>
        public const string OpenCheck = "REV-002";
    }
}
