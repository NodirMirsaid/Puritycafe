using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.State;
using MK.Sim.Works;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/construction.yaml</c> and <c>balance/innovations_867.yaml</c> (16 §1, 17 §8, play/sim-build).</summary>
    public static partial class BalanceLoader
    {
        /// <summary>Construction, burh, era and council rules.</summary>
        public const string ConstructionFile = "construction.yaml";

        /// <summary>Innovations of the slice 867–899.</summary>
        public const string InnovationsFile = "innovations_867.yaml";

        private static readonly string[] RequireTagKeys = { "none", "river", "water", "plains_hills", "burh_site", "mint_site", "town_walls_2" };

        /// <summary>
        /// Loads <c>construction.yaml</c> (and <c>innovations_867.yaml</c> when present) from <paramref name="directory"/> into
        /// <see cref="BalanceTables.Works"/>. Without the construction file the tables keep <see cref="WorksRules.Default"/>.
        /// </summary>
        public static void LoadWorks(string directory, BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            string file = Path.Combine(directory, ConstructionFile);
            if (!File.Exists(file))
            {
                return;
            }

            string inn = Path.Combine(directory, InnovationsFile);
            string? innText = File.Exists(inn) ? File.ReadAllText(inn) : null;
            balance.Works = ParseWorks(File.ReadAllText(file), innText, balance);
        }

        /// <summary>Parses the construction rules and (optionally) the innovations; line ids are resolved against <paramref name="balance"/>.</summary>
        public static WorksRules ParseWorks(string constructionYaml, string? innovationsYaml, BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            var rules = new WorksRules();
            if (innovationsYaml != null)
            {
                rules.Innovations = ParseInnovations(innovationsYaml, InnovationsFile);
            }

            Map root = Root(constructionYaml, ConstructionFile);
            root.Str("schema");
            root.Str("owner");
            root.Str("status");

            Map pay = root.Sub("payment");
            rules.DepositShare = pay.Fraction("deposit_share");
            rules.CancelRefundShare = pay.Fraction("cancel_refund_share");
            rules.PlanSize = pay.Int("plan_size", 0, 10);
            rules.AutomationReserveMd12 = pay.NonNegative("automation_reserve_md12");
            rules.RomanWallsDiscount = pay.Fraction("roman_walls_discount");
            rules.AiMaxNewPerMonth = pay.Int("ai_max_new_per_month", 0, 3);
            pay.Done();

            Map stalls = root.Sub("stalls");
            rules.RaidStallDays = stalls.Int("raid_days", 0, 3650);
            rules.SiegeStalls = string.Equals(stalls.Str("siege"), "true", StringComparison.Ordinal);
            stalls.Done();

            Map small = root.Sub("small_works");
            rules.SmallWorksQueue = small.Int("queue", 0, 20);
            rules.SmallWorksAiReserveMd12 = small.NonNegative("ai_reserve_md12");
            rules.SmallWorksAiMaxPerMonth = small.Int("ai_max_new_per_month", 0, 10);
            rules.SmallWorksAiFear = small.NonNegative("ai_fear");
            small.Done();

            Map slots = root.Sub("slots");
            rules.MinSlots = slots.Int("min_slots", 1, CountyRow.HoldingSlots);
            rules.Slot4Development = slots.Int("slot_4_development", 0, 100);
            rules.Slot5Development = slots.Int("slot_5_development", 0, 100);
            slots.Done();

            Map found = root.Sub("founding");
            ReadFounding(found, "castle", HoldingKind.Castle, rules);
            ReadFounding(found, "town", HoldingKind.Town, rules);
            ReadFounding(found, "temple", HoldingKind.Temple, rules);
            found.Done();

            Map burh = root.Sub("burh");
            rules.BurhGameScale = burh.NonNegative("game_scale");
            rules.BurhUpkeepPerMan = burh.NonNegative("upkeep_per_man");
            rules.BurhCenterHides = burh.Int("center_hides", 0, 10000);
            rules.BurhFieldLevyShare = burh.Fraction("field_levy_share");
            rules.BurhProtectedCompleteness = burh.Fraction("protected_completeness");
            rules.BurhProtectedLoot = burh.Fraction("protected_loot");
            rules.BurhProtectedEnemySupply = burh.Fraction("protected_enemy_supply");
            burh.Done();

            Map fort = root.Sub("fortification");
            rules.RomanTownU = fort.NonNegative("roman_town_u");
            rules.TownGarrisonPerU = fort.Int("town_garrison_per_u", 0, 10000);
            rules.SiegeBaseDays = fort.Positive("siege_base_days");
            rules.SiegeMinU = fort.NonNegative("siege_min_u");
            rules.SiegeReferenceMen = fort.Int("siege_reference_men", 1, 1000000);
            rules.SiegeMinMen = fort.Int("siege_min_men", 1, 1000000);
            rules.SiegeEnginesFactor = fort.Fraction("siege_engines_factor");
            rules.SiegeMartialFactor = fort.Fraction("siege_martial_factor");
            rules.OccupyDaysNoWalls = fort.Int("occupy_days_no_walls", 0, 365);
            fort.Done();

            int lastFrom = int.MinValue;
            foreach (Map e in root.List("eras"))
            {
                var era = new EraDef
                {
                    Era = e.Int("era", 1, 9),
                    From = e.Int("from", 1, 9999),
                    DevelopmentLimit = e.Int("dev_limit", 0, 100),
                    MaxLevel = e.Int("max_level", 1, BuildingDef.MaxLevel),
                };
                if (era.From <= lastFrom)
                {
                    throw e.Error("from", "eras must be in ascending order of 'from'");
                }

                lastFrom = era.From;
                rules.Eras.Add(era);
                e.Done();
            }

            Map dev = root.Sub("development");
            rules.SpreadPerNeighbour = dev.NonNegative("spread_per_neighbour");
            rules.SpreadGap = dev.Int("spread_gap", 0, 100);
            dev.Done();

            Map c = root.Sub("council");
            rules.Council = new CouncilRules
            {
                MinAge = c.Int("min_age", 0, 100),
                MinSkill = c.Int("min_skill", 0, 30),
                TreasurerDevelopPerPoint = c.NonNegative("treasurer_develop_per_point"),
                TreasurerTaxPerPoint = c.NonNegative("treasurer_tax_per_point"),
                MarshalGarrisonPct = c.NonNegative("marshal_garrison_pct"),
                MarshalSiegeSlow = c.Fraction("marshal_siege_slow"),
                MarshalLevyPct = c.NonNegative("marshal_levy_pct"),
                SpymasterSpotIntrigue = c.Int("spymaster_spot_intrigue", 0, 30),
                ChaplainPietyPer5 = c.NonNegative("chaplain_piety_per_5"),
            };
            c.Done();

            rules.Lines = new LineSlice?[balance.Buildings.Count];
            foreach (Map l in root.List("lines"))
            {
                string id = l.Str("id");
                int line = -1;
                for (int b = 0; b < balance.Buildings.Count; b++)
                {
                    if (string.Equals(balance.Buildings[b].Id, id, StringComparison.Ordinal))
                    {
                        line = b;
                    }
                }

                if (line < 0)
                {
                    throw l.Error("id", "unknown building line '" + id + "' (not in " + BuildingsFile + ")");
                }

                if (rules.Lines[line] != null)
                {
                    throw l.Error("id", "duplicate line '" + id + "'");
                }

                var slice = new LineSlice { Id = id, NameRu = l.Str("name_ru") };
                var levels = new List<LevelSlice>();
                foreach (Map lv in l.List("levels"))
                {
                    levels.Add(ReadLevel(lv, rules.Innovations));
                }

                if (levels.Count > BuildingDef.MaxLevel)
                {
                    throw l.Error("levels", "at most " + BuildingDef.MaxLevel + " levels");
                }

                slice.Levels = levels.ToArray();
                rules.Lines[line] = slice;
                l.Done();
            }

            rules.MintMaxPerRealm = root.Int("mint_max_per_realm", 0, 10);
            rules.MintExtraShare = root.Fraction("mint_extra_share");
            root.Done();

            rules.WallsLine = LineIndex(balance, "walls");
            rules.TownWallsLine = LineIndex(balance, "town_walls");
            rules.MintLine = LineIndex(balance, "mint");
            rules.MarketLine = LineIndex(balance, "market");
            rules.SchoolLine = LineIndex(balance, "school");
            return rules;
        }

        /// <summary>Parses <c>innovations_867.yaml</c>.</summary>
        public static InnovationTable ParseInnovations(string yaml, string file)
        {
            Map root = Root(yaml, file);
            root.Str("schema");
            root.Str("owner");
            root.Str("status");
            var t = new InnovationTable
            {
                TrackedCultures = SplitList(root.Str("tracked_cultures")),
                StartYear = root.Int("start_year", 1, 9999),
                InitiativeMult = root.Positive("initiative_mult"),
                DevPerPoint = root.NonNegative("dev_per_point"),
                DevReference = root.Int("dev_reference", 0, 100),
            };
            foreach (Map m in root.List("innovations"))
            {
                string id = m.Str("id");
                if (t.IndexOf(id) >= 0)
                {
                    throw m.Error("id", "duplicate innovation '" + id + "'");
                }

                var d = new InnovationDef
                {
                    Id = id,
                    NameRu = m.Str("name_ru"),
                    Start = CheckRange(ParseFx(m.Str("start"), x => m.Error("start", x)), Fx.Zero, Fx.Hundred, x => m.Error("start", x)),
                    ExpectedYear = m.Int("expected_year", t.StartYear, 9999),
                };
                string others = m.Str("others");
                if (others != "known" && others != "locked")
                {
                    throw m.Error("others", "expected 'known' or 'locked'");
                }

                d.OthersKnown = others == "known";
                if (d.Start < Fx.Hundred && d.ExpectedYear <= t.StartYear)
                {
                    throw m.Error("expected_year", "an innovation in progress needs an expected year after " + t.StartYear);
                }

                m.Str("source");
                t.Defs.Add(d);
                m.Done();
            }

            root.Done();
            return t;
        }

        private static void ReadFounding(Map found, string key, HoldingKind kind, WorksRules rules)
        {
            Map f = found.Sub(key);
            rules.Founding[(int)kind] = new FoundingDef
            {
                Cost = f.Positive("cost"),
                Months = f.Int("months", 1, 120),
                MinDevelopment = f.Int("min_development", 0, 100),
            };
            f.Done();
        }

        private static LevelSlice ReadLevel(Map m, InnovationTable innovations)
        {
            var s = new LevelSlice { NameRu = m.Str("name_ru") };
            if (m.Has("requires"))
            {
                string inn = m.Str("requires");
                s.RequiresInnovation = innovations.IndexOf(inn);
                if (s.RequiresInnovation < 0)
                {
                    throw m.Error("requires", "unknown innovation '" + inn + "' (not in " + InnovationsFile + ")");
                }
            }

            if (m.Has("requires_tag"))
            {
                int tag = Array.IndexOf(RequireTagKeys, m.Str("requires_tag"));
                if (tag < 0)
                {
                    throw m.Error("requires_tag", "unknown tag (expected " + string.Join("|", RequireTagKeys) + ")");
                }

                s.RequiresTag = (RequireTag)tag;
            }

            s.FortU = OptFx(m, "fort_u", Fx.Zero);
            s.Burh = OptBool(m, "burh");
            s.Bridge = OptBool(m, "bridge");
            s.Garrison = m.Has("garrison") ? m.Int("garrison", 0, 100000) : 0;
            s.LevyPct = OptFx(m, "levy_pct", Fx.Zero);
            s.LevyRegen = OptFx(m, "levy_regen", Fx.Zero);
            s.RegimentsCap = OptFx(m, "regiments_cap", Fx.Zero);
            s.MarchSpeedPct = OptFx(m, "march_speed_pct", Fx.Zero);
            s.Supply = m.Has("supply") ? m.Int("supply", 0, 100000) : 0;
            s.Piety = OptFx(m, "piety", Fx.Zero);
            s.CrossingMult = OptFx(m, "crossing_mult", Fx.One);
            s.RaidSpot = OptFx(m, "raid_spot", Fx.Zero);
            s.RaidDevLossMult = OptFx(m, "raid_dev_loss_mult", Fx.One);
            s.SiegeDevLossMult = OptFx(m, "siege_dev_loss_mult", Fx.One);
            s.DomainIncomePct = OptFx(m, "domain_income_pct", Fx.Zero);
            s.InnovationPct = OptFx(m, "innovation_pct", Fx.Zero);
            m.Done();
            return s;
        }

        private static Fx OptFx(Map m, string key, Fx fallback) => m.Has(key) ? m.NonNegative(key) : fallback;

        private static bool OptBool(Map m, string key)
        {
            if (!m.Has(key))
            {
                return false;
            }

            string v = m.Str(key);
            if (v != "true" && v != "false")
            {
                throw m.Error(key, "expected true or false");
            }

            return v == "true";
        }

        private static int LineIndex(BalanceTables b, string id)
        {
            for (int i = 0; i < b.Buildings.Count; i++)
            {
                if (string.Equals(b.Buildings[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private static string[] SplitList(string flow)
        {
            string s = flow.Trim();
            if (s.StartsWith("[", StringComparison.Ordinal) && s.EndsWith("]", StringComparison.Ordinal))
            {
                s = s.Substring(1, s.Length - 2);
            }

            string[] parts = s.Split(new[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = parts[i].Trim();
            }

            return parts;
        }

        private static Map Root(string yaml, string file)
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

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode node))
            {
                throw new BalanceLoadException(file + ":1: expected one YAML document with a mapping at the root");
            }

            return new Map(node, file, string.Empty);
        }
    }
}
