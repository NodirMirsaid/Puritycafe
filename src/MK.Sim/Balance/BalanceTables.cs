using System;
using System.Collections.Generic;
using MK.Core;
using MK.Sim.State;

namespace MK.Sim.Balance
{
    /// <summary>
    /// All balance numbers used by the economy (11 §13.6, ECO-01, BAL-001: no balance constant lives in
    /// code). Loaded from <c>balance/*</c> by <see cref="BalanceLoader"/>; immutable after loading and not
    /// part of the world hash (like content definitions).
    /// </summary>
    public sealed class BalanceTables
    {
        /// <summary>Creates the bundle.</summary>
        public BalanceTables(
            EconomyConstants economy,
            IReadOnlyList<HoldingTypeDef> holdings,
            IReadOnlyList<TerrainDef> terrains,
            IReadOnlyList<BuildingDef> buildings,
            IReadOnlyList<GovernmentDef> governments)
        {
            Economy = economy ?? throw new ArgumentNullException(nameof(economy));
            Terrains = terrains ?? throw new ArgumentNullException(nameof(terrains));
            Buildings = buildings ?? throw new ArgumentNullException(nameof(buildings));
            Governments = governments ?? throw new ArgumentNullException(nameof(governments));
            if (holdings is null)
            {
                throw new ArgumentNullException(nameof(holdings));
            }

            _holdingByKind = new HoldingTypeDef?[(int)HoldingKind.Camp + 1];
            foreach (HoldingTypeDef h in holdings)
            {
                _holdingByKind[(int)h.Kind] = h;
            }

            Holdings = holdings;
            CraftQuarterLine = -1;
            for (int i = 0; i < buildings.Count; i++)
            {
                if (string.Equals(buildings[i].Id, "craft_quarter", StringComparison.Ordinal))
                {
                    CraftQuarterLine = i;
                }
            }
        }

        private readonly HoldingTypeDef?[] _holdingByKind;

        /// <summary>Global constants (<c>economy.yaml</c>).</summary>
        public EconomyConstants Economy { get; }

        /// <summary>
        /// Succession laws of day 0 and the succession fallbacks (<c>succession.yaml</c>, DYN-02); the built-in defaults
        /// (all «Раздел») when the file is absent or the tables were built from text.
        /// </summary>
        public Life.SuccessionTables Succession { get; set; } = Life.SuccessionTables.Defaults;

        /// <summary>
        /// Construction, burh, era, council and innovation rules of the slice (<c>construction.yaml</c>, <c>innovations_867.yaml</c>,
        /// 16 §1, 17 §8); <see cref="MK.Sim.Works.WorksRules.Default"/> when the files are absent or the tables were built from text.
        /// </summary>
        public MK.Sim.Works.WorksRules Works { get; set; } = MK.Sim.Works.WorksRules.Default;

        /// <summary>Numbers of the role-play layer (<c>roleplay.yaml</c>, 20 §6.4); the built-in defaults equal the file.</summary>
        public MK.Sim.Roleplay.RoleplayRules Roleplay { get; set; } = new MK.Sim.Roleplay.RoleplayRules();

        /// <summary>The pace of «Вести» and of the lines from above (<c>pace.yaml</c>, 24 §2.6); no pace at all when the tables were built from text.</summary>
        public PaceRules Pace { get; set; } = new PaceRules();

        /// <summary>Holding types (<c>holdings.csv</c>) in file order.</summary>
        public IReadOnlyList<HoldingTypeDef> Holdings { get; }

        /// <summary>Terrains (<c>terrain.csv</c>), position = <see cref="CountyRow.Terrain"/>.</summary>
        public IReadOnlyList<TerrainDef> Terrains { get; }

        /// <summary>Building lines (<c>buildings.csv</c>), position = line index of a packed building.</summary>
        public IReadOnlyList<BuildingDef> Buildings { get; }

        /// <summary>Governments (<c>governments.csv</c>), position = <see cref="RulerRow.Government"/>.</summary>
        public IReadOnlyList<GovernmentDef> Governments { get; }

        /// <summary>Definition of a holding kind; throws for <see cref="HoldingKind.Empty"/> or a kind missing from the table.</summary>
        public HoldingTypeDef Holding(HoldingKind kind)
        {
            HoldingTypeDef? h = (uint)kind < (uint)_holdingByKind.Length ? _holdingByKind[(int)kind] : null;
            return h ?? throw new KeyNotFoundException("No holding type for " + kind);
        }

        /// <summary>Terrain by index.</summary>
        public TerrainDef Terrain(int index) => Terrains[index];

        /// <summary>Government by index.</summary>
        public GovernmentDef Government(int index) => Governments[index];

        /// <summary>Terrain index by id (e.g. <c>plains</c>); throws when unknown.</summary>
        public int TerrainIndex(string id) => IndexOf(Terrains, id, t => t.Id);

        /// <summary>Building line index by id (e.g. <c>market</c>); throws when unknown.</summary>
        public int BuildingIndex(string id) => IndexOf(Buildings, id, b => b.Id);

        /// <summary>Government index by id (e.g. <c>feudal</c>); throws when unknown.</summary>
        public int GovernmentIndex(string id) => IndexOf(Governments, id, g => g.Id);

        /// <summary>Index of the craft quarter line (<c>craft_quarter</c>, 11 §5.1: −5 % building price per level); −1 when absent.</summary>
        public int CraftQuarterLine { get; }

        /// <summary>
        /// War constants (<c>war.yaml</c>, war-core); null when the bundle was loaded without them (economy-only tests):
        /// <see cref="Simulation"/> then runs without the war system.
        /// </summary>
        public MK.Sim.War.WarRules? War { get; private set; }

        /// <summary>Attaches the war constants once (<see cref="BalanceLoader.LoadWar"/>).</summary>
        public void AttachWar(MK.Sim.War.WarRules rules)
        {
            if (War != null)
            {
                throw new InvalidOperationException("War rules are already attached");
            }

            War = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        private static int IndexOf<T>(IReadOnlyList<T> list, string id, Func<T, string> key)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(key(list[i]), id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            throw new KeyNotFoundException("Unknown balance id '" + id + "'");
        }
    }

    /// <summary>Global economy constants (<c>balance/economy.yaml</c>, 11 §19). Arrays indexed by tier are 0..4 (0 = landless).</summary>
    public sealed class EconomyConstants
    {
        /// <summary>Tax bonus per development point (11 §6.1: +1 %).</summary>
        public Fx DevelopmentTaxPerPoint { get; set; }

        /// <summary>Domain income bonus per stewardship point (11 §6.2: +1 %).</summary>
        public Fx StewardshipIncomePerPoint { get; set; }

        /// <summary>Domain limit base (05 §10.3).</summary>
        public int DomainLimitBase { get; set; }

        /// <summary>Stewardship points per +1 domain limit.</summary>
        public int DomainLimitStewardshipDivisor { get; set; }

        /// <summary>Cap of base + stewardship part (05 §10.3: 8).</summary>
        public int DomainLimitBaseMax { get; set; }

        /// <summary>Domain limit bonus by tier (11 §2.3: king +1, emperor +2).</summary>
        public int[] DomainLimitRankBonus { get; set; } = new int[5];

        /// <summary>Absolute cap of the domain limit (11 §2.3: 10).</summary>
        public int DomainLimitAbsoluteMax { get; set; }

        /// <summary>Domain income penalty per county over the limit (0.15).</summary>
        public Fx DomainPenaltyPerExcess { get; set; }

        /// <summary>Lowest domain-limit multiplier (0.25).</summary>
        public Fx DomainPenaltyFloor { get; set; }

        /// <summary>Prestige cost of changing the vassal contract (05 §11.2: 200).</summary>
        public Fx ContractChangePrestigeCost { get; set; }

        /// <summary>Minimum years between contract changes (05 §11.2: 5).</summary>
        public int ContractChangeCooldownYears { get; set; }

        /// <summary>Share of the liege's levy from which a vassal is shown as a «Сильная рука» (05 §11.5: 0.20). Only a label: no rule reads it yet.</summary>
        public Fx StrongHandShare { get; set; }

        /// <summary>Opinion from which a vassal pays <see cref="VassalTaxWarm"/> (20 §4.3: +50).</summary>
        public int VassalTaxWarmFrom { get; set; } = 50;

        /// <summary>Tax multiplier of a warm vassal (1.10).</summary>
        public Fx VassalTaxWarm { get; set; } = Fx.One;

        /// <summary>Tax multiplier of a cool vassal, opinion below 0 and above <see cref="VassalTaxColdTo"/> (0.85).</summary>
        public Fx VassalTaxCool { get; set; } = Fx.One;

        /// <summary>Opinion down to which the vassal is only cool; at or below it <see cref="VassalTaxCold"/> (−50).</summary>
        public int VassalTaxColdTo { get; set; } = -50;

        /// <summary>Tax multiplier of a hostile vassal (0.60).</summary>
        public Fx VassalTaxCold { get; set; } = Fx.One;

        /// <summary>Months between two orders on the tenure of one county (20 §3.4: 12).</summary>
        public int TenureCooldownMonths { get; set; }

        /// <summary>Control lost by a county taken into the domain (20 §3.4: 10).</summary>
        public int TenureTakeControlHit { get; set; }

        /// <summary>Upkeep of raised levy, gold per man per month before the price index (11 §6.6.2).</summary>
        public Fx LevyUpkeepPerMan { get; set; }

        /// <summary>Retinue upkeep per regiment per month by <see cref="RegimentKind"/> (11 §6.6.1).</summary>
        public Fx[] RetinueUpkeep { get; set; } = new Fx[6];

        /// <summary>Court rate by <see cref="CourtPomp"/> (11 §6.6.4).</summary>
        public Fx[] CourtRate { get; set; } = new Fx[3];

        /// <summary>Court rank multiplier by tier (11 §6.6.4).</summary>
        public Fx[] CourtRankMultiplier { get; set; } = new Fx[5];

        /// <summary>Monthly prestige by tier (11 §3.3).</summary>
        public Fx[] PrestigeMonthlyByTier { get; set; } = new Fx[5];

        /// <summary>Extra monthly prestige per rank point by <see cref="CourtPomp"/> (11 §3.3).</summary>
        public Fx[] CourtPrestigePerRank { get; set; } = new Fx[3];

        /// <summary>Monthly control growth, points (11 §3.1: +1 %).</summary>
        public int ControlMonthlyGrowth { get; set; }

        /// <summary>Control maximum (100).</summary>
        public int ControlMax { get; set; }

        /// <summary>Base development growth per year (11 §4.6: 0.10).</summary>
        public Fx DevelopmentBaseGrowth { get; set; }

        /// <summary>Capital multiplier of development growth (11 §4.6: 1.10).</summary>
        public Fx DevelopmentCapitalMultiplier { get; set; }

        /// <summary>Era multipliers of development growth (11 §4.6), sorted by start year.</summary>
        public IReadOnlyList<EraGrowth> EraGrowth { get; set; } = Array.Empty<EraGrowth>();

        /// <summary>Price index steps (11 §4.7), sorted by start year.</summary>
        public IReadOnlyList<PriceIndexStep> PriceIndex { get; set; } = Array.Empty<PriceIndexStep>();

        /// <summary>
        /// Price index for <paramref name="year"/>: the value of the last step that started at or before the
        /// year; during the first <see cref="PriceIndexStep.RampYears"/> years of a step the value moves
        /// linearly from the previous step's value (11 §4.7 "линейно за 10 лет").
        /// </summary>
        public Fx PriceIndexAt(int year)
        {
            IReadOnlyList<PriceIndexStep> steps = PriceIndex;
            if (steps.Count == 0)
            {
                return Fx.One;
            }

            int k = -1;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].FromYear <= year)
                {
                    k = i;
                }
            }

            if (k < 0)
            {
                return steps[0].Value;
            }

            PriceIndexStep s = steps[k];
            int elapsed = year - s.FromYear;
            if (k == 0 || s.RampYears <= 0 || elapsed >= s.RampYears)
            {
                return s.Value;
            }

            Fx prev = steps[k - 1].Value;
            return prev + ((s.Value - prev) * elapsed / s.RampYears);
        }

        /// <summary>Era multiplier of development growth for <paramref name="year"/> in Europe (1 when no era covers it).</summary>
        public Fx EraGrowthAt(int year) => EraGrowthAt(year, EconomicRegion.Europe);

        /// <summary>
        /// Era multiplier of development growth for <paramref name="year"/> in <paramref name="region"/> (11 §4.6:
        /// columns «Европа» and «Ближний Восток, Сев. Африка»); 1 when no era covers the year.
        /// </summary>
        public Fx EraGrowthAt(int year, EconomicRegion region)
        {
            IReadOnlyList<EraGrowth> eras = EraGrowth;
            for (int i = 0; i < eras.Count; i++)
            {
                if (eras[i].FromYear <= year && year <= eras[i].ToYear)
                {
                    return region == EconomicRegion.MiddleEast ? eras[i].MiddleEast : eras[i].Europe;
                }
            }

            return Fx.One;
        }

        /// <summary>Retinue regiment limit by tier (11 §2.3, §6.6.1), index = <see cref="TitleTier"/>.</summary>
        public int[] RetinueLimit { get; set; } = new int[5];

        /// <summary>Hire cost of one regiment by <see cref="RegimentKind"/> before the price index (05 §14.2).</summary>
        public Fx[] RetinueHireCost { get; set; } = new Fx[6];

        /// <summary>Base construction cost of building levels 1..4 (index 0..3), 11 §5.1.</summary>
        public Fx[] ConstructionCost { get; set; } = new Fx[4];

        /// <summary>Construction time of building levels 1..4 in months (index 0..3), 11 §5.1.</summary>
        public int[] ConstructionMonths { get; set; } = new int[4];

        /// <summary>Construction discount per point of the ruler's stewardship (11 §5.1: 0.005).</summary>
        public Fx ConstructionStewardshipDiscount { get; set; }

        /// <summary>Construction discount per level of the craft quarter in the county (11 §5.1: 0.05).</summary>
        public Fx ConstructionCraftQuarterDiscount { get; set; }

        /// <summary>Lower bound of the discount factor (11 §5.1: 60 % of the base).</summary>
        public Fx ConstructionMinCostShare { get; set; }

        /// <summary>Simultaneous construction projects per realm (11 §5.1: 3), at most <see cref="RulerRow.ConstructionSlots"/>.</summary>
        public int ConstructionQueue { get; set; }

        /// <summary>Debt stage «Долг» starts below −this × МД12 (11 §8.1: 2).</summary>
        public Fx DebtStageDebtMd12 { get; set; }

        /// <summary>Debt stage «Несостоятельность» starts below −this × МД12 (11 §8.1: 6).</summary>
        public Fx DebtStageInsolvencyMd12 { get; set; }

        /// <summary>Debt limit below −this × МД12 (11 §8.1: 12).</summary>
        public Fx DebtStageLimitMd12 { get; set; }

        /// <summary>Lower bound of the debt scale as a share of monthly gross income ([оценка]: МД12 may be ≤ 0).</summary>
        public Fx DebtScaleMinGrossShare { get; set; }

        /// <summary>Window of the МД12 moving average in months (12).</summary>
        public int Md12Months { get; set; } = 12;

        /// <summary>Ceremonies (11 §6.6.6) by <see cref="CeremonyKind"/>.</summary>
        public CeremonyDef[] Ceremonies { get; set; } = new CeremonyDef[4];

        /// <summary>AI budget policy (11 §12.2).</summary>
        public AiBudgetRules AiBudget { get; set; } = new AiBudgetRules();

        /// <summary>Prestige per month to the funder while a phase of a Great work is paid (11 §5.4 rule 4: +0,5).</summary>
        public Fx GreatWorkBuildingPrestige { get; set; }

        /// <summary>Great works (11 §5.4) in file order; position = row in <see cref="MK.Sim.Economy.GreatWorkTable"/>.</summary>
        public IReadOnlyList<GreatWorkDef> GreatWorks { get; set; } = Array.Empty<GreatWorkDef>();

        /// <summary>
        /// Mercenary price hook of econ-sinks (11 §7.3, <c>EconomyMath.Mercenary*</c>). The live companies of war-ext use
        /// <c>mercenaries.yaml</c> (<see cref="MK.Sim.War.WarRules.Mercenaries"/>, 05 §14.9); this hook is not used by the
        /// simulation (integ/war, open question: one source of mercenary prices).
        /// </summary>
        public MercenaryRules Mercenaries { get; set; } = new MercenaryRules();
    }

    /// <summary>
    /// A Great work (11 §5.4 «Великие стройки»): a historical monument in a historical county, paid phase by phase.
    /// Only rows of the spec table are allowed (no invented monuments, 11 §16).
    /// </summary>
    public sealed class GreatWorkDef
    {
        /// <summary>Stable id (<c>white_tower</c>...).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name as in 11 §5.4.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Content id of the county (<c>cty.london</c>); empty when the place is not on any map yet.</summary>
        public string County { get; set; } = string.Empty;

        /// <summary>Faith id prefix the funder must have (<c>chr_</c> for a cathedral or abbey); empty for any faith (a fortress).</summary>
        public string FaithPrefix { get; set; } = string.Empty;

        /// <summary>First year the work may be founded (11 §5.4 rule 2: historical foundation − 25 years, «Доступна с»).</summary>
        public int AvailableFrom { get; set; }

        /// <summary>Base price in gold for all phases (× price index).</summary>
        public Fx Cost { get; set; }

        /// <summary>Number of phases (3–5).</summary>
        public int Phases { get; set; }

        /// <summary>Years per phase (the phase price is paid evenly over them).</summary>
        public int YearsPerPhase { get; set; }

        /// <summary>Prestige per month to the county holder once complete.</summary>
        public Fx PrestigeMonthly { get; set; }

        /// <summary>Piety per month to the county holder once complete.</summary>
        public Fx PietyMonthly { get; set; }

        /// <summary>Months of one phase.</summary>
        public int PhaseMonths => YearsPerPhase * 12;
    }

    /// <summary>Price rules of mercenary companies (11 §7.3 «Вольные дружины»).</summary>
    public sealed class MercenaryRules
    {
        /// <summary>Upkeep multiplier over the retinue rates (1,6).</summary>
        public Fx UpkeepMultiplier { get; set; }

        /// <summary>Demand step per company already hired in the region (0,1).</summary>
        public Fx DemandStep { get; set; }

        /// <summary>Demand cap (1,5).</summary>
        public Fx DemandMax { get; set; }

        /// <summary>One-off hire cost in months of upkeep (3).</summary>
        public int HireMonths { get; set; }

        /// <summary>Longest contract in months (36).</summary>
        public int MaxContractMonths { get; set; }

        /// <summary>Renewal price as a share of a new hire (0,5).</summary>
        public Fx RenewalShare { get; set; }

        /// <summary>Highest debt stage at which companies may be hired (11 §7.3: not from «Долг»).</summary>
        public DebtStage MaxDebtStage { get; set; } = DebtStage.Empty;
    }

    /// <summary>A ceremony of 11 §6.6.6: gold cost in МД12 of the payer, piety cost and prestige by tier.</summary>
    public sealed class CeremonyDef
    {
        /// <summary>Gold cost in МД12 of the payer, index = <see cref="TitleTier"/> of the ceremony's rank.</summary>
        public Fx[] GoldMd12 { get; set; } = new Fx[5];

        /// <summary>Piety cost, index = <see cref="TitleTier"/>.</summary>
        public Fx[] Piety { get; set; } = new Fx[5];

        /// <summary>Prestige gained per rank point above <see cref="PrestigeRankOffset"/>.</summary>
        public Fx PrestigePerRank { get; set; }

        /// <summary>Rank offset of the prestige gain: <c>prestige = per_rank × (rank − offset)</c>, not below 0.</summary>
        public int PrestigeRankOffset { get; set; }
    }

    /// <summary>AI budget policy constants (11 §12.2) and the AI's guards from 11 §10.3–§10.4.</summary>
    public sealed class AiBudgetRules
    {
        /// <summary>Target reserve in МД12 (8).</summary>
        public Fx ReserveMd12 { get; set; }

        /// <summary>Share of the monthly surplus that may go to construction payments (0.40).</summary>
        public Fx ConstructionShare { get; set; }

        /// <summary>The share for a steward of at least <see cref="HighStewardship"/> (0.55).</summary>
        public Fx ConstructionShareHighStewardship { get; set; }

        /// <summary>Stewardship threshold of <see cref="ConstructionShareHighStewardship"/> (12).</summary>
        public int HighStewardship { get; set; }

        /// <summary>Longest accepted payback of a building in years (11 §5.3).</summary>
        public Fx MaxPaybackYears { get; set; }

        /// <summary>Building lines the AI considers, by index in <see cref="BalanceTables.Buildings"/> (resolved after loading).</summary>
        public int[] BuildLines { get; set; } = Array.Empty<int>();

        /// <summary>Building line ids the AI considers (as written in economy.yaml).</summary>
        public string[] BuildLineIds { get; set; } = Array.Empty<string>();

        /// <summary>Regiment type the AI hires.</summary>
        public RegimentKind HireRegiment { get; set; }

        /// <summary>Target share of gross income spent on the retinue, by tier (11 §10.3).</summary>
        public Fx[] ArmyShareTarget { get; set; } = new Fx[5];

        /// <summary>Maximum share of gross income spent on the retinue, by tier (11 §10.3).</summary>
        public Fx[] ArmyShareMax { get; set; } = new Fx[5];

        /// <summary>Treasury in МД12 above which the AI holds a splendid court, by tier (11 §3.2 «Скупость казны»: 36).</summary>
        public Fx[] SplendidAboveMd12 { get; set; } = new Fx[5];

        /// <summary>
        /// Building lines the AI builds only to spend a surplus (no modelled income: walls, barracks...), by index in
        /// <see cref="BalanceTables.Buildings"/> (resolved after loading); considered when no income line qualifies.
        /// </summary>
        public int[] SpendDownLines { get; set; } = Array.Empty<int>();

        /// <summary>Spend-down line ids as written in economy.yaml.</summary>
        public string[] SpendDownLineIds { get; set; } = Array.Empty<string>();

        /// <summary>Shortest interval between two great feasts of one ruler, in years.</summary>
        public int FeastCooldownYears { get; set; }

        /// <summary>Treasury in МД12 above which the AI holds great feasts more often (surplus sink, s4/econ-sinks).</summary>
        public Fx SurplusFeastAboveMd12 { get; set; }

        /// <summary>Shortest interval between two great feasts while the treasury is above <see cref="SurplusFeastAboveMd12"/>, in months.</summary>
        public int SurplusFeastCooldownMonths { get; set; } = 3;

        /// <summary>Lowest tier that founds Great works (11 §12.2: К+).</summary>
        public TitleTier GreatWorkMinTier { get; set; } = TitleTier.Kingdom;

        /// <summary>Treasury in МД12 required to found a Great work (11 §12.2: резерв &gt; 24 МД12).</summary>
        public Fx GreatWorkReserveMd12 { get; set; }
    }

    /// <summary>Price index step (11 §4.7).</summary>
    public sealed class PriceIndexStep
    {
        /// <summary>First year of the step.</summary>
        public int FromYear { get; set; }

        /// <summary>Index value.</summary>
        public Fx Value { get; set; }

        /// <summary>Years of linear transition from the previous value (0 = jump).</summary>
        public int RampYears { get; set; }
    }

    /// <summary>Era multiplier of development growth (11 §4.6).</summary>
    public sealed class EraGrowth
    {
        /// <summary>First year (inclusive).</summary>
        public int FromYear { get; set; }

        /// <summary>Last year (inclusive).</summary>
        public int ToYear { get; set; }

        /// <summary>Multiplier for Europe.</summary>
        public Fx Europe { get; set; }

        /// <summary>Multiplier for the Middle East and North Africa (unused until counties carry a region).</summary>
        public Fx MiddleEast { get; set; }
    }

    /// <summary>Holding type (<c>holdings.csv</c>, 11 §4.1).</summary>
    public sealed class HoldingTypeDef
    {
        /// <summary>Stable id (<c>castle</c>, <c>town</c>...).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Kind in the simulation.</summary>
        public HoldingKind Kind { get; set; }

        /// <summary>Base tax, gold per month (already net of the holders' share).</summary>
        public Fx Tax { get; set; }

        /// <summary>Base levy, men.</summary>
        public int Levy { get; set; }

        /// <summary>Building slots.</summary>
        public int BuildingSlots { get; set; }

        /// <summary>Monthly piety to the owner.</summary>
        public Fx PietyToOwner { get; set; }
    }

    /// <summary>Terrain (<c>terrain.csv</c>, 11 §4.3).</summary>
    public sealed class TerrainDef
    {
        /// <summary>Stable id (<c>plains</c>...).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Tax multiplier.</summary>
        public Fx Tax { get; set; }

        /// <summary>Levy multiplier.</summary>
        public Fx Levy { get; set; }

        /// <summary>Supply multiplier.</summary>
        public Fx Supply { get; set; }

        /// <summary>Development limit.</summary>
        public int DevelopmentLimit { get; set; }

        /// <summary>Development growth multiplier.</summary>
        public Fx DevelopmentGrowth { get; set; }

        /// <summary>Building cost multiplier.</summary>
        public Fx BuildCost { get; set; }
    }

    /// <summary>Building line, economic effects only (<c>buildings.csv</c>, 11 §5.1).</summary>
    public sealed class BuildingDef
    {
        /// <summary>Maximum building level.</summary>
        public const int MaxLevel = 4;

        /// <summary>Stable id (<c>market</c>...).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Holding kinds where the line can be built (bit <c>1 &lt;&lt; kind</c>).</summary>
        public int BuildableMask { get; set; }

        /// <summary>Holding kinds whose tax receives the effect (bit <c>1 &lt;&lt; kind</c>).</summary>
        public int TaxMask { get; set; }

        /// <summary>Flat tax at level 1..4 (index 0..3); the value of the current level, not cumulative.</summary>
        public Fx[] TaxFlat { get; set; } = new Fx[MaxLevel];

        /// <summary>Tax percentage at level 1..4 (index 0..3); the value of the current level, not cumulative.</summary>
        public Fx[] TaxPercent { get; set; } = new Fx[MaxLevel];

        /// <summary>Development growth per year per level (11 §4.6 term П).</summary>
        public Fx DevelopmentGrowthPerLevel { get; set; }

        /// <summary>Highest level under a government limited below level 4 (11 §5.2: tribal walls — 2, otherwise 1).</summary>
        public int LimitedMaxLevel { get; set; } = 1;

        /// <summary>True when the line can be built in <paramref name="kind"/>.</summary>
        public bool CanBuildIn(HoldingKind kind) => (BuildableMask & (1 << (int)kind)) != 0;

        /// <summary>True when the line's tax effect applies to <paramref name="kind"/>.</summary>
        public bool TaxAppliesTo(HoldingKind kind) => (TaxMask & (1 << (int)kind)) != 0;
    }

    /// <summary>Government (уклад, <c>governments.csv</c>, 11 §4.2, §6.3).</summary>
    public sealed class GovernmentDef
    {
        /// <summary>Stable id (<c>feudal</c>...).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Vassal tax rate by <see cref="VassalContract"/>.</summary>
        public Fx[] VassalTax { get; set; } = new Fx[3];

        /// <summary>Gold multiplier of retinue upkeep (tribal 0.7).</summary>
        public Fx RetinueGoldMultiplier { get; set; }

        /// <summary>Lowest court splendour allowed (11 §6.6.4: chancery — «Достойный»).</summary>
        public CourtPomp CourtMinimum { get; set; } = CourtPomp.Modest;

        /// <summary>Highest building level this government may build (11 §5.2: tribal and nomadic — 1).</summary>
        public int MaxBuildingLevel { get; set; } = BuildingDef.MaxLevel;
    }
}
