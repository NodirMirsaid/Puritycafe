using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.War;

namespace MK.Sim.War
{
    /// <summary>Table traits of a unit card (22 §2.2): the closed list of the first release. Names and texts are data (<c>battle.yaml → table_traits</c>).</summary>
    [Flags]
    public enum LineTrait : ushort
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>«Стена щитов»: the enemy's Обстрел on this main card is the lower value.</summary>
        ShieldWall = 1,

        /// <summary>«Броня»: the same against the Обстрел.</summary>
        Armor = 2,

        /// <summary>«Стойкие»: the first «Дрогнула» of the battle is not set on a column with such a main card.</summary>
        Steady = 4,

        /// <summary>«Обстрел»: a column with such a card gets the Надбавка «Обстрел».</summary>
        Volley = 8,

        /// <summary>«Верхом»: род Конные, the lower arrow against Стрелки.</summary>
        MountedScouts = 16,

        /// <summary>«На стенах»: +1 on the wall works when the card is the main one of the defence.</summary>
        OnWalls = 32,
    }

    /// <summary>The lines of the Надбавка under «Надо N+» (22 §4.5). Names and icons are data (<c>battle.yaml → parts</c>).</summary>
    public enum LinePartKind
    {
        /// <summary>«Числом».</summary>
        Numbers = 0,

        /// <summary>«Стрелка рода».</summary>
        Arrow = 1,

        /// <summary>«Обстрел».</summary>
        Volley = 2,

        /// <summary>«Место»: a tile or a work.</summary>
        Place = 3,

        /// <summary>«На стенах».</summary>
        OnWalls = 4,

        /// <summary>«Вожак».</summary>
        Leader = 5,

        /// <summary>«Дрогнула».</summary>
        Shaken = 6,

        /// <summary>«Свежие силы».</summary>
        Fresh = 7,

        /// <summary>Наказ «Навалиться».</summary>
        Press = 8,

        /// <summary>A Приём of the template press.</summary>
        Card = 9,
    }

    /// <summary>The eight templates of a Приём (22 §4.8).</summary>
    public enum LineTemplate
    {
        /// <summary>«Нажим»: +V to a column this round.</summary>
        Press = 0,

        /// <summary>«Стойка»: a lost roll is softer by V rungs.</summary>
        Guard = 1,

        /// <summary>«Знак»: a Благой знак to us in a column.</summary>
        Sign = 2,

        /// <summary>«Сбор»: Дух +V (not above the start), all own «Дрогнула» removed.</summary>
        Rally = 3,

        /// <summary>«Залп»: the Обстрел of the column +V this round.</summary>
        Volley = 4,

        /// <summary>«Поединок» (release 2).</summary>
        Duel = 5,

        /// <summary>«Погоня»: if the battle is won, the pursuit +V.</summary>
        Chase = 6,

        /// <summary>«Уход» (release 2).</summary>
        Escape = 7,
    }

    /// <summary>Flags of a Приём (22 §4.8).</summary>
    [Flags]
    public enum LineCardFlags
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>A lost roll is harsher by one rung.</summary>
        Risk = 1,

        /// <summary>Removes the «Место» of the tile.</summary>
        CancelPlace = 2,

        /// <summary>Acts on every column.</summary>
        AllColumns = 4,

        /// <summary>On an own natural 1 the leader rolls his fate.</summary>
        FateOn1 = 8,

        /// <summary>An equal Дух after the last round is ours.</summary>
        WinsTie = 16,
    }

    /// <summary>Where a Приём may be played (22 §4.8 <c>where</c>).</summary>
    public enum LineWhere
    {
        /// <summary>No column (rally, chase).</summary>
        None = 0,

        /// <summary>Any own column.</summary>
        Any = 1,

        /// <summary>The column of the ruler.</summary>
        Ruler = 2,

        /// <summary>A column with a led card.</summary>
        Leader = 3,

        /// <summary>The main card is of one of the suits.</summary>
        Suit = 4,

        /// <summary>The main card has one of the traits.</summary>
        Trait = 5,

        /// <summary>The tile is one of the listed.</summary>
        Tile = 6,
    }

    /// <summary>What a side must have for a Приём to come into its hand (22 §4.8 «Условие»).</summary>
    public enum LineArmyNeed
    {
        /// <summary>Nothing.</summary>
        Any = 0,

        /// <summary>A card of one of the suits.</summary>
        Suit = 1,

        /// <summary>A card with one of the traits.</summary>
        Trait = 2,

        /// <summary>A card whose kind grants this Приём (<c>units.yaml → grants</c>).</summary>
        Grant = 3,

        /// <summary>The ruler is with the army.</summary>
        Ruler = 4,

        /// <summary>A bishop among the nobles.</summary>
        Bishop = 5,
    }

    /// <summary>A род войск (22 §2.1).</summary>
    public sealed class LineSuitDef
    {
        /// <summary>Index in <see cref="LineRules.Suits"/>.</summary>
        public int Index { get; set; }

        /// <summary>Id (<c>spears</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name («Копья»).</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Shape of the icon (<c>circle</c>).</summary>
        public string Shape { get; set; } = string.Empty;

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>Battle classes that belong to the suit (the check of <c>units.yaml → suit</c>).</summary>
        public List<string> Classes { get; } = new List<string>();
    }

    /// <summary>A table trait (22 §2.2).</summary>
    public sealed class LineTableTraitDef
    {
        /// <summary>Id (<c>shield_wall</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>The flag.</summary>
        public LineTrait Flag { get; set; }

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>One line of text.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>The suit the trait gives to a card (−1 — none; «Верхом» → Конные).</summary>
        public int Suit { get; set; } = -1;

        /// <summary>Classes for which <see cref="Suit"/> replaces the suit of the class.</summary>
        public List<string> FromClasses { get; } = new List<string>();
    }

    /// <summary>A rung of the outcome of a roll (22 §4.6).</summary>
    public sealed class LineRungDef
    {
        /// <summary>Index (0 «Потеснили»).</summary>
        public int Index { get; set; }

        /// <summary>The rung covers «сверх нужного» up to this value.</summary>
        public int Upto { get; set; }

        /// <summary>Id (<c>pushed</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Дух the loser loses.</summary>
        public int Morale { get; set; }

        /// <summary>The loser's column gets «Дрогнула».</summary>
        public bool Shaken { get; set; }

        /// <summary>The leader of the column rolls his fate with a Дурной знак after the battle.</summary>
        public bool LeaderFateBadSign { get; set; }

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;
    }

    /// <summary>A row of the arrows of the suits (22 §2.3).</summary>
    public sealed class LineArrowDef
    {
        /// <summary>Suit of our main card.</summary>
        public int Ours { get; set; }

        /// <summary>Suit of the enemy's main card.</summary>
        public int Theirs { get; set; }

        /// <summary>Надбавка.</summary>
        public int Value { get; set; }

        /// <summary>Надбавка of a card with «Верхом» (equal to <see cref="Value"/> when the row has none).</summary>
        public int ScoutsValue { get; set; }

        /// <summary>The words on the arrow.</summary>
        public string TextRu { get; set; } = string.Empty;
    }

    /// <summary>A named thing with a line of text and a drawing: a line of the Надбавка, a Наказ, a state.</summary>
    public sealed class LineTextDef
    {
        /// <summary>Id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>One line of text (may be empty).</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>Shape of the icon (states).</summary>
        public string Shape { get; set; } = string.Empty;
    }

    /// <summary>A line of «Как играть» (22 §12.4): the numbers in it are already put in from the rules.</summary>
    public sealed class LineHelpDef
    {
        /// <summary>Id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Battle step from which it is shown (22 §8.2).</summary>
        public int Step { get; set; }

        /// <summary>Title.</summary>
        public string TitleRu { get; set; } = string.Empty;

        /// <summary>Text.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>Key of the icon.</summary>
        public string Art { get; set; } = string.Empty;
    }

    /// <summary>A Приём (22 §4.8, §10.5).</summary>
    public sealed class LineCardDef
    {
        /// <summary>Index in <see cref="LineRules.Cards"/>.</summary>
        public int Index { get; set; }

        /// <summary>Id (<c>shield_wall</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Template.</summary>
        public LineTemplate Template { get; set; }

        /// <summary>V of the template.</summary>
        public int Value { get; set; }

        /// <summary>Where it may be played.</summary>
        public LineWhere Where { get; set; }

        /// <summary>Mask of suits, traits or tiles of <see cref="Where"/>.</summary>
        public uint WhereMask { get; set; }

        /// <summary>The text of <c>where</c> as written.</summary>
        public string WhereText { get; set; } = string.Empty;

        /// <summary>Only this side may hold it: −1 any, 0 the attacker, 1 the defender.</summary>
        public int Side { get; set; } = -1;

        /// <summary>What the army must have.</summary>
        public LineArmyNeed Army { get; set; }

        /// <summary>Mask of suits or traits of <see cref="Army"/>.</summary>
        public uint ArmyMask { get; set; }

        /// <summary>Bits of the rounds in which it may be played.</summary>
        public int Rounds { get; set; }

        /// <summary>Flags.</summary>
        public LineCardFlags Flags { get; set; }

        /// <summary>Дух at once (not above the start).</summary>
        public int MoraleNow { get; set; }

        /// <summary>Дух when the column of the card wins its roll (not above the start).</summary>
        public int MoraleOnWin { get; set; }

        /// <summary>Release (1 — the first; 2 — after the stop gate).</summary>
        public int Release { get; set; }

        /// <summary>Text of the card.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>Text of the condition.</summary>
        public string CondRu { get; set; } = string.Empty;

        /// <summary>Source key of <c>content/sources.yaml</c> (<c>src.asser</c>) or «[ИГРА]».</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Locus in the source (may be empty).</summary>
        public string Locus { get; set; } = string.Empty;

        /// <summary>Reliability letter; empty for «[ИГРА]» without one.</summary>
        public string Rel { get; set; } = string.Empty;

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>True when the card may be played in <paramref name="round"/>.</summary>
        public bool InRound(int round) => (Rounds & (1 << round)) != 0;

        /// <summary>True when the card has the flag.</summary>
        public bool Has(LineCardFlags flag) => (Flags & flag) != 0;
    }

    /// <summary>A wall of the Приступ (22 §4.12; package 7).</summary>
    public sealed class LineStormWall
    {
        /// <summary>From this U.</summary>
        public Fx UFrom { get; set; }

        /// <summary>«Место» of the defence.</summary>
        public int Place { get; set; }

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;
    }

    /// <summary>
    /// Rules of the battle on three columns (22 §4, §9): <c>balance/battle.yaml</c>, <c>ground.yaml</c> and
    /// <c>statuses.yaml</c>. Every number of the rules lives here; the code of <c>War/Line</c> has none. Not hashed: balance.
    /// </summary>
    public sealed class LineRules
    {
        /// <summary>Number of rounds of a battle (Сшибка, Сеча, Перелом): the layout of the dice slots and of the state.</summary>
        public const int RoundCount = 3;

        /// <summary>Number of columns of a full battle.</summary>
        public const int MaxColumns = 3;

        private static readonly string[] PartIds = { "numbers", "arrow", "volley", "place", "on_walls", "leader", "shaken", "fresh", "press", "card" };
        private static readonly string[] TraitIds = { "shield_wall", "armor", "steady", "volley", "mounted_scouts", "on_walls" };

        /// <summary>Ids of the parts in the order of <see cref="LinePartKind"/>.</summary>
        public static IReadOnlyList<string> PartKindIds => PartIds;

        /// <summary>Ids of the table traits in the order of the bits of <see cref="LineTrait"/>.</summary>
        public static IReadOnlyList<string> TraitFlagIds => TraitIds;

        /// <summary>Version of the file.</summary>
        public int Version { get; set; }

        /// <summary>Release of the Приёмы that is switched on (1).</summary>
        public int Release { get; set; }

        /// <summary>Columns of a full battle (3).</summary>
        public int Columns { get; set; }

        /// <summary>Names of the columns («Левое крыло», «Середина», «Правое крыло»).</summary>
        public string[] ColumnNamesRu { get; set; } = Array.Empty<string>();

        /// <summary>Ids of the rounds (<c>clash</c>, <c>melee</c>, <c>turn</c>).</summary>
        public string[] RoundIds { get; set; } = Array.Empty<string>();

        /// <summary>Names of the rounds.</summary>
        public string[] RoundNamesRu { get; set; } = Array.Empty<string>();

        /// <summary>«Надо» at equal Надбавки (11).</summary>
        public int NeedBase { get; set; }

        /// <summary>Lowest «Надо» (2).</summary>
        public int NeedMin { get; set; }

        /// <summary>Highest «Надо» (20).</summary>
        public int NeedMax { get; set; }

        /// <summary>Мощь per step of Выучка, percent.</summary>
        public int DrillStepPct { get; set; }

        /// <summary>Мощь per step of Снаряжение, percent.</summary>
        public int GearStepPct { get; set; }

        /// <summary>Highest Выучка.</summary>
        public int DrillMax { get; set; }

        /// <summary>Highest Снаряжение.</summary>
        public int GearMax { get; set; }

        /// <summary>«Числом»: the ratio of Мощь ×1000 from which the n-th rung starts.</summary>
        public int[] NumbersThresholds { get; set; } = Array.Empty<int>();

        /// <summary>Cap of «Числом».</summary>
        public int NumbersCap { get; set; }

        /// <summary>Rungs of the outcome, by «сверх нужного».</summary>
        public List<LineRungDef> Rungs { get; } = new List<LineRungDef>();

        /// <summary>Extra Дух the loser loses when the die shows 20 for the winner («Слава»).</summary>
        public int Nat20Extra { get; set; }

        /// <summary>Extra Дух the loser loses when his die shows 1 («Смятение»).</summary>
        public int Nat1Extra { get; set; }

        /// <summary>«Дрогнула» (−2).</summary>
        public int Shaken { get; set; }

        /// <summary>The arrow acts when our main card is at least this share of the enemy's main card, percent.</summary>
        public int ArrowFairSharePct { get; set; }

        /// <summary>Arrows of the suits.</summary>
        public List<LineArrowDef> Arrows { get; } = new List<LineArrowDef>();

        /// <summary>Обстрел against a main card with «Стена щитов» or «Броня».</summary>
        public int VolleyBase { get; set; }

        /// <summary>Обстрел against a main card without them.</summary>
        public int VolleyUnshielded { get; set; }

        /// <summary>The shooters are «few» below this share of the men of the enemy column, percent.</summary>
        public int VolleyThinPct { get; set; }

        /// <summary>Обстрел of the few is lower by this.</summary>
        public int VolleyThinPenalty { get; set; }

        /// <summary>Конные of the enemy column cancel the Обстрел from this share of our shooters, percent.</summary>
        public int VolleyRidersCancelPct { get; set; }

        /// <summary>The words of the Обстрел.</summary>
        public string VolleyTextRu { get; set; } = string.Empty;

        /// <summary>«На стенах».</summary>
        public int OnWallsValue { get; set; }

        /// <summary>Ids of the works that count as walls for «На стенах».</summary>
        public string[] OnWallsWorks { get; set; } = Array.Empty<string>();

        /// <summary>«Вожак»: the lowest skill that gives the Надбавка.</summary>
        public int LeaderMin { get; set; }

        /// <summary>«Вожак»: the skill of the higher Надбавка.</summary>
        public int LeaderHigh { get; set; }

        /// <summary>«Вожак».</summary>
        public int LeaderValue { get; set; }

        /// <summary>«Вожак» at the high skill.</summary>
        public int LeaderHighValue { get; set; }

        /// <summary>Cap of «Вожак».</summary>
        public int LeaderCap { get; set; }

        /// <summary>«Свежие силы» by the round of entry.</summary>
        public int[] FreshByRound { get; set; } = Array.Empty<int>();

        /// <summary>«Свежие силы» need a card of at least this share of the Мощь of the enemy column, percent.</summary>
        public int FreshMinSharePct { get; set; }

        /// <summary>«Навалиться»: to the column.</summary>
        public int PressValue { get; set; }

        /// <summary>«Навалиться»: to the other own columns (−1).</summary>
        public int PressOthers { get; set; }

        /// <summary>«Упереться»: rungs softer.</summary>
        public int BraceSoften { get; set; }

        /// <summary>Most cards in the Запас.</summary>
        public int ReserveMaxCards { get; set; }

        /// <summary>Most Мощь in the Запас, percent of the army.</summary>
        public int ReserveMaxPowerPct { get; set; }

        /// <summary>Size of a hand.</summary>
        public int HandSize { get; set; }

        /// <summary>Size of a hand of a commander with the high martial.</summary>
        public int HandSizeHighMartial { get; set; }

        /// <summary>The high martial of the hand.</summary>
        public int HandHighMartial { get; set; }

        /// <summary>Base of the Дух (8).</summary>
        public int MoraleBase { get; set; }

        /// <summary>Cap of the pluses of the Дух.</summary>
        public int MoralePlusCap { get; set; }

        /// <summary>Cap of the minuses of the Дух.</summary>
        public int MoraleMinusCap { get; set; }

        /// <summary>The lines of the Дух at the start of a battle of the world (19 §5.3, 22 §4.9): the numbers of <c>morale.parts</c>.</summary>
        public LineMoraleParts MoraleParts { get; } = new LineMoraleParts();

        /// <summary>The pursuit and the fates after a battle of the world (19 §5.8): the numbers of <c>aftermath</c>.</summary>
        public LineAftermathRules Aftermath { get; } = new LineAftermathRules();

        /// <summary>Days of the rounds of a Стычка on the table: after the start, after Сшибка, after Сеча (22 §4.13).</summary>
        public int[] SkirmishRoundDays { get; } = new int[RoundCount];

        /// <summary>The battle step of a game that has not chosen one (22 §8.2; package 3 lets it grow from 0).</summary>
        public int StartStep { get; set; }

        /// <summary>A skirmish: both sides have fewer men than this…</summary>
        public int SkirmishMenBelow { get; set; }

        /// <summary>…or a side has fewer cards than this.</summary>
        public int SkirmishCardsBelow { get; set; }

        /// <summary>The battle step (22 §8.2) from which each Наказ is open, by <see cref="LineOrderKind"/>.</summary>
        public int[] OrderSteps { get; } = new int[6];

        /// <summary>The battle step from which the player places his cards himself.</summary>
        public int DeployStep { get; set; }

        /// <summary>The highest battle step: every rule is open.</summary>
        public int FullStep { get; set; }

        /// <summary>«Весть»: the enemy's Запас is open when our commander's martial is higher by this.</summary>
        public int ScoutingMartialEdge { get; set; }

        /// <summary>Loss weight of a card whose column ended the battle «Дрогнула».</summary>
        public Fx LossShakenColumn { get; set; }

        /// <summary>The losses of the loser grow with the Дух the winner has left up to this one (22 §4.10 п. 3).</summary>
        public int LossMoraleCap { get; set; }

        /// <summary>The first round, from 0, in which «Отступить» may be given (22 §4.7).</summary>
        public int RetreatFromRound { get; set; }

        /// <summary>Loss weight of a card that stayed in the Запас.</summary>
        public Fx LossUnusedReserve { get; set; }

        /// <summary>Воевода: the worth of a «Дрогнула» per round left.</summary>
        public Fx CommanderStateValue { get; set; }

        /// <summary>Воевода: the worth of a «Дрогнула» in the price of a column G(m).</summary>
        public Fx CommanderShakenWeightInLine { get; set; }

        /// <summary>Воевода: the price of spending a Приём per round left.</summary>
        public Fx CommanderCardKeep { get; set; }

        /// <summary>Воевода: the lasting worth of a reserve card per round left and point of Надбавка.</summary>
        public Fx CommanderReserveLasting { get; set; }

        /// <summary>Воевода: the price of an early entry by round.</summary>
        public Fx[] CommanderReserveWait { get; set; } = Array.Empty<Fx>();

        /// <summary>Воевода: a reserve is kept from this many cards.</summary>
        public int CommanderReserveMinCards { get; set; }

        /// <summary>Воевода: the reserve card is at least this share of the army, percent.</summary>
        public int CommanderReserveMinPowerPct { get; set; }

        /// <summary>Воевода: the chance of the second best Наказ, percent.</summary>
        public int CommanderSecondBestPct { get; set; }

        /// <summary>Воевода: …below this martial.</summary>
        public int CommanderSecondBestBelowMartial { get; set; }

        /// <summary>Воевода: passes of the improvement of a line.</summary>
        public int CommanderImprovePasses { get; set; }

        /// <summary>«Совет воеводы» (23 §5.2): the line of advice lies open up to this battle step; above it — by a touch.</summary>
        public int AdviceOpenUntilStep { get; set; }

        /// <summary>Готовые строи (23 §4.2) in the order of <c>formations.list</c>: <see cref="MK.Sim.State.ArmyRow.Formation"/> is the index + 1.</summary>
        public List<LineFormationDef> Formations { get; } = new List<LineFormationDef>();

        /// <summary>Index in <see cref="Formations"/> of the formation a player's army stands in until he sets his own (<c>formations.default</c>).</summary>
        public int FormationDefault { get; set; }

        /// <summary>A formation worse than the commander's line by this many points of a hundred gets a warning line (<c>formations.warn_points</c>).</summary>
        public int FormationWarnPoints { get; set; }

        /// <summary>Index of a Готовый строй by id; −1 when unknown.</summary>
        public int FormationIndex(string id)
        {
            for (int i = 0; i < Formations.Count; i++)
            {
                if (string.Equals(Formations[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Walls of the Приступ.</summary>
        public List<LineStormWall> StormWalls { get; } = new List<LineStormWall>();

        /// <summary>Приступ: cap of «Числом» at the gate.</summary>
        public int StormGateTightCap { get; set; }

        /// <summary>Приступ: the attacker's Обстрел.</summary>
        public int StormAttackerVolley { get; set; }

        /// <summary>Приступ: the least ratio of the men.</summary>
        public Fx StormMinRatio { get; set; }

        /// <summary>Приступ: days of «Лестницы и таран».</summary>
        public int StormPrepareDays { get; set; }

        /// <summary>Приступ: the least men for the preparation.</summary>
        public int StormPrepareMinMen { get; set; }

        /// <summary>Приступ: the «Место» of the prepared tile.</summary>
        public int StormPreparePlace { get; set; }

        /// <summary>Suits.</summary>
        public List<LineSuitDef> Suits { get; } = new List<LineSuitDef>();

        /// <summary>Table traits.</summary>
        public List<LineTableTraitDef> TableTraits { get; } = new List<LineTableTraitDef>();

        /// <summary>Names of the lines of the Надбавка, by <see cref="LinePartKind"/>.</summary>
        public LineTextDef[] Parts { get; set; } = Array.Empty<LineTextDef>();

        /// <summary>Texts of the Наказы (ids: none, unit, press, brace, card, auto, retreat).</summary>
        public List<LineTextDef> OrderTexts { get; } = new List<LineTextDef>();

        /// <summary>«Как играть», in the order of the page.</summary>
        public List<LineHelpDef> Help { get; } = new List<LineHelpDef>();

        /// <summary>Names of the kinds of Приёмы, by <see cref="LineTemplate"/> (22 §4.8: «Нажим», «Стойка»…).</summary>
        public string[] TemplateNamesRu { get; } = new string[TemplateCount];

        internal const int TemplateCount = (int)LineTemplate.Escape + 1;

        /// <summary>Приёмы.</summary>
        public List<LineCardDef> Cards { get; } = new List<LineCardDef>();

        /// <summary>States (<c>statuses.yaml</c>).</summary>
        public List<LineTextDef> Statuses { get; } = new List<LineTextDef>();

        /// <summary>Tiles and works (<c>ground.yaml</c>).</summary>
        public LineGround Ground { get; set; } = new LineGround();

        /// <summary>Index of the suit Конные (the Обстрел rule and «Верхом»).</summary>
        public int SuitRiders { get; set; } = -1;

        /// <summary>Index of the highest rung.</summary>
        public int TopRung => Rungs.Count - 1;

        /// <summary>The cache of the forecasts of these rules (<see cref="LineOdds"/>).</summary>
        internal Dictionary<LineOddsInput, LineChance> OddsCache { get; } = new Dictionary<LineOddsInput, LineChance>();

        /// <summary>Work grids of the forecast, kept between calls (used under the lock of <see cref="OddsCache"/>).</summary>
        internal ulong[]? OddsBufferA { get; set; }

        /// <summary>The second work grid.</summary>
        internal ulong[]? OddsBufferB { get; set; }

        /// <summary>The price G(m) of a column by difference (<see cref="LinePolicy"/>), filled on the first use; the rules do not change after loading.</summary>
        internal long[]? WorthCache { get; set; }

        /// <summary>True when a Наказ of this kind is open at battle step <paramref name="step"/> (22 §8.2).</summary>
        public bool Opens(int step, LineOrderKind kind) => step >= OrderSteps[(int)kind];

        /// <summary>Index of a suit by id; −1 when unknown.</summary>
        public int SuitIndex(string id)
        {
            for (int i = 0; i < Suits.Count; i++)
            {
                if (string.Equals(Suits[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Index of a Приём by id; −1 when unknown.</summary>
        public int CardIndex(string id)
        {
            for (int i = 0; i < Cards.Count; i++)
            {
                if (string.Equals(Cards[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Index of a round by id (<c>clash</c>); −1 when unknown.</summary>
        public int RoundIndex(string id) => Array.IndexOf(RoundIds, id);

        /// <summary>The flag of a table trait id; <see cref="LineTrait.None"/> when unknown.</summary>
        public static LineTrait TraitFlag(string id)
        {
            int i = Array.IndexOf(TraitIds, id);
            return i < 0 ? LineTrait.None : (LineTrait)(1 << i);
        }

        /// <summary>The table trait of a flag (null when the data has none).</summary>
        public LineTableTraitDef? TableTrait(LineTrait flag)
        {
            for (int i = 0; i < TableTraits.Count; i++)
            {
                if (TableTraits[i].Flag == flag)
                {
                    return TableTraits[i];
                }
            }

            return null;
        }

        /// <summary>The text of a Наказ by id (null when unknown).</summary>
        public LineTextDef? OrderText(string id)
        {
            for (int i = 0; i < OrderTexts.Count; i++)
            {
                if (OrderTexts[i].Id == id)
                {
                    return OrderTexts[i];
                }
            }

            return null;
        }

        /// <summary>The state by id (null when unknown).</summary>
        public LineTextDef? Status(string id)
        {
            for (int i = 0; i < Statuses.Count; i++)
            {
                if (Statuses[i].Id == id)
                {
                    return Statuses[i];
                }
            }

            return null;
        }

        /// <summary>The rung of «сверх нужного» <paramref name="over"/> (22 §4.6).</summary>
        public int RungOf(int over)
        {
            for (int i = 0; i < Rungs.Count; i++)
            {
                if (over <= Rungs[i].Upto)
                {
                    return i;
                }
            }

            return Rungs.Count - 1;
        }

        /// <summary>
        /// The suit the rule of 22 §2.1 gives to a kind of class <paramref name="classId"/> with the table traits
        /// <paramref name="traits"/>: the suit of a trait that replaces it for this class, else the suit of the class; −1 when
        /// no suit lists the class.
        /// </summary>
        public int SuitByRule(string classId, LineTrait traits)
        {
            for (int i = 0; i < TableTraits.Count; i++)
            {
                LineTableTraitDef t = TableTraits[i];
                if (t.Suit >= 0 && (traits & t.Flag) != 0 && t.FromClasses.Contains(classId))
                {
                    return t.Suit;
                }
            }

            for (int i = 0; i < Suits.Count; i++)
            {
                if (Suits[i].Classes.Contains(classId))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Checks the table fields of every kind of <paramref name="catalog"/> against these rules (22 §2.1: «загрузчик сверяет
        /// его с правилом и падает при расхождении») and sets <see cref="UnitKindDef.LineSuit"/> and
        /// <see cref="UnitKindDef.LineTraits"/>. Throws <see cref="MK.Sim.Balance.BalanceLoadException"/> with the name of the
        /// kind on a missing or unknown suit, an unknown trait, a suit that contradicts the class, or a granted Приём the kind
        /// could never open.
        /// </summary>
        public void Bind(UnitCatalog catalog, string file)
        {
            if (catalog is null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            for (int k = 0; k < catalog.Kinds.Count; k++)
            {
                UnitKindDef d = catalog.Kinds[k];
                string at = file + ":0: kinds: kind '" + d.Id + "': ";
                if (d.Suit.Length == 0)
                {
                    throw new MK.Sim.Balance.BalanceLoadException(at + "suit is missing (battle.yaml is loaded, every kind needs a род войск: 22 §2.1)");
                }

                int suit = SuitIndex(d.Suit);
                if (suit < 0)
                {
                    throw new MK.Sim.Balance.BalanceLoadException(at + "unknown suit '" + d.Suit + "'");
                }

                LineTrait traits = LineTrait.None;
                for (int t = 0; t < d.TableTraits.Count; t++)
                {
                    LineTrait flag = TraitFlag(d.TableTraits[t]);
                    if (flag == LineTrait.None || TableTrait(flag) == null)
                    {
                        throw new MK.Sim.Balance.BalanceLoadException(at + "unknown table trait '" + d.TableTraits[t] + "'");
                    }

                    if ((traits & flag) != 0)
                    {
                        throw new MK.Sim.Balance.BalanceLoadException(at + "table trait '" + d.TableTraits[t] + "' is listed twice");
                    }

                    traits |= flag;
                }

                int rule = SuitByRule(d.ClassId, traits);
                if (rule != suit)
                {
                    throw new MK.Sim.Balance.BalanceLoadException(at + "suit '" + d.Suit + "' contradicts class '" + d.ClassId + "' (the rule of 22 §2.1 gives '"
                        + (rule < 0 ? "?" : Suits[rule].Id) + "')");
                }

                d.LineSuit = suit;
                d.LineTraits = traits;
            }
        }
    }
}

namespace MK.Sim.War
{
    /// <summary>Numbers of the lines of the Дух (<c>battle.yaml → morale.parts</c>; the list is that of 19 §5.3).</summary>
    public sealed class LineMoraleParts
    {
        /// <summary>Воинское of the commander from which he gives <see cref="CommanderValue"/>.</summary>
        public int CommanderMin { get; set; }

        /// <summary>Воинское from which he gives <see cref="CommanderHighValue"/>.</summary>
        public int CommanderHigh { get; set; }

        /// <summary>Дух of a good commander.</summary>
        public int CommanderValue { get; set; }

        /// <summary>Дух of a great commander.</summary>
        public int CommanderHighValue { get; set; }

        /// <summary>Удаль from which a noble counts.</summary>
        public int NobleProwess { get; set; }

        /// <summary>Дух per such noble.</summary>
        public int NobleEach { get; set; }

        /// <summary>The most the nobles give.</summary>
        public int NobleCap { get; set; }

        /// <summary>The defence on its own land.</summary>
        public int OwnLand { get; set; }

        /// <summary>The defence in its capital (instead of <see cref="OwnLand"/>).</summary>
        public int Capital { get; set; }

        /// <summary>The ruler on the field.</summary>
        public int Ruler { get; set; }

        /// <summary>A card with a vow and a churchman among the nobles.</summary>
        public int Vow { get; set; }

        /// <summary>A card of «Своя земля» in the county it came from.</summary>
        public int HomeGround { get; set; }

        /// <summary>«Пахари» on their own land.</summary>
        public int Ploughmen { get; set; }

        /// <summary>The supply (percent) below which the army is hungry.</summary>
        public int HungerBelowPct { get; set; }

        /// <summary>Дух of a hungry army (negative).</summary>
        public int Hunger { get; set; }

        /// <summary>The supply (percent) below which the army starves.</summary>
        public int StarvingBelowPct { get; set; }

        /// <summary>Дух of a starving army (negative).</summary>
        public int Starving { get; set; }

        /// <summary>Share of the men (percent) past their term above which the army counts as overdue.</summary>
        public int OverdueSharePct { get; set; }

        /// <summary>Дух of an overdue army (negative).</summary>
        public int Overdue { get; set; }

        /// <summary>«Перевес в битве» of a Весть (the former +N to the roll).</summary>
        public int Edge { get; set; }

        /// <summary>A leader of 19 §8 fighting in his own shire (the former +v to the roll).</summary>
        public int LeaderShire { get; set; }

        /// <summary>A raid caught pillaging (negative; the former «Рассеяны»).</summary>
        public int Scattered { get; set; }
    }

    /// <summary>Numbers of the pursuit and of the fates (<c>battle.yaml → aftermath</c>; the rules are those of 19 §5.8).</summary>
    public sealed class LineAftermathRules
    {
        /// <summary>The trait of the cards that ride after the beaten.</summary>
        public string HorseTrait { get; set; } = string.Empty;

        /// <summary>Share of the winner's men (percent) with that trait that gives <see cref="HorseValue"/>.</summary>
        public int HorseSharePct { get; set; }

        /// <summary>The bonus of the riders to the pursuit.</summary>
        public int HorseValue { get; set; }

        /// <summary>«Числом» of the whole armies is divided by this…</summary>
        public int NumbersDivisor { get; set; }

        /// <summary>…and gives at most this much to the pursuit.</summary>
        public int NumbersCap { get; set; }

        /// <summary>The trait of the cards that slip away by forest paths.</summary>
        public string PathsTrait { get; set; } = string.Empty;

        /// <summary>Share of the loser's men (percent) with that trait that raises the threshold.</summary>
        public int PathsSharePct { get; set; }

        /// <summary>How much the threshold of the pursuit grows in or near a forest.</summary>
        public int PathsThreshold { get; set; }

        /// <summary>A loser dies on this or less.</summary>
        public int LoserDead { get; set; }

        /// <summary>The same in a great battle.</summary>
        public int LoserDeadGreat { get; set; }

        /// <summary>A loser is captured on this or less.</summary>
        public int LoserCaptured { get; set; }

        /// <summary>The same after a pursuit that caught the loser.</summary>
        public int LoserCapturedPursued { get; set; }

        /// <summary>A loser is wounded on this or less.</summary>
        public int LoserWounded { get; set; }

        /// <summary>A winner rolls again on this or less…</summary>
        public int WinnerRollsAgainOn { get; set; }

        /// <summary>…and dies on this or less of the second die (wounded otherwise).</summary>
        public int WinnerDead { get; set; }

        /// <summary>The extra die of a leader sent to his fate by a Приём: wounded on this or less.</summary>
        public int FatedWounded { get; set; }

        /// <summary>The banner of a beaten side is taken when its bearer rolled this or less.</summary>
        public int BannerOn { get; set; }

        /// <summary>Prestige for a taken banner.</summary>
        public int BannerPrestige { get; set; }

        /// <summary>Prestige for each «Слава».</summary>
        public int GloryPrestige { get; set; }

        /// <summary>
        /// The beaten side loses at most this share (in percent) of the men the winner brought to the field: forty men do not
        /// cut down two thousand, whatever the dice said.
        /// </summary>
        public int LoserLossCapOfWinnerPct { get; set; }
    }
}

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/battle.yaml</c>, <c>ground.yaml</c> and <c>statuses.yaml</c> (22 §10): strict, as <c>war.yaml</c>.</summary>
    public static partial class BalanceLoader
    {
        /// <summary>Rules of the battle on three columns (22 §10.1). Optional: without it <see cref="WarRules.Line"/> is null.</summary>
        public const string BattleFile = "battle.yaml";

        /// <summary>Tiles and works (22 §10.3); required next to <see cref="BattleFile"/>.</summary>
        public const string GroundFile = "ground.yaml";

        /// <summary>States (22 §10.4); required next to <see cref="BattleFile"/>.</summary>
        public const string StatusesFile = "statuses.yaml";

        private static readonly string[] TemplateKeys = { "press", "guard", "sign", "rally", "volley", "duel", "chase", "escape" };
        private static readonly string[] CardFlagKeys = { "risk", "cancel_place", "all_columns", "fate_on_1", "wins_tie" };
        private static readonly string[] OrderTextKeys = { "none", "unit", "press", "brace", "card", "auto", "retreat" };
        private static readonly string[] StatusKeys = { "shaken", "fresh", "steady", "tight", "good_sign", "bad_sign" };
        private static readonly string[] RelKeys = { "A", "B", "C", "A/B", "A/C", "B/C", "-" };

        /// <summary>
        /// Loads the three files from <paramref name="directory"/> into <see cref="WarRules.Line"/> when <c>battle.yaml</c> is
        /// there, and checks the table fields of <c>units.yaml</c> against them.
        /// </summary>
        private static void LoadLine(string directory, WarRules rules)
        {
            string battle = Path.Combine(directory, BattleFile);
            if (!File.Exists(battle))
            {
                return;
            }

            string ground = Path.Combine(directory, GroundFile);
            string statuses = Path.Combine(directory, StatusesFile);
            if (!File.Exists(ground))
            {
                throw new BalanceLoadException(GroundFile + ":0: the file is missing (" + BattleFile + " needs it)");
            }

            if (!File.Exists(statuses))
            {
                throw new BalanceLoadException(StatusesFile + ":0: the file is missing (" + BattleFile + " needs it)");
            }

            LineRules line = ParseLine(File.ReadAllText(battle), File.ReadAllText(ground), File.ReadAllText(statuses));
            if (rules.Catalog.Enabled)
            {
                line.Bind(rules.Catalog, UnitsFile);
            }

            rules.Line = line;
        }

        /// <summary>Parses the texts of <c>battle.yaml</c>, <c>ground.yaml</c> and <c>statuses.yaml</c> and checks them against each other.</summary>
        public static LineRules ParseLine(string battleYaml, string groundYaml, string statusesYaml)
        {
            var r = new LineRules();
            Map root = Root(battleYaml, BattleFile);
            if (root.Str("schema") != "mk.balance.battle/1")
            {
                throw root.Error("schema", "expected 'mk.balance.battle/1'");
            }

            root.Str("owner");
            root.Str("status");
            r.Version = root.Int("version", 1, 1);
            r.Release = root.Has("release") ? root.Int("release", 1, 9) : 1;
            r.Columns = root.Int("columns", LineRules.MaxColumns, LineRules.MaxColumns);
            r.ColumnNamesRu = Exactly(root, "column_names_ru", r.Columns);
            r.RoundIds = Exactly(root, "rounds", LineRules.RoundCount);
            Distinct(root, "rounds", r.RoundIds);
            r.RoundNamesRu = Exactly(root, "round_names_ru", LineRules.RoundCount);

            Map need = root.Sub("need");
            r.NeedMin = need.Int("min", 1, 20);
            r.NeedMax = need.Int("max", r.NeedMin, 20);
            r.NeedBase = need.Int("base", r.NeedMin, r.NeedMax);
            need.Done();

            Map power = root.Sub("power");
            r.DrillStepPct = power.Int("drill_step_pct", 0, 100);
            r.GearStepPct = power.Int("gear_step_pct", 0, 100);
            r.DrillMax = power.Int("drill_max", 0, 9);
            r.GearMax = power.Int("gear_max", 0, 9);
            power.Done();

            Map numbers = root.Sub("numbers");
            r.NumbersCap = numbers.Int("cap", 0, 20);
            r.NumbersThresholds = numbers.Ints("thresholds", 1001, 1000000);
            if (r.NumbersThresholds.Length != r.NumbersCap)
            {
                throw numbers.Error("thresholds", "expected " + r.NumbersCap + " thresholds (one per rung up to cap), got " + r.NumbersThresholds.Length);
            }

            for (int i = 1; i < r.NumbersThresholds.Length; i++)
            {
                if (r.NumbersThresholds[i] <= r.NumbersThresholds[i - 1])
                {
                    throw numbers.Error("thresholds", "must rise: " + r.NumbersThresholds[i] + " after " + r.NumbersThresholds[i - 1]);
                }
            }

            numbers.Done();

            int last = 0;
            foreach (Map g in root.List("rungs"))
            {
                var rung = new LineRungDef
                {
                    Index = r.Rungs.Count,
                    Upto = g.Int("upto", last + 1, 99),
                    Id = g.Str("id"),
                    NameRu = g.Str("name_ru"),
                    Morale = g.Int("morale", 1, 20),
                    Shaken = g.Bool("shaken"),
                    LeaderFateBadSign = g.Has("leader_fate_bad_sign") && g.Bool("leader_fate_bad_sign"),
                    Art = g.Has("art") ? g.Str("art") : string.Empty,
                };
                g.Done();
                if (r.Rungs.Exists(x => x.Id == rung.Id))
                {
                    throw root.Error("rungs", "duplicate rung '" + rung.Id + "'");
                }

                last = rung.Upto;
                r.Rungs.Add(rung);
            }

            if (r.Rungs.Count == 0 || last < 20)
            {
                throw root.Error("rungs", "the last rung must cover «сверх нужного» up to at least 20");
            }

            r.Nat20Extra = root.Int("nat20_extra", 0, 20);
            r.Nat1Extra = root.Int("nat1_extra", 0, 20);
            r.Shaken = root.Int("shaken", -20, 0);

            // Suits and traits first: the arrows, the tiles and the cards refer to them.
            foreach (Map s in root.List("suits"))
            {
                var suit = new LineSuitDef { Index = r.Suits.Count, Id = s.Str("id"), NameRu = s.Str("name_ru"), Shape = s.Str("shape"), Art = s.Str("art") };
                foreach (string c in s.Strs("classes"))
                {
                    if (Array.IndexOf(UnitKeys, c) < 0)
                    {
                        throw s.Error("classes", "unknown class '" + c + "'");
                    }

                    foreach (LineSuitDef other in r.Suits)
                    {
                        if (other.Classes.Contains(c))
                        {
                            throw s.Error("classes", "class '" + c + "' already belongs to suit '" + other.Id + "'");
                        }
                    }

                    suit.Classes.Add(c);
                }

                s.Done();
                if (r.SuitIndex(suit.Id) >= 0)
                {
                    throw root.Error("suits", "duplicate suit '" + suit.Id + "'");
                }

                r.Suits.Add(suit);
            }

            if (r.Suits.Count == 0 || r.Suits.Count > 8)
            {
                throw root.Error("suits", "expected 1…8 suits");
            }

            r.SuitRiders = r.SuitIndex("riders");
            if (r.SuitRiders < 0)
            {
                throw root.Error("suits", "the suit 'riders' is required (the Обстрел rule of 22 §4.5 names it)");
            }

            foreach (Map t in root.List("table_traits"))
            {
                var def = new LineTableTraitDef { Id = t.Str("id"), NameRu = t.Str("name_ru"), TextRu = t.Str("text_ru") };
                def.Flag = LineRules.TraitFlag(def.Id);
                if (def.Flag == LineTrait.None)
                {
                    throw t.Error("id", "unknown table trait '" + def.Id + "' (the list is closed: " + string.Join(", ", LineRules.TraitFlagIds) + ")");
                }

                if (r.TableTrait(def.Flag) != null)
                {
                    throw t.Error("id", "duplicate table trait '" + def.Id + "'");
                }

                if (t.Has("suit"))
                {
                    def.Suit = r.SuitIndex(t.Str("suit"));
                    if (def.Suit < 0)
                    {
                        throw t.Error("suit", "unknown suit '" + t.Str("suit") + "'");
                    }

                    foreach (string c in t.Strs("from_classes"))
                    {
                        if (Array.IndexOf(UnitKeys, c) < 0)
                        {
                            throw t.Error("from_classes", "unknown class '" + c + "'");
                        }

                        def.FromClasses.Add(c);
                    }
                }

                t.Done();
                r.TableTraits.Add(def);
            }

            foreach (string id in LineRules.TraitFlagIds)
            {
                if (r.TableTrait(LineRules.TraitFlag(id)) == null)
                {
                    throw root.Error("table_traits", "the table trait '" + id + "' is missing");
                }
            }

            Map arrow = root.Sub("arrow");
            r.ArrowFairSharePct = arrow.Int("fair_share_pct", 0, 100);
            foreach (Map a in arrow.List("table"))
            {
                var def = new LineArrowDef { Ours = SuitOf(r, a, "ours"), Theirs = SuitOf(r, a, "theirs"), Value = a.Int("value", 0, 10), TextRu = a.Str("text_ru") };
                def.ScoutsValue = a.Has("scouts_value") ? a.Int("scouts_value", 0, 10) : def.Value;
                a.Done();
                if (r.Arrows.Exists(x => x.Ours == def.Ours && x.Theirs == def.Theirs))
                {
                    throw arrow.Error("table", "duplicate arrow " + r.Suits[def.Ours].Id + " → " + r.Suits[def.Theirs].Id);
                }

                r.Arrows.Add(def);
            }

            arrow.Done();

            Map volley = root.Sub("volley");
            r.VolleyBase = volley.Int("base", 0, 10);
            r.VolleyUnshielded = volley.Int("unshielded", r.VolleyBase, 10);
            r.VolleyThinPct = volley.Int("thin_pct", 0, 100);
            r.VolleyThinPenalty = volley.Int("thin_penalty", 0, 10);
            r.VolleyRidersCancelPct = volley.Int("riders_cancel_share_pct", 0, 1000);
            r.VolleyTextRu = volley.Str("text_ru");
            volley.Done();

            Map walls = root.Sub("on_walls");
            r.OnWallsValue = walls.Int("value", 0, 10);
            r.OnWallsWorks = walls.Strs("works");
            walls.Done();

            Map leader = root.Sub("leader");
            r.LeaderMin = leader.Int("min", 1, 100);
            r.LeaderHigh = leader.Int("high", r.LeaderMin, 100);
            r.LeaderValue = leader.Int("value", 0, 10);
            r.LeaderHighValue = leader.Int("high_value", r.LeaderValue, 10);
            r.LeaderCap = leader.Int("cap", 0, 10);
            leader.Done();

            Map fresh = root.Sub("fresh");
            r.FreshByRound = fresh.Ints("by_round", 0, 10);
            if (r.FreshByRound.Length != LineRules.RoundCount)
            {
                throw fresh.Error("by_round", "expected " + LineRules.RoundCount + " values, one per round");
            }

            r.FreshMinSharePct = fresh.Int("min_share_pct", 0, 1000);
            fresh.Done();

            Map orders = root.Sub("orders");
            Map press = orders.Sub("press");
            r.PressValue = press.Int("value", 0, 10);
            r.PressOthers = press.Int("others", -10, 0);
            press.Done();
            Map brace = orders.Sub("brace");
            r.BraceSoften = brace.Int("soften", 0, 10);
            brace.Done();
            Map retreat = orders.Sub("retreat");
            r.RetreatFromRound = retreat.Int("from_round", 1, LineRules.RoundCount) - 1;
            retreat.Done();
            orders.Done();

            Map reserve = root.Sub("reserve");
            r.ReserveMaxCards = reserve.Int("max_cards", 0, 12);
            r.ReserveMaxPowerPct = reserve.Int("max_power_pct", 0, 100);
            reserve.Done();

            Map hand = root.Sub("hand");
            r.HandSize = hand.Int("size", 0, LineState.HandSlots);
            r.HandSizeHighMartial = hand.Int("size_high_martial", r.HandSize, LineState.HandSlots);
            r.HandHighMartial = hand.Int("high_martial", 0, 100);
            hand.Done();

            Map morale = root.Sub("morale");
            r.MoraleBase = morale.Int("base", 1, LineOdds.MaxMorale);
            r.MoralePlusCap = morale.Int("plus_cap", 0, LineOdds.MaxMorale - r.MoraleBase);
            r.MoraleMinusCap = morale.Int("minus_cap", 0, r.MoraleBase - 1);
            Map mp = morale.Sub("parts");
            LineMoraleParts parts = r.MoraleParts;
            Map mc = mp.Sub("commander");
            parts.CommanderMin = mc.Int("min", 0, 100);
            parts.CommanderHigh = mc.Int("high", parts.CommanderMin, 100);
            parts.CommanderValue = mc.Int("value", 0, 10);
            parts.CommanderHighValue = mc.Int("high_value", parts.CommanderValue, 10);
            mc.Done();
            Map mn = mp.Sub("nobles");
            parts.NobleProwess = mn.Int("prowess", 0, 100);
            parts.NobleEach = mn.Int("each", 0, 10);
            parts.NobleCap = mn.Int("cap", 0, 10);
            mn.Done();
            Map mh = mp.Sub("home");
            parts.OwnLand = mh.Int("own_land", 0, 10);
            parts.Capital = mh.Int("capital", parts.OwnLand, 10);
            mh.Done();
            parts.Ruler = mp.Int("ruler", 0, 10);
            parts.Vow = mp.Int("vow", 0, 10);
            parts.HomeGround = mp.Int("home_ground", 0, 10);
            parts.Ploughmen = mp.Int("ploughmen", 0, 10);
            Map mu = mp.Sub("hunger");
            parts.HungerBelowPct = mu.Int("below_pct", 0, 100);
            parts.Hunger = mu.Int("value", -10, 0);
            parts.StarvingBelowPct = mu.Int("starving_below_pct", 0, parts.HungerBelowPct);
            parts.Starving = mu.Int("starving_value", -10, parts.Hunger);
            mu.Done();
            Map mo = mp.Sub("overdue");
            parts.OverdueSharePct = mo.Int("share_pct", 0, 100);
            parts.Overdue = mo.Int("value", -10, 0);
            mo.Done();
            parts.Edge = mp.Int("edge", 0, 10);
            parts.LeaderShire = mp.Int("leader_shire", 0, 10);
            parts.Scattered = mp.Int("scattered", -10, 0);
            mp.Done();
            morale.Done();

            Map after = root.Sub("aftermath");
            LineAftermathRules am = r.Aftermath;
            Map ap = after.Sub("pursuit");
            am.HorseTrait = ap.Str("horse_trait");
            am.HorseSharePct = ap.Int("horse_share_pct", 0, 100);
            am.HorseValue = ap.Int("horse_value", 0, 20);
            am.NumbersDivisor = ap.Int("numbers_divisor", 1, 20);
            am.NumbersCap = ap.Int("numbers_cap", 0, 20);
            am.PathsTrait = ap.Str("paths_trait");
            am.PathsSharePct = ap.Int("paths_share_pct", 0, 100);
            am.PathsThreshold = ap.Int("paths_threshold", 0, 20);
            ap.Done();
            Map af = after.Sub("fates");
            am.LoserDead = af.Int("loser_dead", 0, 20);
            am.LoserDeadGreat = af.Int("loser_dead_great", am.LoserDead, 20);
            am.LoserCaptured = af.Int("loser_captured", am.LoserDeadGreat, 20);
            am.LoserCapturedPursued = af.Int("loser_captured_pursued", am.LoserCaptured, 20);
            am.LoserWounded = af.Int("loser_wounded", am.LoserCaptured, 20);
            am.WinnerRollsAgainOn = af.Int("winner_rolls_again_on", 0, 20);
            am.WinnerDead = af.Int("winner_dead", 0, 20);
            am.FatedWounded = af.Int("fated_wounded", 0, 20);
            am.BannerOn = af.Int("banner_on", 0, 20);
            af.Done();
            am.BannerPrestige = after.Int("banner_prestige", 0, 1000);
            am.GloryPrestige = after.Int("glory_prestige", 0, 1000);
            am.LoserLossCapOfWinnerPct = after.Int("loser_loss_cap_of_winner_pct", 1, 100000);
            after.Done();

            Map skirmish = root.Sub("skirmish");
            r.SkirmishMenBelow = skirmish.Int("men_below", 0, 1000000);
            r.SkirmishCardsBelow = skirmish.Int("cards_below", 0, 64);
            int[] days = skirmish.Ints("round_days", 1, 30);
            if (days.Length != LineRules.RoundCount)
            {
                throw skirmish.Error("round_days", "expected " + LineRules.RoundCount + " numbers of days");
            }

            Array.Copy(days, r.SkirmishRoundDays, LineRules.RoundCount);
            skirmish.Done();

            Map loss = root.Sub("loss_weights");
            r.LossShakenColumn = loss.Positive("shaken_column");
            r.LossUnusedReserve = loss.Positive("unused_reserve");
            loss.Done();
            r.LossMoraleCap = root.Int("loss_morale_cap", 0, LineOdds.MaxMorale);

            Map steps = root.Sub("steps");
            r.FullStep = steps.Int("full", 0, 9);
            r.DeployStep = steps.Int("deploy", 0, r.FullStep);
            r.OrderSteps[(int)LineOrderKind.Unit] = steps.Int("unit", 0, r.FullStep);
            r.OrderSteps[(int)LineOrderKind.Press] = steps.Int("press", 0, r.FullStep);
            r.OrderSteps[(int)LineOrderKind.Brace] = steps.Int("brace", 0, r.FullStep);
            r.OrderSteps[(int)LineOrderKind.Card] = steps.Int("card", 0, r.FullStep);
            r.OrderSteps[(int)LineOrderKind.Retreat] = steps.Int("retreat", 0, r.FullStep);
            r.StartStep = steps.Int("start", 0, r.FullStep);
            steps.Done();
            Map scouting = root.Sub("scouting");
            r.ScoutingMartialEdge = scouting.Int("martial_edge", 0, 100);
            scouting.Done();

            Map cmd = root.Sub("commander");
            r.CommanderStateValue = cmd.NonNegative("state_value");
            r.CommanderShakenWeightInLine = cmd.NonNegative("shaken_weight_in_line");
            r.CommanderCardKeep = cmd.NonNegative("card_keep");
            r.CommanderReserveLasting = cmd.NonNegative("reserve_lasting");
            string[] wait = cmd.Strs("reserve_wait");
            if (wait.Length != LineRules.RoundCount)
            {
                throw cmd.Error("reserve_wait", "expected " + LineRules.RoundCount + " values, one per round");
            }

            r.CommanderReserveWait = new Fx[wait.Length];
            for (int i = 0; i < wait.Length; i++)
            {
                r.CommanderReserveWait[i] = CheckRange(ParseFx(wait[i], m => cmd.Error("reserve_wait", m)), Fx.Zero, null, m => cmd.Error("reserve_wait", m));
            }

            r.CommanderReserveMinCards = cmd.Int("reserve_min_cards", 0, 64);
            r.CommanderReserveMinPowerPct = cmd.Int("reserve_min_power_pct", 0, 100);
            r.CommanderSecondBestPct = cmd.Int("second_best_pct", 0, 100);
            r.CommanderSecondBestBelowMartial = cmd.Int("second_best_below_martial", 0, 100);
            r.CommanderImprovePasses = cmd.Int("improve_passes", 0, 1000);
            r.AdviceOpenUntilStep = cmd.Int("advice_open_until_step", 0, r.FullStep);
            cmd.Done();
            ParseFormations(root.Sub("formations"), r);

            Map storm = root.Sub("storm");
            foreach (Map w in storm.List("walls"))
            {
                r.StormWalls.Add(new LineStormWall { UFrom = w.NonNegative("u_from"), Place = w.Int("place", 0, 10), NameRu = w.Str("name_ru") });
                w.Done();
            }

            r.StormGateTightCap = storm.Int("gate_tight_cap", 0, 20);
            r.StormAttackerVolley = storm.Int("attacker_volley", -10, 0);
            r.StormMinRatio = storm.Positive("min_ratio");
            Map prep = storm.Sub("prepare");
            r.StormPrepareDays = prep.Int("days", 0, 3650);
            r.StormPrepareMinMen = prep.Int("min_men", 0, 1000000);
            r.StormPreparePlace = prep.Int("place", -10, 0);
            prep.Done();
            storm.Done();

            r.Parts = new LineTextDef[LineRules.PartKindIds.Count];
            foreach (Map p in root.List("parts"))
            {
                LineTextDef def = TextDef(p, false);
                int kind = IndexIn(LineRules.PartKindIds, def.Id);
                if (kind < 0 || r.Parts[kind] != null)
                {
                    throw p.Error("id", kind < 0 ? "unknown part '" + def.Id + "'" : "duplicate part '" + def.Id + "'");
                }

                p.Done();
                r.Parts[kind] = def;
            }

            for (int i = 0; i < r.Parts.Length; i++)
            {
                if (r.Parts[i] == null)
                {
                    throw root.Error("parts", "the part '" + LineRules.PartKindIds[i] + "' is missing");
                }
            }

            foreach (Map o in root.List("order_texts"))
            {
                LineTextDef def = TextDef(o, true);
                if (Array.IndexOf(OrderTextKeys, def.Id) < 0 || r.OrderText(def.Id) != null)
                {
                    throw o.Error("id", "unknown or duplicate order '" + def.Id + "'");
                }

                o.Done();
                r.OrderTexts.Add(def);
            }

            foreach (string id in OrderTextKeys)
            {
                if (r.OrderText(id) == null)
                {
                    throw root.Error("order_texts", "the order '" + id + "' is missing");
                }
            }

            foreach (Map t in root.List("template_texts"))
            {
                int at = Array.IndexOf(TemplateKeys, t.Str("id"));
                if (at < 0 || r.TemplateNamesRu[at] != null)
                {
                    throw t.Error("id", "unknown or duplicate template");
                }

                r.TemplateNamesRu[at] = t.Str("name_ru");
                t.Done();
            }

            for (int i = 0; i < TemplateKeys.Length; i++)
            {
                if (string.IsNullOrEmpty(r.TemplateNamesRu[i]))
                {
                    throw root.Error("template_texts", "the template '" + TemplateKeys[i] + "' is missing");
                }
            }

            foreach (Map h in root.List("help"))
            {
                r.Help.Add(new LineHelpDef
                {
                    Id = h.Str("id"),
                    Step = h.Int("step", 0, r.FullStep),
                    TitleRu = HelpText(h, "title_ru", r),
                    TextRu = HelpText(h, "text_ru", r),
                    Art = h.Str("art"),
                });
                h.Done();
            }

            // Ground before the cards: `where: tile:…` names tiles; the tiles name cards (`opens_card`), checked after.
            r.Ground = ParseGround(groundYaml, r);
            foreach (string w in r.OnWallsWorks)
            {
                if (r.Ground.WorkIndex(w) < 0)
                {
                    throw root.Error("on_walls", "unknown work '" + w + "' (not in " + GroundFile + ")");
                }
            }

            foreach (Map c in root.List("cards"))
            {
                r.Cards.Add(ParseLineCard(c, r));
            }

            foreach (LineTileDef t in r.Ground.Tiles)
            {
                if (t.OpensCard.Length != 0 && r.CardIndex(t.OpensCard) < 0)
                {
                    throw new BalanceLoadException(GroundFile + ":0: tiles: tile '" + t.Id + "': opens_card: unknown card '" + t.OpensCard + "' (not in " + BattleFile + ")");
                }
            }

            root.Done();
            ParseStatuses(statusesYaml, r);
            return r;
        }

        // Готовые строи (23 §4.2, §6.5): the shares of the columns, the rule of the Запас, the conditions, and — apart — where the
        // WORDS of the name come from (`words`) and that the layout itself is a convention of the game (`layout: game`).
        private static void ParseFormations(Map f, LineRules r)
        {
            string byDefault = f.Str("default");
            r.FormationWarnPoints = f.Int("warn_points", 0, 100);
            foreach (Map m in f.List("list"))
            {
                var d = new LineFormationDef { Index = r.Formations.Count, Id = m.Str("id"), NameRu = m.Str("name_ru") };
                if (r.FormationIndex(d.Id) >= 0)
                {
                    throw m.Error("id", "duplicate formation '" + d.Id + "'");
                }

                if (m.Has("share_by"))
                {
                    if (m.Str("share_by") != "place" || m.Has("share"))
                    {
                        throw m.Error("share_by", "expected 'place', and no 'share' beside it");
                    }

                    d.ShareByPlace = true;
                    d.Strong = m.Int("strong", 34, 98);
                }
                else
                {
                    int[] share = m.Ints("share", 1, 98);
                    if (share.Length != LineRules.MaxColumns || share[0] + share[1] + share[2] != 100)
                    {
                        throw m.Error("share", "expected three shares of the columns that make a hundred");
                    }

                    Array.Copy(share, d.Share, share.Length);
                }

                string reserve = m.Str("reserve");
                d.ReserveByCommander = reserve == "commander" || (reserve == "none" ? false : throw m.Error("reserve", "expected commander or none"));
                d.MinCards = m.Has("min_cards") ? m.Int("min_cards", LineRules.MaxColumns, 64) : 0;
                d.Layout = m.Str("layout");
                if (d.Layout != "game")
                {
                    throw m.Error("layout", "expected 'game': the layout of a formation is a convention of the game (23 §4.2)");
                }

                if (m.Has("name_ru_by_set"))
                {
                    Map names = m.Sub("name_ru_by_set");
                    foreach (string set in names.Keys())
                    {
                        d.NameRuBySet[set] = names.Str(set);
                    }

                    names.Done();
                }

                if (m.Has("need"))
                {
                    Map need = m.Sub("need");
                    d.NeedDefender = need.Has("defender") && need.Int("defender", 0, 1) == 1;
                    d.NeedPlaceTile = need.Has("place_tile") && need.Int("place_tile", 0, 1) == 1;
                    need.Done();
                }

                Map words = m.Sub("words");
                d.WordsSource = words.Str("source");
                d.WordsRu = words.Str("name_ru");
                d.WordsLocus = words.Str("locus");
                d.WordsRel = words.Str("rel");
                d.WordsVerify = words.Int("verify", 0, 1) == 1;
                words.Done();
                if (!d.WordsSource.StartsWith("src.", StringComparison.Ordinal))
                {
                    throw m.Error("words", "the words of the name need a source of content/sources.yaml (src.*)");
                }

                r.Formations.Add(d);
                m.Done();
            }

            r.FormationDefault = r.FormationIndex(byDefault);
            if (r.FormationDefault < 0)
            {
                throw f.Error("default", "unknown formation '" + byDefault + "'");
            }

            LineFormationDef first = r.Formations[r.FormationDefault];
            if (first.MinCards > 0 || first.NeedDefender || first.NeedPlaceTile || first.ShareByPlace)
            {
                throw f.Error("default", "the default formation must have no conditions: it stands in every battle");
            }

            if (r.Formations.Count > 200)
            {
                throw f.Error("list", "at most 200 formations (a byte of the army row names one)");
            }

            f.Done();
        }

        private static LineCardDef ParseLineCard(Map c, LineRules r)
        {
            var d = new LineCardDef { Index = r.Cards.Count, Id = c.Str("id"), NameRu = c.Str("name_ru") };
            if (r.CardIndex(d.Id) >= 0)
            {
                throw c.Error("id", "duplicate card '" + d.Id + "'");
            }

            int template = Array.IndexOf(TemplateKeys, c.Str("template"));
            if (template < 0)
            {
                throw c.Error("template", "unknown template '" + c.Str("template") + "' (22 §4.8: " + string.Join(", ", TemplateKeys) + ")");
            }

            d.Template = (LineTemplate)template;
            d.Value = c.Has("value") ? c.Int("value", 0, 20) : 0;
            foreach (string f in c.Strs("flags"))
            {
                int fi = Array.IndexOf(CardFlagKeys, f);
                if (fi < 0)
                {
                    throw c.Error("flags", "unknown flag '" + f + "'");
                }

                d.Flags |= (LineCardFlags)(1 << fi);
            }

            foreach (string round in c.Strs("rounds"))
            {
                int ri = r.RoundIndex(round);
                if (ri < 0)
                {
                    throw c.Error("rounds", "unknown round '" + round + "'");
                }

                d.Rounds |= 1 << ri;
            }

            if (d.Rounds == 0)
            {
                throw c.Error("rounds", "a card needs at least one round");
            }

            d.WhereText = c.Str("where");
            ParseWhere(c, r, d);
            bool noColumn = d.Template == LineTemplate.Rally || d.Template == LineTemplate.Chase || d.Template == LineTemplate.Escape || d.Template == LineTemplate.Duel;
            if (noColumn != (d.Where == LineWhere.None) && !d.Has(LineCardFlags.AllColumns))
            {
                throw c.Error("where", noColumn ? "template '" + TemplateKeys[template] + "' has no column: expected 'none'" : "template '" + TemplateKeys[template] + "' needs a column");
            }

            if (c.Has("side"))
            {
                string side = c.Str("side");
                d.Side = side == "attacker" ? 0 : side == "defender" ? 1 : side == "any" ? -1 : throw c.Error("side", "expected attacker, defender or any");
            }

            if (c.Has("army"))
            {
                ParseArmyNeed(c, r, d);
            }

            d.MoraleNow = c.Has("morale_now") ? c.Int("morale_now", 0, 20) : 0;
            d.MoraleOnWin = c.Has("morale_on_win") ? c.Int("morale_on_win", 0, 20) : 0;
            d.Release = c.Int("release", 1, 9);
            d.TextRu = c.Str("text_ru");
            d.CondRu = c.Has("cond_ru") ? c.Str("cond_ru") : string.Empty;
            d.Source = c.Str("source");
            d.Locus = c.Has("locus") ? c.Str("locus") : string.Empty;
            string rel = c.Str("rel");
            if (Array.IndexOf(RelKeys, rel) < 0)
            {
                throw c.Error("rel", "expected one of " + string.Join(", ", RelKeys));
            }

            d.Rel = rel == "-" ? string.Empty : rel;
            if (!d.Source.StartsWith("src.", StringComparison.Ordinal) && d.Source != "[ИГРА]")
            {
                throw c.Error("source", "expected a key of content/sources.yaml (src.…) or «[ИГРА]»");
            }

            d.Art = c.Has("art") ? c.Str("art") : string.Empty;
            c.Done();
            return d;
        }

        private static void ParseWhere(Map c, LineRules r, LineCardDef d)
        {
            string text = d.WhereText;
            int colon = text.IndexOf(':');
            string head = colon < 0 ? text : text.Substring(0, colon);
            string[] args = colon < 0 ? Array.Empty<string>() : Bars(text.Substring(colon + 1));
            switch (head)
            {
                case "none":
                    d.Where = LineWhere.None;
                    break;
                case "any":
                    d.Where = LineWhere.Any;
                    break;
                case "ruler":
                    d.Where = LineWhere.Ruler;
                    break;
                case "leader":
                    d.Where = LineWhere.Leader;
                    break;
                case "suit":
                    d.Where = LineWhere.Suit;
                    d.WhereMask = SuitMask(c, r, "where", args);
                    break;
                case "trait":
                    d.Where = LineWhere.Trait;
                    d.WhereMask = TraitMask(c, "where", args);
                    break;
                case "tile":
                    d.Where = LineWhere.Tile;
                    foreach (string a in args)
                    {
                        int ti = r.Ground.TileIndex(a);
                        if (ti < 0)
                        {
                            throw c.Error("where", "unknown tile '" + a + "'");
                        }

                        d.WhereMask |= 1u << ti;
                    }

                    break;
                default:
                    throw c.Error("where", "unknown target '" + text + "' (22 §4.8: none, any, ruler, leader, suit:…, trait:…, tile:…)");
            }

            if ((d.Where == LineWhere.Suit || d.Where == LineWhere.Trait || d.Where == LineWhere.Tile) && d.WhereMask == 0)
            {
                throw c.Error("where", "'" + head + ":' needs at least one id");
            }
        }

        private static void ParseArmyNeed(Map c, LineRules r, LineCardDef d)
        {
            string text = c.Str("army");
            int colon = text.IndexOf(':');
            string head = colon < 0 ? text : text.Substring(0, colon);
            string[] args = colon < 0 ? Array.Empty<string>() : Bars(text.Substring(colon + 1));
            switch (head)
            {
                case "any":
                    d.Army = LineArmyNeed.Any;
                    break;
                case "grant":
                    d.Army = LineArmyNeed.Grant;
                    break;
                case "ruler":
                    d.Army = LineArmyNeed.Ruler;
                    break;
                case "bishop":
                    d.Army = LineArmyNeed.Bishop;
                    break;
                case "suit":
                    d.Army = LineArmyNeed.Suit;
                    d.ArmyMask = SuitMask(c, r, "army", args);
                    break;
                case "trait":
                    d.Army = LineArmyNeed.Trait;
                    d.ArmyMask = TraitMask(c, "army", args);
                    break;
                default:
                    throw c.Error("army", "unknown condition '" + text + "' (any, grant, ruler, bishop, suit:…, trait:…)");
            }
        }

        private static uint SuitMask(Map c, LineRules r, string key, string[] ids)
        {
            uint mask = 0;
            foreach (string id in ids)
            {
                int si = r.SuitIndex(id);
                if (si < 0)
                {
                    throw c.Error(key, "unknown suit '" + id + "'");
                }

                mask |= 1u << si;
            }

            return mask;
        }

        private static uint TraitMask(Map c, string key, string[] ids)
        {
            uint mask = 0;
            foreach (string id in ids)
            {
                LineTrait flag = LineRules.TraitFlag(id);
                if (flag == LineTrait.None)
                {
                    throw c.Error(key, "unknown table trait '" + id + "'");
                }

                mask |= (uint)flag;
            }

            return mask;
        }

        private static void ParseStatuses(string yaml, LineRules r)
        {
            Map root = Root(yaml, StatusesFile);
            if (root.Str("schema") != "mk.balance.statuses/1")
            {
                throw root.Error("schema", "expected 'mk.balance.statuses/1'");
            }

            root.Str("owner");
            root.Str("status");
            foreach (Map s in root.List("statuses"))
            {
                var def = new LineTextDef { Id = s.Str("id"), NameRu = s.Str("name_ru"), TextRu = s.Str("text_ru"), Art = s.Str("art"), Shape = s.Str("shape") };
                if (Array.IndexOf(StatusKeys, def.Id) < 0 || r.Status(def.Id) != null)
                {
                    throw s.Error("id", "unknown or duplicate status '" + def.Id + "' (22 §4.6: " + string.Join(", ", StatusKeys) + ")");
                }

                if (s.Has("value"))
                {
                    int v = s.Int("value", -20, 20);
                    if (def.Id == "shaken" && v != r.Shaken)
                    {
                        throw s.Error("value", "«Дрогнула» is " + v + " here and " + r.Shaken + " in " + BattleFile + " (shaken)");
                    }
                }

                s.Done();
                r.Statuses.Add(def);
            }

            foreach (string id in StatusKeys)
            {
                if (r.Status(id) == null)
                {
                    throw root.Error("statuses", "the status '" + id + "' is missing");
                }
            }

            root.Done();
        }

        // The text of «Как играть»: every number stands as {name} and comes from the rules; one written by hand is refused.
        private static string HelpText(Map m, string key, LineRules r)
        {
            string text = m.Str(key);
            var into = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsDigit(text[i]))
                {
                    throw m.Error(key, "a number is written by hand: name it as {name}");
                }

                int end = text[i] == '{' ? text.IndexOf('}', i) : -1;
                if (end < 0)
                {
                    into.Append(text[i]);
                    continue;
                }

                string name = text.Substring(i + 1, end - i - 1);
                int value = HelpNumber(r, name) ?? throw m.Error(key, "unknown number '{" + name + "}'");
                into.Append(value < 0 ? "−" : string.Empty).Append(Math.Abs(value).ToString(System.Globalization.CultureInfo.InvariantCulture));
                i = end;
            }

            return into.ToString();
        }

        private static int? HelpNumber(LineRules r, string name)
        {
            switch (name)
            {
                case "die": return LineBuild.DieFaces;
                case "need": return r.NeedBase;
                case "rounds": return LineRules.RoundCount;
                case "shaken": return r.Shaken;
                case "press": return r.PressValue;
                case "press_others": return r.PressOthers;
                case "nat_high": return r.Nat20Extra;
                case "nat_low": return r.Nat1Extra;
                case "reserve_cards": return r.ReserveMaxCards;
                case "fresh_1": return r.FreshByRound[0];
                case "fresh_2": return r.FreshByRound[1];
                case "fresh_3": return r.FreshByRound[2];
                default:
                    int rung = r.Rungs.FindIndex(x => x.Id == name);
                    return rung < 0 ? (int?)null : r.Rungs[rung].Morale;
            }
        }

        private static LineTextDef TextDef(Map m, bool text)
        {
            return new LineTextDef
            {
                Id = m.Str("id"),
                NameRu = m.Str("name_ru"),
                TextRu = text ? m.Str("text_ru") : string.Empty,
                Art = m.Has("art") ? m.Str("art") : string.Empty,
            };
        }

        private static int SuitOf(LineRules r, Map m, string key)
        {
            int i = r.SuitIndex(m.Str(key));
            return i >= 0 ? i : throw m.Error(key, "unknown suit '" + m.Str(key) + "'");
        }

        private static string[] Exactly(Map m, string key, int count)
        {
            string[] v = m.Strs(key);
            return v.Length == count ? v : throw m.Error(key, "expected " + count + " values, got " + v.Length);
        }

        private static void Distinct(Map m, string key, string[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    if (values[i] == values[j])
                    {
                        throw m.Error(key, "duplicate '" + values[i] + "'");
                    }
                }
            }
        }

        private static int IndexIn(IReadOnlyList<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
