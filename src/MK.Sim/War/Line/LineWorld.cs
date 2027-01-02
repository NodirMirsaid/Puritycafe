using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// The fields of the counties and of the great battles of a pack (<c>fields.yaml</c>, 22 §3.3) as the world reads them.
    /// Content set by the loader, not hashed: it never changes during play (like <see cref="World.Sites"/>).
    /// </summary>
    public sealed class WorldFields
    {
        private readonly Dictionary<ulong, byte[]> _counties = new Dictionary<ulong, byte[]>();
        private readonly Dictionary<string, byte[]> _battles = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, byte[]> _countyWorks = new Dictionary<ulong, byte[]>();
        private readonly Dictionary<string, byte[]> _battleWorks = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        /// <summary>No hand-written fields: every field is derived from the terrain.</summary>
        public static WorldFields Empty { get; } = new WorldFields();

        /// <summary>Builds the lookup from the records of a pack.</summary>
        public static WorldFields From(LineFields fields)
        {
            if (fields is null)
            {
                throw new ArgumentNullException(nameof(fields));
            }

            var w = new WorldFields();
            for (int i = 0; i < fields.Counties.Count; i++)
            {
                w._counties[Fnv1a64.Hash(fields.Counties[i].Id)] = Bytes(fields.Counties[i].Tiles);
                w._countyWorks[Fnv1a64.Hash(fields.Counties[i].Id)] = WorkBytes(fields.Counties[i].Works);
            }

            for (int i = 0; i < fields.Battles.Count; i++)
            {
                w._battles[GreatId(fields.Battles[i].Id)] = Bytes(fields.Battles[i].Tiles);
                w._battleWorks[GreatId(fields.Battles[i].Id)] = WorkBytes(fields.Battles[i].Works);
            }

            return w;
        }

        /// <summary>The hand-written field of the county with this content key; null — derive it.</summary>
        public byte[]? OfCounty(ulong contentKey) => _counties.TryGetValue(contentKey, out byte[]? t) ? t : null;

        /// <summary>The field of the great battle <paramref name="greatId"/> of <c>attacks.yaml</c>; null — the field of the county.</summary>
        public byte[]? OfGreat(string greatId) => _battles.TryGetValue(greatId, out byte[]? t) ? t : null;

        /// <summary>
        /// The works the place itself gives to the field of the county (<see cref="LineField.NoWork"/> — none); null — the county
        /// has no hand-written field.
        /// </summary>
        public byte[]? WorksOfCounty(ulong contentKey) => _countyWorks.TryGetValue(contentKey, out byte[]? w) ? w : null;

        /// <summary>The works of the field of the great battle <paramref name="greatId"/>; null — the battle has no field of its own.</summary>
        public byte[]? WorksOfGreat(string greatId) => _battleWorks.TryGetValue(greatId, out byte[]? w) ? w : null;

        // «gb.ashdown_871» of fields.yaml is the battle «ashdown» of attacks.yaml.
        private static string GreatId(string id)
        {
            string s = id.StartsWith("gb.", StringComparison.Ordinal) ? id.Substring(3) : id;
            int cut = s.LastIndexOf('_');
            if (cut > 0)
            {
                bool digits = cut < s.Length - 1;
                for (int i = cut + 1; i < s.Length; i++)
                {
                    digits &= s[i] >= '0' && s[i] <= '9';
                }

                if (digits)
                {
                    s = s.Substring(0, cut);
                }
            }

            return s;
        }

        private static byte[] Bytes(int[] tiles)
        {
            var b = new byte[LineRules.MaxColumns];
            for (int i = 0; i < b.Length && i < tiles.Length; i++)
            {
                b[i] = (byte)tiles[i];
            }

            return b;
        }

        private static byte[] WorkBytes(int[] works)
        {
            var b = new byte[LineRules.MaxColumns];
            for (int i = 0; i < b.Length; i++)
            {
                b[i] = i < works.Length && works[i] >= 0 ? (byte)works[i] : LineField.NoWork;
            }

            return b;
        }
    }

    /// <summary>Men not yet called, as a card of a supposed army (<see cref="LineSupposition"/>).</summary>
    public readonly struct LineLevy
    {
        /// <summary>Creates a card.</summary>
        public LineLevy(int kind, int men, CountyId origin)
        {
            Kind = kind;
            Men = men;
            Origin = origin;
        }

        /// <summary>Kind in the catalogue of units (<see cref="UnitCatalog.Kind(int)"/>).</summary>
        public int Kind { get; }

        /// <summary>Men.</summary>
        public int Men { get; }

        /// <summary>The county they come from.</summary>
        public CountyId Origin { get; }
    }

    /// <summary>
    /// What a forecast supposes beyond the world as it stands: men who would come to the call
    /// (<c>FieldWorks.HomeChance</c>). Such a battle is never one of the great battles: its field is the field of the county.
    /// </summary>
    public sealed class LineSupposition
    {
        /// <summary>Cards of the attacker besides those of his armies.</summary>
        public List<LineLevy> Attacker { get; } = new List<LineLevy>();

        /// <summary>Cards of the defender besides those of his armies.</summary>
        public List<LineLevy> Defender { get; } = new List<LineLevy>();
    }

    /// <summary>A person on the field (19 §5.8): the commander, a noble or the leader of a card, and the card he stands with.</summary>
    public sealed class LinePerson
    {
        /// <summary>The character.</summary>
        public CharacterId Id { get; set; }

        /// <summary>Content id of his leader card (<c>ch.*</c>); empty without one.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Воинское.</summary>
        public int Martial { get; set; }

        /// <summary>Удаль.</summary>
        public int Prowess { get; set; }

        /// <summary>The commander of the side.</summary>
        public bool Commander { get; set; }

        /// <summary>A noble of an army (or a commander of another army of the side).</summary>
        public bool Noble { get; set; }

        /// <summary>The leader of a unit card.</summary>
        public bool CardLeader { get; set; }

        /// <summary>A ruler who owns an army of the side.</summary>
        public bool Ruler { get; set; }

        /// <summary>A man of the house of an owner of the side.</summary>
        public bool Kin { get; set; }

        /// <summary>A churchman.</summary>
        public bool Clergy { get; set; }

        /// <summary>His leader card of 19 §8 (null without one).</summary>
        public LeaderCardDef? Card { get; set; }

        /// <summary>The card of the side he stands with (index in <see cref="LineSide.Cards"/>; −1 — with none).</summary>
        public int Unit { get; set; } = -1;
    }

    /// <summary>One line of the Дух at the start («Полководец +1»).</summary>
    public readonly struct LineMoraleLine
    {
        /// <summary>Creates a line.</summary>
        public LineMoraleLine(string id, string nameRu, int v)
        {
            Id = id;
            NameRu = nameRu;
            V = v;
        }

        /// <summary>Id of the line (<c>cmd</c>, <c>home</c>, <c>hunger</c>…).</summary>
        public string Id { get; }

        /// <summary>Russian label.</summary>
        public string NameRu { get; }

        /// <summary>The value.</summary>
        public int V { get; }
    }

    /// <summary>One side of a battle of the world: its armies, its line, its people and the Дух it starts with.</summary>
    public sealed class LineSetupSide
    {
        /// <summary>The armies of the side.</summary>
        public BattleSide Source { get; set; } = new BattleSide();

        /// <summary>The cards of the table.</summary>
        public LineSide Side { get; set; } = new LineSide();

        /// <summary>The army of each card.</summary>
        public ArmyId[] CardArmy { get; set; } = Array.Empty<ArmyId>();

        /// <summary>The kind of each card (null — a class counter standing in for cards).</summary>
        public UnitKindDef?[] CardKind { get; set; } = Array.Empty<UnitKindDef?>();

        /// <summary>The class of each card.</summary>
        public int[] CardClass { get; set; } = Array.Empty<int>();

        /// <summary>The county each card came from.</summary>
        public CountyId[] CardOrigin { get; set; } = Array.Empty<CountyId>();

        /// <summary>The regional trait of each card (by the terrain of its county; empty without one).</summary>
        public string[] CardRegion { get; set; } = Array.Empty<string>();

        /// <summary>The leader of each card as the roster names him.</summary>
        public CharacterId[] CardLeader { get; set; } = Array.Empty<CharacterId>();

        /// <summary>People in the order of their fate dice: the commander, the nobles, the card leaders.</summary>
        public List<LinePerson> People { get; } = new List<LinePerson>();

        /// <summary>The lines of the Дух (the base first).</summary>
        public List<LineMoraleLine> MoraleParts { get; } = new List<LineMoraleLine>();

        /// <summary>The Дух at the start (22 §4.9).</summary>
        public int MoraleStart { get; set; }

        /// <summary>True when the limit of the pluses or of the minuses cut a line off.</summary>
        public bool MoraleCapped { get; set; }

        /// <summary>Men.</summary>
        public int Men { get; set; }

        /// <summary>A raid army is on the side.</summary>
        public bool Raid { get; set; }

        /// <summary>A raid army of the side is pillaging or packing.</summary>
        public bool Scattered { get; set; }

        /// <summary>The Great Host is on the side.</summary>
        public bool Host { get; set; }

        /// <summary>A ruler rides with his own army.</summary>
        public bool Ruler { get; set; }

        /// <summary>A card of bodyguards is on the side.</summary>
        public bool Guards { get; set; }

        /// <summary>Men of the cards whose term of service is over.</summary>
        public long OverdueMen { get; set; }

        /// <summary>Men of the cards.</summary>
        public int CardMen { get; set; }

        /// <summary>True when a person with leader card <paramref name="key"/> is on the side.</summary>
        public bool HasKey(string key)
        {
            for (int i = 0; i < People.Count; i++)
            {
                if (string.Equals(People[i].Key, key, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Share of the men (percent, rounded down) in cards with <paramref name="trait"/> (of the kind or of the region).</summary>
        public int SharePct(string trait)
        {
            long with = 0;
            long all = 0;
            LineCard[] cards = Side.Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                all += cards[i].Men;
                UnitKindDef? k = CardKind[i];
                if ((k != null && k.Has(trait)) || string.Equals(CardRegion[i], trait, StringComparison.Ordinal))
                {
                    with += cards[i].Men;
                }
            }

            return all <= 0 ? 0 : (int)(with * 100 / all);
        }
    }

    /// <summary>
    /// A battle of the world before its first round: the field, both sides and the state to deploy. Built from the world by
    /// <see cref="LineWorld.Build"/>; the same object feeds the forecast, the battle without the table and the table.
    /// </summary>
    public sealed class LineSetup
    {
        /// <summary>The war rules.</summary>
        public WarRules Rules { get; set; } = null!;

        /// <summary>The rules of the line.</summary>
        public LineRules Line { get; set; } = null!;

        /// <summary>The dice of the battle.</summary>
        public DiceKey Key { get; set; }

        /// <summary>Id of the battle on the table (−1 without the table).</summary>
        public int BattleId { get; set; } = -1;

        /// <summary>The war (none for a raid).</summary>
        public WarId War { get; set; }

        /// <summary>The county.</summary>
        public CountyId County { get; set; }

        /// <summary>The year.</summary>
        public int Year { get; set; }

        /// <summary>Terrain index of the county.</summary>
        public int Terrain { get; set; }

        /// <summary>Terrain id of the county (<c>forest</c>); empty when unknown.</summary>
        public string TerrainId { get; set; } = string.Empty;

        /// <summary>A forest county is next to the field.</summary>
        public bool ForestNear { get; set; }

        /// <summary>The attacker crossed a river today.</summary>
        public bool River { get; set; }

        /// <summary>The defender is the Great Host in its camp.</summary>
        public bool Camp { get; set; }

        /// <summary>Стычка: one column (22 §4.1).</summary>
        public bool Skirmish { get; set; }

        /// <summary>The great battle fought here (null — an ordinary one).</summary>
        public GreatBattleDef? Great { get; set; }

        /// <summary>The attacker.</summary>
        public LineSetupSide A { get; set; } = new LineSetupSide();

        /// <summary>The defender.</summary>
        public LineSetupSide D { get; set; } = new LineSetupSide();

        /// <summary>The side of a player (0, 1; −1 — nobody's): his commander always gives the best order (22 §5.2).</summary>
        public int Master { get; set; } = -1;

        /// <summary>The state before the lines are set: the cards stand as <see cref="LinePolicy.Deploy"/> will change them.</summary>
        public LineState State { get; set; } = null!;

        /// <summary>The side by its number.</summary>
        public LineSetupSide Of(int side) => side == LineState.Attacker ? A : D;
    }

    /// <summary>Builds the battles of the world for the line (22 §4): the cards, the people, the Дух, the field.</summary>
    public static class LineWorld
    {
        private static readonly string[] ClassIds = { "levy", "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };
        private static readonly object LeaderGate = new object();

        // Keyed weakly: a rules object dropped with its balance takes its map with it.
        private static readonly ConditionalWeakTable<AttackRules, Dictionary<ulong, LeaderCardDef>> LeaderMaps = new ConditionalWeakTable<AttackRules, Dictionary<ulong, LeaderCardDef>>();

        /// <summary>The leader card of a character (19 §8); null without one.</summary>
        public static LeaderCardDef? LeaderCard(World world, AttackRules rules, CharacterId id)
        {
            if (world is null || rules is null || rules.Leaders.Count == 0 || !world.Characters.Contains(id))
            {
                return null;
            }

            Dictionary<ulong, LeaderCardDef> map;
            lock (LeaderGate)
            {
                if (!LeaderMaps.TryGetValue(rules, out map!))
                {
                    map = new Dictionary<ulong, LeaderCardDef>();
                    foreach (LeaderCardDef d in rules.Leaders)
                    {
                        map[Fnv1a64.Hash(d.Ch)] = d;
                    }

                    LeaderMaps.Add(rules, map);
                }
            }

            return map.TryGetValue(world.Characters.Get(id).ContentKey, out LeaderCardDef? c) ? c : null;
        }

        /// <summary>The rules of the line of a world battle; a clear error when <c>battle.yaml</c> was not loaded.</summary>
        public static LineRules RulesOf(WarRules rules)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return rules.Line ?? throw new InvalidOperationException("the battles of the world need balance/battle.yaml (WarRules.Line is not loaded)");
        }

        /// <summary>
        /// The three tiles of a battle in <paramref name="county"/> from the side of the defence (22 §3.3): the field of the
        /// great battle, else the hand-written field of the county, else the field derived from its terrain, river and coast
        /// (an unlisted terrain counts as open ground). No state, no dice.
        /// </summary>
        public static void FieldOf(World world, LineRules line, CountyId county, GreatBattleDef? great, byte[] tiles)
        {
            if (world is null || line is null || tiles is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : line is null ? nameof(line) : nameof(tiles));
            }

            LineGround ground = line.Ground;
            byte[]? written = great != null ? world.Fields.OfGreat(great.Id) : null;
            if (written == null && world.Counties.Contains(county))
            {
                written = world.Fields.OfCounty(world.Counties.Get(county).ContentKey);
            }

            if (written != null)
            {
                Array.Copy(written, tiles, LineRules.MaxColumns);
                return;
            }

            Array.Clear(tiles, 0, LineRules.MaxColumns);
            if (!world.Counties.Contains(county) || ground.DeriveTerrains.Count == 0)
            {
                return;
            }

            int terrain = world.Counties.Get(county).Terrain;
            string id = terrain < ground.TerrainIds.Length ? ground.TerrainIds[terrain] : string.Empty;
            var derived = new int[LineRules.MaxColumns];
            bool river = world.Sites.HasRiver(county);
            bool coast = world.Sites.IsCoast(county);
            if (!LineField.TryDerive(ground, id, river, coast, county.Index, derived)
                && !LineField.TryDerive(ground, ground.DeriveTerrains[0], river, coast, county.Index, derived))
            {
                return;
            }

            for (int i = 0; i < LineRules.MaxColumns; i++)
            {
                tiles[i] = (byte)derived[i];
            }
        }

        /// <summary>
        /// The battle of <paramref name="att"/> against <paramref name="def"/> in <paramref name="county"/> as the world stands.
        /// <paramref name="asOfDay"/> &gt; 0 — a forecast «at the meeting» (19 §5.10): cards on the road that come by that day
        /// count as come. <paramref name="suppose"/> — men and works that are not there yet (the forecast of a building or of a
        /// малая работа). The world is only read.
        /// </summary>
        public static LineSetup Build(World world, WarRules rules, WarId war, CountyId county, BattleSide att, BattleSide def, DiceKey key, int battleId, bool river, int asOfDay = 0, LineSupposition? suppose = null)
        {
            if (world is null || rules is null || att is null || def is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : att is null ? nameof(att) : nameof(def));
            }

            LineRules line = RulesOf(rules);
            var s = new LineSetup
            {
                Rules = rules,
                Line = line,
                Key = key,
                BattleId = battleId,
                War = war,
                County = county,
                Year = world.Date.Year,
                River = river,
            };
            if (world.Counties.Contains(county))
            {
                s.Terrain = world.Counties.Get(county).Terrain;
                s.TerrainId = s.Terrain < line.Ground.TerrainIds.Length ? line.Ground.TerrainIds[s.Terrain] : string.Empty;
                ReadOnlySpan<MK.Sim.Map.CountyLink> links = world.Adjacency.Neighbours(county);
                for (int i = 0; i < links.Length; i++)
                {
                    if (world.Counties.Contains(links[i].To))
                    {
                        int t = world.Counties.Get(links[i].To).Terrain;
                        s.ForestNear |= t < line.Ground.TerrainIds.Length && line.Ground.TerrainIds[t] == "forest";
                    }
                }
            }

            s.A = Side(world, rules, line, att, asOfDay, suppose?.Attacker);
            s.D = Side(world, rules, line, def, asOfDay, suppose?.Defender);
            HostRow host = world.Wars.Ext.Attack.Host;
            s.Camp = host.Formed && host.Camp == county && s.D.Host;
            s.Great = suppose != null ? null : Great(world, rules, s);
            if (s.Great != null)
            {
                Grant(s.A, s.Great.Cards);
                Grant(s.D, s.Great.Cards);
                Grant(s.D, s.Great.DefCards);
                Grant(s.A.Host || s.A.Raid ? s.D : s.A, s.Great.EngCards);
            }

            Morale(world, line, s, s.A, false, county);
            Morale(world, line, s, s.D, true, county);
            for (int k = 0; k < 2 && s.Master < 0; k++)
            {
                BattleSide src = k == 0 ? att : def;
                for (int i = 0; i < src.Owners.Count; i++)
                {
                    if (MK.Sim.Life.PlayerControl.IsPlayer(world, src.Owners[i]))
                    {
                        s.Master = k;
                        break;
                    }
                }
            }

            LineCard[] ca = s.A.Side.Cards;
            LineCard[] cd = s.D.Side.Cards;
            s.Skirmish = LineBuild.IsSkirmish(line, s.A.Men, ca.Length, s.D.Men, cd.Length);
            var field = new byte[LineRules.MaxColumns];
            FieldOf(world, line, county, s.Great, field);
            var built = new byte[LineRules.MaxColumns];
            LineFieldFlags flags = MK.Sim.Works.FieldWorks.OnField(world, line.Ground, s, field, default, built);
            var tiles = new byte[LineRules.MaxColumns];
            var works = new[] { LineField.NoWork, LineField.NoWork, LineField.NoWork };
            if (s.Skirmish)
            {
                tiles[0] = field[1];
                works[0] = built[1];
            }
            else
            {
                Array.Copy(field, tiles, LineRules.MaxColumns);
                Array.Copy(built, works, LineRules.MaxColumns);
            }

            flags |= river && Rivers.IsBlockingSide(world, def) ? LineFieldFlags.RiverHeld : LineFieldFlags.None;
            s.State = LineState.Create(s.Skirmish ? 1 : LineRules.MaxColumns, tiles, works, flags, s.A.Side, s.D.Side, new byte[ca.Length], new byte[cd.Length], s.A.MoraleStart, s.D.MoraleStart);
            return s;
        }

        /// <summary>True when the battle of the two sides would be a great one (19 §5.11): the table opens for it.</summary>
        public static bool IsGreat(World world, WarRules rules, WarId war, CountyId county, BattleSide att, BattleSide def)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return rules.Attacks.Great.Count > 0
                && Build(world, rules, war, county, att, def, DiceKey.Phased(0, 0), -1, false).Great != null;
        }

        private static void Grant(LineSetupSide side, List<string> cards)
        {
            LineCard[] own = side.Side.Cards;
            if (cards.Count == 0 || own.Length == 0)
            {
                return;
            }

            var all = new List<string>(own[0].Grants);
            for (int i = 0; i < cards.Count; i++)
            {
                if (!all.Contains(cards[i]))
                {
                    all.Add(cards[i]);
                }
            }

            own[0].Grants = all.ToArray();
        }

        /// <summary>
        /// One army as a side of a battle, outside any battle, with the cards on the road (23 §7.3: the sheet of the строй). The
        /// world is only read.
        /// </summary>
        public static LineSetupSide ArmySide(World world, WarRules rules, ArmyId army)
        {
            var src = new BattleSide();
            Battles.AddArmy(world, src, army);
            return Side(world, rules, RulesOf(rules), src, int.MaxValue, null);
        }

        private static LineSetupSide Side(World world, WarRules rules, LineRules line, BattleSide src, int asOfDay, List<LineLevy>? levy)
        {
            var side = new LineSetupSide { Source = src, Men = src.Men };
            UnitCatalog cat = rules.Catalog;
            List<ArmyUnitRow> rows = world.Wars.Units;
            HostRow host = world.Wars.Ext.Attack.Host;
            var cards = new List<LineCard>();
            var armies = new List<ArmyId>();
            var kinds = new List<UnitKindDef?>();
            var classes = new List<int>();
            var origins = new List<CountyId>();
            var leaders = new List<CharacterId>();
            long overdue = 0;
            Span<int> units = stackalloc int[UnitClass.Count];
            for (int i = 0; i < src.Armies.Count; i++)
            {
                ArmyId id = src.Armies[i];
                if (!world.Armies.Contains(id))
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(id);
                int before = cards.Count;
                if (cat.Enabled)
                {
                    for (int k = 0; k < rows.Count; k++)
                    {
                        ArmyUnitRow u = rows[k];
                        if (u.Army != id || !(u.Arrived || (asOfDay > 0 && u.ReadyOn.Days <= asOfDay)) || u.Men <= 0)
                        {
                            continue;
                        }

                        UnitKindDef? d = cat.Kind(u.Kind);
                        if (d == null || d.LineSuit < 0)
                        {
                            cards.Add(ClassCard(rules, line, u.Id, Math.Max(0, Math.Min(UnitClass.Count - 1, d?.Class ?? u.Pool)), u.Men));
                        }
                        else
                        {
                            cards.Add(LineBuild.Card(line, d, u.Id, u.Men));
                        }

                        armies.Add(id);
                        kinds.Add(d);
                        classes.Add(d?.Class ?? u.Pool);
                        origins.Add(u.Origin);
                        leaders.Add(u.Leader);
                        overdue += (u.Flags & UnitFlags.Overdue) != 0 ? u.Men : 0;
                    }
                }

                if (cards.Count == before)
                {
                    // No cards: the class counters stand in for them.
                    units.Clear();
                    Battles.UnitsOf(a, units);
                    for (int c = 0; c < UnitClass.Count; c++)
                    {
                        if (units[c] > 0)
                        {
                            cards.Add(ClassCard(rules, line, 0, c, units[c]));
                            armies.Add(id);
                            kinds.Add(null);
                            classes.Add(c);
                            origins.Add(CountyId.None);
                            leaders.Add(CharacterId.None);
                        }
                    }
                }

                int raid = world.Wars.Ext.RaidIndex(id);
                if (raid >= 0)
                {
                    side.Raid = true;
                    RaidPhase ph = world.Wars.Ext.Raids[raid].Phase;
                    side.Scattered |= ph == RaidPhase.Pillaging || ph == RaidPhase.Packing;
                }

                side.Host |= host.Formed && (host.Army == id || (a.Owner == host.Leader && !host.Leader.IsNone));
                side.Ruler |= a.Carries(a.Owner) && world.Characters.Contains(a.Owner) && (world.Characters.Get(a.Owner).Flags & CharacterFlags.Ruler) != 0;
            }

            for (int i = 0; levy != null && i < levy.Count; i++)
            {
                UnitKindDef? d = cat.Enabled ? cat.Kind(levy[i].Kind) : null;
                cards.Add(d == null || d.LineSuit < 0 ? ClassCard(rules, line, 0, d?.Class ?? UnitClass.Levy, levy[i].Men) : LineBuild.Card(line, d, 0, levy[i].Men));
                armies.Add(ArmyId.None);
                kinds.Add(d);
                classes.Add(d?.Class ?? UnitClass.Levy);
                origins.Add(levy[i].Origin);
                leaders.Add(CharacterId.None);
            }

            int n = cards.Count;
            side.CardArmy = armies.ToArray();
            side.CardKind = kinds.ToArray();
            side.CardClass = classes.ToArray();
            side.CardOrigin = origins.ToArray();
            side.CardLeader = leaders.ToArray();
            side.CardRegion = new string[n];
            int men = 0;
            for (int i = 0; i < n; i++)
            {
                side.CardRegion[i] = RegionTrait(world, line, cat, origins[i]);
                side.Guards |= kinds[i] != null && kinds[i]!.Has("bodyguard");
                men += cards[i].Men;
            }

            side.Side = new LineSide { Cards = cards.ToArray(), Martial = src.Martial };
            side.OverdueMen = overdue;
            side.CardMen = men;
            People(world, rules, line, src, side);
            return side;
        }

        // A class counter as a card: the stats of the class, its suit by the rule of 22 §2.1.
        private static LineCard ClassCard(WarRules rules, LineRules line, int id, int cls, int men)
        {
            UnitStats st = rules.Units[cls];
            int suit = Math.Max(0, line.SuitByRule(ClassIds[cls], LineTrait.None));
            return new LineCard
            {
                Id = id,
                KindId = ClassIds[cls],
                NameRu = string.Empty,
                Suit = suit,
                Men = men,
                Power = LineBuild.CardPower(line, men, (st.Attack + st.Defense).RoundToInt(), 0, 0, 0),
            };
        }

        private static string RegionTrait(World world, LineRules line, UnitCatalog cat, CountyId origin)
        {
            if (origin.IsNone || !world.Counties.Contains(origin) || cat.RegionTraits.Count == 0)
            {
                return string.Empty;
            }

            int t = world.Counties.Get(origin).Terrain;
            string terrain = t < line.Ground.TerrainIds.Length ? line.Ground.TerrainIds[t] : string.Empty;
            if (terrain.Length > 0 && cat.RegionTraits.TryGetValue(terrain, out UnitTraitDef? d))
            {
                return d.Id;
            }

            return world.Sites.IsCoast(origin) && cat.RegionTraits.TryGetValue("coast", out UnitTraitDef? c) ? c.Id : string.Empty;
        }

        // The commander first, then the nobles of the armies and the other commanders, then the card leaders; no repeats.
        // Then who stands where: a leader with his own card, the commander without one with the strongest card (Дружина
        // first), the free nobles with the next strongest cards that have no leader.
        private static void People(World world, WarRules rules, LineRules line, BattleSide src, LineSetupSide side)
        {
            var seen = new List<CharacterId>();
            LinePerson? Add(CharacterId id, bool commander, bool noble, bool cardLeader)
            {
                if (id.IsNone || !WarQueries.IsLiving(world, id))
                {
                    return null;
                }

                int at = seen.IndexOf(id);
                if (at >= 0)
                {
                    return side.People[at];
                }

                ref CharacterRow c = ref world.Characters.Get(id);
                if ((c.Flags & CharacterFlags.Prisoner) != 0)
                {
                    return null;
                }

                seen.Add(id);
                LeaderCardDef? card = LeaderCard(world, rules.Attacks, id);
                var p = new LinePerson
                {
                    Id = id,
                    Key = card?.Ch ?? string.Empty,
                    Martial = c.Martial,
                    Prowess = c.Prowess,
                    Commander = commander,
                    Noble = noble,
                    CardLeader = cardLeader,
                    Ruler = src.Owners.Contains(id) && (c.Flags & CharacterFlags.Ruler) != 0,
                    Kin = OwnersHouse(world, src, c.House),
                    Clergy = (c.Flags & CharacterFlags.Clergy) != 0,
                    Card = card,
                };
                side.People.Add(p);
                return p;
            }

            Add(src.Commander, true, false, false);
            for (int i = 0; i < src.Armies.Count; i++)
            {
                if (!world.Armies.Contains(src.Armies[i]))
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(src.Armies[i]);
                if (rules.Catalog.Enabled)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        Add(a.GetNoble(k), false, true, false);
                    }
                }

                Add(a.Commander, false, true, false);
            }

            if (!rules.Catalog.Enabled)
            {
                for (int i = 0; i < src.Knights.Count; i++)
                {
                    Add(src.Knights[i], false, true, false);
                }
            }

            LineCard[] cards = side.Side.Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                LinePerson? p = Add(side.CardLeader[i], false, false, true);
                if (p != null && p.Unit < 0)
                {
                    Stand(side, p, i);
                }
            }

            int household = -1;
            for (int i = 0; i < line.Suits.Count; i++)
            {
                if (line.Suits[i].Id == "household")
                {
                    household = i;
                }
            }

            for (int i = 0; i < side.People.Count; i++)
            {
                LinePerson p = side.People[i];
                if (p.Unit >= 0 || !(p.Commander || p.Noble))
                {
                    continue;
                }

                int best = -1;
                for (int k = 0; k < cards.Length; k++)
                {
                    if (cards[k].LeaderSkill > 0 || Taken(side, k))
                    {
                        continue;
                    }

                    if (best < 0
                        || (p.Commander && (cards[k].Suit == household) != (cards[best].Suit == household) ? cards[k].Suit == household : cards[k].Power > cards[best].Power))
                    {
                        best = k;
                    }
                }

                if (best >= 0)
                {
                    Stand(side, p, best);
                }
            }

            for (int i = 0; i < side.People.Count; i++)
            {
                side.Side.Bishop |= side.People[i].Noble && side.People[i].Clergy;
            }
        }

        private static bool Taken(LineSetupSide side, int card)
        {
            for (int i = 0; i < side.People.Count; i++)
            {
                if (side.People[i].Unit == card)
                {
                    return true;
                }
            }

            return false;
        }

        // The person stands with the card: his Воинское leads it, his grants come with him.
        private static void Stand(LineSetupSide side, LinePerson p, int card)
        {
            p.Unit = card;
            LineCard c = side.Side.Cards[card];
            c.LeaderSkill = p.Martial;
            c.LeaderNameRu = p.Card?.NameRu ?? string.Empty;
            c.Ruler |= p.Ruler;
            if (p.Card != null && p.Card.Grants.Count > 0)
            {
                var all = new List<string>(c.Grants);
                for (int i = 0; i < p.Card.Grants.Count; i++)
                {
                    if (!all.Contains(p.Card.Grants[i]))
                    {
                        all.Add(p.Card.Grants[i]);
                    }
                }

                c.Grants = all.ToArray();
            }
        }

        private static bool OwnersHouse(World world, BattleSide src, HouseId house)
        {
            if (house.IsNone)
            {
                return false;
            }

            for (int i = 0; i < src.Owners.Count; i++)
            {
                if (world.Characters.Contains(src.Owners[i]) && world.Characters.Get(src.Owners[i]).House == house)
                {
                    return true;
                }
            }

            return false;
        }

        // 22 §4.9: Дух = base + pluses (capped) − minuses (capped); the lines are those of 19 §5.3, the numbers of
        // battle.yaml → morale.parts.
        private static void Morale(World world, LineRules line, LineSetup s, LineSetupSide me, bool defender, CountyId county)
        {
            LineMoraleParts r = line.MoraleParts;
            BattleSide src = me.Source;
            CharacterId lead = src.Lead;
            CharacterId realm = lead.IsNone ? CharacterId.None : WarQueries.TopLiege(world, lead);
            CharacterId holder = world.Counties.Contains(county) ? WarQueries.CountyHolder(world, county) : CharacterId.None;
            bool ownLand = !realm.IsNone && !holder.IsNone && WarQueries.TopLiege(world, holder) == realm;
            bool capital = ownLand && WarQueries.Capital(world, realm) == county;
            Fx16 supply = Fx16.FromInt(1);
            for (int i = 0; i < src.Armies.Count; i++)
            {
                if (world.Armies.Contains(src.Armies[i]))
                {
                    Fx16 sp = world.Armies.Get(src.Armies[i]).Supply;
                    if (sp < supply)
                    {
                        supply = sp;
                    }
                }
            }

            List<LineMoraleLine> parts = me.MoraleParts;
            parts.Add(new LineMoraleLine("base", "Основа", line.MoraleBase));
            int m = src.Martial;
            int cmd = m >= r.CommanderHigh ? r.CommanderHighValue : m >= r.CommanderMin ? r.CommanderValue : 0;
            if (cmd > 0)
            {
                parts.Add(new LineMoraleLine("cmd", "Полководец", cmd));
            }

            int nobles = 0;
            bool churchman = false;
            for (int i = 0; i < me.People.Count; i++)
            {
                LinePerson p = me.People[i];
                nobles += p.Noble && p.Prowess >= r.NobleProwess ? r.NobleEach : 0;
                churchman |= p.Noble && p.Clergy;
            }

            if (nobles > 0)
            {
                parts.Add(new LineMoraleLine("nobles", "Знать", Math.Min(r.NobleCap, nobles)));
            }

            long men = 0;
            long sum = 0;
            bool homeGround = false;
            bool ploughmen = false;
            bool vowUnit = false;
            LineCard[] cards = me.Side.Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                men += cards[i].Men;
                UnitKindDef? d = me.CardKind[i];
                if (d != null)
                {
                    sum += (long)cards[i].Men * d.Morale;
                    homeGround |= d.Has("home_ground") && me.CardOrigin[i] == county;
                    ploughmen |= d.Has("ploughmen");
                    vowUnit |= d.Has("vow");
                }
            }

            int units = men <= 0 ? 0 : sum >= 0 ? (int)(((sum * 2) + men) / (men * 2)) : -(int)(((-sum * 2) + men) / (men * 2));
            if (units != 0)
            {
                parts.Add(new LineMoraleLine("units", "Отряды", units));
            }

            if (defender && ownLand && (capital ? r.Capital : r.OwnLand) != 0)
            {
                parts.Add(new LineMoraleLine("home", capital ? "Столица" : "Своя земля", capital ? r.Capital : r.OwnLand));
            }

            if (me.Ruler && r.Ruler != 0)
            {
                parts.Add(new LineMoraleLine("ruler", "Правитель на поле", r.Ruler));
            }

            // Abilities of 19 §8 (a group never gives more than its cap).
            bool manyRealms = ManyRealms(world, src);
            Dictionary<string, int>? groups = null;
            for (int i = 0; i < me.People.Count; i++)
            {
                LeaderCardDef? lc = me.People[i].Card;
                if (lc == null)
                {
                    continue;
                }

                if (lc.Type == "roll" && !string.IsNullOrEmpty(lc.County) && r.LeaderShire != 0 && Rivers.Resolve(world, lc.County) == county)
                {
                    parts.Add(new LineMoraleLine("shire", lc.NameRu + ": свой шир", r.LeaderShire));
                    continue;
                }

                if ((lc.Type != "morale" && lc.Type != "raven" && lc.Type != "allies")
                    || (!string.IsNullOrEmpty(lc.With) && !me.HasKey(lc.With))
                    || (lc.Type == "allies" && !manyRealms)
                    || (lc.Group == "jarls" && !me.People[i].Noble))
                {
                    continue;
                }

                int v = lc.V;
                if (!string.IsNullOrEmpty(lc.Group))
                {
                    groups ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    groups.TryGetValue(lc.Group, out int have);
                    if (have >= lc.Cap)
                    {
                        continue;
                    }

                    v = Math.Min(lc.V, lc.Cap - have);
                    groups[lc.Group] = have + v;
                }

                parts.Add(new LineMoraleLine("ability", lc.NameRu + ": " + AbilityShort(lc), v));
            }

            if (vowUnit && churchman && r.Vow != 0)
            {
                int have = 0;
                groups?.TryGetValue("vow", out have);
                if (have < 1)
                {
                    parts.Add(new LineMoraleLine("vow", "Обет", r.Vow));
                }
            }

            if (homeGround && r.HomeGround != 0)
            {
                parts.Add(new LineMoraleLine("home_ground", "Родной край", r.HomeGround));
            }

            if (ploughmen && ownLand && r.Ploughmen != 0)
            {
                parts.Add(new LineMoraleLine("ploughmen", "Пахари", r.Ploughmen));
            }

            int edge = Battles.EdgeOf(world, src);
            if (edge > 0 && r.Edge != 0)
            {
                parts.Add(new LineMoraleLine("edge", "Перевес в битве", r.Edge));
            }

            if (supply < Fx16.FromRatio(r.StarvingBelowPct, 100))
            {
                parts.Add(new LineMoraleLine("hunger", "Истощение", r.Starving));
            }
            else if (supply < Fx16.FromRatio(r.HungerBelowPct, 100))
            {
                parts.Add(new LineMoraleLine("hunger", "Голод", r.Hunger));
            }

            if (men > 0 && me.OverdueMen * 100 > men * r.OverdueSharePct && r.Overdue != 0)
            {
                parts.Add(new LineMoraleLine("overdue", "Срок вышел", r.Overdue));
            }

            if (me.Scattered && r.Scattered != 0)
            {
                parts.Add(new LineMoraleLine("scattered", "Рассеяны по округе", r.Scattered));
            }

            int plus = 0;
            int minus = 0;
            for (int i = 1; i < parts.Count; i++)
            {
                plus += Math.Max(0, parts[i].V);
                minus += Math.Max(0, -parts[i].V);
            }

            me.MoraleStart = LineBuild.MoraleStart(line, plus, minus, out bool capped);
            me.MoraleCapped = capped;
        }

        private static string AbilityShort(LeaderCardDef lc)
        {
            int k = lc.AbilityRu.IndexOf(':');
            return k > 0 ? lc.AbilityRu.Substring(0, k) : lc.AbilityRu;
        }

        private static bool ManyRealms(World world, BattleSide src)
        {
            CharacterId first = CharacterId.None;
            for (int i = 0; i < src.Owners.Count; i++)
            {
                CharacterId top = WarQueries.TopLiege(world, src.Owners[i]);
                if (first.IsNone)
                {
                    first = top;
                }
                else if (top != first)
                {
                    return true;
                }
            }

            return false;
        }

        // 19 §5.11: the place within its window and a historical participant on either side.
        private static GreatBattleDef? Great(World world, WarRules rules, LineSetup s)
        {
            List<GreatBattleDef> list = rules.Attacks.Great;
            for (int i = 0; i < list.Count; i++)
            {
                GreatBattleDef g = list[i];
                if (s.Year < g.From || s.Year > g.To || Rivers.Resolve(world, g.County) != s.County)
                {
                    continue;
                }

                bool forage = (s.A.Raid && s.A.Scattered) || (s.D.Raid && s.D.Scattered);
                bool kind = g.When switch
                {
                    "camp" => s.Camp,
                    "forage" => forage,
                    "open" => !s.Camp && !forage,
                    _ => true,
                };
                if (!kind)
                {
                    continue;
                }

                for (int p = 0; p < g.People.Count; p++)
                {
                    if (s.A.HasKey(g.People[p]) || s.D.HasKey(g.People[p]))
                    {
                        return g;
                    }
                }
            }

            return null;
        }
    }
}
