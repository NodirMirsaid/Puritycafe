using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Core;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Life
{
    /// <summary>Malformed <c>balance/demography.yaml</c>: the message starts with <c>file:line:</c>.</summary>
    public sealed class DemographyLoadException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public DemographyLoadException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Loads <c>balance/demography.yaml</c> (schema <c>mk.balance.demography/2</c>) into <see cref="DemographyTables"/>.
    /// Strict: unknown and missing keys are errors; numbers are parsed from decimal text straight into
    /// <see cref="Fx"/> (no floating point).
    /// </summary>
    public static class DemographyLoader
    {
        /// <summary>File name inside the balance directory.</summary>
        public const string FileName = "demography.yaml";

        /// <summary>Loads <c>demography.yaml</c> from <paramref name="balanceDirectory"/>.</summary>
        public static DemographyTables LoadDirectory(string balanceDirectory)
            => Parse(File.ReadAllText(Path.Combine(balanceDirectory, FileName)), FileName);

        /// <summary>Parses the YAML text; <paramref name="file"/> is used in messages.</summary>
        public static DemographyTables Parse(string yaml, string file)
        {
            var stream = new YamlStream();
            try
            {
                stream.Load(new StringReader(yaml));
            }
            catch (YamlException ex)
            {
                throw new DemographyLoadException(file + ":" + ex.Start.Line + ": YAML syntax error: " + ex.Message);
            }

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode rootNode))
            {
                throw new DemographyLoadException(file + ":1: expected one YAML mapping document");
            }

            var root = new StrictYamlNode(rootNode, file, string.Empty, m => new DemographyLoadException(m));
            if (root.Str("schema") != "mk.balance.demography/2")
            {
                throw root.Error("schema", "expected 'mk.balance.demography/2'");
            }

            root.Str("owner");
            root.Str("status");
            var t = new DemographyTables { AdulthoodAge = root.Int("adulthood_age", 1, 30) };

            StrictYamlNode mortality = root.Sub("mortality");
            t.HealthBase = mortality.Fraction("health_base", Fx.One, Fx.FromInt(10));
            t.HealthPivot = mortality.Int("health_pivot", 0, 10);
            var bands = new List<MortalityBand>();
            foreach (StrictYamlNode b in mortality.List("bands"))
            {
                int from = b.Int("from", 0, 200);
                int to = b.Has("to") ? b.Int("to", from, 200) : int.MaxValue;
                bands.Add(new MortalityBand(from, to, b.Fraction("annual", Fx.Zero, Fx.One)));
                b.Done();
            }

            t.Mortality = bands;
            mortality.Done();

            StrictYamlNode newborn = root.Sub("newborn");
            t.NewbornHealth = newborn.Int("health", 0, 10);
            t.NewbornFertility = newborn.Int("fertility", 0, 100);
            t.NewbornSkill = newborn.Int("skill", 0, 30);
            newborn.Done();

            StrictYamlNode fert = root.Sub("fertility");
            t.ConceptionMonthly = fert.Fraction("conception_monthly", Fx.Zero, Fx.One);
            t.FertilityPivot = fert.Int("fertility_pivot", 1, 100);
            t.MotherMinAge = fert.Int("mother_min_age", 1, 100);
            t.MotherMaxAge = fert.Int("mother_max_age", t.MotherMinAge, 100);
            t.LateAge = fert.Int("late_age", 0, 100);
            t.LateMultiplier = fert.Fraction("late_multiplier", Fx.Zero, Fx.One);
            t.CooldownMonths = fert.Int("cooldown_months", 0, 120);
            t.PregnancyDays = fert.Int("pregnancy_days", 1, 400);
            t.MalePer100Female = fert.Int("male_per_100_female", 0, 1000);
            fert.Done();

            StrictYamlNode marriage = root.Sub("marriage");
            t.MarriageMinAge = marriage.Int("min_age", 16, 100); // 12 §1.5.5: in game, marriage from 16 for both
            StrictYamlNode match = marriage.Sub("matchmaking");
            t.MatchmakingEnabled = match.Bool("enabled");
            t.MatchIncludeHistorical = match.Bool("include_historical");
            t.FamilyMarriageChance = match.Fraction("family_yearly_chance", Fx.Zero, Fx.One);
            t.MatchFemaleMaxAge = match.Int("female_max_age", t.MarriageMinAge, 100);
            t.MatchMaleMaxAge = match.Int("male_max_age", t.MarriageMinAge, 100);
            t.MatchMaxAgeGap = match.Int("max_age_gap", 0, 100);
            t.MatchSearchWindow = match.Int("search_window", 1, 1000);
            StrictYamlNode weights0 = match.Sub("weights");
            t.MatchWeightRank = weights0.Int("rank", 0, 1000);
            t.MatchWeightCulture = weights0.Int("culture", 0, 1000);
            t.MatchWeightDynasty = weights0.Int("dynasty", 0, 1000);
            t.MatchWeightAgeYear = weights0.Int("age_year", 0, 1000);
            weights0.Done();
            match.Done();

            StrictYamlNode pop = marriage.Sub("population");
            t.CapacityPerCounty = pop.Int("capacity_per_county", 1, 1000);
            t.PressureSoftShare = pop.Fraction("soft_share", Fx.Zero, Fx.One);
            t.PressureFertility = pop.Bool("fertility");
            t.PopulationHardCap = pop.Int("hard_cap", 1, 15000);
            pop.Done();

            StrictYamlNode tp = marriage.Sub("time_person");
            t.TimePersonEnabled = tp.Bool("enabled");
            t.TimePersonMinAge = tp.Int("min_age", t.MarriageMinAge, 100);
            t.TimePersonMaxAge = tp.Int("max_age", t.TimePersonMinAge, 100);
            t.TimePersonCourtMaxAdults = tp.Int("court_max_adults", 1, 100);
            tp.Done();
            marriage.Done();

            StrictYamlNode hist = root.Sub("historical_births");
            t.HistMotherMinAge = hist.Int("mother_min_age", 1, 100);
            t.HistMotherMaxAge = hist.Int("mother_max_age", t.HistMotherMinAge, 100);
            t.HistFatherMinAge = hist.Int("father_min_age", 1, 100);
            t.HistWindowSlackYears = hist.Int("window_slack_years", 0, 10);
            t.HistEarliestAfterStartMonths = hist.Int("earliest_after_start_months", 0, 120);
            hist.Done();

            StrictYamlNode arrivals = root.Sub("arrivals");
            t.ArrivalMinAge = arrivals.Int("min_age", 0, 100);
            StrictYamlNode inferred = arrivals.Sub("inferred_age");
            t.InferredAgeMale = inferred.Int("male", 0, 100);
            t.InferredAgeFemale = inferred.Int("female", 0, 100);
            t.InferredAgeBishop = inferred.Int("bishop", 0, 100);
            inferred.Done();
            arrivals.Done();

            StrictYamlNode naming = root.Sub("naming");
            t.NameAncestorPercent = naming.Int("ancestor_percent", 0, 100);
            t.NameLeitPercent = naming.Int("leit_percent", 0, 100);
            t.NamePoolPercent = naming.Int("pool_percent", 0, 100);
            t.NameMaxGenerations = naming.Int("max_generations", 1, 10);
            t.NameAttestedSlackYears = naming.Int("attested_slack_years", 0, 1000);
            t.NameSecondCulturePercent = naming.Int("second_culture_percent", 0, 100);
            StrictYamlNode weights = naming.Sub("band_weights");
            t.NameBandWeights = new[] { weights.Int("high", 0, 100), weights.Int("mid", 0, 100), weights.Int("low", 0, 100) };
            weights.Done();
            naming.Done();
            root.Done();

            try
            {
                t.Validate();
            }
            catch (ArgumentException ex)
            {
                throw new DemographyLoadException(file + ":1: " + ex.Message);
            }

            return t;
        }
    }
}
