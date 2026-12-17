using System;
using System.Collections.Generic;
using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Validation.Rules
{
    /// <summary>VAL-S01: every registry source has a class and a bias note (a bare dash is a warning: "checked, nothing to note" must be confirmed).</summary>
    public sealed class SourceClassBiasRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public SourceClassBiasRule()
            : base("VAL-S01", RuleLevel.Blocking, "sources have a class and a bias note")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (SourceRecord s in ctx.Sources.Sources)
            {
                if (s.Classes.Count == 0)
                {
                    ctx.Report(DiagnosticSeverity.Error, s, "class", "source has no class (P1, P2, P3, R, S)");
                }

                string bias = s.BiasRu.Trim();
                if (bias.Length == 0)
                {
                    ctx.Report(DiagnosticSeverity.Error, s, "bias_ru", "source has no bias note");
                }
                else if (bias == "—" || bias == "-" || bias == "–")
                {
                    ctx.Report(DiagnosticSeverity.Warning, s, "bias_ru", "bias note is a placeholder dash; the historian must write or confirm it");
                }
            }
        }
    }

    /// <summary>VAL-S02: no tertiary sources (encyclopedias, Wikipedia, Wikidata) in the registry.</summary>
    public sealed class NoTertiarySourcesRule : ValidationRule
    {
        private static readonly string[] Markers = { "wikipedia", "wikidata", "википеди", "encyclopaedia", "encyclopedia", "энциклопеди" };

        /// <summary>Creates the rule.</summary>
        public NoTertiarySourcesRule()
            : base("VAL-S02", RuleLevel.Blocking, "no class T sources in the registry")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (SourceRecord s in ctx.Sources.Sources)
            {
                string text = (s.Id + " " + s.TitleRu + " " + (s.TitleOrig ?? string.Empty)).ToLowerInvariant();
                foreach (string m in Markers)
                {
                    if (text.IndexOf(m, StringComparison.Ordinal) >= 0)
                    {
                        ctx.Report(DiagnosticSeverity.Error, s, "title_ru", "tertiary source ('" + m + "') cannot be registered (class T is forbidden)");
                        break;
                    }
                }
            }
        }
    }

    /// <summary>VAL-S03: every source reference has a non-empty locus.</summary>
    public sealed class LocusPresentRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public LocusPresentRule()
            : base("VAL-S03", RuleLevel.Blocking, "locus is not empty")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (IHistoricalRecord r in ctx.Pack.AllRecords())
            {
                foreach (Claim claim in r.Claims)
                {
                    Check(ctx, r, "claims[" + claim.Field + "]", claim.Sources);
                    foreach (ClaimAlternative alt in claim.Alternatives)
                    {
                        Check(ctx, r, "claims[" + claim.Field + "].alternatives", alt.Sources);
                    }
                }

                IReadOnlyList<TraitBasis> traits = r is CharacterRecord c ? c.TraitBasis : r is BirthArrivalRecord b ? b.TraitBasis : new TraitBasis[0];
                foreach (TraitBasis t in traits)
                {
                    if (t.Locus.Trim().Length == 0)
                    {
                        ctx.Error(r, "trait_basis", "locus of '" + t.Src + "' is empty");
                    }
                }
            }

            foreach (NameRecord n in ctx.Pack.NamePools)
            {
                foreach (SourceRef s in n.Src)
                {
                    if (s.Locus.Trim().Length == 0)
                    {
                        ctx.Report(DiagnosticSeverity.Error, n, "src", "locus of '" + s.Src + "' is empty");
                    }
                }
            }
        }

        private static void Check(ValidationContext ctx, IHistoricalRecord r, string field, IReadOnlyList<SourceRef> refs)
        {
            foreach (SourceRef s in refs)
            {
                if (s.Locus.Trim().Length == 0)
                {
                    ctx.Error(r, field, "locus of '" + s.Src + "' is empty (annal year, chapter, page; \"[проверить]\" as a visible placeholder)");
                }
            }
        }
    }

    /// <summary>VAL-W01: a Wikidata QID is unique among entities of one type.</summary>
    public sealed class WikidataUniqueRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public WikidataUniqueRule()
            : base("VAL-W01", RuleLevel.Blocking, "wikidata_qid unique per entity type")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var characters = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                Check(ctx, c, c.WikidataQid, characters);
            }

            var counties = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                Check(ctx, c, c.WikidataQid, counties);
            }
        }

        private static void Check(ValidationContext ctx, IHistoricalRecord r, string? qid, Dictionary<string, string> seen)
        {
            if (qid == null || qid.Length == 0)
            {
                return;
            }

            if (seen.TryGetValue(qid, out string? first))
            {
                ctx.Error(r, "wikidata_qid", "wikidata_qid " + qid + " is already used by '" + first + "'");
            }
            else
            {
                seen.Add(qid, r.Id);
            }
        }
    }
}
