using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>
    /// How the holder of a county title holds the county (ADR-S3-01, 05 §10.1). Stored in <see cref="CountyRow.Tenure"/>.
    /// </summary>
    public enum CountyTenure : byte
    {
        /// <summary>Direct: the county is in the personal domain of the title holder (default).</summary>
        Direct = 0,

        /// <summary>
        /// Abstract holding (абстрактное держание): the title holder keeps the county title, but the county is
        /// administered by an unnamed holder who is not a character ("шир под элдорменом без имени", 05 §10.1).
        /// The county does not count against the domain limit and pays the holder only the vassal share (11 §6.3).
        /// </summary>
        Abstract = 1,
    }

    /// <summary>Economic region of a county for the era multiplier of development growth (11 §4.6, R-06).</summary>
    public enum EconomicRegion : byte
    {
        /// <summary>Europe (column «Европа», default).</summary>
        Europe = 0,

        /// <summary>Near East and North Africa (column «Ближний Восток, Сев. Африка»).</summary>
        MiddleEast = 1,
    }

    /// <summary>Debt stage of a treasury (11 §8.1). Stored in <see cref="RulerRow.DebtStage"/>.</summary>
    public enum DebtStage : byte
    {
        /// <summary>«Казна в порядке»: gold ≥ 0.</summary>
        None = 0,

        /// <summary>«Пустая казна»: 0 … −2 × МД12.</summary>
        Empty = 1,

        /// <summary>«Долг»: −2 … −6 × МД12.</summary>
        Debt = 2,

        /// <summary>«Несостоятельность»: −6 … −12 × МД12.</summary>
        Insolvency = 3,

        /// <summary>«Предел»: below −12 × МД12 — gold spending blocked except upkeep, retinue disbanded regiment by regiment.</summary>
        Limit = 4,
    }

    /// <summary>Solemn deeds with a gold cost in МД12 (11 §6.6.6 «Торжественные деяния»).</summary>
    public enum CeremonyKind : byte
    {
        /// <summary>Коронация (king and emperor).</summary>
        Coronation = 0,

        /// <summary>Королевская свадьба.</summary>
        RoyalWedding = 1,

        /// <summary>Погребение правителя (paid by the heir, priced by the deceased's rank).</summary>
        Funeral = 2,

        /// <summary>Великий пир.</summary>
        GreatFeast = 3,
    }

}
