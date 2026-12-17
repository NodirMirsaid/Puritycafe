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
        }

        private readonly HoldingTypeDef?[] _holdingByKind;

        /// <summary>Global constants (<c>economy.yaml</c>).</summary>
        public EconomyConstants Economy { get; }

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

        /// <summary>Era multiplier of development growth for <paramref name="year"/> (1 when no era covers it).</summary>
        public Fx EraGrowthAt(int year)
        {
            IReadOnlyList<EraGrowth> eras = EraGrowth;
            for (int i = 0; i < eras.Count; i++)
            {
                if (eras[i].FromYear <= year && year <= eras[i].ToYear)
                {
                    return eras[i].Europe;
                }
            }

            return Fx.One;
        }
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
    }
}
