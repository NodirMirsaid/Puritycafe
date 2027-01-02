using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Core;
using MK.Sim.State;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>Malformed balance data: message starts with <c>file:line:</c>.</summary>
    public sealed class BalanceLoadException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public BalanceLoadException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Loads <c>balance/economy.yaml</c>, <c>holdings.csv</c>, <c>terrain.csv</c>, <c>buildings.csv</c>
    /// and <c>governments.csv</c> (format: <c>balance/README.md</c>), and <c>war.yaml</c> when present (war-core). Strict: unknown keys and columns, missing
    /// values, a missing <c>owner</c> (ECO-01) and out-of-range numbers are errors. Numbers are parsed
    /// straight into <see cref="Fx"/> from decimal text (no floating point).
    /// </summary>
    public static partial class BalanceLoader
    {
        /// <summary>File names inside the balance directory.</summary>
        public const string EconomyFile = "economy.yaml";

        /// <summary>Holdings table.</summary>
        public const string HoldingsFile = "holdings.csv";

        /// <summary>Terrain table.</summary>
        public const string TerrainFile = "terrain.csv";

        /// <summary>Buildings table.</summary>
        public const string BuildingsFile = "buildings.csv";

        /// <summary>Governments table.</summary>
        public const string GovernmentsFile = "governments.csv";

        private static readonly string[] TierKeys = { "count", "duke", "king", "emperor" };
        private static readonly string[] PompKeys = { "proper", "modest", "splendid" };
        private static readonly string[] RegimentKeys = { "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };
        private static readonly string[] HoldingKindKeys = { "empty", "castle", "town", "temple", "hillfort", "camp" };
        private static readonly string[] CeremonyKeys = { "coronation", "royal_wedding", "funeral", "great_feast" };
        private static readonly string[] RegionKeys = { "europe", "middle_east" };

        /// <summary>Loads all tables from <paramref name="directory"/>.</summary>
        public static BalanceTables LoadDirectory(string directory)
        {
            string Read(string name) => File.ReadAllText(Path.Combine(directory, name));
            BalanceTables tables = Load(Read(EconomyFile), Read(HoldingsFile), Read(TerrainFile), Read(BuildingsFile), Read(GovernmentsFile));
            tables.Succession = Life.SuccessionLoader.LoadDirectory(directory); // succession.yaml (DYN-02), defaults when absent
            if (File.Exists(Path.Combine(directory, WarFile)))
            {
                LoadWar(directory, tables);
            }

            LoadWorks(directory, tables); // construction.yaml, innovations_867.yaml (play/sim-build); defaults when absent
            LoadRoleplay(directory, tables); // roleplay.yaml (20 §6.4); defaults when absent
            LoadPace(directory, tables); // pace.yaml (24 §2.6); required
            return tables;
        }

        /// <summary>Loads all tables from text (e.g. Unity <c>TextAsset</c>s).</summary>
        public static BalanceTables Load(string economyYaml, string holdingsCsv, string terrainCsv, string buildingsCsv, string governmentsCsv)
        {
            EconomyConstants economy = ParseEconomy(economyYaml, EconomyFile);
            var holdings = ParseHoldings(holdingsCsv, HoldingsFile);
            var terrains = ParseTerrains(terrainCsv, TerrainFile);
            var buildings = ParseBuildings(buildingsCsv, BuildingsFile);
            var governments = ParseGovernments(governmentsCsv, GovernmentsFile);

            // ai_budget.build_lines refers to buildings.csv ids.
            string[] ids = economy.AiBudget.BuildLineIds;
            var lines = new int[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                lines[i] = -1;
                for (int b = 0; b < buildings.Count; b++)
                {
                    if (string.Equals(buildings[b].Id, ids[i], StringComparison.Ordinal))
                    {
                        lines[i] = b;
                    }
                }

                if (lines[i] < 0)
                {
                    throw new BalanceLoadException(EconomyFile + ":0: ai_budget.build_lines: unknown building '" + ids[i] + "' (not in " + BuildingsFile + ")");
                }
            }

            economy.AiBudget.BuildLines = lines;
            economy.AiBudget.SpendDownLines = ResolveLines(economy.AiBudget.SpendDownLineIds, buildings, "spend_down_lines");
            return new BalanceTables(economy, holdings, terrains, buildings, governments);
        }

        private static int[] ResolveLines(string[] ids, List<BuildingDef> buildings, string key)
        {
            var lines = new int[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                lines[i] = -1;
                for (int b = 0; b < buildings.Count; b++)
                {
                    if (string.Equals(buildings[b].Id, ids[i], StringComparison.Ordinal))
                    {
                        lines[i] = b;
                    }
                }

                if (lines[i] < 0)
                {
                    throw new BalanceLoadException(EconomyFile + ":0: ai_budget." + key + ": unknown building '" + ids[i] + "' (not in " + BuildingsFile + ")");
                }
            }

            return lines;
        }

        // ------------------------------------------------------------------ economy.yaml

        /// <summary>Parses <c>economy.yaml</c>.</summary>
        public static EconomyConstants ParseEconomy(string yaml, string file)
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
            if (root.Str("schema") != "mk.balance.economy/1")
            {
                throw root.Error("schema", "expected 'mk.balance.economy/1'");
            }

            root.Str("owner");
            root.Str("status");

            var e = new EconomyConstants();
            Map taxes = root.Sub("taxes");
            e.DevelopmentTaxPerPoint = taxes.Fraction("development_tax_per_point");
            taxes.Done();

            Map domain = root.Sub("domain");
            e.StewardshipIncomePerPoint = domain.Fraction("stewardship_income_per_point");
            e.DomainLimitBase = domain.Int("limit_base", 0, 100);
            e.DomainLimitStewardshipDivisor = domain.Int("limit_stewardship_divisor", 1, 100);
            e.DomainLimitBaseMax = domain.Int("limit_base_max", 0, 100);
            e.DomainLimitRankBonus = TierIntArray(domain.Sub("limit_rank_bonus"));
            e.DomainLimitAbsoluteMax = domain.Int("limit_absolute_max", 0, 100);
            e.DomainPenaltyPerExcess = domain.Fraction("penalty_per_excess_county");
            e.DomainPenaltyFloor = domain.Fraction("penalty_floor");
            domain.Done();

            Map contract = root.Sub("vassal_contract");
            e.ContractChangePrestigeCost = contract.NonNegative("change_prestige_cost");
            e.ContractChangeCooldownYears = contract.Int("change_cooldown_years", 0, 1000);
            e.StrongHandShare = contract.Fraction("strong_hand_share");
            contract.Done();

            Map dues = root.Sub("vassal_tax_opinion");
            e.VassalTaxWarmFrom = dues.Int("warm_from", 1, 100);
            e.VassalTaxWarm = dues.NonNegative("warm");
            e.VassalTaxCool = dues.Fraction("cool");
            e.VassalTaxColdTo = dues.Int("cold_to", -100, -1);
            e.VassalTaxCold = dues.Fraction("cold");
            dues.Done();

            Map tenure = root.Sub("tenure");
            e.TenureCooldownMonths = tenure.Int("cooldown_months", 0, 1200);
            e.TenureTakeControlHit = tenure.Int("take_control_hit", 0, 100);
            tenure.Done();

            Map expenses = root.Sub("expenses");
            e.LevyUpkeepPerMan = expenses.NonNegative("levy_upkeep_per_man");
            e.RetinueUpkeep = KeyedArray(expenses.Sub("retinue_upkeep_per_regiment"), RegimentKeys);
            e.CourtRate = KeyedArray(expenses.Sub("court_rate"), PompKeys);
            e.CourtRankMultiplier = TierFxArray(expenses.Sub("court_rank_multiplier"));
            expenses.Done();

            Map prestige = root.Sub("prestige");
            e.PrestigeMonthlyByTier = TierFxArray(prestige.Sub("monthly_by_rank"));
            e.CourtPrestigePerRank = KeyedArray(prestige.Sub("court_bonus_per_rank"), PompKeys);
            prestige.Done();

            Map control = root.Sub("control");
            e.ControlMonthlyGrowth = control.Int("monthly_growth", 0, 100);
            e.ControlMax = control.Int("max", 0, 100);
            control.Done();

            Map dev = root.Sub("development");
            e.DevelopmentBaseGrowth = dev.NonNegative("base_growth");
            e.DevelopmentCapitalMultiplier = dev.NonNegative("capital_multiplier");
            var eras = new List<EraGrowth>();
            foreach (Map era in dev.List("era_multipliers"))
            {
                var g = new EraGrowth
                {
                    FromYear = era.Int("from", 1, 9999),
                    ToYear = era.Int("to", 1, 9999),
                    Europe = era.NonNegative("europe"),
                    MiddleEast = era.NonNegative("middle_east"),
                };
                if (g.ToYear < g.FromYear || (eras.Count > 0 && g.FromYear <= eras[eras.Count - 1].ToYear))
                {
                    throw era.Error("from", "eras must be ordered and must not overlap");
                }

                era.Done();
                eras.Add(g);
            }

            e.EraGrowth = eras;
            dev.Done();

            Map price = root.Sub("price_index");
            int defaultRamp = price.Int("ramp_years", 0, 100);
            var steps = new List<PriceIndexStep>();
            foreach (Map step in price.List("steps"))
            {
                var s = new PriceIndexStep
                {
                    FromYear = step.Int("from", 1, 9999),
                    Value = step.Positive("value"),
                    RampYears = step.Has("ramp_years") ? step.Int("ramp_years", 0, 100) : defaultRamp,
                };
                if (steps.Count > 0 && s.FromYear <= steps[steps.Count - 1].FromYear)
                {
                    throw step.Error("from", "steps must be in increasing year order");
                }

                step.Done();
                steps.Add(s);
            }

            if (steps.Count == 0)
            {
                throw price.Error("steps", "at least one step is required");
            }

            e.PriceIndex = steps;
            price.Done();

            Map retinue = root.Sub("retinue");
            e.RetinueLimit = TierIntArray(retinue.Sub("limit_by_rank"));
            e.RetinueHireCost = KeyedArray(retinue.Sub("hire_cost_per_regiment"), RegimentKeys);
            retinue.Done();

            Map build = root.Sub("construction");
            for (int lvl = 0; lvl < BuildingDef.MaxLevel; lvl++)
            {
                string n = (lvl + 1).ToString(CultureInfo.InvariantCulture);
                e.ConstructionCost[lvl] = build.Positive("cost_level_" + n);
                e.ConstructionMonths[lvl] = build.Int("months_level_" + n, 1, 255);
            }

            e.ConstructionStewardshipDiscount = build.Fraction("stewardship_discount_per_point");
            e.ConstructionCraftQuarterDiscount = build.Fraction("craft_quarter_discount_per_level");
            e.ConstructionMinCostShare = build.Fraction("min_cost_share");
            e.ConstructionQueue = build.Int("queue", 0, RulerRow.ConstructionSlots);
            build.Done();

            Map debt = root.Sub("debt");
            e.DebtStageDebtMd12 = debt.Positive("debt_md12");
            e.DebtStageInsolvencyMd12 = debt.Positive("insolvency_md12");
            e.DebtStageLimitMd12 = debt.Positive("limit_md12");
            if (!(e.DebtStageDebtMd12 < e.DebtStageInsolvencyMd12 && e.DebtStageInsolvencyMd12 < e.DebtStageLimitMd12))
            {
                throw debt.Error("limit_md12", "stages must increase: debt_md12 < insolvency_md12 < limit_md12");
            }

            e.DebtScaleMinGrossShare = debt.Fraction("scale_min_gross_share");
            e.Md12Months = debt.Int("md12_months", 1, 120);
            debt.Done();

            Map ceremonies = root.Sub("ceremonies");
            for (int k = 0; k < CeremonyKeys.Length; k++)
            {
                Map c = ceremonies.Sub(CeremonyKeys[k]);
                e.Ceremonies[k] = new CeremonyDef
                {
                    GoldMd12 = TierFxArray(c.Sub("gold_md12")),
                    Piety = TierFxArray(c.Sub("piety")),
                    PrestigePerRank = c.NonNegative("prestige_per_rank"),
                    PrestigeRankOffset = c.Int("prestige_rank_offset", 0, 4),
                };
                c.Done();
            }

            ceremonies.Done();

            Map ai = root.Sub("ai_budget");
            AiBudgetRules rules = e.AiBudget;
            rules.ReserveMd12 = ai.NonNegative("reserve_md12");
            rules.ConstructionShare = ai.Fraction("construction_share");
            rules.ConstructionShareHighStewardship = ai.Fraction("construction_share_high_stewardship");
            rules.HighStewardship = ai.Int("high_stewardship", 0, 30);
            rules.MaxPaybackYears = ai.Positive("max_payback_years");
            rules.BuildLineIds = ai.Str("build_lines").Split('|');
            for (int i = 0; i < rules.BuildLineIds.Length; i++)
            {
                rules.BuildLineIds[i] = rules.BuildLineIds[i].Trim();
            }

            string hire = ai.Str("hire_regiment");
            int hireKind = Array.IndexOf(RegimentKeys, hire);
            if (hireKind < 0)
            {
                throw ai.Error("hire_regiment", "unknown regiment '" + hire + "'");
            }

            rules.HireRegiment = (RegimentKind)hireKind;
            rules.ArmyShareTarget = TierFxArray(ai.Sub("army_share_target"));
            rules.ArmyShareMax = TierFxArray(ai.Sub("army_share_max"));
            rules.SplendidAboveMd12 = TierFxArray(ai.Sub("splendid_above_md12"));
            rules.SpendDownLineIds = ai.Str("spend_down_lines").Split('|');
            for (int i = 0; i < rules.SpendDownLineIds.Length; i++)
            {
                rules.SpendDownLineIds[i] = rules.SpendDownLineIds[i].Trim();
            }

            rules.FeastCooldownYears = ai.Int("feast_cooldown_years", 1, 100);
            rules.SurplusFeastAboveMd12 = ai.NonNegative("surplus_feast_above_md12");
            rules.SurplusFeastCooldownMonths = ai.Int("surplus_feast_cooldown_months", 1, 120);
            string gwTier = ai.Str("great_work_min_tier");
            int gwTierIndex = Array.IndexOf(TierKeys, gwTier);
            if (gwTierIndex < 0)
            {
                throw ai.Error("great_work_min_tier", "unknown tier '" + gwTier + "' (count, duke, king, emperor)");
            }

            rules.GreatWorkMinTier = (TitleTier)(gwTierIndex + 1);
            rules.GreatWorkReserveMd12 = ai.NonNegative("great_work_reserve_md12");
            ai.Done();

            Map gw = root.Sub("great_works");
            e.GreatWorkBuildingPrestige = gw.NonNegative("building_prestige_monthly");
            var works = new List<GreatWorkDef>();
            foreach (Map w in gw.List("works"))
            {
                string county = w.Str("county");
                string faith = w.Str("faith");
                var def = new GreatWorkDef
                {
                    Id = w.Str("id"),
                    NameRu = w.Str("name_ru"),
                    County = county == "-" ? string.Empty : county,
                    FaithPrefix = faith == "any" ? string.Empty : faith,
                    AvailableFrom = w.Int("available_from", 1, 9999),
                    Cost = w.Positive("cost"),
                    Phases = w.Int("phases", 1, 10),
                    YearsPerPhase = w.Int("years_per_phase", 1, 100),
                    PrestigeMonthly = w.NonNegative("prestige_monthly"),
                    PietyMonthly = w.NonNegative("piety_monthly"),
                };
                w.Str("source");
                for (int i = 0; i < works.Count; i++)
                {
                    if (string.Equals(works[i].Id, def.Id, StringComparison.Ordinal))
                    {
                        throw w.Error("id", "duplicate great work '" + def.Id + "'");
                    }
                }

                w.Done();
                works.Add(def);
            }

            e.GreatWorks = works;
            gw.Done();

            Map merc = root.Sub("mercenaries");
            e.Mercenaries = new MercenaryRules
            {
                UpkeepMultiplier = merc.Positive("upkeep_multiplier"),
                DemandStep = merc.NonNegative("demand_step"),
                DemandMax = merc.Positive("demand_max"),
                HireMonths = merc.Int("hire_months", 0, 120),
                MaxContractMonths = merc.Int("max_contract_months", 1, 1200),
                RenewalShare = merc.Fraction("renewal_share"),
                MaxDebtStage = (DebtStage)merc.Int("max_debt_stage", 0, 4),
            };
            merc.Done();
            root.Done();
            return e;
        }

        private static int[] TierIntArray(Map m)
        {
            var r = new int[5];
            for (int i = 0; i < TierKeys.Length; i++)
            {
                r[i + 1] = m.Int(TierKeys[i], 0, 100);
            }

            m.Done();
            return r;
        }

        private static Fx[] TierFxArray(Map m)
        {
            var r = new Fx[5];
            for (int i = 0; i < TierKeys.Length; i++)
            {
                r[i + 1] = m.NonNegative(TierKeys[i]);
            }

            m.Done();
            return r;
        }

        private static Fx[] KeyedArray(Map m, string[] keys)
        {
            var r = new Fx[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                r[i] = m.NonNegative(keys[i]);
            }

            m.Done();
            return r;
        }

        // ------------------------------------------------------------------ CSV tables

        /// <summary>Parses <c>holdings.csv</c>.</summary>
        public static List<HoldingTypeDef> ParseHoldings(string csv, string file)
        {
            var t = new Csv(csv, file, "id", "tax", "levy", "building_slots", "piety_to_owner", "owner", "source");
            var list = new List<HoldingTypeDef>();
            var seen = new bool[HoldingKindKeys.Length];
            for (int r = 0; r < t.RowCount; r++)
            {
                string id = t.Str(r, "id");
                int kind = Array.IndexOf(HoldingKindKeys, id);
                if (kind <= 0)
                {
                    throw t.Error(r, "id", "unknown holding kind '" + id + "' (castle, town, temple, hillfort, camp)");
                }

                if (seen[kind])
                {
                    throw t.Error(r, "id", "duplicate holding kind '" + id + "'");
                }

                seen[kind] = true;
                list.Add(new HoldingTypeDef
                {
                    Id = id,
                    Kind = (HoldingKind)kind,
                    Tax = t.NonNegative(r, "tax"),
                    Levy = t.Int(r, "levy", 0, 100000),
                    BuildingSlots = t.Int(r, "building_slots", 0, HoldingRow.BuildingSlots),
                    PietyToOwner = t.NonNegative(r, "piety_to_owner"),
                });
            }

            for (int k = 1; k < seen.Length; k++)
            {
                if (!seen[k])
                {
                    throw new BalanceLoadException(file + ":1: missing holding kind '" + HoldingKindKeys[k] + "'");
                }
            }

            return list;
        }

        /// <summary>Parses <c>terrain.csv</c>.</summary>
        public static List<TerrainDef> ParseTerrains(string csv, string file)
        {
            var t = new Csv(csv, file, "index", "id", "tax", "levy", "supply", "dev_limit", "dev_growth", "build_cost", "owner", "source");
            var list = new List<TerrainDef>();
            for (int r = 0; r < t.RowCount; r++)
            {
                t.CheckIndex(r, list.Count);
                list.Add(new TerrainDef
                {
                    Id = t.UniqueId(r, list, x => x.Id),
                    Tax = t.NonNegative(r, "tax"),
                    Levy = t.NonNegative(r, "levy"),
                    Supply = t.NonNegative(r, "supply"),
                    DevelopmentLimit = t.Int(r, "dev_limit", 0, 100),
                    DevelopmentGrowth = t.NonNegative(r, "dev_growth"),
                    BuildCost = t.NonNegative(r, "build_cost"),
                });
            }

            t.RequireRows(1, byte.MaxValue + 1);
            return list;
        }

        /// <summary>Parses <c>buildings.csv</c>.</summary>
        public static List<BuildingDef> ParseBuildings(string csv, string file)
        {
            var t = new Csv(
                csv,
                file,
                "index", "id", "holdings", "tax_applies_to",
                "tax_flat_1", "tax_flat_2", "tax_flat_3", "tax_flat_4",
                "tax_pct_1", "tax_pct_2", "tax_pct_3", "tax_pct_4",
                "dev_growth_per_level", "limited_max_level", "owner", "source");
            var list = new List<BuildingDef>();
            for (int r = 0; r < t.RowCount; r++)
            {
                t.CheckIndex(r, list.Count);
                var b = new BuildingDef
                {
                    Id = t.UniqueId(r, list, x => x.Id),
                    BuildableMask = t.KindMask(r, "holdings", HoldingKindKeys),
                    TaxMask = t.KindMask(r, "tax_applies_to", HoldingKindKeys),
                    DevelopmentGrowthPerLevel = t.NonNegative(r, "dev_growth_per_level"),
                    LimitedMaxLevel = t.Int(r, "limited_max_level", 0, BuildingDef.MaxLevel),
                };
                for (int lvl = 0; lvl < BuildingDef.MaxLevel; lvl++)
                {
                    string n = (lvl + 1).ToString(CultureInfo.InvariantCulture);
                    b.TaxFlat[lvl] = t.NonNegative(r, "tax_flat_" + n);
                    b.TaxPercent[lvl] = t.NonNegative(r, "tax_pct_" + n);
                }

                if ((b.TaxMask & ~b.BuildableMask) != 0)
                {
                    throw t.Error(r, "tax_applies_to", "must be a subset of 'holdings'");
                }

                list.Add(b);
            }

            t.RequireRows(0, byte.MaxValue + 1);
            return list;
        }

        /// <summary>Parses <c>governments.csv</c>.</summary>
        public static List<GovernmentDef> ParseGovernments(string csv, string file)
        {
            var t = new Csv(csv, file, "index", "id", "vassal_tax_treasury", "vassal_tax_balance", "vassal_tax_banners", "court_min", "max_building_level", "retinue_gold_mult", "owner", "source");
            var list = new List<GovernmentDef>();
            for (int r = 0; r < t.RowCount; r++)
            {
                t.CheckIndex(r, list.Count);
                var g = new GovernmentDef
                {
                    Id = t.UniqueId(r, list, x => x.Id),
                    RetinueGoldMultiplier = t.NonNegative(r, "retinue_gold_mult"),
                    MaxBuildingLevel = t.Int(r, "max_building_level", 0, BuildingDef.MaxLevel),
                };
                string court = t.Str(r, "court_min");
                int pomp = Array.IndexOf(PompKeys, court);
                if (pomp < 0)
                {
                    throw t.Error(r, "court_min", "unknown court level '" + court + "' (modest, proper, splendid)");
                }

                g.CourtMinimum = (CourtPomp)pomp;
                g.VassalTax[(int)VassalContract.Treasury] = t.Fraction(r, "vassal_tax_treasury");
                g.VassalTax[(int)VassalContract.Balance] = t.Fraction(r, "vassal_tax_balance");
                g.VassalTax[(int)VassalContract.Banners] = t.Fraction(r, "vassal_tax_banners");
                list.Add(g);
            }

            t.RequireRows(1, byte.MaxValue + 1);
            return list;
        }

        // ------------------------------------------------------------------ helpers

        private static Fx ParseFx(string text, Func<string, Exception> error)
        {
            if (!Fx.TryParse(text, out Fx v))
            {
                throw error("'" + text + "' is not a decimal number");
            }

            return v;
        }

        private static int ParseInt(string text, int min, int max, Func<string, Exception> error)
        {
            if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v))
            {
                throw error("'" + text + "' is not an integer");
            }

            if (v < min || v > max)
            {
                throw error(v + " is out of range [" + min + ", " + max + "]");
            }

            return v;
        }

        private static Fx CheckRange(Fx v, Fx min, Fx? max, Func<string, Exception> error)
        {
            if (v < min || (max.HasValue && v > max.Value))
            {
                throw error(v + " is out of range");
            }

            return v;
        }

        /// <summary>Strict reader over a YAML mapping: tracks used keys so that <see cref="Done"/> can reject unknown ones.</summary>
        private sealed class Map
        {
            private readonly YamlMappingNode _node;
            private readonly string _file;
            private readonly string _path;
            private readonly List<string> _used = new List<string>();

            public Map(YamlMappingNode node, string file, string path)
            {
                _node = node;
                _file = file;
                _path = path;
            }

            public bool Has(string key) => _node.Children.ContainsKey(new YamlScalarNode(key));

            public BalanceLoadException Error(string key, string message)
            {
                YamlNode? n = Find(key);
                long line = n != null ? n.Start.Line : _node.Start.Line;
                return new BalanceLoadException(_file + ":" + line + ": " + Path(key) + ": " + message);
            }

            public string Str(string key)
            {
                YamlNode n = Req(key);
                if (!(n is YamlScalarNode s) || string.IsNullOrEmpty(s.Value))
                {
                    throw Error(key, "expected a non-empty scalar");
                }

                return s.Value!;
            }

            public int Int(string key, int min, int max) => ParseInt(Str(key), min, max, m => Error(key, m));

            public Fx NonNegative(string key) => CheckRange(ParseFx(Str(key), m => Error(key, m)), Fx.Zero, null, m => Error(key, m));

            public Fx Positive(string key)
            {
                Fx v = NonNegative(key);
                if (v == Fx.Zero)
                {
                    throw Error(key, "must be positive");
                }

                return v;
            }

            public Fx Fraction(string key) => CheckRange(ParseFx(Str(key), m => Error(key, m)), Fx.Zero, Fx.One, m => Error(key, m));

            public Map Sub(string key)
            {
                if (!(Req(key) is YamlMappingNode m))
                {
                    throw Error(key, "expected a mapping");
                }

                return new Map(m, _file, Path(key));
            }

            public List<Map> List(string key)
            {
                if (!(Req(key) is YamlSequenceNode seq))
                {
                    throw Error(key, "expected a list");
                }

                var r = new List<Map>();
                for (int i = 0; i < seq.Children.Count; i++)
                {
                    if (!(seq.Children[i] is YamlMappingNode m))
                    {
                        throw new BalanceLoadException(_file + ":" + seq.Children[i].Start.Line + ": " + Path(key) + "[" + i + "]: expected a mapping");
                    }

                    r.Add(new Map(m, _file, Path(key) + "[" + i + "]"));
                }

                return r;
            }

            /// <summary>A flow or block list of non-empty scalars (<c>[clash, melee]</c>); may be empty.</summary>
            public string[] Strs(string key)
            {
                if (!(Req(key) is YamlSequenceNode seq))
                {
                    throw Error(key, "expected a list");
                }

                var r = new string[seq.Children.Count];
                for (int i = 0; i < r.Length; i++)
                {
                    if (!(seq.Children[i] is YamlScalarNode s) || string.IsNullOrEmpty(s.Value))
                    {
                        throw new BalanceLoadException(_file + ":" + seq.Children[i].Start.Line + ": " + Path(key) + "[" + i + "]: expected a non-empty scalar");
                    }

                    r[i] = s.Value!;
                }

                return r;
            }

            /// <summary>A list of integers, each within the range.</summary>
            public int[] Ints(string key, int min, int max)
            {
                string[] s = Strs(key);
                var r = new int[s.Length];
                for (int i = 0; i < s.Length; i++)
                {
                    int at = i;
                    r[i] = ParseInt(s[i], min, max, m => Error(key, "[" + at + "]: " + m));
                }

                return r;
            }

            /// <summary>The scalar keys of the mapping in file order (for mappings keyed by ids).</summary>
            public List<string> Keys()
            {
                var keys = new List<string>();
                foreach (KeyValuePair<YamlNode, YamlNode> pair in _node.Children)
                {
                    if (!(pair.Key is YamlScalarNode s) || string.IsNullOrEmpty(s.Value))
                    {
                        throw new BalanceLoadException(_file + ":" + pair.Key.Start.Line + ": " + _path + ": expected scalar keys");
                    }

                    keys.Add(s.Value!);
                }

                return keys;
            }

            /// <summary><c>true</c> or <c>false</c>.</summary>
            public bool Bool(string key)
            {
                string v = Str(key);
                if (v != "true" && v != "false")
                {
                    throw Error(key, "expected true or false");
                }

                return v == "true";
            }

            /// <summary>Rejects keys that were never read.</summary>
            public void Done()
            {
                foreach (KeyValuePair<YamlNode, YamlNode> pair in _node.Children)
                {
                    string k = pair.Key is YamlScalarNode s ? s.Value ?? string.Empty : string.Empty;
                    if (!_used.Contains(k))
                    {
                        throw new BalanceLoadException(_file + ":" + pair.Key.Start.Line + ": " + Path(k) + ": unknown key");
                    }
                }
            }

            private string Path(string key) => _path.Length == 0 ? key : _path + "." + key;

            private YamlNode? Find(string key)
            {
                return _node.Children.TryGetValue(new YamlScalarNode(key), out YamlNode? v) ? v : null;
            }

            private YamlNode Req(string key)
            {
                YamlNode? n = Find(key);
                if (n == null)
                {
                    throw new BalanceLoadException(_file + ":" + _node.Start.Line + ": " + Path(key) + ": required key is missing");
                }

                _used.Add(key);
                return n;
            }
        }

        /// <summary>
        /// Minimal strict CSV: header row with exactly the expected columns (any order), comma separator, no
        /// quoting, blank lines and lines starting with <c>#</c> ignored, cells trimmed.
        /// </summary>
        private sealed class Csv
        {
            private readonly string _file;
            private readonly string[] _header;
            private readonly List<string[]> _rows = new List<string[]>();
            private readonly List<int> _lines = new List<int>();

            public Csv(string text, string file, params string[] columns)
            {
                _file = file;
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                string[]? header = null;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#')
                    {
                        continue;
                    }

                    if (line.IndexOf('"') >= 0)
                    {
                        throw new BalanceLoadException(file + ":" + (i + 1) + ": quotes are not supported");
                    }

                    string[] cells = line.Split(',');
                    for (int c = 0; c < cells.Length; c++)
                    {
                        cells[c] = cells[c].Trim();
                    }

                    if (header == null)
                    {
                        header = cells;
                        continue;
                    }

                    if (cells.Length != header.Length)
                    {
                        throw new BalanceLoadException(file + ":" + (i + 1) + ": expected " + header.Length + " cells, got " + cells.Length);
                    }

                    _rows.Add(cells);
                    _lines.Add(i + 1);
                }

                if (header == null)
                {
                    throw new BalanceLoadException(file + ":1: missing header row");
                }

                foreach (string c in columns)
                {
                    if (Array.IndexOf(header, c) < 0)
                    {
                        throw new BalanceLoadException(file + ":1: missing column '" + c + "'");
                    }
                }

                foreach (string h in header)
                {
                    if (Array.IndexOf(columns, h) < 0)
                    {
                        throw new BalanceLoadException(file + ":1: unknown column '" + h + "'");
                    }
                }

                _header = header;
                for (int r = 0; r < _rows.Count; r++)
                {
                    Str(r, "owner"); // ECO-01: owner on every row
                }
            }

            public int RowCount => _rows.Count;

            public BalanceLoadException Error(int row, string column, string message)
                => new BalanceLoadException(_file + ":" + _lines[row] + ": " + column + ": " + message);

            public string Str(int row, string column)
            {
                string v = _rows[row][Array.IndexOf(_header, column)];
                if (v.Length == 0)
                {
                    throw Error(row, column, "empty value");
                }

                return v;
            }

            public int Int(int row, string column, int min, int max) => ParseInt(Str(row, column), min, max, m => Error(row, column, m));

            public Fx NonNegative(int row, string column)
                => CheckRange(ParseFx(Str(row, column), m => Error(row, column, m)), Fx.Zero, null, m => Error(row, column, m));

            public Fx Fraction(int row, string column)
                => CheckRange(ParseFx(Str(row, column), m => Error(row, column, m)), Fx.Zero, Fx.One, m => Error(row, column, m));

            public void CheckIndex(int row, int expected)
            {
                if (Int(row, "index", 0, int.MaxValue) != expected)
                {
                    throw Error(row, "index", "indexes must be 0, 1, 2... in file order (expected " + expected + ")");
                }
            }

            public string UniqueId<T>(int row, List<T> previous, Func<T, string> key)
            {
                string id = Str(row, "id");
                foreach (T p in previous)
                {
                    if (key(p) == id)
                    {
                        throw Error(row, "id", "duplicate id '" + id + "'");
                    }
                }

                return id;
            }

            public int KindMask(int row, string column, string[] kinds)
            {
                string v = Str(row, column);
                if (v == "none")
                {
                    return 0;
                }

                if (v == "any")
                {
                    int all = 0;
                    for (int k = 1; k < kinds.Length; k++)
                    {
                        all |= 1 << k;
                    }

                    return all;
                }

                int mask = 0;
                foreach (string part in v.Split('|'))
                {
                    int k = Array.IndexOf(kinds, part.Trim());
                    if (k <= 0)
                    {
                        throw Error(row, column, "unknown holding kind '" + part + "'");
                    }

                    mask |= 1 << k;
                }

                return mask;
            }

            public void RequireRows(int min, int max)
            {
                if (_rows.Count < min || _rows.Count > max)
                {
                    throw new BalanceLoadException(_file + ":1: expected " + min + ".." + max + " rows, got " + _rows.Count);
                }
            }
        }
    }
}
