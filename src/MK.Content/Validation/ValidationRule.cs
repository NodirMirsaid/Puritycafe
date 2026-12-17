using MK.Content.Loading;

namespace MK.Content.Validation
{
    /// <summary>Severity level of a rule as listed in 12 §4.4 (E, W or E/W).</summary>
    public enum RuleLevel
    {
        /// <summary>Blocking error (E): the content build is red.</summary>
        Blocking,

        /// <summary>Warning (W): report only.</summary>
        Warning,

        /// <summary>Blocking for definite violations, warning for plausible ones (E/W).</summary>
        Mixed,
    }

    /// <summary>
    /// One automatic check of <see cref="HistoryValidator"/>. Codes follow 12 §4.4 (<c>VAL-C..</c>,
    /// <c>VAL-T..</c>, <c>VAL-P..</c>, <c>VAL-S..</c>, <c>VAL-W..</c>); MK extensions use <c>VAL-M..</c>.
    /// Rules must be deterministic: they iterate records in pack order and use dictionaries for lookup only.
    /// </summary>
    public abstract class ValidationRule
    {
        /// <summary>Creates a rule.</summary>
        protected ValidationRule(string code, RuleLevel level, string title)
        {
            Code = code;
            Level = level;
            Title = title;
        }

        /// <summary>Stable rule code, e.g. <c>VAL-C04</c>.</summary>
        public string Code { get; }

        /// <summary>Level from 12 §4.4.</summary>
        public RuleLevel Level { get; }

        /// <summary>Short English description of what is checked.</summary>
        public string Title { get; }

        /// <summary>Runs the check and reports problems through <paramref name="ctx"/>.</summary>
        public abstract void Check(ValidationContext ctx);

        /// <summary>Severity used for definite violations.</summary>
        protected DiagnosticSeverity Definite => Level == RuleLevel.Warning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error;

        /// <inheritdoc/>
        public override string ToString() => Code + " (" + Level + "): " + Title;
    }
}
