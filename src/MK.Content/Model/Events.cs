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

    /// <summary>One option of a «Весть»: a button text, an optional one-line hint and 1–4 whitelisted effects.</summary>
    public sealed record EventOptionRecord
    {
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

        /// <summary>Options (2–3).</summary>
        public IReadOnlyList<EventOptionRecord> Options { get; init; } = new EventOptionRecord[0];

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
            ["peace"] = new[] { new EventArgSpec("kind", EventArgType.Choice, true, Peaces) },
            ["command"] = new[] { new EventArgSpec("command", EventArgType.Choice, true, Commands) },
            ["battle_edge"] = new[] { new EventArgSpec("amount", EventArgType.Int, true), new EventArgSpec("days", EventArgType.Int, true) },
        };
    }
}
