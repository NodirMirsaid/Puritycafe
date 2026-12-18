using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.State;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>
    /// Day-0 values that the historical content does not carry (<c>balance/start_&lt;era&gt;.yaml</c>, schema
    /// <c>mk.balance.start/1</c>): starting development and control of counties, placeholder character attributes,
    /// realm government, starting retinue and treasury (11 §4.4, §10.3, §10.4). All numbers are game estimates
    /// [оценка]; development is a stand-in until <c>balance/dev_start_867.csv</c> (11 §13.6) exists.
    /// </summary>
    public sealed class StartRules
    {
        /// <summary>Era key the file applies to (matches <c>pack.yaml</c> <c>era</c>).</summary>
        public string Era { get; set; } = string.Empty;

        /// <summary>Starting control of every county, 0..100.</summary>
        public int CountyControl { get; set; } = 100;

        /// <summary>Starting development by content density class (<c>high</c>, <c>medium</c>, <c>low</c>), in that order.</summary>
        public int[] DevelopmentByDensity { get; set; } = new int[3];

        /// <summary>Per-county development overrides (content county ID → development).</summary>
        public IReadOnlyList<KeyValuePair<string, int>> DevelopmentOverrides { get; set; } = Array.Empty<KeyValuePair<string, int>>();

        /// <summary>Content terrain ID → balance terrain ID, for content terrains whose name differs in <c>terrain.csv</c>.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> TerrainAliases { get; set; } = Array.Empty<KeyValuePair<string, string>>();

        /// <summary>Placeholder value of all six skills until the content carries skills (trait_basis, RP-01).</summary>
        public int CharacterSkill { get; set; }

        /// <summary>play/fix [ИГРА]: half-width of the per-character skill spread around <see cref="CharacterSkill"/> (0 = all equal).</summary>
        public int CharacterSkillSpread { get; set; }

        /// <summary>
        /// play/fix: characters whose content death date is applied as a historical death in «Летопись» (12 §1.6.3) even
        /// though the content has no cause of death yet — the reign hand-overs the scenario rests on (17 §10). Content ids.
        /// </summary>
        public IReadOnlyList<string> HistoricalDeaths { get; set; } = Array.Empty<string>();

        /// <summary>Placeholder health of a living character, 0..10.</summary>
        public int CharacterHealth { get; set; }

        /// <summary>Placeholder fertility of a living character, 0..100.</summary>
        public int CharacterFertility { get; set; }

        /// <summary>Government (row ID of <c>governments.csv</c>) when no faith rule matches.</summary>
        public string DefaultGovernment { get; set; } = "feudal";

        /// <summary>Ruler faith → government (first match wins).</summary>
        public IReadOnlyList<KeyValuePair<string, string>> GovernmentByFaith { get; set; } = Array.Empty<KeyValuePair<string, string>>();

        /// <summary>Government by culture (play/fix: the British kingdoms of Wales, Cornwall and Strathclyde); after the faith rule.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> GovernmentByCulture { get; set; } = Array.Empty<KeyValuePair<string, string>>();

        /// <summary>Starting treasury in months of day-0 net income (МД12 proxy), by tier (index 0 = landless, 1..4 = count..emperor).</summary>
        public int[] TreasuryMonths { get; set; } = new int[5];

        /// <summary>Regiment type of the starting retinue.</summary>
        public RegimentKind RetinueRegiment { get; set; }

        /// <summary>
        /// Starting regiments by tier (index 0 = landless) [оценка]: about half the rank limit of 11 §6.6.1; trimmed at load to
        /// the top of the army corridor of 11 §10.3 (<see cref="AiBudgetRules.ArmyShareMax"/>).
        /// </summary>
        public int[] RetinueStart { get; set; } = new int[5];

        /// <summary>Economic region of counties without an override (11 §4.6, R-06).</summary>
        public EconomicRegion RegionDefault { get; set; }

        /// <summary>Per-county economic region overrides (content county ID → region).</summary>
        public IReadOnlyList<KeyValuePair<string, EconomicRegion>> RegionOverrides { get; set; } = Array.Empty<KeyValuePair<string, EconomicRegion>>();

        /// <summary>Economic region of <paramref name="countyId"/>: its override or <see cref="RegionDefault"/>.</summary>
        public EconomicRegion RegionFor(string countyId)
        {
            for (int i = 0; i < RegionOverrides.Count; i++)
            {
                if (string.Equals(RegionOverrides[i].Key, countyId, StringComparison.Ordinal))
                {
                    return RegionOverrides[i].Value;
                }
            }

            return RegionDefault;
        }

        /// <summary>Development for a density class; throws for an unknown class.</summary>
        public int DevelopmentFor(string densityClass)
        {
            switch (densityClass)
            {
                case "high": return DevelopmentByDensity[0];
                case "medium": return DevelopmentByDensity[1];
                case "low": return DevelopmentByDensity[2];
                default: throw new KeyNotFoundException("Unknown density class '" + densityClass + "'");
            }
        }

        /// <summary>Development override of a county, or null.</summary>
        public int? DevelopmentOverride(string countyId)
        {
            for (int i = 0; i < DevelopmentOverrides.Count; i++)
            {
                if (string.Equals(DevelopmentOverrides[i].Key, countyId, StringComparison.Ordinal))
                {
                    return DevelopmentOverrides[i].Value;
                }
            }

            return null;
        }

        /// <summary>Balance terrain ID for a content terrain ID (identity when no alias exists).</summary>
        public string BalanceTerrain(string contentTerrain)
        {
            for (int i = 0; i < TerrainAliases.Count; i++)
            {
                if (string.Equals(TerrainAliases[i].Key, contentTerrain, StringComparison.Ordinal))
                {
                    return TerrainAliases[i].Value;
                }
            }

            return contentTerrain;
        }

        /// <summary>Government ID for a ruler of <paramref name="faith"/>.</summary>
        public string GovernmentFor(string? faith) => GovernmentFor(faith, null);

        /// <summary>Government ID for a ruler of <paramref name="faith"/> and <paramref name="culture"/> (faith first, then culture).</summary>
        public string GovernmentFor(string? faith, string? culture)
        {
            for (int i = 0; i < GovernmentByFaith.Count; i++)
            {
                if (string.Equals(GovernmentByFaith[i].Key, faith, StringComparison.Ordinal))
                {
                    return GovernmentByFaith[i].Value;
                }
            }

            for (int i = 0; i < GovernmentByCulture.Count; i++)
            {
                if (string.Equals(GovernmentByCulture[i].Key, culture, StringComparison.Ordinal))
                {
                    return GovernmentByCulture[i].Value;
                }
            }

            return DefaultGovernment;
        }
    }

    public static partial class BalanceLoader
    {
        /// <summary>File name of the day-0 rules of <paramref name="era"/>: <c>start_&lt;era&gt;.yaml</c>.</summary>
        public static string StartFile(string era) => "start_" + era + ".yaml";

        /// <summary>Loads <c>start_&lt;era&gt;.yaml</c> from <paramref name="directory"/>.</summary>
        public static StartRules LoadStartRules(string directory, string era)
        {
            string file = StartFile(era);
            string path = Path.Combine(directory, file);
            if (!File.Exists(path))
            {
                throw new BalanceLoadException(file + ":0: day-0 rules for era '" + era + "' not found in " + directory);
            }

            StartRules rules = ParseStartRules(File.ReadAllText(path), file);
            if (!string.Equals(rules.Era, era, StringComparison.Ordinal))
            {
                throw new BalanceLoadException(file + ":0: era: expected '" + era + "', found '" + rules.Era + "'");
            }

            return rules;
        }

        /// <summary>Parses a <c>start_&lt;era&gt;.yaml</c> document (schema <c>mk.balance.start/1</c>).</summary>
        public static StartRules ParseStartRules(string yaml, string file)
        {
            var stream = new YamlStream();
            try
            {
                stream.Load(new StringReader(yaml));
            }
            catch (YamlException ex)
            {
                throw new BalanceLoadException(file + ":" + ex.Start.Line + ": YAML syntax error: " + ex.Message);
            }

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode rootMap))
            {
                throw new BalanceLoadException(file + ":1: expected one YAML mapping document");
            }

            var root = new Map(rootMap, file, string.Empty);
            if (root.Str("schema") != "mk.balance.start/1")
            {
                throw root.Error("schema", "expected 'mk.balance.start/1'");
            }

            root.Str("owner");
            root.Str("status");
            var r = new StartRules { Era = root.Str("era") };

            Map county = root.Sub("county");
            r.CountyControl = county.Int("control", 0, 100);
            Map density = county.Sub("development_by_density");
            r.DevelopmentByDensity = new[] { density.Int("high", 0, 100), density.Int("medium", 0, 100), density.Int("low", 0, 100) };
            density.Done();
            var overrides = new List<KeyValuePair<string, int>>();
            foreach (Map m in county.List("development_overrides"))
            {
                overrides.Add(new KeyValuePair<string, int>(m.Str("county"), m.Int("development", 0, 100)));
                m.Str("source");
                m.Done();
            }

            r.DevelopmentOverrides = overrides;
            var aliases = new List<KeyValuePair<string, string>>();
            foreach (Map m in county.List("terrain_aliases"))
            {
                aliases.Add(new KeyValuePair<string, string>(m.Str("content"), m.Str("balance")));
                m.Done();
            }

            r.TerrainAliases = aliases;
            r.RegionDefault = Region(county, "region_default");
            var regions = new List<KeyValuePair<string, EconomicRegion>>();
            foreach (Map m in county.List("region_overrides"))
            {
                regions.Add(new KeyValuePair<string, EconomicRegion>(m.Str("county"), Region(m, "region")));
                m.Str("source");
                m.Done();
            }

            r.RegionOverrides = regions;
            county.Done();

            Map character = root.Sub("character");
            r.CharacterSkill = character.Int("skill", 0, 30);
            r.CharacterSkillSpread = character.Has("skill_spread") ? character.Int("skill_spread", 0, 10) : 0;
            r.CharacterHealth = character.Int("health", 0, 10);
            r.CharacterFertility = character.Int("fertility", 0, 100);
            if (character.Has("historical_deaths"))
            {
                var deaths = new List<string>();
                foreach (Map m in character.List("historical_deaths"))
                {
                    deaths.Add(m.Str("character"));
                    m.Str("source");
                    m.Done();
                }

                r.HistoricalDeaths = deaths;
            }

            character.Done();

            Map realm = root.Sub("realm");
            r.DefaultGovernment = realm.Str("government_default");
            var govs = new List<KeyValuePair<string, string>>();
            foreach (Map m in realm.List("government_by_faith"))
            {
                govs.Add(new KeyValuePair<string, string>(m.Str("faith"), m.Str("government")));
                m.Str("source");
                m.Done();
            }

            r.GovernmentByFaith = govs;
            var byCulture = new List<KeyValuePair<string, string>>();
            if (realm.Has("government_by_culture"))
            {
                foreach (Map m in realm.List("government_by_culture"))
                {
                    byCulture.Add(new KeyValuePair<string, string>(m.Str("culture"), m.Str("government")));
                    m.Str("source");
                    m.Done();
                }
            }

            r.GovernmentByCulture = byCulture;
            r.TreasuryMonths = TierIntArray(realm.Sub("treasury_months"));
            string regiment = realm.Str("retinue_regiment");
            int kind = Array.IndexOf(RegimentKeys, regiment);
            if (kind < 0)
            {
                throw realm.Error("retinue_regiment", "unknown regiment '" + regiment + "'");
            }

            r.RetinueRegiment = (RegimentKind)kind;
            r.RetinueStart = TierIntArray(realm.Sub("retinue_start"));
            realm.Done();
            root.Done();
            return r;
        }

        private static EconomicRegion Region(Map m, string key)
        {
            string id = m.Str(key);
            int k = Array.IndexOf(RegionKeys, id);
            if (k < 0)
            {
                throw m.Error(key, "unknown region '" + id + "' (europe, middle_east)");
            }

            return (EconomicRegion)k;
        }
    }
}
