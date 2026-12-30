using System;
using System.Collections.Generic;
using MK.Content.Model;
using MK.Core;
using MK.Core.Hashing;

namespace MK.Sim.Deeds
{
    /// <summary>What a deed is checked by (21 «Завязка» §3; the names of <see cref="ChapterVocabulary.Conditions"/>).</summary>
    public enum DeedCondition : byte
    {
        /// <summary>Unknown condition: never done.</summary>
        None = 0,

        /// <summary>Councillors of the ruler who have a task.</summary>
        CouncilTasks = 1,

        /// <summary>Buildings of the domain, built or under construction.</summary>
        WorksStarted = 2,

        /// <summary>Built buildings of the domain (levels).</summary>
        Buildings = 3,

        /// <summary>Alliances by treaty.</summary>
        TreatyAlliances = 4,

        /// <summary>Allies, by treaty or by kinship.</summary>
        Alliances = 5,

        /// <summary>Counties of the realm with fortifications of strength 1 or more.</summary>
        FortCounties = 6,

        /// <summary>The first heir is married (0 or 1).</summary>
        HeirMarried = 7,

        /// <summary>The ruler is married (0 or 1).</summary>
        RulerMarried = 8,

        /// <summary>Counties of the realm; done on the last day of the chapter when there are no fewer than at its opening.</summary>
        KeepRealm = 9,

        /// <summary>Men in the armies of the ruler.</summary>
        ArmyMen = 10,

        /// <summary>Battles won against the Great Army.</summary>
        HostBattlesWon = 11,

        /// <summary>Battles won.</summary>
        BattlesWon = 12,

        /// <summary>Wars won.</summary>
        WarsWon = 13,

        /// <summary>Wars with the Great Army ended without defeat.</summary>
        HostPeace = 14,

        /// <summary>Gold in the treasury.</summary>
        Gold = 15,

        /// <summary>Prestige.</summary>
        Prestige = 16,

        /// <summary>Piety.</summary>
        Piety = 17,

        /// <summary>Counties of the realm.</summary>
        RealmCounties = 18,

        /// <summary>Development of the capital county.</summary>
        CapitalDevelopment = 19,

        /// <summary>Free vassals who consent to send men.</summary>
        FreeVassalConsents = 20,

        /// <summary>Holdings of the domain with the building line <see cref="DeedDef.Param"/>.</summary>
        BuildingLine = 21,

        /// <summary>Living children of the ruler.</summary>
        Children = 22,

        /// <summary>Direct vassals whose opinion of the ruler is at least <see cref="DeedDef.Param"/>.</summary>
        LoyalVassals = 23,

        /// <summary>Living married members of the ruler's house.</summary>
        FamilyMarried = 24,
    }

    /// <summary>A deed compiled for play: the condition and the reward (texts stay in the content record).</summary>
    public sealed class DeedDef
    {
        internal DeedDef(int index, string id, int chapter, DeedCondition condition, int need, int param, bool relative, bool capstone, int prestige, int piety, int gold)
        {
            Index = index;
            Id = id;
            Chapter = chapter;
            Condition = condition;
            Need = need;
            Param = param;
            Relative = relative;
            Capstone = capstone;
            Prestige = prestige;
            Piety = piety;
            Gold = gold;
        }

        /// <summary>Index in <see cref="DeedCatalog.Deeds"/> and in the state rows.</summary>
        public int Index { get; }

        /// <summary>Content id (<c>deed.*</c>), the name in command journals.</summary>
        public string Id { get; }

        /// <summary>Index of its chapter, or −1 for a deed of the evergreen pool.</summary>
        public int Chapter { get; }

        /// <summary>Condition.</summary>
        public DeedCondition Condition { get; }

        /// <summary>How much is needed.</summary>
        public int Need { get; }

        /// <summary>Parameter of the condition.</summary>
        public int Param { get; }

        /// <summary>Counted from the value on the day the deed opened.</summary>
        public bool Relative { get; }

        /// <summary>Capstone of its chapter.</summary>
        public bool Capstone { get; }

        /// <summary>Reward: prestige.</summary>
        public int Prestige { get; }

        /// <summary>Reward: piety.</summary>
        public int Piety { get; }

        /// <summary>Reward: gold.</summary>
        public int Gold { get; }

        /// <summary>True for a deed of the pool «Дела короля»: it opens again after every claim.</summary>
        public bool Evergreen => Chapter < 0;
    }

    /// <summary>A chapter compiled for play.</summary>
    public sealed class ChapterDef
    {
        internal ChapterDef(int index, string id, GameDate from, GameDate until, int firstDeed, int deedCount)
        {
            Index = index;
            Id = id;
            From = from;
            Until = until;
            FirstDeed = firstDeed;
            DeedCount = deedCount;
        }

        /// <summary>Index in <see cref="DeedCatalog.Chapters"/>.</summary>
        public int Index { get; }

        /// <summary>Content id (<c>chp.*</c>).</summary>
        public string Id { get; }

        /// <summary>First day by the calendar of history.</summary>
        public GameDate From { get; }

        /// <summary>Last day: the next chapter opens on the day after it at the latest.</summary>
        public GameDate Until { get; }

        /// <summary>Index of its first deed in <see cref="DeedCatalog.Deeds"/>.</summary>
        public int FirstDeed { get; }

        /// <summary>Number of its deeds.</summary>
        public int DeedCount { get; }
    }

    /// <summary>
    /// «Главы» and «Дела» of a pack compiled for play (21 «Завязка»): static content set by the world loader, not hashed
    /// (<see cref="Checksum"/> identifies it). Chapters come in their order, each with its deeds in file order; the deeds of the pool
    /// «Дела короля» follow the last chapter.
    /// </summary>
    public sealed class DeedCatalog
    {
        private readonly List<ChapterDef> _chapters = new List<ChapterDef>();
        private readonly List<DeedDef> _deeds = new List<DeedDef>();
        private readonly Dictionary<string, int> _byId = new Dictionary<string, int>(StringComparer.Ordinal);

        private DeedCatalog()
        {
        }

        /// <summary>A catalogue without chapters: the deeds are off.</summary>
        public static DeedCatalog Empty { get; } = new DeedCatalog();

        /// <summary>Chapters in order.</summary>
        public IReadOnlyList<ChapterDef> Chapters => _chapters;

        /// <summary>All deeds: of the chapters in order, then of the evergreen pool.</summary>
        public IReadOnlyList<DeedDef> Deeds => _deeds;

        /// <summary>Index of the first evergreen deed (equals <see cref="Deeds"/>.Count when there is no pool).</summary>
        public int EvergreenFirst { get; private set; }

        /// <summary>True when the pack has no chapters and no pool.</summary>
        public bool IsEmpty => _deeds.Count == 0;

        /// <summary>FNV-style checksum of the compiled rules (ids, conditions, numbers).</summary>
        public ulong Checksum { get; private set; }

        /// <summary>The deed with the content id, or null.</summary>
        public DeedDef? Find(string? id) => id != null && _byId.TryGetValue(id, out int i) ? _deeds[i] : null;

        /// <summary>Compiles the records of <c>chapters.yaml</c>; prologue scenes are not rules and are skipped.</summary>
        public static DeedCatalog Compile(IReadOnlyList<ChapterRecord> records)
        {
            if (records is null)
            {
                throw new ArgumentNullException(nameof(records));
            }

            var chapters = new List<ChapterRecord>();
            var pool = new List<ChapterRecord>();
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].Kind == ChapterKind.Chapter && records[i].From != null && records[i].Until != null)
                {
                    chapters.Add(records[i]);
                }
                else if (records[i].Kind == ChapterKind.Evergreen)
                {
                    pool.Add(records[i]);
                }
            }

            if (chapters.Count == 0 && pool.Count == 0)
            {
                return Empty;
            }

            Comparison<ChapterRecord> byOrder = (a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id);
            chapters.Sort(byOrder);
            pool.Sort(byOrder);
            var c = new DeedCatalog();
            for (int i = 0; i < chapters.Count; i++)
            {
                ChapterRecord r = chapters[i];
                c._chapters.Add(new ChapterDef(i, r.Id, r.From!.Value, r.Until!.Value, c._deeds.Count, r.Deeds.Count));
                c.AddDeeds(r, i);
            }

            c.EvergreenFirst = c._deeds.Count;
            for (int i = 0; i < pool.Count; i++)
            {
                c.AddDeeds(pool[i], -1);
            }

            var hash = new XxHash64(0x4D4B444545445331UL); // "MKDEEDS1"
            hash.Append(c._chapters.Count);
            for (int i = 0; i < c._chapters.Count; i++)
            {
                hash.Append(c._chapters[i].Id);
                hash.Append(c._chapters[i].From);
                hash.Append(c._chapters[i].Until);
                hash.Append(c._chapters[i].DeedCount);
            }

            for (int i = 0; i < c._deeds.Count; i++)
            {
                DeedDef d = c._deeds[i];
                hash.Append(d.Id);
                hash.Append((byte)d.Condition);
                hash.Append(d.Need);
                hash.Append(d.Param);
                hash.Append(d.Relative);
                hash.Append(d.Prestige);
                hash.Append(d.Piety);
                hash.Append(d.Gold);
            }

            c.Checksum = hash.Finish();
            return c;
        }

        private void AddDeeds(ChapterRecord r, int chapter)
        {
            for (int i = 0; i < r.Deeds.Count; i++)
            {
                DeedRecord d = r.Deeds[i];
                if (_byId.ContainsKey(d.Id))
                {
                    continue; // the loader reports the duplicate; the first one stands
                }

                _byId[d.Id] = _deeds.Count;
                _deeds.Add(new DeedDef(_deeds.Count, d.Id, chapter, ConditionOf(d.Condition), d.Need, d.Param, d.Relative || chapter < 0, d.Capstone, d.Prestige, d.Piety, d.Gold));
            }
        }

        /// <summary>The condition of a content name (<see cref="DeedCondition.None"/> when unknown).</summary>
        public static DeedCondition ConditionOf(string name)
        {
            switch (name)
            {
                case "council_tasks": return DeedCondition.CouncilTasks;
                case "works_started": return DeedCondition.WorksStarted;
                case "buildings": return DeedCondition.Buildings;
                case "treaty_alliances": return DeedCondition.TreatyAlliances;
                case "alliances": return DeedCondition.Alliances;
                case "fort_counties": return DeedCondition.FortCounties;
                case "heir_married": return DeedCondition.HeirMarried;
                case "ruler_married": return DeedCondition.RulerMarried;
                case "keep_realm": return DeedCondition.KeepRealm;
                case "army_men": return DeedCondition.ArmyMen;
                case "host_battles_won": return DeedCondition.HostBattlesWon;
                case "battles_won": return DeedCondition.BattlesWon;
                case "wars_won": return DeedCondition.WarsWon;
                case "host_peace": return DeedCondition.HostPeace;
                case "gold": return DeedCondition.Gold;
                case "prestige": return DeedCondition.Prestige;
                case "piety": return DeedCondition.Piety;
                case "realm_counties": return DeedCondition.RealmCounties;
                case "capital_development": return DeedCondition.CapitalDevelopment;
                case "free_vassal_consents": return DeedCondition.FreeVassalConsents;
                case "building_line": return DeedCondition.BuildingLine;
                case "children": return DeedCondition.Children;
                case "loyal_vassals": return DeedCondition.LoyalVassals;
                case "family_married": return DeedCondition.FamilyMarried;
                default: return DeedCondition.None;
            }
        }
    }
}
