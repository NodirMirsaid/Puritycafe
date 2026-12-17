using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.State;
using MK.Sim.War;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/war.yaml</c> (war-core): same strict rules as <c>economy.yaml</c>.</summary>
    public static partial class BalanceLoader
    {
        /// <summary>War constants file.</summary>
        public const string WarFile = "war.yaml";

        private static readonly string[] UnitKeys = { "levy", "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };
        private static readonly string[] ContractKeys = { "balance", "treasury", "banners" };

        /// <summary>
        /// Loads <c>war.yaml</c> from <paramref name="directory"/> and attaches it to <paramref name="balance"/>
        /// (<see cref="BalanceTables.War"/>). Terrain and government ids are resolved against the loaded tables.
        /// </summary>
        public static WarRules LoadWar(string directory, BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            WarRules rules = ParseWar(File.ReadAllText(Path.Combine(directory, WarFile)), WarFile, balance);
            balance.AttachWar(rules);
            return rules;
        }

        /// <summary>Parses <c>war.yaml</c> text; <paramref name="balance"/> resolves terrain and government ids.</summary>
        public static WarRules ParseWar(string yaml, string file, BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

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
            if (root.Str("schema") != "mk.balance.war/1")
            {
                throw root.Error("schema", "expected 'mk.balance.war/1'");
            }

            root.Str("owner");
            root.Str("status");
            var w = new WarRules();

            Map levy = root.Sub("levy");
            Map share = levy.Sub("vassal_share_by_contract");
            for (int i = 0; i < ContractKeys.Length; i++)
            {
                w.VassalLevyShare[i] = share.Fraction(ContractKeys[i]);
            }

            share.Done();
            w.LevyDevelopmentPerPoint = levy.NonNegative("development_per_point");
            w.MusterPoints = levy.Int("muster_points", 1, 10);
            w.MusterDaysMin = levy.Int("muster_days_min", 0, 365);
            w.MusterDaysMax = levy.Int("muster_days_max", w.MusterDaysMin, 365);
            w.LevyReplenishPerMonth = levy.Fraction("replenish_per_month");
            w.LevyScatteredShare = levy.Fraction("scattered_share");
            w.LevyScatteredReturnMonths = levy.Int("scattered_return_months", 0, 120);
            levy.Done();

            Map maa = root.Sub("men_at_arms");
            w.RegimentSize = maa.Int("regiment_size", 1, 10000);
            w.MenAtArmsReinforcePerMonth = maa.Fraction("reinforce_per_month");
            Map types = maa.Sub("types");
            for (int u = 0; u < UnitKeys.Length; u++)
            {
                Map t = types.Sub(UnitKeys[u]);
                w.Units[u] = new UnitStats
                {
                    Attack = t.NonNegative("attack"),
                    Defense = t.NonNegative("defense"),
                    Pursuit = t.NonNegative("pursuit"),
                    Screen = t.NonNegative("screen"),
                };
                t.Done();
            }

            types.Done();
            foreach (Map c in maa.List("counters"))
            {
                int unit = KeyIndex(c, "unit", UnitKeys);
                int versus = KeyIndex(c, "versus", UnitKeys);
                w.Counters[unit, versus] = c.Positive("factor");
                c.Done();
            }

            maa.Done();

            Map kn = root.Sub("knights");
            w.KnightSlots = TierIntArray(kn.Sub("slots_by_rank"));
            w.KnightProwessPower = kn.NonNegative("prowess_power");
            w.KnightMinAge = kn.Int("min_age", 0, 100);
            w.KnightDeathWin = kn.Fraction("death_win");
            w.KnightDeathLoss = kn.Fraction("death_loss");
            w.KnightWoundMultiplier = kn.Int("wound_multiplier", 0, 100);
            w.KnightWoundHealth = kn.NonNegative("wound_health");
            kn.Done();

            Map cmd = root.Sub("commander");
            w.CommanderAdvantageCap = cmd.Int("advantage_cap", 0, 100);
            w.CommanderMinAge = cmd.Int("min_age", 0, 100);
            w.CommanderDeathLoss = cmd.Fraction("death_loss");
            w.CommanderCaptureLoss = cmd.Fraction("capture_loss");
            w.CommanderWoundLoss = cmd.Fraction("wound_loss");
            w.CommanderWoundHealth = cmd.NonNegative("wound_health");
            cmd.Done();

            Map mv = root.Sub("movement");
            w.Travel = ReadTravel(mv);
            w.SeaCostPer100Men = mv.NonNegative("sea_cost_per_100_men");
            mv.Done();

            Map sup = root.Sub("supply");
            w.SupplyBase = sup.NonNegative("base");
            w.SupplyPerDevelopment = sup.NonNegative("per_development");
            foreach (string m in Bars(sup.Str("winter_months")))
            {
                int month = ParseInt(m, 1, 12, msg => sup.Error("winter_months", msg));
                w.WinterMonthMask |= 1 << month;
            }

            w.WinterMultiplier = sup.Fraction("winter_multiplier");
            foreach (string r in Bars(sup.Str("winter_regions")))
            {
                int k = Array.IndexOf(RegionKeys, r);
                if (k < 0)
                {
                    throw sup.Error("winter_regions", "unknown region '" + r + "'");
                }

                w.WinterRegionMask |= 1 << k;
            }

            w.AttritionPerStep = sup.Fraction("attrition_per_step");
            w.AttritionExcessStep = sup.Positive("excess_step");
            sup.Done();

            Map bt = root.Sub("battle");
            w.AdvantageFactor = bt.Fraction("advantage_factor");
            w.MinAdvantageMultiplier = bt.Positive("min_factor");
            w.TerrainDefense = new int[balance.Terrains.Count];
            Map td = bt.Sub("terrain_defense");
            for (int i = 0; i < balance.Terrains.Count; i++)
            {
                if (td.Has(balance.Terrains[i].Id))
                {
                    w.TerrainDefense[i] = td.Int(balance.Terrains[i].Id, 0, 100);
                }
            }

            td.Done();
            w.RiverCrossingPenalty = bt.Int("river_crossing_penalty", 0, 100);
            w.FortAdvantagePerLevel = bt.Int("fort_per_level", 0, 100);
            w.RandomR = bt.Fraction("random_r");
            w.ClashDays = bt.Int("clash_days", 0, 100);
            w.MeleeMaxDays = bt.Int("melee_max_days", 0, 100);
            w.PursuitDays = bt.Int("pursuit_days", 0, 100);
            w.LoserLossesMin = bt.Fraction("loser_losses_min");
            w.LoserLossesMax = bt.Fraction("loser_losses_max");
            w.PursuitPer10 = bt.Fraction("pursuit_per_10");
            w.LoserLossesCap = bt.Fraction("loser_losses_cap");
            w.WinnerLossesMin = bt.Fraction("winner_losses_min");
            w.WinnerLossesMax = bt.Fraction("winner_losses_max");
            w.RoutDestroyRatio = bt.Fraction("rout_destroy_ratio");
            w.VictoryPrestigeMin = bt.NonNegative("prestige_min");
            w.VictoryPrestigeMax = bt.NonNegative("prestige_max");
            w.VictoryPrestigePerMan = bt.NonNegative("prestige_per_enemy_man");
            bt.Done();
            if (w.LoserLossesMax < w.LoserLossesMin || w.WinnerLossesMax < w.WinnerLossesMin || w.LoserLossesCap < w.LoserLossesMax)
            {
                throw new BalanceLoadException(file + ":0: battle: losses must satisfy min ≤ max ≤ cap");
            }

            Map sg = root.Sub("siege");
            w.SiegeBaseDays = sg.Positive("base_days");
            w.SiegeReferenceMen = sg.Int("reference_men", 1, 1000000);
            w.SiegeMinMen = sg.Int("min_men", 1, 1000000);
            w.SiegeEnginesFactor = sg.Fraction("engines_factor");
            w.SiegeMartialFactor = sg.Fraction("martial_factor");
            w.BaseFortLevel = sg.Int("base_fort_level", 0, 10);
            w.GarrisonPerFortLevel = sg.Int("garrison_per_fort_level", 0, 100000);
            w.SiegeMinRatio = sg.NonNegative("min_ratio");
            w.ForkMinFortLevel = sg.Int("fork_min_fort_level", 0, 10);
            w.ForkProgress = sg.Fraction("fork_progress");
            w.AssaultRatio = sg.NonNegative("assault_ratio");
            w.AssaultLossesMin = sg.Fraction("assault_losses_min");
            w.AssaultLossesMax = sg.Fraction("assault_losses_max");
            w.BribePerLevel = sg.NonNegative("bribe_per_level");
            w.BribeDevelopmentDivisor = sg.Int("bribe_development_divisor", 1, 1000);
            w.BribeBase = sg.NonNegative("bribe_base");
            w.BribeChance = sg.Fraction("bribe_chance");
            w.BribeFailProgress = sg.Fraction("bribe_fail_progress");
            w.LootMonths = sg.Int("loot_months", 0, 120);
            sg.Done();

            Map ws = root.Sub("war_score");
            w.ScoreBattleCap = ws.NonNegative("battle_cap");
            w.ScoreTargetMin = ws.NonNegative("target_county_min");
            w.ScoreTargetMax = ws.NonNegative("target_county_max");
            w.ScoreOtherMin = ws.NonNegative("other_county_min");
            w.ScoreOtherMax = ws.NonNegative("other_county_max");
            w.ScoreHoldPerMonth = ws.NonNegative("hold_per_month");
            w.ScoreHoldCap = ws.NonNegative("hold_cap");
            w.ScoreCaptureRuler = ws.NonNegative("capture_ruler");
            w.ScoreCaptureHeir = ws.NonNegative("capture_heir");
            w.ScoreEnforce = ws.Positive("enforce");
            w.ScoreOffer = ws.NonNegative("offer");
            ws.Done();

            Map pc = root.Sub("peace");
            w.TruceYears = pc.Int("truce_years", 0, 100);
            w.ConquestControl = pc.Int("conquest_control", 0, 100);
            w.AiEnforceThreshold = pc.NonNegative("ai_enforce_threshold");
            w.AiWhiteThreshold = pc.NonNegative("ai_white_threshold");
            w.AiExhaustionPerMonth = pc.NonNegative("ai_exhaustion_per_month");
            w.AiExhaustionCap = pc.NonNegative("ai_exhaustion_cap");
            w.AiWhiteAfterMonths = pc.Int("ai_white_after_months", 0, 1200);
            w.AiWhiteMaxScore = pc.NonNegative("ai_white_max_score");
            w.RansomMonths = pc.Int("ransom_months", 0, 240);
            w.RansomRank = TierFxArray(pc.Sub("ransom_rank"));
            w.RansomRuler = pc.NonNegative("ransom_ruler");
            w.RansomHeir = pc.NonNegative("ransom_heir");
            w.RansomOther = pc.NonNegative("ransom_other");
            pc.Done();

            Map cb = root.Sub("casus_belli");
            w.CbClaimPrestigePerRank = cb.NonNegative("claim_prestige_per_rank");
            w.CbDeJurePrestige = cb.NonNegative("de_jure_prestige");
            w.CbHolyWarPiety = cb.NonNegative("holy_war_piety");
            w.CbConquestPrestige = cb.NonNegative("conquest_prestige");
            w.CbSubjugationPrestige = cb.NonNegative("subjugation_prestige");
            w.CbSubjugationSizeRatio = cb.Int("subjugation_size_ratio", 1, 100);
            var govIds = new List<string>();
            foreach (string g in Bars(cb.Str("subjugation_governments")))
            {
                int k = -1;
                for (int i = 0; i < balance.Governments.Count; i++)
                {
                    if (string.Equals(balance.Governments[i].Id, g, StringComparison.Ordinal))
                    {
                        k = i;
                    }
                }

                if (k < 0 || k > 30)
                {
                    throw cb.Error("subjugation_governments", "unknown government '" + g + "' (not in " + GovernmentsFile + ")");
                }

                w.CbSubjugationGovernmentMask |= 1 << k;
                govIds.Add(g);
            }

            w.CbSubjugationGovernmentIds = govIds.ToArray();
            cb.Done();

            Map ai = root.Sub("ai");
            w.AiReplanDays = ai.Int("replan_days", 1, 365);
            w.AiAttackMinChance = ai.Fraction("attack_min_chance");
            w.AiRetreatMaxChance = ai.Fraction("retreat_max_chance");
            w.AiDefendMinChance = ai.Fraction("defend_min_chance");
            w.AiGroups = ai.Int("groups", 1, 3);
            w.AiRaiseMinShare = ai.Fraction("raise_min_share");
            w.AiBribeGoldRatio = ai.NonNegative("bribe_gold_ratio");
            ai.Done();
            root.Done();
            return w;
        }

        private static int KeyIndex(Map m, string key, string[] keys)
        {
            string v = m.Str(key);
            int i = Array.IndexOf(keys, v);
            if (i < 0)
            {
                throw m.Error(key, "unknown value '" + v + "'");
            }

            return i;
        }

        private static string[] Bars(string text)
        {
            string[] parts = text.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = parts[i].Trim();
            }

            return parts;
        }

        private static MK.Sim.Map.TravelTimes ReadTravel(Map m) => new MK.Sim.Map.TravelTimes
        {
            LandOpen = m.Positive("land_open_days"),
            LandBroken = m.Positive("land_broken_days"),
            LandRough = m.Positive("land_rough_days"),
            RoadFactor = m.Positive("road_factor"),
            SeaStrait = m.Positive("sea_strait_days"),
            SeaShort = m.Positive("sea_short_days"),
            SeaOpen = m.Positive("sea_open_days"),
        };
    }
}
