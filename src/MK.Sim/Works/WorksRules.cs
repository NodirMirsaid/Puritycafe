using System;
using System.Collections.Generic;
using MK.Core;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>Site or county condition a building level needs (16 §1.4 «требование места»).</summary>
    public enum RequireTag : byte
    {
        /// <summary>No condition.</summary>
        None = 0,

        /// <summary>A river in the county (Пашня ур. 2).</summary>
        River = 1,

        /// <summary>Coast or a navigable river (Пристань).</summary>
        Water = 2,

        /// <summary>Plains or hills terrain (Конский двор ур. 2).</summary>
        PlainsHills = 3,

        /// <summary>A place of the Burghal Hidage or the county centre (Бург, AC-16-B-04).</summary>
        BurhSite = 4,

        /// <summary>Capital county or a historical mint (Монетный двор ур. 1).</summary>
        MintSite = 5,

        /// <summary>Ограда посада ≥ 2 in this town (Посад ур. 3).</summary>
        TownWalls2 = 6,
    }

    /// <summary>Effects and requirement of one building level of the slice (<c>construction.yaml</c> <c>lines[].levels[]</c>, 16 §1.4).</summary>
    public sealed class LevelSlice
    {
        /// <summary>Russian name of the level.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Index of the required innovation in <see cref="InnovationTable.Defs"/>, or −1.</summary>
        public int RequiresInnovation { get; set; } = -1;

        /// <summary>Site condition.</summary>
        public RequireTag RequiresTag { get; set; }

        /// <summary>Fort level U of the holding from this level (without completeness and Roman walls).</summary>
        public Fx FortU { get; set; }

        /// <summary>The level is a burh: U += completeness, garrison by hides (16 §1.4.1.1).</summary>
        public bool Burh { get; set; }

        /// <summary>The level is a bridge (condition of «Перегородить реку», 16 §2.2.3).</summary>
        public bool Bridge { get; set; }

        /// <summary>Garrison men (castle walls level 1).</summary>
        public int Garrison { get; set; }

        /// <summary>County levy +share.</summary>
        public Fx LevyPct { get; set; }

        /// <summary>Levy recovery +share per month.</summary>
        public Fx LevyRegen { get; set; }

        /// <summary>Retinue regiment limit +.</summary>
        public Fx RegimentsCap { get; set; }

        /// <summary>March speed +share for armies of / through the county.</summary>
        public Fx MarchSpeedPct { get; set; }

        /// <summary>Supply limit + men.</summary>
        public int Supply { get; set; }

        /// <summary>Piety per month to the holding owner.</summary>
        public Fx Piety { get; set; }

        /// <summary>River crossing penalty multiplier in the county (1 = none).</summary>
        public Fx CrossingMult { get; set; } = Fx.One;

        /// <summary>Chance that a raid from the water is spotted one step earlier (16 §2.6.1).</summary>
        public Fx RaidSpot { get; set; }

        /// <summary>Development loss multiplier of a raid.</summary>
        public Fx RaidDevLossMult { get; set; } = Fx.One;

        /// <summary>Development loss multiplier of a siege.</summary>
        public Fx SiegeDevLossMult { get; set; } = Fx.One;

        /// <summary>Domain income +share of the realm (Монетный двор).</summary>
        public Fx DomainIncomePct { get; set; }

        /// <summary>Innovation progress +share when the owner heads the culture (Школа).</summary>
        public Fx InnovationPct { get; set; }
    }

    /// <summary>Slice data of one building line (<c>construction.yaml</c> <c>lines[]</c>).</summary>
    public sealed class LineSlice
    {
        /// <summary>Line id (<c>buildings.csv</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name of the line.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Levels 1..n of the early era (index 0 = level 1); higher levels open with era 2.</summary>
        public LevelSlice[] Levels { get; set; } = Array.Empty<LevelSlice>();
    }

    /// <summary>Era step (13 §6.1, 16 §1.5): development limit and the highest building level.</summary>
    public struct EraDef
    {
        /// <summary>Era number (1 «Ранняя»…).</summary>
        public int Era;

        /// <summary>First year.</summary>
        public int From;

        /// <summary>Development limit of the era.</summary>
        public int DevelopmentLimit;

        /// <summary>Highest building level.</summary>
        public int MaxLevel;
    }

    /// <summary>Founding of a holding on a free site (16 §1.3.3).</summary>
    public struct FoundingDef
    {
        /// <summary>Base price (× price index).</summary>
        public Fx Cost;

        /// <summary>Build time in months.</summary>
        public int Months;

        /// <summary>Lowest development of the county.</summary>
        public int MinDevelopment;
    }

    /// <summary>One innovation of the slice (<c>innovations_867.yaml</c>, 16 §1.5).</summary>
    public sealed class InnovationDef
    {
        /// <summary>Id (<c>inn.burh_bot</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Progress on the start date for tracked cultures, 0..100.</summary>
        public Fx Start { get; set; }

        /// <summary>Expected year of discovery in the «Летопись» mode.</summary>
        public int ExpectedYear { get; set; }

        /// <summary>Known from the start by untracked cultures (else locked until era 2).</summary>
        public bool OthersKnown { get; set; }
    }

    /// <summary>Innovations of the slice and the progress formula (16 §1.5).</summary>
    public sealed class InnovationTable
    {
        /// <summary>Empty table (no gating by innovations).</summary>
        public static readonly InnovationTable Empty = new InnovationTable();

        /// <summary>Culture ids whose progress is simulated.</summary>
        public string[] TrackedCultures { get; set; } = Array.Empty<string>();

        /// <summary>Year of the start values.</summary>
        public int StartYear { get; set; } = 867;

        /// <summary>Multiplier without «Почин».</summary>
        public Fx InitiativeMult { get; set; } = Fx.One;

        /// <summary>+share per development point above the reference.</summary>
        public Fx DevPerPoint { get; set; }

        /// <summary>Reference development.</summary>
        public int DevReference { get; set; } = 10;

        /// <summary>Definitions in file order (the index is the innovation number in the state).</summary>
        public List<InnovationDef> Defs { get; } = new List<InnovationDef>();

        /// <summary>Index of <paramref name="id"/>, or −1.</summary>
        public int IndexOf(string id)
        {
            for (int i = 0; i < Defs.Count; i++)
            {
                if (string.Equals(Defs[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>Council constants (17 §8, 05 §12).</summary>
    public sealed class CouncilRules
    {
        /// <summary>Lowest age of a councillor.</summary>
        public int MinAge { get; set; } = 16;

        /// <summary>Below this skill the task gives nothing («неумел»).</summary>
        public int MinSkill { get; set; } = 5;

        /// <summary>К = this × stewardship per year (11 §4.6).</summary>
        public Fx TreasurerDevelopPerPoint { get; set; } = Fx.FromRatio(24, 100);

        /// <summary>«Собирать подати»: domain income + this × stewardship.</summary>
        public Fx TreasurerTaxPerPoint { get; set; } = Fx.FromRatio(5, 1000);

        /// <summary>«Укрепить рубеж»: garrison +share.</summary>
        public Fx MarshalGarrisonPct { get; set; } = Fx.FromRatio(25, 100);

        /// <summary>«Укрепить рубеж»: siege against the county slower by this share.</summary>
        public Fx MarshalSiegeSlow { get; set; } = Fx.FromRatio(20, 100);

        /// <summary>«Сбор ополчения»: county levy +share.</summary>
        public Fx MarshalLevyPct { get; set; } = Fx.FromRatio(20, 100);

        /// <summary>Intrigue at which the spymaster reveals raid intents at «Замечены».</summary>
        public int SpymasterSpotIntrigue { get; set; } = 10;

        /// <summary>«Ладить с церковью»: piety per month per 5 learning.</summary>
        public Fx ChaplainPietyPer5 { get; set; } = Fx.FromRatio(1, 10);
    }

    /// <summary>
    /// Construction, founding, burh, era and council rules (<c>balance/construction.yaml</c>) and the innovations of the slice
    /// (<c>balance/innovations_867.yaml</c>), 16 §1, 17 §8. <see cref="Default"/> (no files) keeps the 11 §5.1 numbers without slice
    /// gating: every level up to 4, no requirements, no era limit.
    /// </summary>
    public sealed class WorksRules
    {
        /// <summary>Rules without slice data (tables built from text, synthetic worlds).</summary>
        public static WorksRules Default => new WorksRules();

        /// <summary>Deposit share of the price (16 §1.6.1).</summary>
        public Fx DepositShare { get; set; } = Fx.FromRatio(1, 4);

        /// <summary>Share of the paid gold returned on cancel.</summary>
        public Fx CancelRefundShare { get; set; } = Fx.Half;

        /// <summary>Planned constructions per realm.</summary>
        public int PlanSize { get; set; } = 3;

        /// <summary>«Доверить»: treasury after the deposit ≥ this × МД12.</summary>
        public Fx AutomationReserveMd12 { get; set; } = Fx.FromInt(3);

        /// <summary>Price and time multiplier of town walls level 1 in a Roman town.</summary>
        public Fx RomanWallsDiscount { get; set; } = Fx.FromRatio(3, 4);

        /// <summary>New AI constructions per ruler and month.</summary>
        public int AiMaxNewPerMonth { get; set; } = 1;

        /// <summary>Days constructions stand after a raid on the county.</summary>
        public int RaidStallDays { get; set; } = 90;

        /// <summary>Constructions stand in a besieged or occupied county.</summary>
        public bool SiegeStalls { get; set; } = true;

        /// <summary>Малые работы a realm may have under way at once (24 §4.2), apart from the places of the buildings.</summary>
        public int SmallWorksQueue { get; set; } = 2;

        /// <summary>Малые работы of the computer: the treasury after the order is at least this × МД12.</summary>
        public Fx SmallWorksAiReserveMd12 { get; set; } = Fx.FromInt(2);

        /// <summary>Малые работы the computer orders per ruler and month.</summary>
        public int SmallWorksAiMaxPerMonth { get; set; } = 1;

        /// <summary>A foreign neighbour is a danger to the computer when his full strength is at least this share of its own.</summary>
        public Fx SmallWorksAiFear { get; set; } = Fx.One;

        /// <summary>Holding slots of a county: max(start holdings, this).</summary>
        public int MinSlots { get; set; } = 3;

        /// <summary>Development opening the 4th slot.</summary>
        public int Slot4Development { get; set; } = 40;

        /// <summary>Development opening the 5th slot.</summary>
        public int Slot5Development { get; set; } = 60;

        /// <summary>Founding by holding kind (index <see cref="HoldingKind"/>; castle, town, temple).</summary>
        public FoundingDef[] Founding { get; } = new FoundingDef[(int)HoldingKind.Camp + 1];

        /// <summary>Burh garrison per hide.</summary>
        public Fx BurhGameScale { get; set; } = Fx.FromRatio(1, 4);

        /// <summary>Burh upkeep, gold per man and month.</summary>
        public Fx BurhUpkeepPerMan { get; set; } = Fx.FromRatio(2, 1000);

        /// <summary>Hides of a burh at a county centre without a roll entry.</summary>
        public int BurhCenterHides { get; set; } = 300;

        /// <summary>Share of the burh garrison taken from the field levy.</summary>
        public Fx BurhFieldLevyShare { get; set; } = Fx.Half;

        /// <summary>Completeness a burh needs to protect its neighbours.</summary>
        public Fx BurhProtectedCompleteness { get; set; } = Fx.Half;

        /// <summary>Raid loot multiplier under a burh's protection.</summary>
        public Fx BurhProtectedLoot { get; set; } = Fx.FromRatio(85, 100);

        /// <summary>Enemy supply multiplier under a burh's protection.</summary>
        public Fx BurhProtectedEnemySupply { get; set; } = Fx.FromRatio(8, 10);

        /// <summary>U of old Roman walls without town walls.</summary>
        public Fx RomanTownU { get; set; } = Fx.Half;

        /// <summary>Town garrison per U.</summary>
        public int TownGarrisonPerU { get; set; } = 100;

        /// <summary>Siege formula (16 §2.3.2): base days.</summary>
        public Fx SiegeBaseDays { get; set; } = Fx.FromInt(45);

        /// <summary>Siege formula: lowest U.</summary>
        public Fx SiegeMinU { get; set; } = Fx.Half;

        /// <summary>Siege formula: reference men.</summary>
        public int SiegeReferenceMen { get; set; } = 1000;

        /// <summary>Siege formula: lowest besieger count.</summary>
        public int SiegeMinMen { get; set; } = 500;

        /// <summary>Siege formula: engines factor.</summary>
        public Fx SiegeEnginesFactor { get; set; } = Fx.FromRatio(1, 4);

        /// <summary>Siege formula: per point of the commander's martial.</summary>
        public Fx SiegeMartialFactor { get; set; } = Fx.FromRatio(1, 100);

        /// <summary>Days to occupy a county with U = 0.</summary>
        public int OccupyDaysNoWalls { get; set; } = 5;

        /// <summary>Eras by first year (ascending); empty: one era without limits.</summary>
        public List<EraDef> Eras { get; } = new List<EraDef>();

        /// <summary>Р: development growth per neighbour ahead by <see cref="SpreadGap"/>.</summary>
        public Fx SpreadPerNeighbour { get; set; }

        /// <summary>Development gap of a pulling neighbour.</summary>
        public int SpreadGap { get; set; } = 10;

        /// <summary>Council constants.</summary>
        public CouncilRules Council { get; set; } = new CouncilRules();

        /// <summary>Slice data by building line index (null: no slice data, every level open up to the era maximum).</summary>
        public LineSlice?[] Lines { get; set; } = Array.Empty<LineSlice?>();

        /// <summary>Mints per realm.</summary>
        public int MintMaxPerRealm { get; set; } = 3;

        /// <summary>Effect share of the 2nd and 3rd mint.</summary>
        public Fx MintExtraShare { get; set; } = Fx.Half;

        /// <summary>Innovations (empty: no gating).</summary>
        public InnovationTable Innovations { get; set; } = InnovationTable.Empty;

        /// <summary>Index of the <c>walls</c> line (−1 when absent).</summary>
        public int WallsLine { get; set; } = -1;

        /// <summary>Index of the <c>town_walls</c> line (−1 when absent).</summary>
        public int TownWallsLine { get; set; } = -1;

        /// <summary>Index of the <c>mint</c> line (−1 when absent).</summary>
        public int MintLine { get; set; } = -1;

        /// <summary>Index of the <c>market</c> line (−1 when absent).</summary>
        public int MarketLine { get; set; } = -1;

        /// <summary>Index of the <c>school</c> line (−1 when absent).</summary>
        public int SchoolLine { get; set; } = -1;

        /// <summary>Slice data of level <paramref name="level"/> (1-based) of line <paramref name="line"/>, or null.</summary>
        public LevelSlice? Level(int line, int level)
        {
            if (line < 0 || line >= Lines.Length || level < 1)
            {
                return null;
            }

            LineSlice? s = Lines[line];
            return s != null && level <= s.Levels.Length ? s.Levels[level - 1] : null;
        }

        /// <summary>Era of <paramref name="year"/> (era 1 without data).</summary>
        public EraDef EraAt(int year)
        {
            EraDef best = new EraDef { Era = 1, From = 1, DevelopmentLimit = 100, MaxLevel = 4 };
            for (int i = 0; i < Eras.Count; i++)
            {
                if (Eras[i].From <= year)
                {
                    best = Eras[i];
                }
            }

            return best;
        }
    }
}
