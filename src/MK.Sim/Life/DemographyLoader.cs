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
    /// Loads <c>balance/demography.yaml</c> (schema <c>mk.balance.demography/1</c>) into <see cref="DemographyTables"/>.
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

            var root = new Node(rootNode, file, string.Empty);
            if (root.Str("schema") != "mk.balance.demography/1")
            {
                throw root.Error("schema", "expected 'mk.balance.demography/1'");
            }

            root.Str("owner");
            root.Str("status");
            var t = new DemographyTables { AdulthoodAge = root.Int("adulthood_age", 1, 30) };

            Node mortality = root.Sub("mortality");
            t.HealthBase = mortality.Fraction("health_base", Fx.One, Fx.FromInt(10));
            t.HealthPivot = mortality.Int("health_pivot", 0, 10);
            var bands = new List<MortalityBand>();
            foreach (Node b in mortality.List("bands"))
            {
                int from = b.Int("from", 0, 200);
                int to = b.Has("to") ? b.Int("to", from, 200) : int.MaxValue;
                bands.Add(new MortalityBand(from, to, b.Fraction("annual", Fx.Zero, Fx.One)));
                b.Done();
            }

            t.Mortality = bands;
            mortality.Done();

            Node newborn = root.Sub("newborn");
            t.NewbornHealth = newborn.Int("health", 0, 10);
            t.NewbornFertility = newborn.Int("fertility", 0, 100);
            t.NewbornSkill = newborn.Int("skill", 0, 30);
            newborn.Done();

            Node fert = root.Sub("fertility");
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

            Node marriage = root.Sub("marriage");
            t.MarriageMinAge = marriage.Int("min_age", 1, 100);
            Node interim = marriage.Sub("interim");
            t.InterimMarriage = interim.Bool("enabled");
            t.InterimMarriageChance = interim.Fraction("yearly_chance", Fx.Zero, Fx.One);
            t.InterimFemaleMaxAge = interim.Int("female_max_age", t.MarriageMinAge, 100);
            t.InterimMaleMaxAge = interim.Int("male_max_age", t.MarriageMinAge, 100);
            t.InterimMaxAgeGap = interim.Int("max_age_gap", 0, 100);
            t.InterimIncludeHistorical = interim.Bool("include_historical");
            interim.Done();
            marriage.Done();

            Node hist = root.Sub("historical_births");
            t.HistMotherMinAge = hist.Int("mother_min_age", 1, 100);
            t.HistMotherMaxAge = hist.Int("mother_max_age", t.HistMotherMinAge, 100);
            t.HistFatherMinAge = hist.Int("father_min_age", 1, 100);
            t.HistWindowSlackYears = hist.Int("window_slack_years", 0, 10);
            t.HistEarliestAfterStartMonths = hist.Int("earliest_after_start_months", 0, 120);
            hist.Done();

            Node arrivals = root.Sub("arrivals");
            t.ArrivalMinAge = arrivals.Int("min_age", 0, 100);
            Node inferred = arrivals.Sub("inferred_age");
            t.InferredAgeMale = inferred.Int("male", 0, 100);
            t.InferredAgeFemale = inferred.Int("female", 0, 100);
            t.InferredAgeBishop = inferred.Int("bishop", 0, 100);
            inferred.Done();
            arrivals.Done();

            Node naming = root.Sub("naming");
            t.NameAncestorPercent = naming.Int("ancestor_percent", 0, 100);
            t.NameLeitPercent = naming.Int("leit_percent", 0, 100);
            t.NamePoolPercent = naming.Int("pool_percent", 0, 100);
            t.NameMaxGenerations = naming.Int("max_generations", 1, 10);
            t.NameAttestedSlackYears = naming.Int("attested_slack_years", 0, 1000);
            t.NameSecondCulturePercent = naming.Int("second_culture_percent", 0, 100);
            Node weights = naming.Sub("band_weights");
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

        // Strict mapping reader: remembers the keys read, Done() rejects the rest.
        private sealed class Node
        {
            private readonly YamlMappingNode _map;
            private readonly string _file;
            private readonly string _path;
            private readonly List<string> _read = new List<string>();

            public Node(YamlMappingNode map, string file, string path)
            {
                _map = map;
                _file = file;
                _path = path;
            }

            public DemographyLoadException Error(string key, string message)
            {
                int line = (int)_map.Start.Line;
                foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
                {
                    if (kv.Key is YamlScalarNode k && k.Value == key)
                    {
                        line = (int)kv.Value.Start.Line;
                    }
                }

                return new DemographyLoadException(_file + ":" + line.ToString(CultureInfo.InvariantCulture) + ": " + _path + key + ": " + message);
            }

            public bool Has(string key) => Find(key) != null;

            public string Str(string key)
            {
                if (!(Get(key) is YamlScalarNode s) || s.Value == null)
                {
                    throw Error(key, "expected a scalar");
                }

                return s.Value;
            }

            public int Int(string key, int min, int max)
            {
                string s = Str(key);
                if (!int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) || v < min || v > max)
                {
                    throw Error(key, "expected an integer in [" + min.ToString(CultureInfo.InvariantCulture) + ", " + max.ToString(CultureInfo.InvariantCulture) + "], got '" + s + "'");
                }

                return v;
            }

            public bool Bool(string key)
            {
                string s = Str(key);
                if (s == "true")
                {
                    return true;
                }

                if (s == "false")
                {
                    return false;
                }

                throw Error(key, "expected true or false");
            }

            public Fx Fraction(string key, Fx min, Fx max)
            {
                string s = Str(key);
                Fx v;
                try
                {
                    v = Fx.Parse(s);
                }
                catch (FormatException)
                {
                    throw Error(key, "expected a decimal number, got '" + s + "'");
                }

                if (v < min || v > max)
                {
                    throw Error(key, "value " + s + " out of [" + min + ", " + max + "]");
                }

                return v;
            }

            public Node Sub(string key)
            {
                if (!(Get(key) is YamlMappingNode m))
                {
                    throw Error(key, "expected a mapping");
                }

                return new Node(m, _file, _path + key + ".");
            }

            public List<Node> List(string key)
            {
                if (!(Get(key) is YamlSequenceNode seq) || seq.Children.Count == 0)
                {
                    throw Error(key, "expected a non-empty list");
                }

                var list = new List<Node>();
                for (int i = 0; i < seq.Children.Count; i++)
                {
                    if (!(seq.Children[i] is YamlMappingNode m))
                    {
                        throw Error(key, "item " + i.ToString(CultureInfo.InvariantCulture) + " is not a mapping");
                    }

                    list.Add(new Node(m, _file, _path + key + "[" + i.ToString(CultureInfo.InvariantCulture) + "]."));
                }

                return list;
            }

            public void Done()
            {
                foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
                {
                    string k = (kv.Key as YamlScalarNode)?.Value ?? string.Empty;
                    if (!_read.Contains(k))
                    {
                        throw Error(k, "unknown key");
                    }
                }
            }

            private YamlNode Get(string key)
            {
                YamlNode? n = Find(key);
                if (n == null)
                {
                    throw Error(key, "is required");
                }

                return n;
            }

            private YamlNode? Find(string key)
            {
                foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
                {
                    if (kv.Key is YamlScalarNode k && k.Value == key)
                    {
                        if (!_read.Contains(key))
                        {
                            _read.Add(key);
                        }

                        return kv.Value;
                    }
                }

                return null;
            }
        }
    }
}
