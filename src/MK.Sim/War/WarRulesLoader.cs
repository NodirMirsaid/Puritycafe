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

        /// <summary>Mercenary rules file (war-ext).</summary>
        public const string MercenariesFile = "mercenaries.yaml";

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
            string mercs = Path.Combine(directory, MercenariesFile);
            if (File.Exists(mercs))
            {
                rules.Mercenaries = ParseMercenaries(File.ReadAllText(mercs), MercenariesFile);
            }

            LoadAttacks(directory, rules);
            LoadUnits(directory, rules);
            LoadLine(directory, rules);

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
            w.FreeVassalConsentOpinion = levy.Int("free_vassal_consent_opinion", -100, 100);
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
            WarExtRules x = w.Ext;
            x.ConquestGovernmentMask = GovernmentMask(balance, cb, "conquest_governments");
            x.ConquestCultureMask = IndexMask(cb, "conquest_cultures", MK.Content.Validation.ReferenceData.Cultures);
            x.ConquestFaithMask = IndexMask(cb, "conquest_faiths", MK.Content.Validation.ReferenceData.Faiths);
            x.ConquestFailurePrestige = cb.NonNegative("conquest_failure_prestige");
            x.OverthrowMinTier = cb.Int("overthrow_claim_min_tier", 1, 4);
            x.RetaliationYears = cb.Int("retaliation_years", 0, 100);
            x.RetaliationPrestige = cb.NonNegative("retaliation_prestige");
            x.RetaliationTargets = cb.Int("retaliation_targets", 1, 10);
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
            ParseExt(root, w);
            root.Done();
            return w;
        }

        private static void ParseExt(Map root, WarRules w)
        {
            WarExtRules x = w.Ext;
            Map cl = root.Sub("claims");
            x.ClaimStrongGenerations = cl.Int("strong_generations", 1, 20);
            x.ClaimPrepareMonths = cl.Int("prepare_months", 0, 240);
            x.ClaimPrepareGoldPerRank = cl.NonNegative("prepare_gold_per_rank");
            x.ClaimMaxPending = cl.Int("max_pending", 1, 20);
            cl.Int("scan_months", 1, 12);
            cl.Done();

            Map al = root.Sub("alliances");
            x.AllianceMax = al.Int("max", 0, 50);
            x.AllianceTreatyBase = al.Int("treaty_base_opinion", -200, 200);
            x.CallMinOpinion = al.Int("call_min_opinion", -200, 200);
            x.RefuseOpinion = al.Int("refuse_opinion", -200, 0);
            x.RefusePrestige = al.NonNegative("refuse_prestige");
            x.RefuseOpinionYears = al.Int("refuse_opinion_years", 0, 100);
            x.MarriageDefensiveOnly = al.Int("marriage_defensive_only", 0, 1) == 1;
            al.Done();

            Map op = root.Sub("opinion");
            x.OpinionSameDynasty = op.Int("same_dynasty", -200, 200);
            x.OpinionAlliedMarriage = op.Int("allied_marriage", -200, 200);
            x.OpinionSameFaithFamily = op.Int("same_faith_family", -200, 200);
            x.OpinionOtherFaithFamily = op.Int("other_faith_family", -200, 200);
            x.OpinionSameCulture = op.Int("same_culture", -200, 200);
            x.OpinionRecentWar = op.Int("recent_war_enemy", -200, 200);
            x.AiAllianceAccept = op.Int("ai_accept_threshold", -200, 200);
            op.Done();

            Map lg = root.Sub("league");
            x.AlarmPerCounty = lg.NonNegative("alarm_per_county");
            x.AlarmPerOffensiveWar = lg.NonNegative("alarm_per_offensive_war");
            x.AlarmPerRaid = lg.NonNegative("alarm_per_raid");
            x.AlarmDecayPerYear = lg.NonNegative("alarm_decay_per_year");
            x.AlarmDecayPeaceful = lg.NonNegative("alarm_decay_peaceful");
            x.AlarmPeacefulYears = lg.Int("peaceful_years", 0, 100);
            x.LeagueThreshold = lg.NonNegative("threshold");
            x.LeagueJoinChance = lg.Fraction("join_chance");
            x.LeagueMaxMembers = lg.Int("max_members", 0, 20);
            x.LeagueAiWeight = lg.NonNegative("ai_weight");
            x.LeagueDifficultyScale = DifficultyFx(lg.Sub("difficulty_scale"));
            lg.Done();

            Map aw = root.Sub("ai_war");
            x.AiWarEnabled = aw.Int("enabled", 0, 1) == 1;
            string diff = aw.Str("difficulty");
            int di = Array.IndexOf(DifficultyKeys, diff);
            if (di < 0)
            {
                throw aw.Error("difficulty", "expected soft, normal or cruel");
            }

            w.Difficulty = (AiDifficulty)di;
            x.AiThreshold = DifficultyFx(aw.Sub("threshold"));
            x.AiEvalMonths = TierIntArray(aw.Sub("eval_months"));
            Map tp = aw.Sub("temperament");
            x.TempBase = tp.NonNegative("base");
            x.TempMartial = SignedFx(tp, "martial_per_point");
            x.TempDiplomacy = SignedFx(tp, "diplomacy_per_point");
            x.TempRaider = tp.NonNegative("raider_bonus");
            x.TempJitter = tp.NonNegative("jitter");
            x.TempMin = tp.Positive("min");
            x.TempMax = tp.Positive("max");
            tp.Done();
            x.AiAllyWeight = aw.Fraction("ally_weight");
            x.AiMinLevy = aw.Int("min_levy", 0, 1000000);
            x.AiMinGoldMonths = aw.NonNegative("min_gold_months");
            x.AiMaxAttackerWars = aw.Int("max_attacker_wars", 0, 10);
            x.AiMaxTotalWars = aw.Int("max_total_wars", 0, 10);
            x.AiCooldownMonths = aw.Int("cooldown_months", 0, 1200);
            x.AiMaxCandidates = aw.Int("max_candidates", 1, 50);
            x.AiLimitTolerance = aw.NonNegative("limit_tolerance");
            x.AiLimitByTier = TierIntArray(aw.Sub("limit_by_rank"));
            Map rv = aw.Sub("revolt");
            x.RevoltEnabled = rv.Int("enabled", 0, 1) == 1;
            x.RevoltThreshold = rv.Positive("threshold");
            x.RevoltChancePerYear = rv.Fraction("chance_per_year");
            x.RevoltMinTier = rv.Int("min_tier", 1, 4);
            rv.Done();
            x.AiPrestigeReserve = aw.NonNegative("prestige_min_reserve");
            x.AiHireMercenaries = aw.Int("hire_mercenaries", 0, 1) == 1;
            x.AiHireForecastMax = aw.Positive("hire_forecast_max");
            aw.Done();

            Map rd = root.Sub("raids");
            x.RaidsEnabled = rd.Int("enabled", 0, 1) == 1;
            x.RaidCultureMask = IndexMask(rd, "cultures", MK.Content.Validation.ReferenceData.Cultures);
            x.RaidFaithMask = IndexMask(rd, "pagan_faiths", MK.Content.Validation.ReferenceData.Faiths);
            x.RaidCustomEndYear = rd.Int("custom_end_year", 0, 3000);
            x.RaidLootMonths = rd.NonNegative("loot_months");
            x.RaidFortFactor = rd.Fraction("fort_factor");
            x.RaidImmuneFort = rd.Int("immune_fort", 1, 10);
            x.RaidMonasteryMultiplier = rd.NonNegative("monastery_multiplier");
            x.RaidRepeatMultiplier = rd.Fraction("repeat_multiplier");
            x.RaidRepeatYears = rd.Int("repeat_years", 0, 100);
            x.RaidCapacityPerMan = rd.NonNegative("capacity_per_man");
            x.RaidDaysPerCounty = rd.Int("days_per_county", 1, 365);
            x.RaidDevelopmentLoss = rd.Int("development_loss", 0, 100);
            x.RaidControlLoss = rd.Int("control_loss", 0, 100);
            x.RaidVictimOpinion = rd.Int("victim_opinion", -200, 0);
            x.RaidVictimOpinionYears = rd.Int("victim_opinion_years", 0, 100);
            x.RaidAlarm = rd.NonNegative("alarm_to_raider");
            x.RaidPrestigePer10 = rd.NonNegative("prestige_per_10_percent");
            x.RaidPrestigeCap = rd.NonNegative("prestige_cap");
            x.RaidArmyShare = rd.Fraction("army_share");
            x.RaidMinMen = rd.Int("min_men", 1, 100000);
            x.RaidMaxTargets = rd.Int("max_targets", 1, 20);
            x.RaidMaxTravelDays = rd.Positive("max_travel_days");
            x.RaidMusterDays = rd.Int("muster_days", 0, 365);
            x.RaidAiChancePerMonth = rd.Fraction("ai_chance_per_month");
            x.RaidGoldPressure = rd.Int("gold_pressure", 1, 10);
            rd.Done();

            Map dg = root.Sub("danegeld");
            x.DanegeldBase = dg.NonNegative("base");
            x.DanegeldGrowth = dg.Positive("growth");
            x.DanegeldTruceYears = dg.Int("truce_years", 0, 100);
            x.DanegeldMemoryYears = dg.Int("memory_years", 0, 200);
            x.DanegeldAiMaxGoldShare = dg.Fraction("ai_max_gold_share");
            dg.Done();
        }

        private static readonly string[] DifficultyKeys = { "soft", "normal", "cruel" };

        private static Fx[] DifficultyFx(Map m)
        {
            var r = new Fx[3];
            for (int i = 0; i < DifficultyKeys.Length; i++)
            {
                r[i] = m.NonNegative(DifficultyKeys[i]);
            }

            m.Done();
            return r;
        }

        // A number that may be negative (weights): a plain decimal with an optional leading minus.
        private static Fx SignedFx(Map m, string key)
        {
            string text = m.Str(key);
            bool neg = text.StartsWith("-", StringComparison.Ordinal);
            Fx v = ParseFx(neg ? text.Substring(1) : text, msg => m.Error(key, msg));
            return neg ? -v : v;
        }

        private static long IndexMask(Map m, string key, IReadOnlyList<string> list)
        {
            long mask = 0;
            foreach (string id in Bars(m.Str(key)))
            {
                int k = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i], id, StringComparison.Ordinal))
                    {
                        k = i;
                    }
                }

                if (k < 0)
                {
                    throw m.Error(key, "unknown id '" + id + "'");
                }

                // The masks are tested with 1L << row index (1-based, at most 62): a longer reference list needs another encoding.
                if (k + 1 > 62)
                {
                    throw m.Error(key, "id '" + id + "' is past the 62 entries a bit mask holds");
                }

                mask |= 1L << (k + 1);
            }

            return mask;
        }

        private static int GovernmentMask(BalanceTables balance, Map m, string key)
        {
            int mask = 0;
            foreach (string g in Bars(m.Str(key)))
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
                    throw m.Error(key, "unknown government '" + g + "'");
                }

                mask |= 1 << k;
            }

            return mask;
        }

        /// <summary>Parses <c>mercenaries.yaml</c> (05 §14.9, 11 §7.3): hiring rules and generic company types.</summary>
        public static MK.Sim.War.MercenaryRules ParseMercenaries(string yaml, string file)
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
            if (root.Str("schema") != "mk.balance.mercenaries/1")
            {
                throw root.Error("schema", "expected 'mk.balance.mercenaries/1'");
            }

            root.Str("owner");
            root.Str("status");
            var r = new MK.Sim.War.MercenaryRules();
            Map h = root.Sub("hire");
            r.TermYears = h.Int("term_years", 1, 20);
            r.UpfrontShare = h.NonNegative("upfront_share_of_annual_upkeep");
            r.UpkeepMultiplier = h.Positive("upkeep_multiplier");
            r.DemandPerHired = h.NonNegative("demand_per_hired");
            r.DemandCap = h.Positive("demand_cap");
            r.RenewFactor = h.NonNegative("renew_factor");
            r.RecoverMonths = h.Int("recover_months", 0, 240);
            r.UnpaidLeaveChance = h.Fraction("unpaid_leave_chance");
            r.UnpaidDefectMonths = h.Int("unpaid_defect_months", 1, 60);
            r.DebtBanStage = h.Int("debt_ban_stage", 0, 3);
            r.MusterDays = h.Int("muster_days", 0, 365);
            r.MaxDistanceDays = h.Positive("max_distance_days");
            r.RegimentsMin = h.Int("regiments_min", 1, 20);
            r.RegimentsMax = h.Int("regiments_max", r.RegimentsMin, 20);
            h.Done();
            foreach (Map g in root.List("generic"))
            {
                var def = new GenericCompanyDef
                {
                    Id = g.Str("id"),
                    NameRu = g.Str("name_ru"),
                    From = g.Int("from", 0, 3000),
                    Until = g.Int("until", 0, 3000),
                    Instances = g.Int("instances", 1, 20),
                };
                Map comp = g.Sub("composition");
                int total = 0;
                for (int k = 0; k < RegimentKeys.Length; k++)
                {
                    if (comp.Has(RegimentKeys[k]))
                    {
                        def.Composition[k] = comp.Int(RegimentKeys[k], 0, 20);
                        total += def.Composition[k];
                    }
                }

                comp.Done();
                g.Done();
                if (total < r.RegimentsMin || total > r.RegimentsMax)
                {
                    throw new BalanceLoadException(file + ":0: generic." + def.Id + ": " + total + " regiments are outside " + r.RegimentsMin + "-" + r.RegimentsMax + " (05 §14.9)");
                }

                r.Generic.Add(def);
            }

            root.Done();
            return r;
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
