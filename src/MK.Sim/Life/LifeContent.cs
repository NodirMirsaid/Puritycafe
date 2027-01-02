using System;
using System.Collections.Generic;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.Life
{
    /// <summary>A historical birth prepared for play (12 §1.5.3, <c>births_arrivals.yaml</c> kind <c>birth</c>).</summary>
    public sealed class HistoricalBirthEntry
    {
        /// <summary>Content ID, e.g. <c>ch.edward_elder</c>.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>FNV-1a 64 of <see cref="Id"/> (<see cref="State.CharacterRow.ContentKey"/> of the child).</summary>
        public ulong Key { get; set; }

        /// <summary>Historical sex.</summary>
        public bool Female { get; set; }

        /// <summary>Given name for <see cref="World.Names"/> (null when none can be extracted).</summary>
        public string? GivenName { get; set; }

        /// <summary>Full Russian display name.</summary>
        public string DisplayRu { get; set; } = string.Empty;

        /// <summary>Content key of the father (a character or another birth entry).</summary>
        public ulong FatherKey { get; set; }

        /// <summary>Content key of the mother.</summary>
        public ulong MotherKey { get; set; }

        /// <summary>The parents' union is attested in the content (any spouse link between them).</summary>
        public bool AttestedUnion { get; set; }

        /// <summary>House from the record (none: the father's house).</summary>
        public HouseId House { get; set; }

        /// <summary>Dynasty of the child (of <see cref="House"/>, else of the father); used by naming filter (г).</summary>
        public DynastyId Dynasty { get; set; }

        /// <summary>Culture index (0: the father's).</summary>
        public ushort Culture { get; set; }

        /// <summary>Faith index (0: the father's).</summary>
        public ushort Faith { get; set; }

        /// <summary>Cleric (content <c>clergy</c> block).</summary>
        public bool Clergy { get; set; }

        /// <summary>The historical birth day (game date of <c>birth_window</c>).</summary>
        public GameDate Target { get; set; }

        /// <summary>Last day of the EDTF window of <c>birth_window</c> (the slack of 12 §1.5.3 is added in play).</summary>
        public GameDate WindowEnd { get; set; }
    }

    /// <summary>A historical arrival prepared for play (12 §1.5.4, kind <c>arrival</c>).</summary>
    public sealed class ArrivalEntry
    {
        /// <summary>Content ID.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>FNV-1a 64 of <see cref="Id"/>.</summary>
        public ulong Key { get; set; }

        /// <summary>Historical sex.</summary>
        public bool Female { get; set; }

        /// <summary>Given name (null when none can be extracted).</summary>
        public string? GivenName { get; set; }

        /// <summary>Full Russian display name.</summary>
        public string DisplayRu { get; set; } = string.Empty;

        /// <summary>Game birth date from the record; null when unknown (inferred in play by 12 §1.4.3).</summary>
        public GameDate? Birth { get; set; }

        /// <summary>Game date of the appearance: <c>appears</c>, else the first mention (12 §1.5.4).</summary>
        public GameDate Appears { get; set; }

        /// <summary>Role in the source (bishops get the bishop's inferred age).</summary>
        public ArrivalRole? Role { get; set; }

        /// <summary>House (none when the record has none).</summary>
        public HouseId House { get; set; }

        /// <summary>Culture index (0 unknown: the arrival does not happen, 12 §1.5.4 «существует их культура»).</summary>
        public ushort Culture { get; set; }

        /// <summary>Faith index (0 unknown: the arrival does not happen).</summary>
        public ushort Faith { get; set; }

        /// <summary>County of the first mention (none when not given).</summary>
        public CountyId Location { get; set; }

        /// <summary>Cleric (bishop, abbot, cleric role or <c>clergy</c> block).</summary>
        public bool Clergy { get; set; }
    }

    /// <summary>A marriage attested in the content that begins after the start date (spouse link with <c>from</c>).</summary>
    public sealed class HistoricalMarriageEntry
    {
        /// <summary>Content key of the husband.</summary>
        public ulong Husband { get; set; }

        /// <summary>Content key of the wife.</summary>
        public ulong Wife { get; set; }

        /// <summary>Day of the marriage (game date of <c>from</c>).</summary>
        public GameDate On { get; set; }
    }

    /// <summary>A natural (illness, old age) historical death for the «Летопись» option (12 §1.6.3).</summary>
    public sealed class HistoricalDeathEntry
    {
        /// <summary>Content key of the character.</summary>
        public ulong Key { get; set; }

        /// <summary>Game date of the historical death.</summary>
        public GameDate On { get; set; }
    }

    /// <summary>One attested name of a culture pool (12 §1.5.1), with its frequency weight (12 §1.5.2).</summary>
    public sealed class PoolName
    {
        /// <summary>Russian form (<c>name_ru</c>).</summary>
        public string Ru { get; set; } = string.Empty;

        /// <summary>Female name.</summary>
        public bool Female { get; set; }

        /// <summary>First attested year.</summary>
        public int FirstAttested { get; set; }

        /// <summary>Last attested year.</summary>
        public int LastAttested { get; set; }

        /// <summary>Frequency band: 0 high, 1 mid, 2 low (weights in <see cref="DemographyTables.NameBandWeights"/>).</summary>
        public int Band { get; set; }

        /// <summary>Only for ruling houses.</summary>
        public bool RoyalOnly { get; set; }
    }

    /// <summary>
    /// Historical content the life cycle needs during play, prepared once by <see cref="Loading.WorldLoader"/>
    /// from the pack: historical births and arrivals (12 §1.5.3–1.5.4), dated marriages, natural historical
    /// deaths (12 §1.6.3), name pools by culture (12 §1.5.1) and leading names by dynasty (09 §C.0.3).
    /// Immutable during play and not part of the world hash (it is a function of the content). Lists keep
    /// content order; lookups are dictionaries that are never enumerated.
    /// </summary>
    public sealed class LifeContent
    {
        private static readonly string[] Particles = { " мак ", " ап ", " аб ", " инген " };

        private readonly Dictionary<ushort, List<PoolName>> _pools = new Dictionary<ushort, List<PoolName>>();
        private readonly List<string[]> _leitByDynastySlot = new List<string[]>();
        private readonly Dictionary<ulong, string> _display = new Dictionary<ulong, string>();

        /// <summary>Start date of the pack (12 §1.4.2: historical births not earlier than start + 1 month).</summary>
        public GameDate StartDate { get; set; }

        /// <summary>Historical births in content order.</summary>
        public List<HistoricalBirthEntry> Births { get; } = new List<HistoricalBirthEntry>();

        /// <summary>Historical arrivals in content order.</summary>
        public List<ArrivalEntry> Arrivals { get; } = new List<ArrivalEntry>();

        /// <summary>Dated historical marriages after the start, in content order.</summary>
        public List<HistoricalMarriageEntry> Marriages { get; } = new List<HistoricalMarriageEntry>();

        /// <summary>
        /// Natural historical deaths (12 §1.6.3). The content model has no cause of death yet, so the loader
        /// adds none: the option cannot force a death whose cause is not attested as natural (docs/dev/s3-life.md).
        /// </summary>
        public List<HistoricalDeathEntry> NaturalDeaths { get; } = new List<HistoricalDeathEntry>();

        /// <summary>True when the pack has a name pool for culture index <paramref name="culture"/>.</summary>
        public bool HasPool(ushort culture) => culture != 0 && _pools.ContainsKey(culture);

        /// <summary>Pool names of culture index <paramref name="culture"/> (empty when none is loaded).</summary>
        public IReadOnlyList<PoolName> Pool(ushort culture) => _pools.TryGetValue(culture, out List<PoolName>? l) ? l : (IReadOnlyList<PoolName>)Array.Empty<PoolName>();

        /// <summary>Adds a pool name of culture index <paramref name="culture"/>.</summary>
        public void AddPoolName(ushort culture, PoolName name)
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (!_pools.TryGetValue(culture, out List<PoolName>? l))
            {
                l = new List<PoolName>();
                _pools.Add(culture, l);
            }

            l.Add(name);
        }

        /// <summary>Leading names (<c>leit_names</c>) of a dynasty (empty when none).</summary>
        public IReadOnlyList<string> LeitNames(DynastyId dynasty)
            => !dynasty.IsNone && dynasty.Index < _leitByDynastySlot.Count ? _leitByDynastySlot[dynasty.Index] : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Sets the leading names of a dynasty.</summary>
        public void SetLeitNames(DynastyId dynasty, IReadOnlyList<string> names)
        {
            if (names is null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            while (_leitByDynastySlot.Count <= dynasty.Index)
            {
                _leitByDynastySlot.Add(Array.Empty<string>());
            }

            var copy = new string[names.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = names[i];
            }

            _leitByDynastySlot[dynasty.Index] = copy;
        }

        /// <summary>Russian display name of a deferred historical person by content key (empty when unknown).</summary>
        public string DisplayName(ulong key) => _display.TryGetValue(key, out string? s) ? s : string.Empty;

        /// <summary>Registers the display name of a deferred historical person.</summary>
        public void SetDisplayName(ulong key, string name) => _display[key] = name ?? string.Empty;

        /// <summary>
        /// Given name of a historical person for the naming rules (12 §1.5.2 «имя предка»), extracted
        /// conservatively from the Russian name: the longest attested name (<paramref name="known"/>: pool and
        /// leading names) that the name starts with; else the part before a patronymic particle (мак, ап, аб,
        /// инген); else the name itself when it is one word. Returns null otherwise (an epithet cannot be told
        /// apart from a two-word given name, so the name is not used rather than guessed).
        /// </summary>
        public static string? ExtractGivenName(string ru, IEnumerable<string> known)
        {
            if (string.IsNullOrWhiteSpace(ru))
            {
                return null;
            }

            string name = ru.Trim();
            string? best = null;
            if (known != null)
            {
                foreach (string k in known)
                {
                    if (string.IsNullOrEmpty(k) || (best != null && k.Length <= best.Length))
                    {
                        continue;
                    }

                    if (string.Equals(name, k, StringComparison.Ordinal) || name.StartsWith(k + " ", StringComparison.Ordinal))
                    {
                        best = k;
                    }
                }
            }

            if (best != null)
            {
                return best;
            }

            foreach (string particle in Particles)
            {
                int i = name.IndexOf(particle, StringComparison.Ordinal);
                if (i > 0)
                {
                    return name.Substring(0, i);
                }
            }

            return name.IndexOf(' ') < 0 ? name : null;
        }
    }
}
