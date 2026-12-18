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
        {
            if (records is null || title is null || county is null || coastal is null)
            {
                throw new ArgumentNullException(nameof(records));
            }

            var c = new EventCatalog();
            foreach (CountyId id in coastal)
            {
                c._coastal.Add(id);
            }

            var hash = new XxHash64(0x45564E5443415431UL);
            foreach (EventRecord r in records)
            {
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
                };
                foreach (EventTerm t in r.Trigger.Conditions)
                {
                    d.Conditions.Add(Term(t, title, county));
                }

                for (int i = 0; i < r.Options.Count; i++)
                {
                    EventOptionRecord o = r.Options[i];
                    var od = new EventOptionDef { Id = o.Id, LabelRu = o.LabelRu, HintRu = o.HintRu };
                    foreach (EventTerm t in o.Effects)
                    {
                        od.Effects.Add(Term(t, title, county));
                    }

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

        private static EventTermDef Term(EventTerm t, Func<string, TitleId> title, Func<string, CountyId> county)
        {
            var d = new EventTermDef { Kind = t.Kind };
            foreach (KeyValuePair<string, string> kv in t.Args)
            {
                string v = kv.Value;
                switch (kv.Key)
                {
                    case "character":
                    case "of":
                    case "a":
                    case "ally":
                        d.Character = Fnv1a64.Hash(v);
                        break;
                    case "b":
                        d.Character2 = Fnv1a64.Hash(v);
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
