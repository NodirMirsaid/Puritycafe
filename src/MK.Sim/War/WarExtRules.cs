using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>AI difficulty (05 §23): sets the war declaration threshold (14.10) and the league strength (11 §11.5).</summary>
    public enum AiDifficulty : byte
    {
        /// <summary>Мягкий.</summary>
        Soft = 0,

        /// <summary>Обычный.</summary>
        Normal = 1,

        /// <summary>Жестокий.</summary>
        Cruel = 2,
    }

    /// <summary>Generic mercenary company type of <c>mercenaries.yaml</c> [ИГРА]: no people, no historical anchor.</summary>
    public sealed class GenericCompanyDef
    {
        /// <summary>Type id (snake_case).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>First year of existence.</summary>
        public int From { get; set; }

        /// <summary>Last year of existence.</summary>
        public int Until { get; set; }

        /// <summary>Number of instances on the market.</summary>
        public int Instances { get; set; }

        /// <summary>Regiments by <see cref="MK.Sim.State.RegimentKind"/>.</summary>
        public int[] Composition { get; set; } = new int[6];
    }

    /// <summary>Hiring rules of mercenaries (<c>balance/mercenaries.yaml</c>, 05 §14.9, 11 §7.3).</summary>
    public sealed class MercenaryRules
    {
        /// <summary>Contract term in years.</summary>
        public int TermYears { get; set; }

        /// <summary>Upfront price as a share of the annual base upkeep of the regiments.</summary>
        public Fx UpfrontShare { get; set; }

        /// <summary>Upkeep multiplier over the retinue rate.</summary>
        public Fx UpkeepMultiplier { get; set; }

        /// <summary>Demand growth per hired company of the region.</summary>
        public Fx DemandPerHired { get; set; }

        /// <summary>Cap of the whole demand factor <c>Спрос</c> (11 §7.3: ≤ 1,5).</summary>
        public Fx DemandCap { get; set; }

        /// <summary>Renewal price factor.</summary>
        public Fx RenewFactor { get; set; }

        /// <summary>Months after a service before a company is free again.</summary>
        public int RecoverMonths { get; set; }

        /// <summary>Chance to leave after an unpaid month.</summary>
        public Fx UnpaidLeaveChance { get; set; }

        /// <summary>Unpaid months in a row after which the company defects.</summary>
        public int UnpaidDefectMonths { get; set; }

        /// <summary>Debt stage (<see cref="MK.Sim.State.DebtStage"/> as number) from which hiring is banned.</summary>
        public int DebtBanStage { get; set; }

        /// <summary>Days until a hired company with an off-map origin stands in the hirer's capital.</summary>
        public int MusterDays { get; set; }

        /// <summary>Longest march of a company from its base to the hirer's capital, days.</summary>
        public Fx MaxDistanceDays { get; set; }

        /// <summary>Fewest regiments of a company.</summary>
        public int RegimentsMin { get; set; }

        /// <summary>Most regiments of a company.</summary>
        public int RegimentsMax { get; set; }

        /// <summary>Generic company types.</summary>
        public List<GenericCompanyDef> Generic { get; } = new List<GenericCompanyDef>();
    }

    /// <summary>Numbers of the war extension (<c>war.yaml</c> sections claims, alliances, opinion, league, ai_war, raids, danegeld; casus belli additions).</summary>
    public sealed class WarExtRules
    {
        // ---- casus belli additions

        /// <summary>Governments (bit mask of <c>governments.csv</c> rows) with the conqueror custom.</summary>
        public int ConquestGovernmentMask { get; set; }

        /// <summary>Cultures (1-based <see cref="MK.Content.Validation.ReferenceData.Cultures"/> index bit mask) with the conqueror custom.</summary>
        public long ConquestCultureMask { get; set; }

        /// <summary>Faiths (1-based index bit mask) with the conqueror custom.</summary>
        public long ConquestFaithMask { get; set; }

        /// <summary>Extra prestige lost when a conquest war is lost.</summary>
        public Fx ConquestFailurePrestige { get; set; }

        /// <summary>Lowest tier of the liege's title for the overthrow claim.</summary>
        public int OverthrowMinTier { get; set; }

        /// <summary>Years the retaliation casus belli lasts.</summary>
        public int RetaliationYears { get; set; }

        /// <summary>Prestige cost of a retaliation war.</summary>
        public Fx RetaliationPrestige { get; set; }

        /// <summary>Goal counties of a retaliation war.</summary>
        public int RetaliationTargets { get; set; }

        // ---- claims

        /// <summary>Generations a strong claim passes down before it weakens.</summary>
        public int ClaimStrongGenerations { get; set; }

        /// <summary>Months to prepare a claim.</summary>
        public int ClaimPrepareMonths { get; set; }

        /// <summary>Gold per title rank to prepare a claim (× price index).</summary>
        public Fx ClaimPrepareGoldPerRank { get; set; }

        /// <summary>Claims a ruler can prepare at once.</summary>
        public int ClaimMaxPending { get; set; }

        // ---- alliances and opinion

        /// <summary>Alliance limit.</summary>
        public int AllianceMax { get; set; }

        /// <summary>Opinion base of a treaty proposal.</summary>
        public int AllianceTreatyBase { get; set; }

        /// <summary>Opinion needed to answer a call to arms.</summary>
        public int CallMinOpinion { get; set; }

        /// <summary>Opinion penalty for refusing a call.</summary>
        public int RefuseOpinion { get; set; }

        /// <summary>Prestige lost for refusing a call.</summary>
        public Fx RefusePrestige { get; set; }

        /// <summary>Years the refusal penalty lasts.</summary>
        public int RefuseOpinionYears { get; set; }

        /// <summary>Marriage alliances call only in defence.</summary>
        public bool MarriageDefensiveOnly { get; set; }

        /// <summary>Opinion: same dynasty.</summary>
        public int OpinionSameDynasty { get; set; }

        /// <summary>Opinion: allied by marriage.</summary>
        public int OpinionAlliedMarriage { get; set; }

        /// <summary>Opinion: same faith family.</summary>
        public int OpinionSameFaithFamily { get; set; }

        /// <summary>Opinion: other faith family.</summary>
        public int OpinionOtherFaithFamily { get; set; }

        /// <summary>Opinion: same culture.</summary>
        public int OpinionSameCulture { get; set; }

        /// <summary>Opinion: enemy of a recent war (truce).</summary>
        public int OpinionRecentWar { get; set; }

        /// <summary>Opinion needed by an AI to accept an alliance proposal.</summary>
        public int AiAllianceAccept { get; set; }

        // ---- alarm and leagues

        /// <summary>Alarm per county taken.</summary>
        public Fx AlarmPerCounty { get; set; }

        /// <summary>Alarm per offensive war.</summary>
        public Fx AlarmPerOffensiveWar { get; set; }

        /// <summary>Alarm per raid.</summary>
        public Fx AlarmPerRaid { get; set; }

        /// <summary>Alarm decay per year.</summary>
        public Fx AlarmDecayPerYear { get; set; }

        /// <summary>Alarm decay per year after a peaceful decade.</summary>
        public Fx AlarmDecayPeaceful { get; set; }

        /// <summary>Years without an offensive war that count as peaceful.</summary>
        public int AlarmPeacefulYears { get; set; }

        /// <summary>Alarm at which neighbours league against an aggressor.</summary>
        public Fx LeagueThreshold { get; set; }

        /// <summary>League join chance.</summary>
        public Fx LeagueJoinChance { get; set; }

        /// <summary>League size limit.</summary>
        public int LeagueMaxMembers { get; set; }

        /// <summary>Weight of the potential league in an AI attacker's estimate.</summary>
        public Fx LeagueAiWeight { get; set; }

        /// <summary>League scale by <see cref="AiDifficulty"/>.</summary>
        public Fx[] LeagueDifficultyScale { get; set; } = new Fx[3];

        // ---- AI war

        /// <summary>The AI declares wars.</summary>
        public bool AiWarEnabled { get; set; }

        /// <summary>Threshold of the estimate by <see cref="AiDifficulty"/>.</summary>
        public Fx[] AiThreshold { get; set; } = new Fx[3];

        /// <summary>Evaluation period in months by title tier (0..4).</summary>
        public int[] AiEvalMonths { get; set; } = new int[5];

        /// <summary>Temperament: base.</summary>
        public Fx TempBase { get; set; }

        /// <summary>Temperament: per martial point over 10.</summary>
        public Fx TempMartial { get; set; }

        /// <summary>Temperament: per diplomacy point over 10.</summary>
        public Fx TempDiplomacy { get; set; }

        /// <summary>Temperament: raider culture or pagan.</summary>
        public Fx TempRaider { get; set; }

        /// <summary>Temperament: jitter.</summary>
        public Fx TempJitter { get; set; }

        /// <summary>Temperament: lowest.</summary>
        public Fx TempMin { get; set; }

        /// <summary>Temperament: highest.</summary>
        public Fx TempMax { get; set; }

        /// <summary>Share of allies' strength in the estimate.</summary>
        public Fx AiAllyWeight { get; set; }

        /// <summary>Weakest levy that dares to attack.</summary>
        public int AiMinLevy { get; set; }

        /// <summary>Treasury in months of МД12 required.</summary>
        public Fx AiMinGoldMonths { get; set; }

        /// <summary>Offensive wars at a time.</summary>
        public int AiMaxAttackerWars { get; set; }

        /// <summary>Wars at a time of any kind.</summary>
        public int AiMaxTotalWars { get; set; }

        /// <summary>Pause in months after a declaration.</summary>
        public int AiCooldownMonths { get; set; }

        /// <summary>Neighbours judged per evaluation.</summary>
        public int AiMaxCandidates { get; set; }

        /// <summary>Tolerance over the management limit.</summary>
        public Fx AiLimitTolerance { get; set; }

        /// <summary>Management limit by tier (0..4).</summary>
        public int[] AiLimitByTier { get; set; } = new int[5];

        /// <summary>Vassal revolt hook on.</summary>
        public bool RevoltEnabled { get; set; }

        /// <summary>Revolt threshold.</summary>
        public Fx RevoltThreshold { get; set; }

        /// <summary>Revolt chance per year.</summary>
        public Fx RevoltChancePerYear { get; set; }

        /// <summary>Lowest tier of a rebel.</summary>
        public int RevoltMinTier { get; set; }

        /// <summary>Prestige reserve after the cost.</summary>
        public Fx AiPrestigeReserve { get; set; }

        /// <summary>The AI hires mercenaries.</summary>
        public bool AiHireMercenaries { get; set; }

        /// <summary>Hires when own/enemy strength is at most this.</summary>
        public Fx AiHireForecastMax { get; set; }

        // ---- raids and danegeld

        /// <summary>Raids on.</summary>
        public bool RaidsEnabled { get; set; }

        /// <summary>Raider cultures (bit mask of 1-based culture index).</summary>
        public long RaidCultureMask { get; set; }

        /// <summary>Pagan faiths (bit mask of 1-based faith index).</summary>
        public long RaidFaithMask { get; set; }

        /// <summary>Last year of the sea-raid custom for non-pagan raiders.</summary>
        public int RaidCustomEndYear { get; set; }

        /// <summary>Loot in months of county income.</summary>
        public Fx RaidLootMonths { get; set; }

        /// <summary>Loot reduction per fort level.</summary>
        public Fx RaidFortFactor { get; set; }

        /// <summary>Fort level that makes a county immune.</summary>
        public int RaidImmuneFort { get; set; }

        /// <summary>Monastery multiplier.</summary>
        public Fx RaidMonasteryMultiplier { get; set; }

        /// <summary>Repeat raid multiplier.</summary>
        public Fx RaidRepeatMultiplier { get; set; }

        /// <summary>Years a raided county counts as devastated.</summary>
        public int RaidRepeatYears { get; set; }

        /// <summary>Loot capacity per man.</summary>
        public Fx RaidCapacityPerMan { get; set; }

        /// <summary>Days of plunder per county.</summary>
        public int RaidDaysPerCounty { get; set; }

        /// <summary>Development lost by the victim.</summary>
        public int RaidDevelopmentLoss { get; set; }

        /// <summary>Control lost by the victim.</summary>
        public int RaidControlLoss { get; set; }

        /// <summary>Opinion of the victim towards the raider.</summary>
        public int RaidVictimOpinion { get; set; }

        /// <summary>Years the victim's opinion penalty lasts.</summary>
        public int RaidVictimOpinionYears { get; set; }

        /// <summary>Alarm of the raider.</summary>
        public Fx RaidAlarm { get; set; }

        /// <summary>Prestige per 10 % of the raider's МД12 looted, times rank.</summary>
        public Fx RaidPrestigePer10 { get; set; }

        /// <summary>Prestige cap per raid.</summary>
        public Fx RaidPrestigeCap { get; set; }

        /// <summary>Share of available levy sent.</summary>
        public Fx RaidArmyShare { get; set; }

        /// <summary>Smallest raiding army.</summary>
        public int RaidMinMen { get; set; }

        /// <summary>Counties per raid.</summary>
        public int RaidMaxTargets { get; set; }

        /// <summary>Longest march from the capital, days.</summary>
        public Fx RaidMaxTravelDays { get; set; }

        /// <summary>Muster days.</summary>
        public int RaidMusterDays { get; set; }

        /// <summary>AI chance per month to start a raid.</summary>
        public Fx RaidAiChancePerMonth { get; set; }

        /// <summary>Multiplier of the AI chance when the treasury is thin.</summary>
        public int RaidGoldPressure { get; set; }

        /// <summary>Danegeld base multiplier of МД12.</summary>
        public Fx DanegeldBase { get; set; }

        /// <summary>Danegeld growth per payment.</summary>
        public Fx DanegeldGrowth { get; set; }

        /// <summary>Years of the raid truce after a payment.</summary>
        public int DanegeldTruceYears { get; set; }

        /// <summary>Years a paid danegeld is remembered for the ×1,5 escalation (≥ the truce; 11 §7.4).</summary>
        public int DanegeldMemoryYears { get; set; } = 30;

        /// <summary>The AI pays when the sum is at most this share of its gold.</summary>
        public Fx DanegeldAiMaxGoldShare { get; set; }
    }
}
