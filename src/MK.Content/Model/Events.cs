using System.Collections.Generic;
using MK.Core;

namespace MK.Content.Model
{
    /// <summary>Kind of a «Весть» (17 §6.2): a historical node (H-01, needs sourced claims) or a system one ([ИГРА]).</summary>
    public enum EventKind
    {
        /// <summary>A historical node (<c>historical</c>): real people, places and events, every fact with a source.</summary>
        Historical,

        /// <summary>A system «Весть» (<c>system</c>): a game situation, invented text marked [ИГРА].</summary>
        System,

        /// <summary>
        /// A court-life «Весть» (<c>court</c>, 09 C.0.1 «быт эпохи», rp/history): a generic situation [ИГРА] whose actors are real
        /// court members resolved by role, trait and relation; it names no person and states no fact. Only in <c>episodes</c>.
        /// </summary>
        Court,
    }

    /// <summary>How an option relates to a «нрав» (09 A.7): in the trait (gold seal) or against it (crack).</summary>
    public enum SealMode
    {
        /// <summary>In the trait: −Разлад, +Цельность, +опыт нрава.</summary>
        In,

        /// <summary>Against the trait: +Разлад × depth, −Цельность.</summary>
        Against,
    }

    /// <summary>A trait seal of an option (09 A.7): trait, mode and weight (small: an ordinary choice; big: a fateful one).</summary>
    public sealed record EventSeal
    {
        /// <summary>Trait ID (<c>tr.*</c>, kind personality).</summary>
        public string Trait { get; init; } = string.Empty;

        /// <summary>Mode.</summary>
        public SealMode Mode { get; init; }

        /// <summary>A fateful choice (+35 instead of +20 Разлад against the trait, 09 A.2.1).</summary>
        public bool Big { get; init; }
    }

    /// <summary>
    /// An actor of a role-play «Весть» (rp/history): a key used in texts as <c>{key}</c> and in terms, resolved by the engine either to
    /// a fixed real person (<see cref="Character"/>) or to a real member of the player's court by <see cref="Role"/> and filters.
    /// If no person fits, the «Весть» does not fire.
    /// </summary>
    public sealed record EventActor
    {
        /// <summary>Key (<c>a</c>…<c>e</c>).</summary>
        public string Key { get; init; } = string.Empty;

        /// <summary>A fixed person (<c>ch.*</c>), historical episodes only.</summary>
        public string? Character { get; init; }

        /// <summary>Role in the court (<see cref="EventVocabulary.Roles"/>).</summary>
        public string? Role { get; init; }

        /// <summary>Required trait.</summary>
        public string? Trait { get; init; }

        /// <summary>Excluded trait.</summary>
        public string? NotTrait { get; init; }

        /// <summary>Sex <c>m</c>/<c>f</c>.</summary>
        public string? Sex { get; init; }

        /// <summary>Minimum age, years.</summary>
        public int? MinAge { get; init; }

        /// <summary>Maximum age, years.</summary>
        public int? MaxAge { get; init; }

        /// <summary>The actor must share a «Нить» of this arc with the player.</summary>
        public string? Thread { get; init; }

        /// <summary>Minimum opinion of the player.</summary>
        public int? MinOpinion { get; init; }

        /// <summary>Maximum opinion of the player.</summary>
        public int? MaxOpinion { get; init; }

        /// <summary>Line in the file.</summary>
        public int Line { get; init; }
    }

    /// <summary>
    /// One condition or effect of a «Весть»: a whitelisted <see cref="Kind"/> (<see cref="EventVocabulary"/>) with its arguments
    /// as text in file order. The simulation compiles the arguments; the loader checks names, types and references.
    /// </summary>
    public sealed record EventTerm
    {
        /// <summary>Kind, e.g. <c>gold</c>, <c>opinion</c>, <c>player_holds</c>.</summary>
        public string Kind { get; init; } = string.Empty;

        /// <summary>Arguments (name → text) in file order.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Args { get; init; } = new KeyValuePair<string, string>[0];

        /// <summary>Line of the term in its file.</summary>
        public int Line { get; init; }

        /// <summary>The argument <paramref name="name"/>, or null.</summary>
        public string? Arg(string name)
        {
            foreach (KeyValuePair<string, string> kv in Args)
            {
                if (kv.Key == name)
                {
                    return kv.Value;
                }
            }

            return null;
        }
    }

    /// <summary>When a «Весть» fires: a date window, a monthly chance once the conditions hold, once or with a cooldown.</summary>
    public sealed record EventTrigger
    {
        /// <summary>First day it may fire (none: from the start).</summary>
        public GameDate? From { get; init; }

        /// <summary>Last day it may fire (none: until 1453).</summary>
        public GameDate? Until { get; init; }

        /// <summary>Chance, percent, at each monthly check once all conditions hold (1..100).</summary>
        public int ChancePct { get; init; } = 100;

        /// <summary>Fires at most once per game.</summary>
        public bool Once { get; init; }

        /// <summary>Years before it may fire again (when not <see cref="Once"/>).</summary>
        public int CooldownYears { get; init; }

        /// <summary>Conditions, all must hold.</summary>
        public IReadOnlyList<EventTerm> Conditions { get; init; } = new EventTerm[0];
    }

    /// <summary>One option of a «Весть»: a button text, an optional one-line hint, 1–4 whitelisted effects and (role-play) seals.</summary>
    public sealed record EventOptionRecord
    {
        /// <summary>Trait seals (09 A.7): in-trait / against-trait marks (episodes only).</summary>
        public IReadOnlyList<EventSeal> Seals { get; init; } = new EventSeal[0];

        /// <summary>Option shown only to a player with this trait (09 A.7 «Только по нраву»), episodes only.</summary>
        public string? OnlyTrait { get; init; }

        /// <summary>The historical choice («как было», 09 C.0.2 п. 6), marked only after the choice.</summary>
        public bool AsHistory { get; init; }

        /// <summary>Deed tags of the option (18 §3.6, 0–3, <see cref="EventVocabulary.ActTags"/>); an explicit seal overrides them for its trait.</summary>
        public IReadOnlyList<string> Tags { get; init; } = new string[0];

        /// <summary>Size of the deed (<c>minor</c>/<c>major</c>, 18 §4.1); none: major when a seal is <c>big</c>, else minor.</summary>
        public string? Size { get; init; }

        /// <summary>The ruler's voice under the button (18 §11.1 situation <c>inner</c>): first person, ≤ 12 words, [ИГРА].</summary>
        public string? InnerRu { get; init; }

        /// <summary>Option key inside the event (<c>a</c>, <c>b</c>, <c>c</c>).</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Button text (Russian).</summary>
        public string LabelRu { get; init; } = string.Empty;

        /// <summary>One-line hint «зачем» (Russian), optional.</summary>
        public string? HintRu { get; init; }

        /// <summary>Effects in order.</summary>
        public IReadOnlyList<EventTerm> Effects { get; init; } = new EventTerm[0];
    }

    /// <summary>
    /// A «Весть» of the playable prototype (<c>events.yaml</c>, 17 §6.2): trigger, Russian title and text (≤ 60 words, original),
    /// 2–3 options with whitelisted effects, the option applied when the window expires, and — for historical nodes — sourced
    /// claims. Like warbands it is game data validated by its own reader, not an entity of the world.
    /// </summary>
    public sealed record EventRecord : IHistoricalRecord
    {
        /// <summary>Maximum words in <see cref="TextRu"/> (17 §6.2).</summary>
        public const int MaxWords = 60;

        /// <summary>Maximum words in <see cref="TextRu"/> of a role-play episode (rp/history).</summary>
        public const int MaxWordsEpisode = 80;

        /// <summary>Stable ID <c>ev.&lt;name&gt;</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Kind.</summary>
        public EventKind Kind { get; init; }

        /// <summary>Title (Russian).</summary>
        public string TitleRu { get; init; } = string.Empty;

        /// <summary>Text (Russian, original, ≤ <see cref="MaxWords"/> words).</summary>
        public string TextRu { get; init; } = string.Empty;

        /// <summary>Trigger.</summary>
        public EventTrigger Trigger { get; init; } = new EventTrigger();

        /// <summary>Days the player has to choose (the window closes with <see cref="DefaultOption"/>).</summary>
        public int ExpiresDays { get; init; } = 60;

        /// <summary>Option applied when the window closes unanswered.</summary>
        public string DefaultOption { get; init; } = string.Empty;

        /// <summary>Options (2–3; 2–4 in episodes).</summary>
        public IReadOnlyList<EventOptionRecord> Options { get; init; } = new EventOptionRecord[0];

        /// <summary>Actors (episodes only).</summary>
        public IReadOnlyList<EventActor> Actors { get; init; } = new EventActor[0];

        /// <summary>Chain the episode belongs to (<c>chn.*</c>), optional.</summary>
        public string? Chain { get; init; }

        /// <summary>Step in the chain (1 = opening node).</summary>
        public int? ChainStep { get; init; }

        /// <summary>A «Весть» of <c>events.yaml</c> this episode supersedes once the simulation runs episodes.</summary>
        public string? Replaces { get; init; }

        /// <summary>The text retells a legend (class C claim, the text says so, 09 C.0.2 п. 2).</summary>
        public bool Legend { get; init; }

        /// <summary>Director category (18 §8.5, <see cref="EventVocabulary.Categories"/>); required for court «Вести».</summary>
        public string? Category { get; init; }

        /// <summary>Shape of the situation (18 §8.1 п. 8, <see cref="EventVocabulary.Shapes"/>); required for court «Вести».</summary>
        public string? Shape { get; init; }

        /// <summary>Which line the main actor says (18 §11.1, <see cref="EventVocabulary.Situations"/>); required for court «Вести».</summary>
        public string? Situation { get; init; }

        /// <summary>The director may offer it while the player's army is in the field (18 §8.5).</summary>
        public bool WarOk { get; init; }

        /// <summary>Traits of the ruler that raise the director's weight (18 §8.5).</summary>
        public IReadOnlyList<string> TraitAffinity { get; init; } = new string[0];

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }

    /// <summary>Type of an argument of an <see cref="EventTerm"/>.</summary>
    public enum EventArgType
    {
        /// <summary>Signed integer.</summary>
        Int,

        /// <summary>A character ID of the pack (<c>ch.*</c>).</summary>
        Character,

        /// <summary>A title ID of the pack (<c>kgd.*</c>, <c>dch.*</c>, <c>cty.*</c>).</summary>
        Title,

        /// <summary>A county: <c>capital</c>, <c>scope</c> (the county the event fired about) or a county ID.</summary>
        CountyRef,

        /// <summary>One word of a closed list given with the argument.</summary>
        Choice,

        /// <summary><c>player</c>, an actor key of the «Весть» or a character of the pack (episodes).</summary>
        Actor,

        /// <summary>A trait of the catalogue (<c>tr.*</c>, <c>personality.yaml</c>).</summary>
        Trait,

        /// <summary>Free Russian text (reason of a memory, a chronicle line), 1–200 characters.</summary>
        Text,

        /// <summary>A «Весть» ID of the pack (events or episodes).</summary>
        EventRef,

        /// <summary>An option key <c>a</c>…<c>d</c>.</summary>
        OptionKey,
    }

    /// <summary>One argument of a whitelisted term: name, type, required, allowed words for <see cref="EventArgType.Choice"/>.</summary>
    public sealed class EventArgSpec
    {
        internal EventArgSpec(string name, EventArgType type, bool required, string[]? choices = null)
        {
            Name = name;
            Type = type;
            Required = required;
            Choices = choices ?? new string[0];
        }

        /// <summary>Argument name.</summary>
        public string Name { get; }

        /// <summary>Type.</summary>
        public EventArgType Type { get; }

        /// <summary>Must be present.</summary>
        public bool Required { get; }

        /// <summary>Allowed words of a <see cref="EventArgType.Choice"/>.</summary>
        public IReadOnlyList<string> Choices { get; }
    }

    /// <summary>
    /// The white lists of «Вести» (17 §6.2: «каждый вариант — 1–3 команды или эффекта из белого списка»): condition kinds the
    /// trigger may test and effect kinds an option may apply, with their arguments. Shared by the loader (checks) and the
    /// simulation (compilation), so a term the simulation cannot run never passes validation.
    /// </summary>
    public static class EventVocabulary
    {
        private static readonly string[] Commands = { "raise_army", "disband_army", "siege_assault", "siege_wait", "siege_bribe", "pay_danegeld" };
        private static readonly string[] CountyModifiers = { "control", "development" };
        private static readonly string[] Cbs = { "holy_war", "de_jure", "subjugation", "retaliation" };
        private static readonly string[] Peaces = { "white", "concede" };

        private static readonly string[] Seasons = { "spring", "summer", "autumn", "winter" };
        private static readonly string[] MemoryClasses = { "eternal", "long", "short" };
        private static readonly string[] HookStrengths = { "weak", "strong" };
        private static readonly string[] Secrets = { "affair", "plot", "cowardice", "oathbreak", "theft", "heresy", "debt", "violence", "enemy_deal" };
        private static readonly string[] Places = { "coast", "domain", "march" };
        private static readonly string[] Schemes = { "sway", "befriend", "match", "undermine", "find_secret", "conspiracy", "eliminate" };

        /// <summary>
        /// «Зарок» words (18 §4.4): the effect <c>vow</c>, the field <c>historical_vow</c> of a personality and command 49 (as <c>vow.&lt;word&gt;</c>).
        /// <c>historical</c> resolves to the person's <c>historical_vow</c>; <c>brothers_accord</c> (Этельред I) and <c>wessex_letters</c> (Альфред)
        /// are the historical ones of the slice.
        /// </summary>
        public static readonly IReadOnlyList<string> Vows = new[]
        {
            "historical", "crown_by_right", "shield_of_land", "builder", "lawgiver", "bookman", "pilgrim", "revenge", "great_marriage", "kin_unity",
            "sword_glory", "peace_of_soul", "brothers_accord", "wessex_letters",
        };

        /// <summary>Deed tags (18 §3.6): what a person does; traits say which tags are in or against their nature.</summary>
        public static readonly IReadOnlyList<string> ActTags = new[]
        {
            "war.fight", "war.avoid", "war.tribute", "war.raid", "give.gift", "give.land", "take.dues", "refuse.ask", "punish", "forgive", "cruel",
            "mercy", "truth", "deceive", "oath.keep", "oath.break", "duty", "ease", "humble", "pride", "faith.devout", "faith.lax", "social", "solitude",
        };

        /// <summary>Category of a court «Весть» for the director (18 §8.5 п. 4).</summary>
        public static readonly IReadOnlyList<string> Categories = new[] { "family", "court", "church", "land", "war", "self" };

        /// <summary>Shape of the situation (18 §8.1 п. 8): the director keeps «ask» ≤ 40 % and prefers a new shape.</summary>
        public static readonly IReadOnlyList<string> Shapes = new[] { "ask", "judge", "quarrel", "trial", "secret", "grief", "feast", "threat", "choose_between" };

        /// <summary>Situations of a line of speech (18 §11.1): which reply the main actor says in the conversation window.</summary>
        public static readonly IReadOnlyList<string> Situations = new[]
        {
            "inner", "greet", "accept", "refuse", "thank", "grudge", "memory_ref", "ask", "threat", "grief", "counsel", "farewell",
        };

        /// <summary>Size of a deed (18 §4.1): minor — one crack, major — two (+35 × depth instead of +20).</summary>
        public static readonly IReadOnlyList<string> Sizes = new[] { "minor", "major" };

        /// <summary>«Зарубка» kinds of the catalogue (18 §5.2, 52): the optional argument <c>mem</c> of the effect <c>memory</c>.</summary>
        public static readonly IReadOnlyList<string> MemoryKinds = new[]
        {
            "helped", "refused_help", "gift", "rich_gift", "gift_scorned", "loan_given", "granted_land", "denied_share", "title_revoked", "council_seat",
            "passed_over", "dismissed_council", "praised", "rebuked", "banished", "honoured_in_hall", "fought_beside", "saved_life", "abandoned_in_war",
            "paid_enemy", "defended_land", "kin_fell_in_your_war", "spared_me", "executed_kin", "hostage_kept_well", "endowed_church", "refused_church",
            "penance", "defied_bishop", "godparent", "broke_sanctuary", "judged_for", "judged_against", "fined", "pardoned", "oath_sworn",
            "oath_broken_to_me", "lied_to_me", "secret_kept", "blackmailed", "scheme_discovered", "married_well", "match_refused", "mentored",
            "mourned_with", "blessed", "reconciled", "insulted_kin", "feasted", "trusted_child", "entrusted", "rumour",
        };

        /// <summary>«Нить» kinds (18 §5.3) for the condition <c>has_bond</c>.</summary>
        public static readonly IReadOnlyList<string> BondKinds = new[] { "friend", "confidant", "rival", "nemesis", "mentor", "marriage", "kin", "patron" };

        /// <summary>Court roles an actor may be resolved by (rp/history; the engine picks a real person of the player's court).</summary>
        public static readonly IReadOnlyList<string> Roles = new[]
        {
            "spouse", "heir", "child", "sibling", "parent", "kin", "bishop", "cleric", "ealdorman", "thegn", "courtier", "friend", "rival",
            "mentor", "ward", "guest", "vassal", "nephew", "council", "captive", "hostage", "enemy_leader",
        };

        /// <summary>Condition kinds with their arguments.</summary>
        public static readonly IReadOnlyDictionary<string, EventArgSpec[]> Conditions = new Dictionary<string, EventArgSpec[]>(System.StringComparer.Ordinal)
        {
            ["player_holds"] = new[] { new EventArgSpec("title", EventArgType.Title, true) },
            ["alive"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["unmarried"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["adult"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["in_player_house"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["at_war"] = new[] { new EventArgSpec("character", EventArgType.Character, false) },
            ["at_peace"] = new EventArgSpec[0],
            ["host_camp"] = new[] { new EventArgSpec("character", EventArgType.Character, true), new EventArgSpec("county", EventArgType.CountyRef, true) },
            ["heathen_threat"] = new EventArgSpec[0],
            ["coastal_county"] = new EventArgSpec[0],
            ["levy_in_field"] = new[] { new EventArgSpec("days", EventArgType.Int, true) },
            ["besieging"] = new[] { new EventArgSpec("min_progress_pct", EventArgType.Int, true) },
            ["raid_on_realm"] = new EventArgSpec[0],
            ["treasury_at_least"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["ruler_frail"] = new[] { new EventArgSpec("health_at_most", EventArgType.Int, true), new EventArgSpec("age_at_least", EventArgType.Int, true) },
            ["building"] = new EventArgSpec[0],
            ["thriving_county"] = new[] { new EventArgSpec("min_development", EventArgType.Int, true) },
        };

        /// <summary>Effect kinds with their arguments.</summary>
        public static readonly IReadOnlyDictionary<string, EventArgSpec[]> Effects = new Dictionary<string, EventArgSpec[]>(System.StringComparer.Ordinal)
        {
            ["gold"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["prestige"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["piety"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["opinion"] = new[] { new EventArgSpec("of", EventArgType.Character, false), new EventArgSpec("amount", EventArgType.Int, true), new EventArgSpec("years", EventArgType.Int, true) },
            ["county_modifier"] = new[]
            {
                new EventArgSpec("county", EventArgType.CountyRef, true), new EventArgSpec("modifier", EventArgType.Choice, true, CountyModifiers),
                new EventArgSpec("amount", EventArgType.Int, true), new EventArgSpec("months", EventArgType.Int, true),
            },
            ["garrison"] = new[] { new EventArgSpec("county", EventArgType.CountyRef, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["health"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["marry"] = new[] { new EventArgSpec("a", EventArgType.Character, true), new EventArgSpec("b", EventArgType.Character, true) },
            ["join_war"] = new[] { new EventArgSpec("ally", EventArgType.Character, true) },
            ["start_war"] = new[] { new EventArgSpec("cb", EventArgType.Choice, true, Cbs), new EventArgSpec("target", EventArgType.Title, false) },
            ["peace"] = new[] { new EventArgSpec("peace_kind", EventArgType.Choice, true, Peaces) },
            ["command"] = new[] { new EventArgSpec("command", EventArgType.Choice, true, Commands) },
            ["battle_edge"] = new[] { new EventArgSpec("amount", EventArgType.Int, true), new EventArgSpec("days", EventArgType.Int, true) },
        };

        /// <summary>
        /// Role-play condition kinds (rp/history). Allowed only in <c>episodes</c> until the simulation runs them; listed for the sim
        /// stream in <c>docs/dev/rp-history.md</c>.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, EventArgSpec[]> RoleplayConditions = new Dictionary<string, EventArgSpec[]>(System.StringComparer.Ordinal)
        {
            ["player_is"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["dead"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["married"] = new[] { new EventArgSpec("character", EventArgType.Character, true) },
            ["has_trait"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("trait", EventArgType.Trait, true), new EventArgSpec("min_depth", EventArgType.Int, false) },
            ["lacks_trait"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("trait", EventArgType.Trait, true) },
            ["discord_at_least"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["discord_below"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["integrity_at_least"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["integrity_below"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["season"] = new[] { new EventArgSpec("season", EventArgType.Choice, true, Seasons) },
            ["thread"] = new[]
            {
                new EventArgSpec("with", EventArgType.Actor, true), new EventArgSpec("arc", EventArgType.Choice, true, ToArray(ThreadArcs.All)),
                new EventArgSpec("min_tension", EventArgType.Int, false), new EventArgSpec("max_tension", EventArgType.Int, false),
            },
            ["memory_of"] = new[]
            {
                new EventArgSpec("holder", EventArgType.Actor, true), new EventArgSpec("subject", EventArgType.Actor, true),
                new EventArgSpec("min_valence", EventArgType.Int, false), new EventArgSpec("max_valence", EventArgType.Int, false),
            },
            ["opinion_at_least"] = new[] { new EventArgSpec("of", EventArgType.Actor, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["opinion_below"] = new[] { new EventArgSpec("of", EventArgType.Actor, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["chose"] = new[] { new EventArgSpec("event", EventArgType.EventRef, true), new EventArgSpec("option", EventArgType.OptionKey, true) },
            ["fired"] = new[] { new EventArgSpec("event", EventArgType.EventRef, true) },
            ["reign_days_at_most"] = new[] { new EventArgSpec("days", EventArgType.Int, true) },
            ["age_at_least"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("years", EventArgType.Int, true) },

            // 18 §14.5 «Контракт для реализации» (§18): words for the sim streams; the loader checks them, the sim must run them.
            ["has_bond"] = new[] { new EventArgSpec("with", EventArgType.Actor, true), new EventArgSpec("bond", EventArgType.Choice, true, ToArray(BondKinds)) },
            ["has_secret"] = new[] { new EventArgSpec("about", EventArgType.Actor, true), new EventArgSpec("known_by", EventArgType.Actor, false) },
            ["scheme_against_player"] = new EventArgSpec[0],
            ["child_age"] = new[] { new EventArgSpec("min", EventArgType.Int, true), new EventArgSpec("max", EventArgType.Int, true) },
            ["has_coping"] = new EventArgSpec[0],
            ["has_vow"] = new[] { new EventArgSpec("vow", EventArgType.Choice, false, ToArray(Vows)) },
            ["vow_milestone"] = new[] { new EventArgSpec("vow", EventArgType.Choice, true, ToArray(Vows)), new EventArgSpec("step", EventArgType.Int, true) },
            ["place"] = new[] { new EventArgSpec("place", EventArgType.Choice, true, Places) },
        };

        /// <summary>Role-play effect kinds (rp/history), episodes only (see <see cref="RoleplayConditions"/>).</summary>
        public static readonly IReadOnlyDictionary<string, EventArgSpec[]> RoleplayEffects = new Dictionary<string, EventArgSpec[]>(System.StringComparer.Ordinal)
        {
            ["discord"] = new[] { new EventArgSpec("amount", EventArgType.Int, true), new EventArgSpec("who", EventArgType.Actor, false) },
            ["integrity"] = new[] { new EventArgSpec("amount", EventArgType.Int, true) },
            ["memory"] = new[]
            {
                new EventArgSpec("holder", EventArgType.Actor, true), new EventArgSpec("subject", EventArgType.Actor, false),
                new EventArgSpec("valence", EventArgType.Int, true), new EventArgSpec("class", EventArgType.Choice, true, MemoryClasses),
                new EventArgSpec("reason_ru", EventArgType.Text, true), new EventArgSpec("mem", EventArgType.Choice, false, ToArray(MemoryKinds)),
                new EventArgSpec("witness", EventArgType.Trait, false),
            },
            ["thread"] = new[]
            {
                new EventArgSpec("with", EventArgType.Actor, true), new EventArgSpec("arc", EventArgType.Choice, true, ToArray(ThreadArcs.All)),
                new EventArgSpec("tension", EventArgType.Int, true),
            },
            ["add_trait"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("trait", EventArgType.Trait, true) },
            ["remove_trait"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("trait", EventArgType.Trait, true) },
            ["trait_xp"] = new[] { new EventArgSpec("trait", EventArgType.Trait, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["hook"] = new[]
            {
                new EventArgSpec("holder", EventArgType.Actor, true), new EventArgSpec("over", EventArgType.Actor, true),
                new EventArgSpec("strength", EventArgType.Choice, true, HookStrengths), new EventArgSpec("reason_ru", EventArgType.Text, true),
            },
            ["secret"] = new[]
            {
                new EventArgSpec("about", EventArgType.Actor, true), new EventArgSpec("secret", EventArgType.Choice, true, Secrets),
                new EventArgSpec("known_by", EventArgType.Actor, true),
            },
            ["chronicle"] = new[] { new EventArgSpec("text_ru", EventArgType.Text, true), new EventArgSpec("weight", EventArgType.Int, true) },
            ["vow"] = new[] { new EventArgSpec("vow", EventArgType.Choice, true, ToArray(Vows)) },
            ["leave_court"] = new[] { new EventArgSpec("who", EventArgType.Actor, true) },

            // 18 §14.5 «Контракт для реализации» (§18).
            ["bond_tension"] = new[] { new EventArgSpec("with", EventArgType.Actor, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["trait_weight"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("trait", EventArgType.Trait, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["edu_points"] = new[] { new EventArgSpec("who", EventArgType.Actor, true), new EventArgSpec("amount", EventArgType.Int, true) },
            ["start_scheme"] = new[]
            {
                new EventArgSpec("scheme", EventArgType.Choice, true, Schemes), new EventArgSpec("target", EventArgType.Actor, true),
                new EventArgSpec("owner", EventArgType.Actor, false),
            },
            ["reveal_secret"] = new[] { new EventArgSpec("about", EventArgType.Actor, true), new EventArgSpec("to", EventArgType.Actor, false) },
            ["byname"] = new EventArgSpec[0],
        };

        private static string[] ToArray(IReadOnlyList<string> list)
        {
            var a = new string[list.Count];
            for (int i = 0; i < a.Length; i++)
            {
                a[i] = list[i];
            }

            return a;
        }
    }
}
