using System.Collections.Generic;

namespace MK.Sim.Views
{
    // Plain data objects of the read-only views (17 §5, S2–S6): built from the world by Alerts / Advice / Forecasts / Sheets,
    // never stored in the world and never hashed. Numbers are whole numbers or decimal strings (the simulation has no
    // floating point); handles are packed ids (ulong) as the command journal writes them. Property names are the JSON names
    // the web host serializes (camel case by its serializer).

    /// <summary>One icon of the alert ribbon (17 §5.1).</summary>
    public sealed class AlertView
    {
        /// <summary>Stable code (e.g. <c>enemy_army</c>, <c>siege</c>, <c>raid</c>, <c>debt</c>, <c>stalled</c>, <c>queue_free</c>).</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary><c>red</c>, <c>orange</c>, <c>yellow</c>, <c>violet</c> (decision) or <c>green</c> (opportunity).</summary>
        public string Severity { get; set; } = string.Empty;

        /// <summary>The number on the icon.</summary>
        public int Number { get; set; }

        /// <summary><c>county</c>, <c>holding</c>, <c>army</c>, <c>realm</c> or <c>council</c>.</summary>
        public string TargetKind { get; set; } = string.Empty;

        /// <summary>Packed handle of the target (0 for the realm).</summary>
        public ulong TargetId { get; set; }

        /// <summary>One line in Russian.</summary>
        public string TextRu { get; set; } = string.Empty;
    }

    /// <summary>One «Совет» (17 §5.2): the text, the «Почему?» lines and the action that «Сделать» opens.</summary>
    public sealed class AdviceView
    {
        /// <summary>Catalogue id (A-01…A-15, O-…).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Priority class: 1 red alert … 5 opportunity (17 §5.2 rule 1).</summary>
        public int Priority { get; set; }

        /// <summary>Text in Russian.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>«Почему?» lines with numbers.</summary>
        public List<string> WhyRu { get; set; } = new List<string>();

        /// <summary>Screen the action opens (S1…S18).</summary>
        public string Screen { get; set; } = string.Empty;

        /// <summary><c>county</c>, <c>holding</c>, <c>army</c>, <c>character</c>, <c>seat</c> or empty.</summary>
        public string TargetKind { get; set; } = string.Empty;

        /// <summary>Packed handle of the target (or a seat number).</summary>
        public ulong TargetId { get; set; }

        /// <summary>Pre-filled building line (−1 when none).</summary>
        public int Line { get; set; } = -1;

        /// <summary>The standing floor of «Совет» (play/fix): it cannot be dismissed, so the plate is never empty.</summary>
        public bool Sticky { get; set; }
    }

    /// <summary>Forecast of a construction (S4; <c>Forecasts.build_quote</c>).</summary>
    public sealed class BuildQuoteView
    {
        /// <summary>
        /// The first higher level of this line locked behind an innovation the ruler lacks, with its expected decade (V-04,
        /// play/fix: «Ур. 2 …: нужно новшество «…», ≈ 880-е»); empty when none.
        /// </summary>
        public string LockRu { get; set; } = string.Empty;

        /// <summary>True when the command would be accepted now.</summary>
        public bool Allowed { get; set; }

        /// <summary>Refusal code (empty when allowed).</summary>
        public string Refusal { get; set; } = string.Empty;

        /// <summary>Refusal in Russian (one line).</summary>
        public string RefusalRu { get; set; } = string.Empty;

        /// <summary>Line index and target level.</summary>
        public int Line { get; set; }

        /// <summary>Target level.</summary>
        public int Level { get; set; }

        /// <summary>Name of the level.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Price.</summary>
        public int Price { get; set; }

        /// <summary>Deposit at the command.</summary>
        public int Deposit { get; set; }

        /// <summary>Monthly payment (2 decimals).</summary>
        public string Monthly { get; set; } = "0";

        /// <summary>Build time in months.</summary>
        public int Months { get; set; }

        /// <summary>Earliest completion (YYYY-MM-DD).</summary>
        public string ReadyOn { get; set; } = string.Empty;

        /// <summary>Payback in years of an income line (empty when it has no tax effect).</summary>
        public string PaybackYears { get; set; } = string.Empty;

        /// <summary>Holding the building stands in (0 for a founding).</summary>
        public ulong Holding { get; set; }

        /// <summary>True when PlanConstruction (35) would be accepted now («В план», 20 §2.2).</summary>
        public bool PlanAllowed { get; set; }

        /// <summary>Why it cannot be planned, in Russian (null when it can; a founding has no plan).</summary>
        public string? PlanReasonRu { get; set; }

        /// <summary>The monthly balance now and while this construction is paid (2 decimals); null where the host does not count it.</summary>
        public string? NetBefore { get; set; }

        /// <summary>See <see cref="NetBefore"/>.</summary>
        public string? NetAfter { get; set; }

        /// <summary>The day the works would stop because the treasury is empty (YYYY-MM-DD); null when the money lasts to the end.</summary>
        public string? BrokeOn { get; set; }

        /// <summary><see cref="BrokeOn"/> in Russian.</summary>
        public string? BrokeOnRu { get; set; }

        /// <summary>«Для войска»: what the level gives the Колонны (<see cref="Forecasts.ArmyRu"/>); null when it gives them nothing.</summary>
        public string? ArmyRu { get; set; }

        /// <summary>2–3 effect lines in Russian.</summary>
        public List<string> EffectsRu { get; set; } = new List<string>();
    }

    /// <summary>Siege forecast (16 §2.3.2; S5 and S11).</summary>
    public sealed class SiegeForecastView
    {
        /// <summary>U of the county (2 decimals).</summary>
        public string U { get; set; } = "0";

        /// <summary>Garrison.</summary>
        public int Garrison { get; set; }

        /// <summary>Days until the fort falls (whole days).</summary>
        public int Days { get; set; }

        /// <summary>True when U = 0: the county is taken in a few days without a siege.</summary>
        public bool NoWalls { get; set; }
    }

    /// <summary>Burh sheet (S5, 16 §1.4.1.1).</summary>
    public sealed class BurhView
    {
        /// <summary>Holding.</summary>
        public ulong Holding { get; set; }

        /// <summary>Hides assigned (slider value).</summary>
        public int Hides { get; set; }

        /// <summary>Hides listed for the place (slider maximum).</summary>
        public int HidesListed { get; set; }

        /// <summary>Completeness «Полнота» (2 decimals).</summary>
        public string Completeness { get; set; } = "0";

        /// <summary>U of the holding (2 decimals).</summary>
        public string U { get; set; } = "0";

        /// <summary>Garrison on the walls.</summary>
        public int Garrison { get; set; }

        /// <summary>County levy without and with the burh garrison held back («Фирд в поле: 820 → 520»).</summary>
        public int FieldLevyBefore { get; set; }

        /// <summary>County levy in the field with the burh.</summary>
        public int FieldLevyAfter { get; set; }

        /// <summary>Siege days against 2 000 men without the burh (old walls) and with it («Осада ≈ 14 → 57 дней»).</summary>
        public int SiegeDaysBefore { get; set; }

        /// <summary>Siege days with the burh.</summary>
        public int SiegeDaysAfter { get; set; }

        /// <summary>Monthly upkeep (2 decimals).</summary>
        public string Upkeep { get; set; } = "0";
    }

    /// <summary>A building slot of a holding (S3).</summary>
    public sealed class SlotView
    {
        /// <summary>Line index (−1 for an empty slot).</summary>
        public int Line { get; set; } = -1;

        /// <summary>Line name.</summary>
        public string LineRu { get; set; } = string.Empty;

        /// <summary>Current level (0 when empty).</summary>
        public int Level { get; set; }

        /// <summary>Name of the current level.</summary>
        public string LevelRu { get; set; } = string.Empty;

        /// <summary>Name of the level being built (the same name as in the build list, the confirm window and the treasury); empty when none.</summary>
        public string BuildingRu { get; set; } = string.Empty;

        /// <summary>A project on this line: months done / total (0/0 when none).</summary>
        public int MonthsDone { get; set; }

        /// <summary>Months of the project.</summary>
        public int MonthsTotal { get; set; }

        /// <summary>Stall reason of the project (<c>none</c>, <c>gold</c>, <c>raid</c>, <c>siege</c>, <c>debt</c>, <c>waiting</c>; empty when no project).</summary>
        public string Stall { get; set; } = string.Empty;

        /// <summary>Gold already paid for the project.</summary>
        public string Paid { get; set; } = "0";

        /// <summary>Whole gold that comes back when the project is cancelled now (16 §1.6.2).</summary>
        public int Refund { get; set; }
    }

    /// <summary>Holding sheet (S3).</summary>
    public sealed class HoldingView
    {
        /// <summary>Holding handle.</summary>
        public ulong Id { get; set; }

        /// <summary>Name (site name or the type).</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary><c>castle</c>, <c>town</c>, <c>temple</c>, <c>hillfort</c>, <c>camp</c>.</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>Monthly tax (2 decimals).</summary>
        public string Tax { get; set; } = "0";

        /// <summary>U (2 decimals).</summary>
        public string U { get; set; } = "0";

        /// <summary>Garrison.</summary>
        public int Garrison { get; set; }

        /// <summary>True when the holding has a burh (S5 is available).</summary>
        public bool Burh { get; set; }

        /// <summary>Slots: the built lines, then empty slots up to the holding's slot count.</summary>
        public List<SlotView> Slots { get; set; } = new List<SlotView>();

        /// <summary>Lines that can be raised now or are refused (the «+» menu), with quotes.</summary>
        public List<BuildQuoteView> Options { get; set; } = new List<BuildQuoteView>();
    }

    /// <summary>A free site of a county («Основать», S3).</summary>
    public sealed class SiteView
    {
        /// <summary>Site number.</summary>
        public int Site { get; set; }

        /// <summary>Place id (FoundHolding argument).</summary>
        public string Place { get; set; } = string.Empty;

        /// <summary>Holding type (FoundHolding argument).</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>Name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Quote of the founding.</summary>
        public BuildQuoteView Quote { get; set; } = new BuildQuoteView();
    }

    /// <summary>County sheet (S2).</summary>
    public sealed class CountyView
    {
        /// <summary>County handle.</summary>
        public ulong Id { get; set; }

        /// <summary>Name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Holder handle.</summary>
        public ulong Holder { get; set; }

        /// <summary>How the viewer holds the county (<see cref="Sheets.TenureOf"/>): <c>direct</c>, <c>abstract</c>, <c>vassal</c>; null outside the viewer's realm.</summary>
        public string? Tenure { get; set; }

        /// <summary>Holder name.</summary>
        public string HolderRu { get; set; } = string.Empty;

        /// <summary>Development.</summary>
        public int Development { get; set; }

        /// <summary>Development limit now (terrain and era).</summary>
        public int DevelopmentLimit { get; set; }

        /// <summary>Development growth a year (2 decimals).</summary>
        public string GrowthPerYear { get; set; } = "0";

        /// <summary>Control.</summary>
        public int Control { get; set; }

        /// <summary>Monthly income of the county (2 decimals).</summary>
        public string Income { get; set; } = "0";

        /// <summary>Levy in the field.</summary>
        public int Levy { get; set; }

        /// <summary>Holding slots (16 §1.3.1) and holdings standing.</summary>
        public int HoldingSlots { get; set; }

        /// <summary>Automation of the county («Доверить стройки»).</summary>
        public bool AutoBuild { get; set; }

        /// <summary>Holdings.</summary>
        public List<HoldingView> Holdings { get; set; } = new List<HoldingView>();

        /// <summary>Free sites that can be founded.</summary>
        public List<SiteView> FreeSites { get; set; } = new List<SiteView>();

        /// <summary>Siege forecast against 2 000 men.</summary>
        public SiegeForecastView Siege { get; set; } = new SiegeForecastView();
    }

    /// <summary>A line of the treasury (≤ 5 income and ≤ 5 expense lines, S6).</summary>
    public sealed class MoneyLineView
    {
        /// <summary>Label in Russian.</summary>
        public string LabelRu { get; set; } = string.Empty;

        /// <summary>Monthly amount (2 decimals).</summary>
        public string Amount { get; set; } = "0";
    }

    /// <summary>A project in the queue (S6).</summary>
    public sealed class ProjectView
    {
        /// <summary>Project id.</summary>
        public int Id { get; set; }

        /// <summary>Holding (0 for a founding).</summary>
        public ulong Holding { get; set; }

        /// <summary>County.</summary>
        public ulong County { get; set; }

        /// <summary>What is built.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Line (founding: −1).</summary>
        public int Line { get; set; }

        /// <summary>Months done.</summary>
        public int MonthsDone { get; set; }

        /// <summary>Months total.</summary>
        public int MonthsTotal { get; set; }

        /// <summary>Monthly payment (2 decimals).</summary>
        public string Monthly { get; set; } = "0";

        /// <summary>Stall reason.</summary>
        public string Stall { get; set; } = string.Empty;

        /// <summary>Gold already paid.</summary>
        public string Paid { get; set; } = "0";

        /// <summary>Whole gold that comes back when the project is cancelled now (16 §1.6.2).</summary>
        public int Refund { get; set; }
    }

    /// <summary>Treasury tab of S6.</summary>
    public sealed class TreasuryView
    {
        /// <summary>Gold (2 decimals).</summary>
        public string Gold { get; set; } = "0";

        /// <summary>Net change a month (2 decimals).</summary>
        public string NetMonthly { get; set; } = "0";

        /// <summary>МД12 (2 decimals).</summary>
        public string Md12 { get; set; } = "0";

        /// <summary>Debt stage (<c>none</c>, <c>empty</c>, <c>debt</c>, <c>deep</c>, <c>limit</c>).</summary>
        public string DebtStage { get; set; } = string.Empty;

        /// <summary>Income lines (≤ 5).</summary>
        public List<MoneyLineView> Income { get; set; } = new List<MoneyLineView>();

        /// <summary>Expense lines (≤ 5).</summary>
        public List<MoneyLineView> Expenses { get; set; } = new List<MoneyLineView>();

        /// <summary>Queue size.</summary>
        public int QueueSize { get; set; }

        /// <summary>Projects (in creation order).</summary>
        public List<ProjectView> Queue { get; set; } = new List<ProjectView>();

        /// <summary>Plan entries.</summary>
        public List<BuildQuoteView> Plan { get; set; } = new List<BuildQuoteView>();

        /// <summary>«Лучшее вложение»: the best payback building of the domain (null when none).</summary>
        public BuildQuoteView? BestInvestment { get; set; }

        /// <summary>Holding of the best investment.</summary>
        public ulong BestInvestmentHolding { get; set; }

        /// <summary>«Доверить стройки» for the realm.</summary>
        public bool AutoBuild { get; set; }
    }

    /// <summary>A council seat (S6 «Дума»).</summary>
    public sealed class SeatView
    {
        /// <summary>Seat (<c>envoy</c>, <c>marshal</c>, <c>treasurer</c>, <c>spymaster</c>, <c>chaplain</c>).</summary>
        public string Seat { get; set; } = string.Empty;

        /// <summary>Seat name.</summary>
        public string SeatRu { get; set; } = string.Empty;

        /// <summary>Member handle (0 when vacant).</summary>
        public ulong Member { get; set; }

        /// <summary>Member name.</summary>
        public string MemberRu { get; set; } = string.Empty;

        /// <summary>Skill of the seat.</summary>
        public int Skill { get; set; }

        /// <summary>Task (<c>none</c>, <c>develop</c>, …).</summary>
        public string Task { get; set; } = string.Empty;

        /// <summary>Task in Russian.</summary>
        public string TaskRu { get; set; } = string.Empty;

        /// <summary>Target county (0 when none).</summary>
        public ulong Target { get; set; }

        /// <summary>One line of effect, e.g. «Обжитость Хамтуншира +2,40 в год».</summary>
        public string EffectRu { get; set; } = string.Empty;
    }

    /// <summary>Council tab of S6.</summary>
    public sealed class CouncilView
    {
        /// <summary>The five seats.</summary>
        public List<SeatView> Seats { get; set; } = new List<SeatView>();
    }
}
