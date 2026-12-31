using System;
using MK.Core;
using MK.Sim.Map;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Unit classes of a battle line: the levy (index 0) and the six men-at-arms types (index = <see cref="RegimentKind"/> + 1).
    /// </summary>
    public static class UnitClass
    {
        /// <summary>Number of unit classes.</summary>
        public const int Count = 7;

        /// <summary>The levy (ополчение).</summary>
        public const int Levy = 0;

        /// <summary>Index of a men-at-arms type.</summary>
        public static int Of(RegimentKind kind) => (int)kind + 1;

        /// <summary>Men-at-arms type of a unit index (1..6).</summary>
        public static RegimentKind Kind(int unit) => (RegimentKind)(unit - 1);
    }

    /// <summary>Battle stats of a unit class (05 §14.1–§14.2): per 100 men.</summary>
    public sealed class UnitStats
    {
        /// <summary>Натиск.</summary>
        public Fx Attack { get; set; }

        /// <summary>Стойкость.</summary>
        public Fx Defense { get; set; }

        /// <summary>Преследование.</summary>
        public Fx Pursuit { get; set; }

        /// <summary>Прикрытие.</summary>
        public Fx Screen { get; set; }
    }

    /// <summary>
    /// All numbers of the war system (<c>balance/war.yaml</c>, 05 §14, 11 §2.3, §7). Loaded by
    /// <see cref="Balance.BalanceLoader.ParseWar"/>; immutable after loading; not part of the world hash.
    /// Arrays indexed by tier are 0..4 (0 = landless).
    /// </summary>
    public sealed class WarRules
    {
        /// <summary>Vassal levy share by <see cref="VassalContract"/> (05 §11.2).</summary>
        public Fx[] VassalLevyShare { get; set; } = new Fx[3];

        /// <summary>Opinion of the liege from which a free vassal sends men and serves in the field (20 §9.5).</summary>
        public int FreeVassalConsentOpinion { get; set; } = 25;

        /// <summary>Levy bonus per development point (05 §14.1: 1 %).</summary>
        public Fx LevyDevelopmentPerPoint { get; set; }

        /// <summary>Muster points (capital + largest counties), 05 §14.1.</summary>
        public int MusterPoints { get; set; }

        /// <summary>Shortest muster time in days.</summary>
        public int MusterDaysMin { get; set; }

        /// <summary>Longest muster time in days.</summary>
        public int MusterDaysMax { get; set; }

        /// <summary>Levy replenishment per month as a share of the full levy.</summary>
        public Fx LevyReplenishPerMonth { get; set; }

        /// <summary>Share of levy losses that are scattered and come back.</summary>
        public Fx LevyScatteredShare { get; set; }

        /// <summary>Months until scattered levy returns.</summary>
        public int LevyScatteredReturnMonths { get; set; }

        /// <summary>Men per regiment (100).</summary>
        public int RegimentSize { get; set; }

        /// <summary>Men-at-arms replenishment per month as a share of the full strength.</summary>
        public Fx MenAtArmsReinforcePerMonth { get; set; }

        /// <summary>Stats by unit class (<see cref="UnitClass"/>).</summary>
        public UnitStats[] Units { get; set; } = new UnitStats[UnitClass.Count];

        /// <summary>Counter factor <c>[unit, versus]</c> (1 when neutral).</summary>
        public Fx[,] Counters { get; set; } = NeutralCounters();

        /// <summary>Knight slots by tier (05 §14.3).</summary>
        public int[] KnightSlots { get; set; } = new int[5];

        /// <summary>Power per point of prowess (10).</summary>
        public Fx KnightProwessPower { get; set; }

        /// <summary>Minimum age of a knight.</summary>
        public int KnightMinAge { get; set; }

        /// <summary>Knight death chance after a won battle.</summary>
        public Fx KnightDeathWin { get; set; }

        /// <summary>Knight death chance after a lost battle.</summary>
        public Fx KnightDeathLoss { get; set; }

        /// <summary>Wound chance = death chance × this.</summary>
        public int KnightWoundMultiplier { get; set; }

        /// <summary>Health lost by a wounded knight.</summary>
        public Fx KnightWoundHealth { get; set; }

        /// <summary>Cap of the commander martial difference (±15).</summary>
        public int CommanderAdvantageCap { get; set; }

        /// <summary>Minimum age of a commander.</summary>
        public int CommanderMinAge { get; set; }

        /// <summary>Death chance of a losing commander.</summary>
        public Fx CommanderDeathLoss { get; set; }

        /// <summary>Capture chance of a losing commander.</summary>
        public Fx CommanderCaptureLoss { get; set; }

        /// <summary>Wound chance of a losing commander.</summary>
        public Fx CommanderWoundLoss { get; set; }

        /// <summary>Health lost by a wounded commander.</summary>
        public Fx CommanderWoundHealth { get; set; }

        /// <summary>Travel times of the county graph (05 §14.5).</summary>
        public TravelTimes Travel { get; set; } = new TravelTimes();

        /// <summary>Gold per 100 men of a sea crossing.</summary>
        public Fx SeaCostPer100Men { get; set; }

        /// <summary>Supply base (11 §2.3: 2000).</summary>
        public Fx SupplyBase { get; set; }

        /// <summary>Supply per development point (60).</summary>
        public Fx SupplyPerDevelopment { get; set; }

        /// <summary>Winter months, bit <c>1 &lt;&lt; month</c>.</summary>
        public int WinterMonthMask { get; set; }

        /// <summary>Winter supply multiplier in the northern zone (0.5).</summary>
        public Fx WinterMultiplier { get; set; }

        /// <summary>Economic regions that form the northern zone, bit <c>1 &lt;&lt; region</c>.</summary>
        public int WinterRegionMask { get; set; }

        /// <summary>Attrition per month per excess step (0.02).</summary>
        public Fx AttritionPerStep { get; set; }

        /// <summary>Excess step as a share of the limit (0.5).</summary>
        public Fx AttritionExcessStep { get; set; }

        /// <summary>Advantage factor (0.04).</summary>
        public Fx AdvantageFactor { get; set; }

        /// <summary>Lowest value of <c>1 + factor × A</c>.</summary>
        public Fx MinAdvantageMultiplier { get; set; }

        /// <summary>Defence advantage by terrain index (<c>terrain.csv</c> order).</summary>
        public int[] TerrainDefense { get; set; } = Array.Empty<int>();

        /// <summary>Attacker's penalty for a river crossing (5).</summary>
        public int RiverCrossingPenalty { get; set; }

        /// <summary>Defence advantage per fort level (2).</summary>
        public int FortAdvantagePerLevel { get; set; }

        /// <summary>Random spread of R (±0.10).</summary>
        public Fx RandomR { get; set; }

        /// <summary>Clash phase days (3).</summary>
        public int ClashDays { get; set; }

        /// <summary>Longest melee phase (20 days).</summary>
        public int MeleeMaxDays { get; set; }

        /// <summary>Pursuit phase days (2).</summary>
        public int PursuitDays { get; set; }

        /// <summary>Loser casualties, minimum share.</summary>
        public Fx LoserLossesMin { get; set; }

        /// <summary>Loser casualties, maximum share before pursuit.</summary>
        public Fx LoserLossesMax { get; set; }

        /// <summary>Extra loser casualties per 10 pursuit points.</summary>
        public Fx PursuitPer10 { get; set; }

        /// <summary>Cap of loser casualties.</summary>
        public Fx LoserLossesCap { get; set; }

        /// <summary>Winner casualties, minimum share.</summary>
        public Fx WinnerLossesMin { get; set; }

        /// <summary>Winner casualties, maximum share.</summary>
        public Fx WinnerLossesMax { get; set; }

        /// <summary>
        /// A beaten army left with fewer men than this share of the winners' remaining men is destroyed ([ИГРА]: routed
        /// remnants do not survive to block sieges and draw endless pursuits).
        /// </summary>
        public Fx RoutDestroyRatio { get; set; }

        /// <summary>Lowest prestige of a victory.</summary>
        public Fx VictoryPrestigeMin { get; set; }

        /// <summary>Highest prestige of a victory.</summary>
        public Fx VictoryPrestigeMax { get; set; }

        /// <summary>Victory prestige per enemy man lost.</summary>
        public Fx VictoryPrestigePerMan { get; set; }

        /// <summary>Siege base days (45).</summary>
        public Fx SiegeBaseDays { get; set; }

        /// <summary>Siege reference men (1000).</summary>
        public int SiegeReferenceMen { get; set; }

        /// <summary>Siege minimum men in the formula (500).</summary>
        public int SiegeMinMen { get; set; }

        /// <summary>Siege engines factor (0.25).</summary>
        public Fx SiegeEnginesFactor { get; set; }

        /// <summary>Siege martial factor per point (0.01).</summary>
        public Fx SiegeMartialFactor { get; set; }

        /// <summary>Fort level of a county with a castle, hillfort or town when <see cref="CountyRow.FortLevel"/> is 0.</summary>
        public int BaseFortLevel { get; set; }

        /// <summary>Garrison per fort level when <see cref="CountyRow.Garrison"/> is 0.</summary>
        public int GarrisonPerFortLevel { get; set; }

        /// <summary>Besiegers must be at least garrison × this (1.5).</summary>
        public Fx SiegeMinRatio { get; set; }

        /// <summary>Fork only for forts of at least this level (2).</summary>
        public int ForkMinFortLevel { get; set; }

        /// <summary>Fork progress (0.5).</summary>
        public Fx ForkProgress { get; set; }

        /// <summary>Assault needs garrison × this (3).</summary>
        public Fx AssaultRatio { get; set; }

        /// <summary>Assault losses, minimum share.</summary>
        public Fx AssaultLossesMin { get; set; }

        /// <summary>Assault losses, maximum share.</summary>
        public Fx AssaultLossesMax { get; set; }

        /// <summary>Bribe gold per fort level (25).</summary>
        public Fx BribePerLevel { get; set; }

        /// <summary>Development divisor of the bribe (10).</summary>
        public int BribeDevelopmentDivisor { get; set; }

        /// <summary>Bribe base gold (50).</summary>
        public Fx BribeBase { get; set; }

        /// <summary>Bribe success chance (0.6).</summary>
        public Fx BribeChance { get; set; }

        /// <summary>Progress lost on a failed bribe (0.2).</summary>
        public Fx BribeFailProgress { get; set; }

        /// <summary>Loot in months of county income (2).</summary>
        public int LootMonths { get; set; }

        /// <summary>Cap of the war score of one battle (25).</summary>
        public Fx ScoreBattleCap { get; set; }

        /// <summary>Score of an occupied war-goal county, lower bound (10).</summary>
        public Fx ScoreTargetMin { get; set; }

        /// <summary>Score of an occupied war-goal county, upper bound (40).</summary>
        public Fx ScoreTargetMax { get; set; }

        /// <summary>Score of another occupied enemy county, lower bound (2).</summary>
        public Fx ScoreOtherMin { get; set; }

        /// <summary>Score of another occupied enemy county, upper bound (5).</summary>
        public Fx ScoreOtherMax { get; set; }

        /// <summary>Holding the war goal: score per month (1).</summary>
        public Fx ScoreHoldPerMonth { get; set; }

        /// <summary>Holding the war goal: cap (30).</summary>
        public Fx ScoreHoldCap { get; set; }

        /// <summary>Score for the captured enemy ruler (50).</summary>
        public Fx ScoreCaptureRuler { get; set; }

        /// <summary>Score for the captured enemy heir (25).</summary>
        public Fx ScoreCaptureHeir { get; set; }

        /// <summary>Score that forces peace (100).</summary>
        public Fx ScoreEnforce { get; set; }

        /// <summary>Score from which peace may be demanded (50).</summary>
        public Fx ScoreOffer { get; set; }

        /// <summary>Truce length in years (5).</summary>
        public int TruceYears { get; set; }

        /// <summary>Control of a conquered county (11 §7.7: 25).</summary>
        public int ConquestControl { get; set; }

        /// <summary>AI accepts a demand when score + exhaustion ≥ this.</summary>
        public Fx AiEnforceThreshold { get; set; }

        /// <summary>AI accepts white peace when −own score + exhaustion ≥ this.</summary>
        public Fx AiWhiteThreshold { get; set; }

        /// <summary>Exhaustion per month of war.</summary>
        public Fx AiExhaustionPerMonth { get; set; }

        /// <summary>Exhaustion cap.</summary>
        public Fx AiExhaustionCap { get; set; }

        /// <summary>AI-vs-AI wars end in white peace after this many months with a small score.</summary>
        public int AiWhiteAfterMonths { get; set; }

        /// <summary>Largest |score| of the automatic white peace.</summary>
        public Fx AiWhiteMaxScore { get; set; }

        /// <summary>Ransom in months of МД12 (11 §7.6: 12).</summary>
        public int RansomMonths { get; set; }

        /// <summary>Ransom rank factor by tier.</summary>
        public Fx[] RansomRank { get; set; } = new Fx[5];

        /// <summary>Ransom kin factor of a ruler.</summary>
        public Fx RansomRuler { get; set; }

        /// <summary>Ransom kin factor of an heir.</summary>
        public Fx RansomHeir { get; set; }

        /// <summary>Ransom kin factor of anyone else.</summary>
        public Fx RansomOther { get; set; }

        /// <summary>Claim CB prestige per rank of the title (05 §15.5).</summary>
        public Fx CbClaimPrestigePerRank { get; set; }

        /// <summary>De jure CB prestige.</summary>
        public Fx CbDeJurePrestige { get; set; }

        /// <summary>Holy war piety.</summary>
        public Fx CbHolyWarPiety { get; set; }

        /// <summary>Conquest prestige.</summary>
        public Fx CbConquestPrestige { get; set; }

        /// <summary>Subjugation prestige.</summary>
        public Fx CbSubjugationPrestige { get; set; }

        /// <summary>Subjugation: the target must be this many times smaller.</summary>
        public int CbSubjugationSizeRatio { get; set; }

        /// <summary>Governments that may be subjugated (row indexes of <c>governments.csv</c>, bit mask).</summary>
        public int CbSubjugationGovernmentMask { get; set; }

        /// <summary>Government ids of <see cref="CbSubjugationGovernmentMask"/> as written in war.yaml.</summary>
        public string[] CbSubjugationGovernmentIds { get; set; } = Array.Empty<string>();

        /// <summary>Army AI re-plans every this many days.</summary>
        public int AiReplanDays { get; set; }

        /// <summary>AI attacks at a forecast of at least this.</summary>
        public Fx AiAttackMinChance { get; set; }

        /// <summary>AI retreats at a forecast below this.</summary>
        public Fx AiRetreatMaxChance { get; set; }

        /// <summary>«Defend» sorties at a forecast of at least this.</summary>
        public Fx AiDefendMinChance { get; set; }

        /// <summary>Number of AI army groups (1–2).</summary>
        public int AiGroups { get; set; }

        /// <summary>AI raises the levy when at least this share is available.</summary>
        public Fx AiRaiseMinShare { get; set; }

        /// <summary>AI bribes a commander when its gold is at least this × the bribe.</summary>
        public Fx AiBribeGoldRatio { get; set; }

        /// <summary>Casus belli additions, claims, alliances, AI war declaration, raids (war-ext).</summary>
        public WarExtRules Ext { get; set; } = new WarExtRules();

        /// <summary>Mercenary hiring rules (<c>mercenaries.yaml</c>, war-ext).</summary>
        public MercenaryRules Mercenaries { get; set; } = new MercenaryRules();

        /// <summary>Attacks of 16 §2 (<c>attacks.yaml</c>, play/sim-attacks): raids, alerts, rivers, phased battles, sieges, the Great Army.</summary>
        public AttackRules Attacks { get; set; } = new AttackRules();

        /// <summary>Rules of the battle on three columns (22 §4; <c>battle.yaml</c>, <c>ground.yaml</c>, <c>statuses.yaml</c>); null when the files are absent.</summary>
        public LineRules? Line { get; set; }

        /// <summary>Unit card kinds of 19 §4.2 (<c>units.yaml</c>, «Ратный стол»); empty without the file (no cards are made).</summary>
        public UnitCatalog Catalog { get; set; } = UnitCatalog.Empty;

        /// <summary>
        /// AI difficulty of this run (05 §23): a run setting, not a balance value; set it before the first tick (mk-sim
        /// <c>--difficulty</c>). The loaded default is <c>ai_war.difficulty</c>.
        /// </summary>
        public AiDifficulty Difficulty { get; set; } = AiDifficulty.Normal;


        /// <summary>Counter matrix with every factor 1.</summary>
        public static Fx[,] NeutralCounters()
        {
            var m = new Fx[UnitClass.Count, UnitClass.Count];
            for (int a = 0; a < UnitClass.Count; a++)
            {
                for (int b = 0; b < UnitClass.Count; b++)
                {
                    m[a, b] = Fx.One;
                }
            }

            return m;
        }

        /// <summary>True when <paramref name="month"/> (1..12) is a winter month.</summary>
        public bool IsWinterMonth(int month) => (WinterMonthMask & (1 << month)) != 0;
    }
}
