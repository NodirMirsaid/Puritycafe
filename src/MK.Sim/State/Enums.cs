using System;

namespace MK.Sim.State
{
    /// <summary>Character bit flags (07 §5.2.1 <c>flags</c>). Stored as <see cref="uint"/>.</summary>
    [Flags]
    public enum CharacterFlags : uint
    {
        /// <summary>No flags.</summary>
        None = 0,

        /// <summary>Female; absence means male.</summary>
        Female = 1u << 0,

        /// <summary>Dead; <see cref="CharacterRow.Death"/> is meaningful only with this flag.</summary>
        Dead = 1u << 1,

        /// <summary>Holds at least one landed title.</summary>
        Ruler = 1u << 2,

        /// <summary>Imprisoned.</summary>
        Prisoner = 1u << 3,

        /// <summary>Excommunicated.</summary>
        Excommunicated = 1u << 4,

        /// <summary>Controlled by the player.</summary>
        Player = 1u << 5,

        /// <summary>Loaded from historical content (origin = history, not generated).</summary>
        Historical = 1u << 6,

        /// <summary>Hidden from the player UI.</summary>
        Hidden = 1u << 7,

        /// <summary>Cleric (bishop, abbot, priest; content <c>clergy</c> block or arrival role): does not inherit titles and is not matched in marriages.</summary>
        Clergy = 1u << 8,

        /// <summary>Widowed: the primary spouse died; cleared by a new marriage (DYN-04 widow remarriage).</summary>
        Widowed = 1u << 9,
    }

    /// <summary>Title tier of the simulation (07 §5.2.4: count / duke / king / emperor).</summary>
    public enum TitleTier : byte
    {
        /// <summary>Not set (invalid for a live title).</summary>
        None = 0,

        /// <summary>County title (граф).</summary>
        County = 1,

        /// <summary>Duchy (герцог).</summary>
        Duchy = 2,

        /// <summary>Kingdom (король).</summary>
        Kingdom = 3,

        /// <summary>Empire (император).</summary>
        Empire = 4,
    }

    /// <summary>Title bit flags (07 §5.2.4 <c>flags</c>).</summary>
    [Flags]
    public enum TitleFlags : ushort
    {
        /// <summary>No flags.</summary>
        None = 0,

        /// <summary>Titular: has no de jure territory.</summary>
        Titular = 1 << 0,

        /// <summary>Created during play.</summary>
        Dynamic = 1 << 1,

        /// <summary>Theocratic title.</summary>
        Theocracy = 1 << 2,

        /// <summary>Republic (reserved).</summary>
        Republic = 1 << 3,

        /// <summary>Game construct without a historical counterpart (12 §2, <c>game_construct</c>).</summary>
        GameConstruct = 1 << 4,
    }

    /// <summary>Holding type (07 §5.2.5).</summary>
    public enum HoldingKind : byte
    {
        /// <summary>Empty slot.</summary>
        Empty = 0,

        /// <summary>Castle.</summary>
        Castle = 1,

        /// <summary>Town.</summary>
        Town = 2,

        /// <summary>Temple / monastery.</summary>
        Temple = 3,

        /// <summary>Hillfort (городище): castle of the tribal government (11 §4.1).</summary>
        Hillfort = 4,

        /// <summary>Nomad camp (стан, 11 §4.1).</summary>
        Camp = 5,
    }

    /// <summary>
    /// Vassal contract level (Ряд, 05 §11.2): one setting per realm, chosen by the liege. The default
    /// value is the spec default (Равновесие).
    /// </summary>
    public enum VassalContract : byte
    {
        /// <summary>Равновесие: medium tax, medium levy (default).</summary>
        Balance = 0,

        /// <summary>Казна: high tax, low levy.</summary>
        Treasury = 1,

        /// <summary>Знамёна: low tax, high levy.</summary>
        Banners = 2,
    }

    /// <summary>
    /// Autonomy of a vassal under its liege (20 §9.5, Самостоятельность вассала), kept on the vassal's own
    /// <see cref="RulerRow"/>. The rules live in <see cref="MK.Sim.Economy.VassalContracts"/>.
    /// </summary>
    public enum VassalAutonomy : byte
    {
        /// <summary>Обычный: the Ряд of the realm applies in full (default).</summary>
        Ordinary = 0,

        /// <summary>Широкий: reserved, not used by any rule yet; the world loader refuses it.</summary>
        Wide = 1,

        /// <summary>Вольный: smallest dues, levy only by consent, own wars and alliances, no hand of the liege inside.</summary>
        Free = 2,
    }

    /// <summary>Court splendour (Пышность двора, 11 §6.6.4). The default value is the spec default.</summary>
    public enum CourtPomp : byte
    {
        /// <summary>Достойный двор (default).</summary>
        Proper = 0,

        /// <summary>Скромный двор.</summary>
        Modest = 1,

        /// <summary>Блистательный двор.</summary>
        Splendid = 2,
    }

    /// <summary>Retinue regiment type (дружина, 11 §6.6.1, 05 §14.2).</summary>
    public enum RegimentKind : byte
    {
        /// <summary>Копейщики.</summary>
        Spearmen = 0,

        /// <summary>Тяжёлая пехота.</summary>
        HeavyInfantry = 1,

        /// <summary>Стрелки.</summary>
        Archers = 2,

        /// <summary>Лёгкая конница.</summary>
        LightCavalry = 3,

        /// <summary>Тяжёлая конница.</summary>
        HeavyCavalry = 4,

        /// <summary>Осадные машины.</summary>
        SiegeEngines = 5,
    }

    /// <summary>Army state (07 §5.2.9, 05 §14.1–§14.7).</summary>
    public enum ArmyState : byte
    {
        /// <summary>Stationary.</summary>
        Idle = 0,

        /// <summary>Marching.</summary>
        Marching = 1,

        /// <summary>Besieging.</summary>
        Sieging = 2,

        /// <summary>In battle.</summary>
        Fighting = 3,

        /// <summary>Retreating.</summary>
        Retreating = 4,

        /// <summary>Gathering at a muster point (05 §14.1 «Созвать знамёна»): cannot march until <see cref="ArmyRow.ReadyOn"/>.</summary>
        Mustering = 5,
    }
}
