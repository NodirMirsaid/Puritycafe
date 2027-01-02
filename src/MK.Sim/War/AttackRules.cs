using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>Intent of a raid (16 §2.2.2): what the raiders are after.</summary>
    public enum RaidIntent : byte
    {
        /// <summary>«Грабёж» (default).</summary>
        Plunder = 0,

        /// <summary>«Полон»: fewer goods, more captives, slower.</summary>
        Captives = 1,

        /// <summary>«Разорение»: burning, control loss, works stall.</summary>
        Ravage = 2,

        /// <summary>«Поиск земли»: long stay, the county is «присмотрено» for settling.</summary>
        SeekLand = 3,
    }

    /// <summary>Multipliers of one raid intent (16 §2.2.2).</summary>
    public sealed class RaidIntentRules
    {
        /// <summary>Loot multiplier (М_намерения).</summary>
        public Fx Loot { get; set; } = Fx.One;

        /// <summary>March speed multiplier.</summary>
        public Fx Speed { get; set; } = Fx.One;

        /// <summary>Chance to take a captive of rank per pillaged county.</summary>
        public Fx Captives { get; set; }

        /// <summary>Development lost by the victim county.</summary>
        public int Development { get; set; } = 3;

        /// <summary>Extra Control lost (on top of the raid's base loss).</summary>
        public int Control { get; set; }

        /// <summary>Days of pillage in one county.</summary>
        public int Days { get; set; } = 30;

        /// <summary>Days the works of the county stall after the raid (16 §1.6.4); read by the construction stream.</summary>
        public int StallDays { get; set; } = 90;

        /// <summary>Years the county stays «присмотрено» (seek land only).</summary>
        public int EyedYears { get; set; }
    }

    /// <summary>A navigable river reach between two counties (16 §2.2.3; content ids resolved per world).</summary>
    public sealed class RiverReach
    {
        /// <summary>River name (Russian).</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>First county id (<c>cty.*</c>).</summary>
        public string A { get; set; } = string.Empty;

        /// <summary>Second county id.</summary>
        public string B { get; set; } = string.Empty;
    }

    /// <summary>A historical node of the Great Army (16 §2.8, 14 §1.4).</summary>
    public sealed class HostNode
    {
        /// <summary>First year of the node window.</summary>
        public int From { get; set; }

        /// <summary>Last year of the node window.</summary>
        public int Until { get; set; }

        /// <summary>County id of the camp.</summary>
        public string County { get; set; } = string.Empty;

        /// <summary>Russian label of the camp (for logs and views).</summary>
        public string NameRu { get; set; } = string.Empty;
    }

    /// <summary>Stance of an action card (19 §5.5): Натиск beats Обход, Обход beats Стена, Стена beats Натиск.</summary>
    public enum CardStance : byte
    {
        /// <summary>No stance (outside the triangle).</summary>
        None = 0,

        /// <summary>«Натиск».</summary>
        Push = 1,

        /// <summary>«Стена».</summary>
        Wall = 2,

        /// <summary>«Обход».</summary>
        Flank = 3,
    }

    /// <summary>An action card of the battle table (19 §7). Numbers are [ИГРА]; special effects are coded by <see cref="Id"/>.</summary>
    public sealed class BattleCardDef
    {
        /// <summary>Stable id (journal value of <c>BattleCard</c>; ids 1–9 of 16 §2.7 kept).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Russian text of the effect.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>Russian text of the condition.</summary>
        public string CondRu { get; set; } = string.Empty;

        /// <summary>Short source line (19 §7 «Основание»).</summary>
        public string Src { get; set; } = string.Empty;

        /// <summary>Reliability letter (A/B/C, «-» for a game convention).</summary>
        public string Rel { get; set; } = string.Empty;

        /// <summary>Hint (legacy views): the effect text.</summary>
        public string HintRu => TextRu;

        /// <summary>Stance.</summary>
        public CardStance Stance { get; set; }

        /// <summary>Rounds the card may be played in (bit 0 Сшибка, 1 Сеча, 2 Перелом).</summary>
        public int PhaseMask { get; set; }

        /// <summary>Condition id (read by the old battle; kept for old journals).</summary>
        public string Cond { get; set; } = "none";

        /// <summary>Threshold of the condition (share, martial, prowess, men or days).</summary>
        public Fx Threshold { get; set; }

        /// <summary>Bonus to the roll.</summary>
        public int Roll { get; set; }

        /// <summary>Sign to the own roll (−1…+1).</summary>
        public int Sign { get; set; }

        /// <summary>Sign to the enemy's roll (−1…+1).</summary>
        public int SignEnemy { get; set; }

        /// <summary>Extra damage to the enemy when the round is won.</summary>
        public int DmgBonus { get; set; }

        /// <summary>Extra damage to self when the round is lost.</summary>
        public int SelfDmgOnLoss { get; set; }

        /// <summary>Own damage when the round is lost is lower by this much (never below 1).</summary>
        public int LossReduce { get; set; }

        /// <summary>Morale at once (not above the start).</summary>
        public int MoraleNow { get; set; }

        /// <summary>Own losses when the battle is lost (1 — unchanged).</summary>
        public Fx LossMult { get; set; } = Fx.One;

        /// <summary>Bonus to the pursuit when the battle is won.</summary>
        public int Pursuit { get; set; }

        /// <summary>No pursuit when the battle is lost.</summary>
        public bool NoPursuit { get; set; }

        /// <summary>What the card cancels (<c>stance_sign</c>, <c>enemy_stance_melee</c>; empty — nothing).</summary>
        public string Cancels { get; set; } = string.Empty;

        /// <summary>True for the base cards (always in the deck).</summary>
        public bool IsBase => Cond == "base";
    }

    /// <summary>A great (historical) battle of 19 §5.11.</summary>
    public sealed class GreatBattleDef
    {
        /// <summary>Id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Place id (<c>plc.*</c> or the county).</summary>
        public string Place { get; set; } = string.Empty;

        /// <summary>County id.</summary>
        public string County { get; set; } = string.Empty;

        /// <summary>First year of the window.</summary>
        public int From { get; set; }

        /// <summary>Last year of the window.</summary>
        public int To { get; set; }

        /// <summary>Kind of the battle: <c>open</c>, <c>camp</c> (the defender in a camp), <c>forage</c> (the enemy pillages), <c>any</c>.</summary>
        public string When { get; set; } = "any";

        /// <summary>Russian name («Битва при Эшдауне»).</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Historical participants (content ids).</summary>
        public List<string> People { get; } = new List<string>();

        /// <summary>Cards added to both decks.</summary>
        public List<string> Cards { get; } = new List<string>();

        /// <summary>Cards added to the defender's deck.</summary>
        public List<string> DefCards { get; } = new List<string>();

        /// <summary>Cards added to the deck of the English (non-host, non-raid) side.</summary>
        public List<string> EngCards { get; } = new List<string>();

        /// <summary>Cards whose condition is waived here.</summary>
        public List<string> Free { get; } = new List<string>();

        /// <summary>Reliability of the place.</summary>
        public string Rel { get; set; } = string.Empty;
    }

    /// <summary>A card of a commander or noble (19 §8): the ability, the cards he brings, the source.</summary>
    public sealed class LeaderCardDef
    {
        /// <summary>Content id (<c>ch.*</c>).</summary>
        public string Ch { get; set; } = string.Empty;

        /// <summary>Name on the card.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Ability id.</summary>
        public string Ability { get; set; } = string.Empty;

        /// <summary>Ability text.</summary>
        public string AbilityRu { get; set; } = string.Empty;

        /// <summary>Kind of the ability: morale, roll, reroll, allies, raven, doubt, none.</summary>
        public string Type { get; set; } = "none";

        /// <summary>Value of the ability.</summary>
        public int V { get; set; }

        /// <summary>Round of a roll bonus (−1 — any).</summary>
        public int Round { get; set; } = -1;

        /// <summary>County of a roll bonus (empty — any).</summary>
        public string County { get; set; } = string.Empty;

        /// <summary>Needs this person on the same side (empty — none; for a roll — as the commander).</summary>
        public string With { get; set; } = string.Empty;

        /// <summary>Group of abilities that do not add up beyond <see cref="Cap"/>.</summary>
        public string Group { get; set; } = string.Empty;

        /// <summary>Cap of the group.</summary>
        public int Cap { get; set; }

        /// <summary>The ability works from this year (0 — always).</summary>
        public int FromYear { get; set; }

        /// <summary>Shown with «?» in the sheet.</summary>
        public bool Hidden { get; set; }

        /// <summary>Cards he brings into the deck.</summary>
        public List<string> Grants { get; } = new List<string>();

        /// <summary>Source line.</summary>
        public string Src { get; set; } = string.Empty;

        /// <summary>Reliability letter.</summary>
        public string Rel { get; set; } = string.Empty;

        /// <summary>«Как было» — one or two lines.</summary>
        public string HowRu { get; set; } = string.Empty;

        /// <summary>A note under the card name (19 §8): «Убба» — a later name (C); empty when none.</summary>
        public string NameNoteRu { get; set; } = string.Empty;
    }

    /// <summary>
    /// Rules of the attacks of 16 §2 (<c>balance/attacks.yaml</c>, stream play/sim-attacks): raid life cycle and intents, alert
    /// ladder, local levy, rivers, phased battles and cards, danegeld and «Мир с войском», sieges with U, prisoners, the Great Army.
    /// Defaults equal the shipped file; numbers marked [оценка] there are stand estimates.
    /// </summary>
    public sealed class AttackRules
    {
        // ---- raids (16 §2.2)

        /// <summary>Days to pack the baggage before leaving a pillaged county (D16-05).</summary>
        public int PackDays { get; set; } = 3;

        /// <summary>Share of the county's loot lost by leaving early (flight).</summary>
        public Fx FleeLoss { get; set; } = Fx.Half;

        /// <summary>Advantage lost by a raid caught pillaging or packing («рассеяны по округе»).</summary>
        public int ScatterPenalty { get; set; } = 2;

        /// <summary>Share of a beaten raid's baggage taken by the winner.</summary>
        public Fx WinnerLootShare { get; set; } = Fx.Half;

        /// <summary>Loot multiplier of a county under the protection of a neighbouring burh (М_защиты).</summary>
        public Fx BurhProtection { get; set; } = Fx.FromRatio(85, 100);

        /// <summary>U from which a neighbouring burh protects a county.</summary>
        public Fx BurhProtectionU { get; set; } = Fx.FromInt(2);

        /// <summary>Monastery multiplier growth per church level (1,25 + 0,05 × level).</summary>
        public Fx MonasteryPerLevel { get; set; } = Fx.FromRatio(5, 100);

        /// <summary>Lowest top title tier of a county holder that makes the AI raid for captives.</summary>
        public int CaptivesMinTier { get; set; } = 2;

        /// <summary>Year from which the danes of the host seek land (16 §2.2.2, §2.8: after ≥ 8 years of campaigning).</summary>
        public int SeekLandFromYear { get; set; } = 874;

        /// <summary>Intent multipliers by <see cref="RaidIntent"/>.</summary>
        public RaidIntentRules[] Intents { get; set; } = DefaultIntents();

        /// <summary>The raid AI packs when it sees an enemy army within one step whose forecast for the raid is ≤ this.</summary>
        public Fx ThreatMaxChance { get; set; } = Fx.FromRatio(55, 100);

        /// <summary>Years a burnt county shows «гарь».</summary>
        public int BurntYears { get; set; } = 1;

        /// <summary>Years it shows «пепелище» after the гарь.</summary>
        public int AshesYears { get; set; } = 2;

        // ---- alert ladder (16 §2.6.1)

        /// <summary>Steps from the realm at which an approaching enemy is a «Слух».</summary>
        public int RumorSteps { get; set; } = 3;

        /// <summary>Steps at which it is «Замечены».</summary>
        public int SpottedSteps { get; set; } = 1;

        /// <summary>
        /// Days a new raid stays a «Слух» before it can be «Замечены» (play/fix, V-07: a landing next to the realm first comes
        /// as a rumour); 0 = by distance only.
        /// </summary>
        public int RumorDays { get; set; }

        // ---- local levy (16 §2.2.5)

        /// <summary>Fastest muster of a local levy.</summary>
        public int LocalLevyDaysMin { get; set; } = 7;

        /// <summary>Slowest muster.</summary>
        public int LocalLevyDaysMax { get; set; } = 15;

        /// <summary>Term of the levy in days.</summary>
        public int LevyTermDays { get; set; } = 60;

        /// <summary>The AI raises a local levy when its men are at least this × the raid's men.</summary>
        public Fx LocalLevyAiRatio { get; set; } = Fx.One;

        /// <summary>
        /// Days for the card of the county itself to stand (23 §2.8, <c>local_levy.home_days</c>); the neighbours come in
        /// <see cref="LocalLevyDaysMin"/>…<see cref="LocalLevyDaysMax"/> days by the road.
        /// </summary>
        public int LocalLevyHomeDays { get; set; }

        /// <summary>
        /// «Поднять фирд края» is the best answer to a band when at least this × the band's men stand before the harm
        /// (23 §2.8, <c>local_levy.offer_min_ratio</c>).
        /// </summary>
        public Fx LocalLevyOfferRatio { get; set; } = Fx.Zero;

        // ---- rivers (16 §2.2.3)

        /// <summary>Speed of ships on a river reach (×).</summary>
        public Fx RiverSpeed { get; set; } = Fx.FromRatio(3, 2);

        /// <summary>Speed of raiders walking because their ships are cut off (×).</summary>
        public Fx WalkSpeed { get; set; } = Fx.FromRatio(7, 10);

        /// <summary>Minimum men of an army that blocks a river.</summary>
        public int BlockMinMen { get; set; } = 300;

        /// <summary>Advantage of a block attacked from the water.</summary>
        public int BlockAdvantage { get; set; } = 4;

        /// <summary>Days cut-off ships wait before they are lost.</summary>
        public int AbandonDays { get; set; } = 30;

        /// <summary>Prestige to the blocker when the ships are lost.</summary>
        public Fx AbandonPrestige { get; set; } = Fx.FromInt(25);

        /// <summary>U of a burh that, with a bridge, closes the river without an army.</summary>
        public Fx PermanentBlockU { get; set; } = Fx.FromRatio(5, 2);

        /// <summary>Navigable reaches.</summary>
        public List<RiverReach> Reaches { get; } = new List<RiverReach>();

        /// <summary>Counties at river mouths (ships leave to the sea there).</summary>
        public List<string> Mouths { get; } = new List<string>();

        /// <summary>Counties with a bridge on the river [ИГРА] until roads ≥ 2 come from the construction stream.</summary>
        public List<string> Bridges { get; } = new List<string>();

        // ---- phased battle (16 §2.7)

        /// <summary>Weights of the clash, melee and pursuit in the outcome.</summary>
        public Fx[] PhaseWeights { get; set; } = { Fx.FromRatio(25, 100), Fx.FromRatio(60, 100), Fx.FromRatio(15, 100) };

        /// <summary>Clash days.</summary>
        public int ClashDays { get; set; } = 3;

        /// <summary>Shortest melee.</summary>
        public int MeleeMinDays { get; set; } = 3;

        /// <summary>Extra melee days of an even battle.</summary>
        public int MeleeSpreadDays { get; set; } = 6;

        /// <summary>Pursuit days.</summary>
        public int PursuitDays { get; set; } = 2;

        /// <summary>Extra losses of the side that retreats in the melee.</summary>
        public Fx RetreatLosses { get; set; } = Fx.FromRatio(10, 100);

        /// <summary>Cards in a hand.</summary>
        public int HandSize { get; set; } = 3;

        /// <summary>Card catalogue.</summary>
        public List<BattleCardDef> Cards { get; } = new List<BattleCardDef>();

        /// <summary>Weights of the rounds in the damage (19 §5.4: 1/2/1).</summary>
        public int[] RoundWeights { get; set; } = { 1, 2, 1 };

        /// <summary>Morale base (19 §5.3).</summary>
        public int MoraleBase { get; set; } = 6;

        /// <summary>Lowest starting morale.</summary>
        public int MoraleMin { get; set; } = 2;

        /// <summary>Highest starting morale.</summary>
        public int MoraleMax { get; set; } = 12;

        /// <summary>A skirmish: both sides below this many men (one round «Сеча»).</summary>
        public int SkirmishMen { get; set; } = 500;

        /// <summary>«Крупные»: the table opens when both sides have at least this many men.</summary>
        public int BigMen { get; set; } = 1000;

        /// <summary>Threshold of the pursuit.</summary>
        public int PursuitThreshold { get; set; } = 12;

        /// <summary>Loser's losses: base.</summary>
        public Fx LoserLossBase { get; set; } = Fx.FromRatio(20, 100);

        /// <summary>Loser's losses per point of the winner's morale (up to 10).</summary>
        public Fx LoserLossPerMorale { get; set; } = Fx.FromRatio(2, 100);

        /// <summary>Loser's losses when broken before the third round.</summary>
        public Fx LoserLossBroken { get; set; } = Fx.FromRatio(5, 100);

        /// <summary>Loser's losses after a pursuit.</summary>
        public Fx LoserLossPursuit { get; set; } = Fx.FromRatio(10, 100);

        /// <summary>Loser's losses cap.</summary>
        public Fx LoserLossMax { get; set; } = Fx.FromRatio(60, 100);

        /// <summary>Winner's losses: base.</summary>
        public Fx WinnerLossBase { get; set; } = Fx.FromRatio(6, 100);

        /// <summary>Winner's losses per round lost.</summary>
        public Fx WinnerLossPerRound { get; set; } = Fx.FromRatio(2, 100);

        /// <summary>Winner's losses per point of morale lost.</summary>
        public Fx WinnerLossPerMorale { get; set; } = Fx.FromRatio(1, 100);

        /// <summary>Winner's losses cap.</summary>
        public Fx WinnerLossMax { get; set; } = Fx.FromRatio(20, 100);

        /// <summary>Great battles (19 §5.11).</summary>
        public List<GreatBattleDef> Great { get; } = new List<GreatBattleDef>();

        /// <summary>Cards of commanders and nobles (19 §8).</summary>
        public List<LeaderCardDef> Leaders { get; } = new List<LeaderCardDef>();

        /// <summary>Index of a card by id; −1 when unknown.</summary>
        public int CardIndex(string id)
        {
            for (int i = 0; i < Cards.Count; i++)
            {
                if (Cards[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The leader card of a content id; null when none.</summary>
        public LeaderCardDef? Leader(string ch)
        {
            for (int i = 0; i < Leaders.Count; i++)
            {
                if (Leaders[i].Ch == ch)
                {
                    return Leaders[i];
                }
            }

            return null;
        }

        // ---- danegeld and «Мир с войском» (16 §2.4)

        /// <summary>Monthly chance that a bought-off host breaks the peace («Ненадёжный мир»).</summary>
        public Fx BreakChancePerMonth { get; set; } = Fx.FromRatio(2, 100);

        /// <summary>«Мир с войском»: base × МД12.</summary>
        public Fx BuyPeaceBase { get; set; } = Fx.FromInt(4);

        /// <summary>Divisor of the enemy score in the price (1 + max(0, score) / divisor).</summary>
        public Fx BuyPeaceScoreDivisor { get; set; } = Fx.FromInt(50);

        /// <summary>Growth per earlier peace with the same host.</summary>
        public Fx BuyPeaceGrowth { get; set; } = Fx.FromRatio(3, 2);

        /// <summary>Months of war before the defender may buy peace (unless the enemy leads).</summary>
        public int BuyPeaceMinMonths { get; set; } = 3;

        /// <summary>Truce after the peace (years).</summary>
        public int BuyPeaceTruceYears { get; set; } = 3;

        /// <summary>AI host acceptance: value per МД12 of the payment.</summary>
        public Fx AcceptPerMd { get; set; } = Fx.FromInt(15);

        /// <summary>AI host acceptance: МД12 counted at most.</summary>
        public Fx AcceptMdCap { get; set; } = Fx.FromInt(5);

        /// <summary>AI host acceptance: weight of its own score.</summary>
        public Fx AcceptScoreWeight { get; set; } = Fx.Half;

        /// <summary>AI host acceptance: penalty when its armies are stronger.</summary>
        public Fx AcceptStronger { get; set; } = Fx.FromInt(15);

        /// <summary>AI host acceptance: bonus when it holds no war-goal county.</summary>
        public Fx AcceptNoTarget { get; set; } = Fx.FromInt(20);

        /// <summary>AI host acceptance: bonus when winter is near.</summary>
        public Fx AcceptWinter { get; set; } = Fx.FromInt(10);

        /// <summary>AI host acceptance: bonus after 24 months of war.</summary>
        public Fx AcceptLongWar { get; set; } = Fx.FromInt(10);

        /// <summary>AI host acceptance: base (appetite).</summary>
        public Fx AcceptBase { get; set; } = Fx.FromInt(-30);

        /// <summary>Days an AI peace or silver offer to a player waits for an answer.</summary>
        public int OfferDays { get; set; } = 30;

        /// <summary>Months between two offers of the same AI to the same player.</summary>
        public int OfferCooldownMonths { get; set; } = 6;

        // ---- sieges (16 §2.3)

        /// <summary>Lowest U in the siege time formula (max(U, 0,5)).</summary>
        public Fx SiegeMinU { get; set; } = Fx.Half;

        /// <summary>Days of presence to occupy a county with U = 0.</summary>
        public int OccupyDays { get; set; } = 5;

        /// <summary>Supplies: base days.</summary>
        public int SupplyBase { get; set; } = 60;

        /// <summary>Supplies: days per U.</summary>
        public int SupplyPerU { get; set; } = 30;

        /// <summary>Supplies: days per development point.</summary>
        public Fx SupplyPerDevelopment { get; set; } = Fx.Half;

        /// <summary>Progress multiplier when the supplies are out.</summary>
        public Fx StarveFactor { get; set; } = Fx.FromInt(2);

        /// <summary>Breach checks at these progress points.</summary>
        public Fx[] BreachChecks { get; set; } = { Fx.Half, Fx.FromRatio(8, 10) };

        /// <summary>Breach chance.</summary>
        public Fx BreachChance { get; set; } = Fx.FromRatio(30, 100);

        /// <summary>Breach chance bonus with siege engines.</summary>
        public Fx BreachEngines { get; set; } = Fx.FromRatio(20, 100);

        /// <summary>Garrison lost at a breach.</summary>
        public Fx BreachGarrisonLoss { get; set; } = Fx.FromRatio(20, 100);

        /// <summary>Defence advantage per U in an assault.</summary>
        public int AssaultAdvantagePerU { get; set; } = 2;

        /// <summary>Fork from this U.</summary>
        public Fx ForkMinU { get; set; } = Fx.One;

        /// <summary>U of a camp of the host (vallum of the camp).</summary>
        public Fx CampU { get; set; } = Fx.One;

        // ---- prisoners (16 §2.4.4)

        /// <summary>Opinion of a released prisoner's ruler towards the captor.</summary>
        public int ReleaseOpinion { get; set; } = 20;

        /// <summary>Years the opinion lasts.</summary>
        public int ReleaseOpinionYears { get; set; } = 10;

        // ---- Great Army (16 §2.8)

        /// <summary>The Great Army AI is on.</summary>
        public bool HostEnabled { get; set; }

        /// <summary>Only in the chronicle mode (historical nodes).</summary>
        public bool HostChronicleOnly { get; set; } = true;

        /// <summary>Dynasty id of the host's leaders.</summary>
        public string HostLeaderDynasty { get; set; } = string.Empty;

        /// <summary>Host composition by men-at-arms kind (spearmen, heavy infantry, archers, light cavalry, heavy cavalry, engines).</summary>
        public int[] HostComposition { get; set; } = new int[6];

        /// <summary>The host as cards (19 §4.6, <c>composition_cards</c>): empty — the counters of <see cref="HostComposition"/> only.</summary>
        public List<HostCardDef> HostCards { get; } = new List<HostCardDef>();

        /// <summary>The schedule of the host's leaders (19 §4.6, <c>leaders</c>), by date.</summary>
        public List<HostLeaderStep> HostLeaders { get; } = new List<HostLeaderStep>();

        /// <summary>The host forms on day 0 at this county (19 §4.6: York after November 866); empty — at the leader's capital in season.</summary>
        public string HostStartCounty { get; set; } = string.Empty;

        /// <summary>Realm title the host spares before <see cref="HostSpareUntil"/> (19 §4.6 «окно цели»); empty — none.</summary>
        public string HostSpareRealm { get; set; } = string.Empty;

        /// <summary>Until this day the spared realm is not a target in «Летопись» and weighs ×<see cref="HostSpareWeight"/> in free play.</summary>
        public GameDate HostSpareUntil { get; set; }

        /// <summary>Weight of the spared realm in free play before <see cref="HostSpareUntil"/>.</summary>
        public Fx HostSpareWeight { get; set; } = Fx.FromRatio(2, 10);

        /// <summary>Monthly recovery of the host towards its full strength while not at war (share).</summary>
        public Fx HostReplenish { get; set; } = Fx.FromRatio(5, 100);

        /// <summary>Weight of a historical node in its window.</summary>
        public Fx NodeWeight { get; set; } = Fx.FromInt(3);

        /// <summary>Years around the window over which the node weight fades to 1.</summary>
        public int NodeWindowYears { get; set; } = 2;

        /// <summary>Travel days within which the host looks for a target realm.</summary>
        public Fx HostReachDays { get; set; } = Fx.FromInt(90);

        /// <summary>The host takes the field only at this share of its full composition ([ИГРА]).</summary>
        public Fx HostMinStrength { get; set; } = Fx.FromRatio(6, 10);

        /// <summary>
        /// Days the host stands in its camp between the declaration of a war and the march (23 §6.3 п. 1,
        /// <c>great_host.march_after_days</c>). Zero — it marches the same day.
        /// </summary>
        public int HostMarchAfterDays { get; set; }

        /// <summary>Days a routed host rests before it is back (23 §6.3 п. 2, <c>great_host.rest_days</c>). Zero — it gathers at once.</summary>
        public int HostRestDays { get; set; }

        /// <summary>Share of the men of every card of the composition a routed host returns with (<c>great_host.return_share</c>).</summary>
        public Fx HostReturnShare { get; set; } = Fx.One;

        /// <summary>The cards of the steps of the schedule join the host once a game (23 §6.3 п. 3, <c>great_host.schedule_cards_once</c>).</summary>
        public bool HostCardsOnce { get; set; }

        /// <summary>Distance scale of the target's value: the loot of a county counts ÷ (1 + days / this) ([ИГРА]).</summary>
        public Fx HostDistanceDays { get; set; } = Fx.FromInt(30);

        /// <summary>Monthly chance of a forage party in season.</summary>
        public Fx ForageChance { get; set; } = Fx.Half;

        /// <summary>Share of the host sent foraging.</summary>
        public Fx ForageShare { get; set; } = Fx.FromRatio(25, 100);

        /// <summary>Smallest forage party.</summary>
        public int ForageMinMen { get; set; } = 300;

        /// <summary>Largest forage party.</summary>
        public int ForageMaxMen { get; set; } = 1000;

        /// <summary>Travel days from the camp within which a party forages.</summary>
        public Fx ForageReachDays { get; set; } = Fx.FromInt(20);

        /// <summary>First month of the campaign season.</summary>
        public int SeasonFrom { get; set; } = 3;

        /// <summary>Last month of the campaign season.</summary>
        public int SeasonUntil { get; set; } = 10;

        /// <summary>Peaces with one realm after which its value halves.</summary>
        public int PeacesBeforeDiscount { get; set; } = 3;

        /// <summary>Years the discount lasts.</summary>
        public int DiscountYears { get; set; } = 10;

        /// <summary>Historical nodes.</summary>
        public List<HostNode> Nodes { get; } = new List<HostNode>();

        /// <summary>The intent multipliers of the shipped file.</summary>
        public static RaidIntentRules[] DefaultIntents() => new[]
        {
            new RaidIntentRules { Loot = Fx.One, Speed = Fx.One, Captives = Fx.FromRatio(10, 100), Development = 3, Days = 30, StallDays = 90 },
            new RaidIntentRules { Loot = Fx.FromRatio(6, 10), Speed = Fx.FromRatio(7, 10), Captives = Fx.FromRatio(25, 100), Development = 3, Days = 30, StallDays = 90 },
            new RaidIntentRules { Loot = Fx.Half, Speed = Fx.One, Captives = Fx.FromRatio(10, 100), Development = 6, Control = 20, Days = 30, StallDays = 180 },
            new RaidIntentRules { Loot = Fx.Half, Speed = Fx.One, Captives = Fx.FromRatio(5, 100), Development = 2, Days = 45, StallDays = 90, EyedYears = 3 },
        };

        /// <summary>Rules of an intent.</summary>
        public RaidIntentRules Intent(RaidIntent intent) => Intents[(int)intent < Intents.Length ? (int)intent : 0];

        /// <summary>Card by id; null when unknown.</summary>
        public BattleCardDef? Card(string id)
        {
            for (int i = 0; i < Cards.Count; i++)
            {
                if (Cards[i].Id == id)
                {
                    return Cards[i];
                }
            }

            return null;
        }
    }

    /// <summary>A card of the Great Army (19 §4.6): <see cref="Count"/> cards of a kind, <see cref="Men"/> each.</summary>
    public sealed class HostCardDef
    {
        /// <summary>Kind id in <c>units.yaml</c>.</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>Men of one card.</summary>
        public int Men { get; set; }

        /// <summary>Number of such cards.</summary>
        public int Count { get; set; } = 1;

        /// <summary>Content id of the card's leader (empty — none).</summary>
        public string Leader { get; set; } = string.Empty;
    }

    /// <summary>A step of the schedule of the host's leaders (19 §4.6, ASC 867–875).</summary>
    public sealed class HostLeaderStep
    {
        /// <summary>From this day.</summary>
        public GameDate From { get; set; }

        /// <summary>Content id of the leader (empty — the rule by dynasty).</summary>
        public string Leader { get; set; } = string.Empty;

        /// <summary>Content id of the second leader (empty — none).</summary>
        public string CoLeader { get; set; } = string.Empty;

        /// <summary>Content ids of the nobles of the host army, in slot order.</summary>
        public List<string> Nobles { get; } = new List<string>();

        /// <summary>Content ids of the men who leave the map (their place becomes none).</summary>
        public List<string> Gone { get; } = new List<string>();

        /// <summary>Cards that join the host on this day (the Summer Army, ASC 871).</summary>
        public List<HostCardDef> Cards { get; } = new List<HostCardDef>();

        /// <summary>Note for the chronicle (Russian), may be empty.</summary>
        public string NoteRu { get; set; } = string.Empty;
    }
}
