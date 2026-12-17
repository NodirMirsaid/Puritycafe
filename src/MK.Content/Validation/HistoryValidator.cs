using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Content.Validation.Rules;

namespace MK.Content.Validation
{
    /// <summary>Result of a <see cref="HistoryValidator"/> run.</summary>
    public sealed class ValidationReport
    {
        internal ValidationReport(string packId, IReadOnlyList<ValidationRule> rules, DiagnosticBag diagnostics)
        {
            PackId = packId;
            Rules = rules;
            Diagnostics = diagnostics;
        }

        /// <summary>Validated pack ID.</summary>
        public string PackId { get; }

        /// <summary>Rules that ran, in order.</summary>
        public IReadOnlyList<ValidationRule> Rules { get; }

        /// <summary>All diagnostics (loader diagnostics first when validating a <see cref="LoadResult"/>).</summary>
        public DiagnosticBag Diagnostics { get; }

        /// <summary>Number of blocking errors.</summary>
        public int BlockingCount => Diagnostics.ErrorCount;

        /// <summary>Number of warnings.</summary>
        public int WarningCount => Diagnostics.WarningCount;

        /// <summary>True when there is at least one blocking error.</summary>
        public bool HasBlocking => Diagnostics.HasErrors;

        /// <summary>Diagnostics with the given code, in report order.</summary>
        public IReadOnlyList<Diagnostic> WithCode(string code)
        {
            var list = new List<Diagnostic>();
            foreach (Diagnostic d in Diagnostics.Items)
            {
                if (d.Code == code)
                {
                    list.Add(d);
                }
            }

            return list;
        }

        /// <summary>Plain-text report: one line per diagnostic, then a per-rule summary and totals.</summary>
        public string ToText(bool includeWarnings = true)
        {
            var sb = new StringBuilder();
            sb.Append("HistoryValidator report for pack '").Append(PackId).Append("'\n");
            foreach (Diagnostic d in Diagnostics.Items)
            {
                if (includeWarnings || d.Severity == DiagnosticSeverity.Error)
                {
                    sb.Append(d).Append('\n');
                }
            }

            sb.Append("\nRules (").Append(Rules.Count.ToString(CultureInfo.InvariantCulture)).Append("):\n");
            foreach (ValidationRule r in Rules)
            {
                int errors = 0;
                int warnings = 0;
                foreach (Diagnostic d in Diagnostics.Items)
                {
                    if (d.Code != r.Code)
                    {
                        continue;
                    }

                    if (d.Severity == DiagnosticSeverity.Error)
                    {
                        errors++;
                    }
                    else
                    {
                        warnings++;
                    }
                }

                sb.Append("  ").Append(errors == 0 ? (warnings == 0 ? "ok  " : "warn") : "FAIL").Append(' ')
                  .Append(r.Code.PadRight(8)).Append(' ').Append(Level(r.Level)).Append(' ')
                  .Append(errors.ToString(CultureInfo.InvariantCulture)).Append(" E / ")
                  .Append(warnings.ToString(CultureInfo.InvariantCulture)).Append(" W  ").Append(r.Title).Append('\n');
            }

            sb.Append("\nTotal: ").Append(BlockingCount.ToString(CultureInfo.InvariantCulture)).Append(" blocking error(s), ")
              .Append(WarningCount.ToString(CultureInfo.InvariantCulture)).Append(" warning(s)\n");
            return sb.ToString();
        }

        private static string Level(RuleLevel level)
        {
            switch (level)
            {
                case RuleLevel.Blocking: return "E  ";
                case RuleLevel.Warning: return "W  ";
                default: return "E/W";
            }
        }
    }

    /// <summary>
    /// Full automatic checks of historical content (12 §4.4, HIS-03): characters (VAL-C), titles (VAL-T),
    /// counties and places (VAL-P), sources (VAL-S, VAL-W) and MK integrity extensions (VAL-M).
    /// Map checks (VAL-G) belong to MapBaker; until it exists VAL-G05, VAL-G08 and VAL-G11 run on the hand-made
    /// <c>adjacency.yaml</c>, together with the MK adjacency extensions VAL-N01–N02. Event checks (VAL-E) belong
    /// to the chain pipeline.
    /// </summary>
    public static class HistoryValidator
    {
        /// <summary>
        /// Loader codes re-derived from the model by the rules; when a <see cref="LoadResult"/> is validated
        /// the loader's copies are dropped so each problem is reported once.
        /// </summary>
        public static readonly IReadOnlyList<string> RecheckedLoaderCodes = new[]
        {
            "VAL-C01", "VAL-C02", "VAL-C03", "VAL-C09", "VAL-C14", "VAL-C15", "VAL-C16", "VAL-C18", "VAL-C19", "VAL-C26",
            "VAL-T01", "VAL-P10", "VAL-S01", "VAL-S03",
        };

        /// <summary>Creates the full rule set in report order.</summary>
        public static IReadOnlyList<ValidationRule> CreateRules() => new ValidationRule[]
        {
            new BirthBeforeDeathRule(),
            new AliveAtStartRule(),
            new HolderAliveRule(),
            new MotherAgeRule(),
            new FatherAgeRule(),
            new FatherAliveAtConceptionRule(),
            new MotherAliveAtBirthRule(),
            new KinshipCycleRule(),
            new ParentSexRule(),
            new OverlappingMarriageRule(),
            new MarriageAgeRule(),
            new ChildHouseRule(),
            new MandatoryClaimsRule(),
            new SourceInRegistryRule(),
            new ClassCAssumptionRule(),
            new DerivedDateAssumptionRule(),
            new NamePoolRule(),
            new NoGeneratedCharactersRule(),
            new BornBeforeStartRule(),
            new MinorHolderRule(),
            new ClergyChildrenRule(),
            new HistoricalBirthRule(),
            new ArrivalAgeRule(),
            new DuplicateCharacterRule(),
            new ClaimDateParsesRule(),
            new GameDateInsideEdtfRule(),
            new DejureParentRankRule(),
            new DejureCycleRule(),
            new TenureOverlapRule(),
            new TenureHolderAliveRule(),
            new LiegeRankRule(),
            new CapitalInsideTerritoryRule(),
            new ExistsFlagRule(),
            new ExistingTitleHeldRule(),
            new IdStabilityRule(),
            new CountyInOneDuchyRule(),
            new CountyAssignedRule(),
            new CountyCenterClaimRule(),
            new PeriodNameRule(),
            new PeriodFormMissingRule(),
            new ReferenceListsRule(),
            new HolySiteRule(),
            new HoldingSlotsRule(),
            new AdjacencySymmetryRule(),
            new AdjacencyConnectedRule(),
            new RiverCrossingRule(),
            new SeaCrossingCoastRule(),
            new LandCostTerrainRule(),
            new SourceClassBiasRule(),
            new NoTertiarySourcesRule(),
            new LocusPresentRule(),
            new WikidataUniqueRule(),
            new UniqueIdRule(),
            new ReferencesResolveRule(),
            new ReviewStatusRule(),
            new CertaintyClassRule(),
            new RosterSourcedRule(),
            new DynastyHouseRule(),
            new LiegeCycleRule(),
            new StartHolderMatchesHistoryRule(),
            new GameBirthPresentRule(),
            new SpouseReciprocalRule(),
        };

        /// <summary>Validates a pack already in memory against the registry.</summary>
        public static ValidationReport Validate(ContentPack pack, SourceRegistry sources, HistoryValidatorOptions? options = null)
            => Run(pack, sources, options ?? new HistoryValidatorOptions(), new DiagnosticBag());

        /// <summary>
        /// Validates a load result: loader diagnostics (except <see cref="RecheckedLoaderCodes"/>) come first,
        /// then the rule diagnostics. A missing pack yields the loader diagnostics only.
        /// </summary>
        public static ValidationReport Validate(LoadResult load, HistoryValidatorOptions? options = null)
        {
            options ??= new HistoryValidatorOptions();
            var bag = new DiagnosticBag();
            foreach (Diagnostic d in load.Diagnostics.Items)
            {
                if (Contains(RecheckedLoaderCodes, d.Code))
                {
                    continue;
                }

                if (d.Severity == DiagnosticSeverity.Error)
                {
                    bag.Error(d.Code, d.Message, d.File, d.Line, d.Path);
                }
                else
                {
                    bag.Warning(d.Code, d.Message, d.File, d.Line, d.Path);
                }
            }

            if (load.Pack == null)
            {
                return new ValidationReport(string.Empty, new ValidationRule[0], bag);
            }

            return Run(load.Pack, load.Sources, options, bag);
        }

        /// <summary>Loads <paramref name="packName"/> from <paramref name="contentRoot"/> and validates it.</summary>
        public static ValidationReport LoadAndValidate(string contentRoot, string packName, LoadOptions? loadOptions = null, HistoryValidatorOptions? options = null)
            => Validate(ContentLoader.Load(contentRoot, packName, loadOptions), options);

        private static ValidationReport Run(ContentPack pack, SourceRegistry sources, HistoryValidatorOptions options, DiagnosticBag bag)
        {
            var ctx = new ValidationContext(pack, sources, options, bag);
            var ran = new List<ValidationRule>();
            foreach (ValidationRule rule in CreateRules())
            {
                if (options.OnlyRules.Count != 0 && !Contains(options.OnlyRules, rule.Code))
                {
                    continue;
                }

                ctx.Begin(rule);
                rule.Check(ctx);
                ran.Add(rule);
            }

            return new ValidationReport(pack.Manifest.Id, ran, bag);
        }

        private static bool Contains(IReadOnlyList<string> list, string value)
        {
            foreach (string s in list)
            {
                if (string.Equals(s, value, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
