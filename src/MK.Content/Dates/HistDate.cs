using System.Collections.Generic;
using MK.Core;

namespace MK.Content.Dates
{
    /// <summary>
    /// A historical date as stored in data files (12 §4.2.2): the EDTF value from the sources plus the
    /// game date derived from it (deterministically, at content-build time, 12 §1.4.2).
    /// </summary>
    public sealed class HistDate
    {
        private HistDate(EdtfDate edtf, GameDate? game, DateRule rule, bool isAssumption)
        {
            Edtf = edtf;
            Game = game;
            Rule = rule;
            IsAssumption = isAssumption;
        }

        /// <summary>The date as known from sources.</summary>
        public EdtfDate Edtf { get; }

        /// <summary>
        /// Game date, or null when it still has to be inferred from context (12 §1.4.3; open bounds and
        /// <c>XXXX</c> without an explicit <c>game</c> value).
        /// </summary>
        public GameDate? Game { get; }

        /// <summary>How <see cref="Game"/> was derived.</summary>
        public DateRule Rule { get; }

        /// <summary>True when the game date is not literally attested (any rule other than <see cref="DateRule.Exact"/>).</summary>
        public bool IsAssumption { get; }

        /// <summary>Game date by the default rule of the EDTF value.</summary>
        public static HistDate FromEdtf(EdtfDate edtf) => new HistDate(edtf, edtf.DefaultGameDate, edtf.DefaultRule, edtf.DefaultRule != DateRule.Exact);

        /// <summary>
        /// Builds a date from the YAML fields and checks the rules of 12 §1.4 and VAL-C16/VAL-C26.
        /// Problems are appended to <paramref name="problems"/> as (code, message) pairs; a value is
        /// always returned so that loading can continue.
        /// </summary>
        public static HistDate Resolve(EdtfDate edtf, GameDate? game, DateRule? rule, bool? isAssumption, List<KeyValuePair<string, string>> problems)
        {
            DateRule defaultRule = edtf.DefaultRule;
            GameDate? defaultGame = edtf.DefaultGameDate;
            DateRule effectiveRule;
            GameDate? effectiveGame;

            if (rule == null)
            {
                if (game == null)
                {
                    effectiveRule = defaultRule;
                    effectiveGame = defaultGame;
                }
                else
                {
                    effectiveGame = game;
                    effectiveRule = defaultGame != null && defaultGame.Value == game.Value ? defaultRule : DateRule.Manual;
                }
            }
            else if (IsAutomatic(rule.Value))
            {
                if (rule.Value != defaultRule)
                {
                    problems.Add(Problem("LOAD-011", "rule '" + Name(rule.Value) + "' does not match EDTF '" + edtf.Normalized + "' (its rule is '" + Name(defaultRule) + "')"));
                }

                effectiveRule = rule.Value;
                effectiveGame = game ?? defaultGame;
                if (game != null && defaultGame != null && game.Value != defaultGame.Value)
                {
                    problems.Add(Problem("LOAD-011", "game date " + game.Value + " differs from the result of rule '" + Name(rule.Value) + "' (" + defaultGame.Value + "); use rule 'manual' or 'tradition_day'"));
                }
            }
            else
            {
                effectiveRule = rule.Value;
                effectiveGame = game;
                if (game == null)
                {
                    problems.Add(Problem("LOAD-011", "rule '" + Name(rule.Value) + "' requires an explicit game date"));
                }
            }

            if (effectiveGame != null && !edtf.Contains(effectiveGame.Value))
            {
                problems.Add(Problem("VAL-C26", "game date " + effectiveGame.Value + " lies outside EDTF '" + edtf.Normalized + "'"));
            }

            bool assumption = isAssumption ?? effectiveRule != DateRule.Exact;
            if (effectiveRule != DateRule.Exact && !assumption)
            {
                problems.Add(Problem("VAL-C16", "rule '" + Name(effectiveRule) + "' derives the game date, so is_assumption must be true"));
            }

            return new HistDate(edtf, effectiveGame, effectiveRule, assumption);
        }

        /// <summary>True for rules that compute the game date from the EDTF value alone.</summary>
        public static bool IsAutomatic(DateRule rule)
            => rule == DateRule.Exact || rule == DateRule.MonthMid || rule == DateRule.YearMid || rule == DateRule.ApproxYear
               || rule == DateRule.UncertainYear || rule == DateRule.IntervalMid;

        /// <summary>snake_case name used in YAML.</summary>
        public static string Name(DateRule rule)
        {
            switch (rule)
            {
                case DateRule.Exact: return "exact";
                case DateRule.MonthMid: return "month_mid";
                case DateRule.YearMid: return "year_mid";
                case DateRule.ApproxYear: return "approx_year";
                case DateRule.UncertainYear: return "uncertain_year";
                case DateRule.IntervalMid: return "interval_mid";
                case DateRule.Inferred: return "inferred";
                case DateRule.TraditionDay: return "tradition_day";
                default: return "manual";
            }
        }

        /// <summary>Parses a snake_case rule name.</summary>
        public static bool TryParseRule(string text, out DateRule rule)
        {
            for (DateRule r = DateRule.Exact; r <= DateRule.Manual; r++)
            {
                if (Name(r) == text)
                {
                    rule = r;
                    return true;
                }
            }

            rule = DateRule.Exact;
            return false;
        }

        /// <summary>Debug text, e.g. <c>0847~ → 0847-07-01 (approx_year)</c>.</summary>
        public override string ToString() => Edtf.Normalized + " → " + (Game?.ToString() ?? "?") + " (" + Name(Rule) + ")";

        private static KeyValuePair<string, string> Problem(string code, string message) => new KeyValuePair<string, string>(code, message);
    }
}
