using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.Events
{
    /// <summary>How a term names its county.</summary>
    public enum CountyRefKind : byte
    {
        /// <summary>No county.</summary>
        None = 0,

        /// <summary>The capital of the player's realm.</summary>
        Capital = 1,

        /// <summary>The county of the instance.</summary>
        Scope = 2,

        /// <summary>A fixed county.</summary>
        Fixed = 3,
    }

    /// <summary>A compiled condition or effect: the white-list kind and its resolved arguments.</summary>
    public sealed class EventTermDef
    {
        /// <summary>Kind (a key of <see cref="EventVocabulary"/>).</summary>
        public string Kind { get; internal set; } = string.Empty;

        /// <summary>Content key of the first character argument (<c>character</c>, <c>of</c>, <c>a</c>, <c>ally</c>), 0 when none.</summary>
        public ulong Character { get; internal set; }

        /// <summary>Content key of the second character argument (<c>b</c>), 0 when none.</summary>
        public ulong Character2 { get; internal set; }

        /// <summary>Title argument (<c>title</c>, <c>target</c>), none when absent.</summary>
        public TitleId Title { get; internal set; }

        /// <summary>County argument kind.</summary>
        public CountyRefKind CountyRef { get; internal set; }

        /// <summary>Fixed county.</summary>
        public CountyId County { get; internal set; }

        /// <summary>First integer argument (<c>amount</c>, <c>days</c>, <c>min_progress_pct</c>, <c>health_at_most</c>, <c>min_development</c>).</summary>
        public int A { get; internal set; }

        /// <summary>Second integer argument (<c>years</c>, <c>months</c>, <c>days</c> of a battle edge, <c>age_at_least</c>).</summary>
        public int B { get; internal set; }

        /// <summary>Word argument (<c>modifier</c>, <c>cb</c>, <c>kind</c>, <c>command</c>).</summary>
        public string Choice { get; internal set; } = string.Empty;

        /// <summary>All arguments as written (name → text), in file order (role-play terms read them by name).</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Raw { get; internal set; } = new KeyValuePair<string, string>[0];

        /// <summary>The text argument <paramref name="name"/>, or null.</summary>
        public string? Str(string name)
        {
            for (int i = 0; i < Raw.Count; i++)
            {
                if (Raw[i].Key == name)
                {
                    return Raw[i].Value;
                }
            }

            return null;
        }

        /// <summary>The integer argument <paramref name="name"/>, or <paramref name="fallback"/>.</summary>
        public int Int(string name, int fallback = 0)
        {
            string? v = Str(name);
            return v != null && int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x) ? x : fallback;
        }

        /// <summary>The actor reference of argument <paramref name="name"/> (<c>player</c>, an actor key <c>a</c>…<c>e</c>, or a <c>ch.*</c>).</summary>
        public ActorRef Ref(string name) => ActorRef.Parse(Str(name));
    }

    /// <summary>How a term names a person: the player, an actor of the instance, or a fixed person of the pack.</summary>
    public readonly struct ActorRef
    {
        private ActorRef(byte kind, int actor, ulong key)
        {
            Kind = kind;
            Actor = actor;
            Key = key;
        }

        /// <summary>0 none, 1 player, 2 actor, 3 content.</summary>
        public byte Kind { get; }

        /// <summary>Actor slot 0..4 (a..e).</summary>
        public int Actor { get; }

        /// <summary>Content key (FNV-1a 64 of <c>ch.*</c>).</summary>
        public ulong Key { get; }

        /// <summary>No reference.</summary>
        public bool IsNone => Kind == 0;

        /// <summary>Parses <c>player</c>, <c>a</c>…<c>e</c> or a character id.</summary>
        public static ActorRef Parse(string? v)
        {
            if (string.IsNullOrEmpty(v))
            {
                return default;
            }

            if (v == "player")
            {
                return new ActorRef(1, 0, 0);
            }

            if (v!.Length == 1 && v[0] >= 'a' && v[0] <= 'e')
            {
                return new ActorRef(2, v[0] - 'a', 0);
            }

            return new ActorRef(3, 0, Fnv1a64.Hash(v));
        }
    }

    /// <summary>Kind of a compiled «Весть».</summary>
    public enum EventDefKind : byte
    {
        /// <summary>A system «Весть» of <c>events.yaml</c>.</summary>
        System = 0,

        /// <summary>A historical node or a historical personal episode.</summary>
        Historical = 1,

        /// <summary>A court-life «Весть» (picked by the director, 18 §8.5).</summary>
        Court = 2,
    }

    /// <summary>An actor slot of a role-play «Весть» (rp/history): a fixed person or a court role with filters.</summary>
    public sealed class ActorSpec
    {
        /// <summary>Slot 0..4 (key a..e).</summary>
        public int Slot { get; internal set; }

        /// <summary>Content key of a fixed person (0: by role).</summary>
        public ulong Character { get; internal set; }

        /// <summary>Role word (<c>EventVocabulary.Roles</c>).</summary>
        public string? Role { get; internal set; }

        /// <summary>Required trait id.</summary>
        public string? Trait { get; internal set; }

        /// <summary>Excluded trait id.</summary>
        public string? NotTrait { get; internal set; }

        /// <summary>Sex: 'm', 'f' or '\0'.</summary>
        public char Sex { get; internal set; }

        /// <summary>Minimum age (−1 none).</summary>
        public int MinAge { get; internal set; } = -1;

        /// <summary>Maximum age (−1 none).</summary>
        public int MaxAge { get; internal set; } = -1;

        /// <summary>Arc of a required thread with the player.</summary>
        public string? Thread { get; internal set; }

        /// <summary>Minimum opinion of the player (int.MinValue none).</summary>
        public int MinOpinion { get; internal set; } = int.MinValue;

        /// <summary>Maximum opinion of the player (int.MaxValue none).</summary>
        public int MaxOpinion { get; internal set; } = int.MaxValue;
    }

    /// <summary>A trait seal of an option: trait id, against, big.</summary>
    public readonly struct SealDef
    {
        /// <summary>Creates a seal.</summary>
        public SealDef(string trait, bool against, bool big)
        {
            Trait = trait;
            Against = against;
            Big = big;
        }

        /// <summary>Trait id.</summary>
        public string Trait { get; }

        /// <summary>Against the trait.</summary>
        public bool Against { get; }

        /// <summary>A fateful choice.</summary>
        public bool Big { get; }
    }

    /// <summary>A compiled option.</summary>
    public sealed class EventOptionDef
    {
        /// <summary>Key (<c>a</c>, <c>b</c>, <c>c</c>).</summary>
        public string Id { get; internal set; } = string.Empty;

        /// <summary>Button text.</summary>
        public string LabelRu { get; internal set; } = string.Empty;

        /// <summary>Hint «зачем».</summary>
        public string? HintRu { get; internal set; }

        /// <summary>Effects in order.</summary>
        public List<EventTermDef> Effects { get; } = new List<EventTermDef>();

        /// <summary>Trait seals (18 §14.5: an explicit seal overrides the tags for its trait).</summary>
        public List<SealDef> Seals { get; } = new List<SealDef>();

        /// <summary>Deed tag mask (<see cref="MK.Sim.Roleplay.ActTags"/>).</summary>
        public ulong Tags { get; internal set; }

        /// <summary>A major deed (two cracks).</summary>
        public bool Major { get; internal set; }

        /// <summary>Shown only to a chooser with this trait.</summary>
        public string? OnlyTrait { get; internal set; }

        /// <summary>The historical choice («как было»), revealed only after the choice.</summary>
        public bool AsHistory { get; internal set; }

        /// <summary>The ruler's voice under the button (≤ 12 words).</summary>
        public string? InnerRu { get; internal set; }

        /// <summary>Price of the option: −(gold + prestige / 2 + piety / 2) of its effects (18 §14.5 «дороже других»).</summary>
        public int Price { get; internal set; }

        /// <summary>Chronicle line of a <c>chronicle</c> effect (null when none) and its weight.</summary>
        public string? ChronicleRu { get; internal set; }

        /// <summary>Weight of <see cref="ChronicleRu"/>.</summary>
        public int ChronicleWeight { get; internal set; }
    }

    /// <summary>A compiled «Весть» (immutable during play, not hashed: a function of the content).</summary>
    public sealed class EventDef
    {
        /// <summary>Content ID.</summary>
        public string Id { get; internal set; } = string.Empty;

        /// <summary>FNV-1a 64 of <see cref="Id"/> (stored in the state).</summary>
        public ulong Key { get; internal set; }

        /// <summary>Historical node or system «Весть».</summary>
        public bool Historical { get; internal set; }

        /// <summary>Title.</summary>
        public string TitleRu { get; internal set; } = string.Empty;

        /// <summary>Text.</summary>
        public string TextRu { get; internal set; } = string.Empty;

        /// <summary>Window start (none: open).</summary>
        public GameDate? From { get; internal set; }

        /// <summary>Window end (none: open).</summary>
        public GameDate? Until { get; internal set; }

        /// <summary>Monthly chance, percent.</summary>
        public int ChancePct { get; internal set; }

        /// <summary>At most once per game.</summary>
        public bool Once { get; internal set; }

        /// <summary>Cooldown, years.</summary>
        public int CooldownYears { get; internal set; }

        /// <summary>Conditions.</summary>
        public List<EventTermDef> Conditions { get; } = new List<EventTermDef>();

        /// <summary>Days to choose.</summary>
        public int ExpiresDays { get; internal set; }

        /// <summary>Index of the option applied on expiry.</summary>
        public int DefaultOption { get; internal set; }

        /// <summary>Options.</summary>
        public List<EventOptionDef> Options { get; } = new List<EventOptionDef>();

        /// <summary>Source loci of the claims, «src locus» (historical nodes; for the codex line of S13).</summary>
        public List<string> Sources { get; } = new List<string>();

        /// <summary>Kind.</summary>
        public EventDefKind DefKind { get; internal set; }

        /// <summary>Compiled from <c>episodes</c> (role-play vocabulary allowed).</summary>
        public bool Episode { get; internal set; }

        /// <summary>Actor slots.</summary>
        public List<ActorSpec> Actors { get; } = new List<ActorSpec>();

        /// <summary>Director category index (−1 none).</summary>
        public int Category { get; internal set; } = -1;

        /// <summary>Shape index (−1 none).</summary>
        public int Shape { get; internal set; } = -1;

        /// <summary>Situation word of the main actor's line.</summary>
        public string? Situation { get; internal set; }

        /// <summary>Allowed while the army is in the field.</summary>
        public bool WarOk { get; internal set; }

        /// <summary>Trait ids raising the director's weight.</summary>
        public List<string> TraitAffinity { get; } = new List<string>();

        /// <summary>Chain key (0 none).</summary>
        public ulong Chain { get; internal set; }

        /// <summary>Chain id.</summary>
        public string? ChainId { get; internal set; }

        /// <summary>Step in the chain (0 none).</summary>
        public int ChainStep { get; internal set; }

        /// <summary>The text retells a legend.</summary>
        public bool Legend { get; internal set; }

        /// <summary>A «Надрыв» Весть (fired by the discord system only).</summary>
        public bool Breaking { get; internal set; }

        /// <summary>Index of option <paramref name="id"/>, −1 when none.</summary>
        public int OptionIndex(string id)
        {
            for (int i = 0; i < Options.Count; i++)
            {
                if (Options[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>
    /// The «Вести» of the pack compiled for play (17 §6.2) plus the coastal counties of the pack (condition
    /// <c>coastal_county</c>). Static content of the world (<see cref="World.EventCatalog"/>), not hashed; its
    /// <see cref="Checksum"/> identifies it.
    /// </summary>
    public sealed class EventCatalog
    {
        private readonly List<EventDef> _defs = new List<EventDef>();
        private readonly List<CountyId> _coastal = new List<CountyId>();

        /// <summary>An empty catalog (no «Вести»).</summary>
        public static EventCatalog Empty { get; } = new EventCatalog();

        /// <summary>Events in content order.</summary>
        public IReadOnlyList<EventDef> Defs => _defs;

        /// <summary>Coastal counties of the pack, in content order.</summary>
        public IReadOnlyList<CountyId> Coastal => _coastal;

        /// <summary>Checksum of IDs and texts (identifies the catalog in saves and tests).</summary>
        public ulong Checksum { get; private set; }

        /// <summary>The definition with content key <paramref name="key"/> (null when absent).</summary>
        public EventDef? Find(ulong key)
        {
            for (int i = 0; i < _defs.Count; i++)
            {
                if (_defs[i].Key == key)
                {
                    return _defs[i];
                }
            }

            return null;
        }

        /// <summary>True when <paramref name="county"/> is on the coast.</summary>
        public bool IsCoastal(CountyId county) => _coastal.Contains(county);

        /// <summary>
        /// Compiles validated records. <paramref name="title"/> and <paramref name="county"/> resolve content IDs to handles;
        /// characters stay content keys (they may enter the world later).
        /// </summary>
        public static EventCatalog Compile(IReadOnlyList<EventRecord> records, Func<string, TitleId> title, Func<string, CountyId> county, IEnumerable<CountyId> coastal)
            => Compile(records, new EventRecord[0], title, county, coastal);

        /// <summary>
        /// Compiles the system «Вести» of <c>events.yaml</c> and the role-play episodes (18 §14.5): an event replaced by an episode
        /// (<c>replaces</c>) is left out; episodes follow the events in content order.
        /// </summary>
        public static EventCatalog Compile(IReadOnlyList<EventRecord> events, IReadOnlyList<EventRecord> episodes, Func<string, TitleId> title, Func<string, CountyId> county, IEnumerable<CountyId> coastal)
        {
            if (events is null || episodes is null || title is null || county is null || coastal is null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            var replaced = new HashSet<string>(StringComparer.Ordinal);
            foreach (EventRecord e in episodes)
            {
                if (e.Replaces != null)
                {
                    replaced.Add(e.Replaces);
                }
            }

            var records = new List<EventRecord>();
            foreach (EventRecord e in events)
            {
                if (!replaced.Contains(e.Id))
                {
                    records.Add(e);
                }
            }

            int firstEpisode = records.Count;
            records.AddRange(episodes);

            var c = new EventCatalog();
            foreach (CountyId id in coastal)
            {
                c._coastal.Add(id);
            }

            var hash = new XxHash64(0x45564E5443415431UL);
            for (int ri = 0; ri < records.Count; ri++)
            {
                EventRecord r = records[ri];
                var d = new EventDef
                {
                    Id = r.Id,
                    Key = Fnv1a64.Hash(r.Id),
                    Historical = r.Kind == EventKind.Historical,
                    TitleRu = r.TitleRu,
                    TextRu = r.TextRu,
                    From = r.Trigger.From,
                    Until = r.Trigger.Until,
                    ChancePct = r.Trigger.ChancePct,
                    Once = r.Trigger.Once,
                    CooldownYears = r.Trigger.CooldownYears,
                    ExpiresDays = r.ExpiresDays,
                    Episode = ri >= firstEpisode,
                    DefKind = r.Kind == EventKind.Historical ? EventDefKind.Historical : r.Kind == EventKind.Court ? EventDefKind.Court : EventDefKind.System,
                    Category = r.Category == null ? -1 : IndexOf(EventVocabulary.Categories, r.Category),
                    Shape = r.Shape == null ? -1 : IndexOf(EventVocabulary.Shapes, r.Shape),
                    Situation = r.Situation,
                    WarOk = r.WarOk,
                    Chain = r.Chain == null ? 0UL : Fnv1a64.Hash(r.Chain),
                    ChainId = r.Chain,
                    ChainStep = r.ChainStep ?? 0,
                    Legend = r.Legend,
                    Breaking = r.Id.StartsWith("ev.c_breaking_", StringComparison.Ordinal),
                };
                d.TraitAffinity.AddRange(r.TraitAffinity);
                foreach (EventActor a in r.Actors)
                {
                    d.Actors.Add(new ActorSpec
                    {
                        Slot = a.Key.Length == 1 ? a.Key[0] - 'a' : 0,
                        Character = a.Character == null ? 0UL : Fnv1a64.Hash(a.Character),
                        Role = a.Role,
                        Trait = a.Trait,
                        NotTrait = a.NotTrait,
                        Sex = string.IsNullOrEmpty(a.Sex) ? '\0' : a.Sex![0],
                        MinAge = a.MinAge ?? -1,
                        MaxAge = a.MaxAge ?? -1,
                        Thread = a.Thread,
                        MinOpinion = a.MinOpinion ?? int.MinValue,
                        MaxOpinion = a.MaxOpinion ?? int.MaxValue,
                    });
                }

                foreach (EventTerm t in r.Trigger.Conditions)
                {
                    d.Conditions.Add(Term(t, title, county));
                }

                for (int i = 0; i < r.Options.Count; i++)
                {
                    EventOptionRecord o = r.Options[i];
                    var od = new EventOptionDef
                    {
                        Id = o.Id,
                        LabelRu = o.LabelRu,
                        HintRu = o.HintRu,
                        OnlyTrait = o.OnlyTrait,
                        AsHistory = o.AsHistory,
                        InnerRu = o.InnerRu,
                        Tags = MK.Sim.Roleplay.ActTags.Mask(o.Tags),
                    };
                    bool big = false;
                    foreach (EventSeal se in o.Seals)
                    {
                        od.Seals.Add(new SealDef(se.Trait, se.Mode == SealMode.Against, se.Big));
                        big |= se.Big;
                    }

                    od.Major = o.Size == "major" || (o.Size == null && big);
                    int price = 0;
                    foreach (EventTerm t in o.Effects)
                    {
                        EventTermDef td = Term(t, title, county);
                        od.Effects.Add(td);
                        switch (td.Kind)
                        {
                            case "gold": price -= td.A; break;
                            case "prestige": price -= td.A / 2; break;
                            case "piety": price -= td.A / 2; break;
                            case "chronicle":
                                od.ChronicleRu = td.Str("text_ru");
                                od.ChronicleWeight = td.Int("weight", 1);
                                break;
                        }
                    }

                    od.Price = price;

                    if (o.Id == r.DefaultOption)
                    {
                        d.DefaultOption = i;
                    }

                    d.Options.Add(od);
                }

                foreach (Claim cl in r.Claims)
                {
                    foreach (SourceRef s in cl.Sources)
                    {
                        string line = s.Src + (string.IsNullOrEmpty(s.Locus) ? string.Empty : " " + s.Locus);
                        if (!d.Sources.Contains(line))
                        {
                            d.Sources.Add(line);
                        }
                    }
                }

                hash.Append(d.Key);
                hash.Append(Fnv1a64.Hash(d.TextRu));
                c._defs.Add(d);
            }

            hash.Append(c._coastal.Count);
            c.Checksum = hash.Finish();
            return c;
        }

        private static int IndexOf(IReadOnlyList<string> list, string word)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == word)
                {
                    return i;
                }
            }

            return -1;
        }

        private static EventTermDef Term(EventTerm t, Func<string, TitleId> title, Func<string, CountyId> county)
        {
            var d = new EventTermDef { Kind = t.Kind, Raw = t.Args };
            bool rp = EventVocabulary.RoleplayConditions.ContainsKey(t.Kind) || EventVocabulary.RoleplayEffects.ContainsKey(t.Kind);
            foreach (KeyValuePair<string, string> kv in t.Args)
            {
                string v = kv.Value;
                if (rp)
                {
                    // Role-play terms are read by name (Raw); only the common numbers and fixed persons are pre-resolved.
                    if (kv.Key == "character")
                    {
                        d.Character = Fnv1a64.Hash(v);
                    }
                    else if (kv.Key == "amount" || kv.Key == "days")
                    {
                        d.A = Int(v);
                    }

                    continue;
                }

                switch (kv.Key)
                {
                    case "character":
                    case "of":
                    case "a":
                    case "ally":
                        // In episodes «of» may be an actor key or «player»: those are read through Ref("of").
                        d.Character = v.StartsWith("ch.", StringComparison.Ordinal) ? Fnv1a64.Hash(v) : 0UL;
                        break;
                    case "b":
                        d.Character2 = v.StartsWith("ch.", StringComparison.Ordinal) ? Fnv1a64.Hash(v) : 0UL;
                        break;
                    case "title":
                    case "target":
                        d.Title = title(v);
                        break;
                    case "county":
                        if (v == "capital")
                        {
                            d.CountyRef = CountyRefKind.Capital;
                        }
                        else if (v == "scope")
                        {
                            d.CountyRef = CountyRefKind.Scope;
                        }
                        else
                        {
                            d.CountyRef = CountyRefKind.Fixed;
                            d.County = county(v);
                        }

                        break;
                    case "amount":
                    case "min_progress_pct":
                    case "health_at_most":
                    case "min_development":
                        d.A = Int(v);
                        break;
                    case "days":
                        if (t.Kind == "battle_edge")
                        {
                            d.B = Int(v);
                        }
                        else
                        {
                            d.A = Int(v);
                        }

                        break;
                    case "years":
                    case "months":
                    case "age_at_least":
                        d.B = Int(v);
                        break;
                    default:
                        d.Choice = v; // modifier, cb, kind, command
                        break;
                }
            }

            return d;
        }

        private static int Int(string s) => int.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }
}
