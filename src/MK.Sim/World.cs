using System;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Indexes;
using MK.Sim.Map;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim
{
    /// <summary>
    /// Root object of the simulation state (07 §4.2): all entity tables, the ruler side table (treasury),
    /// the calendar date and the RNG seed, plus derived reverse indexes (<see cref="Indexes"/>).
    /// </summary>
    /// <remarks>
    /// Tables are public and rows may be edited in place. Fields that feed the indexes (father, mother,
    /// liege of a character; holder of a title) and creation/deletion of characters and titles must go
    /// through the mutators below (<see cref="CreateCharacter"/>, <see cref="SetLiege"/>,
    /// <see cref="SetTitleHolder"/>...), or the caller must call <see cref="RebuildIndexes"/> afterwards
    /// (bulk loaders, tests). <see cref="WorldInvariants"/> reports a stale index as INV-INDEX.
    /// </remarks>
    public sealed class World
    {
        /// <summary>
        /// Version of the <see cref="ComputeHash"/> layout; bump when the hashed layout changes. v10 (play/integ) joins the
        /// stream layouts: construction (play/sim-build v8, tag 13), attacks (play/sim-attacks v9: raids, local levies, phased
        /// battles, offers, river blocks and the Great Army in <c>WarExtState.Attack</c>, siege stores and breaches in
        /// <c>CountyWarRow</c>) and the «Вести» with the player's line (play/sim-life v8, tag 15). v11 (rp/integ) adds the
        /// role-play state of rp/sim (tag 16, written only when <see cref="RoleplayEnabled"/>). v12 (19 «Ратный стол»: карты и
        /// кости) adds the unit cards of armies (<c>WarState.Units</c>), three nobles and the kind flags on every army, the
        /// step of the schedule of the Great Army's leaders and the resting shires of «Стража края». v13 (20 «Меню державы», волна
        /// M2) adds the day of the last tenure order to every county and the autonomy of the vassal to every ruler. v14 (21 «Завязка»)
        /// adds «Главы» and «Дела» of the player's line (tag 17, written only when <see cref="MK.Sim.Deeds.DeedState.Enabled"/>).
        /// v15 (22 «Строй», пакет 2) puts the state of the line in place of the old dice state of a battle on the table
        /// (<see cref="MK.Sim.War.PhasedBattleRow"/>: the line, the step, the Наказ of the player), adds the column and the round
        /// of entry to every unit card (at the end of its row) and the battle step of the game (at the end of the attack state).
        /// v16 (23 «Игрок ведёт войну», пакет И1а) adds the account of men in the field by shires (<c>WarState.ShireOut</c>,
        /// a block of its own at the end of the war state). v17 (23, пакет И2 «Одно место сбора и честное войско») adds the
        /// day of the call to every army (<c>ArmyRow.MusteredOn</c>, at the end of its row) and the days of the Great Army
        /// (<c>HostRow.MarchOn</c>, <c>ReturnsOn</c>, <c>CardStep</c>, at the end of its row). v18 (23, пакет И1б «Строй и Круг») adds
        /// the строй of the army outside a battle: <c>ArmyRow.Formation</c> and <c>ArmyUnitRow.March</c>, each at the end of its row.
        /// v19 (24 «Темп, стройка, война», пакет Т2) adds the малые работы of the county and the day an enemy began to hold it
        /// (<c>CountyRow.FieldWork0</c>, <c>FieldWork1</c>, <c>EnemyHoldsSince</c>, at the end of its row).
        /// </summary>
        public const int HashLayoutVersion = 19;

        /// <summary>Seed for <see cref="XxHash64"/> in <see cref="ComputeHash"/> ("MKWORLD1" in ASCII).</summary>
        public const ulong HashSeed = 0x4D4B574F524C4431UL;

        /// <summary>Creates an empty world.</summary>
        public World(ulong seed, GameDate date)
        {
            Seed = seed;
            Date = date;
            StartDate = date;
        }

        /// <summary>Game seed used as the first argument of every <see cref="MK.Core.Rng"/>.</summary>
        public ulong Seed { get; }

        /// <summary>Current game date.</summary>
        public GameDate Date { get; set; }

        /// <summary>
        /// Day 0 of the game: the date the world was created with (the quiet start counts from it, 24 §2.3). Not hashed: it never
        /// changes during play, and a save rebuilds the world from the same day 0.
        /// </summary>
        public GameDate StartDate { get; }

        /// <summary>Characters.</summary>
        public EntityTable<CharacterId, CharacterRow> Characters { get; } = new EntityTable<CharacterId, CharacterRow>(64);

        /// <summary>Dynasties.</summary>
        public EntityTable<DynastyId, DynastyRow> Dynasties { get; } = new EntityTable<DynastyId, DynastyRow>();

        /// <summary>Houses.</summary>
        public EntityTable<HouseId, HouseRow> Houses { get; } = new EntityTable<HouseId, HouseRow>();

        /// <summary>Titles.</summary>
        public EntityTable<TitleId, TitleRow> Titles { get; } = new EntityTable<TitleId, TitleRow>(64);

        /// <summary>Counties.</summary>
        public EntityTable<CountyId, CountyRow> Counties { get; } = new EntityTable<CountyId, CountyRow>(64);

        /// <summary>Holdings.</summary>
        public EntityTable<HoldingId, HoldingRow> Holdings { get; } = new EntityTable<HoldingId, HoldingRow>(64);

        /// <summary>Armies.</summary>
        public EntityTable<ArmyId, ArmyRow> Armies { get; } = new EntityTable<ArmyId, ArmyRow>();

        /// <summary>Ruler data (treasury, realm settings) keyed by character.</summary>
        public RulerTable Rulers { get; } = new RulerTable(64);

        /// <summary>Personal names (<see cref="CharacterRow.Name"/> indexes into it; hashed, tag 9).</summary>
        public NameTable Names { get; } = new NameTable();

        /// <summary>Current pregnancies (DYN-01; hashed, tag 10).</summary>
        public PregnancyTable Pregnancies { get; } = new PregnancyTable();

        /// <summary>Great works (11 §5.4): progress by row of <c>EconomyConstants.GreatWorks</c>; empty until day-0 setup.</summary>
        public MK.Sim.Economy.GreatWorkTable GreatWorks { get; } = new MK.Sim.Economy.GreatWorkTable();

        /// <summary>
        /// War side tables: wars, participants, occupation and sieges, truces, prisoners, and the war-ext state
        /// (claims, alliances, raids, danegeld, mercenaries) (war-core/war-ext; hashed, tag 12).
        /// </summary>
        public WarState Wars { get; } = new WarState();

        /// <summary>
        /// Construction projects, plans and the progress of the slice innovations (16 §1, play/sim-build; hashed, tag 13).
        /// </summary>
        public MK.Sim.Works.WorksState Works { get; } = new MK.Sim.Works.WorksState();

        /// <summary>
        /// Holding sites of <c>holdings.yaml</c> and county traits (coast, river), static content set by the loader. Not hashed: it never
        /// changes during play; <see cref="HoldingRow.Site"/> refers to it.
        /// </summary>
        public MK.Sim.Works.SiteCatalog Sites
        {
            get => _sites;
            set => _sites = value ?? throw new ArgumentNullException(nameof(value));
        }

        private MK.Sim.Works.SiteCatalog _sites = MK.Sim.Works.SiteCatalog.Empty;

        /// <summary>
        /// The battle fields of <c>fields.yaml</c> (22 §3.3), static content set by the loader. Not hashed: the field of a county
        /// is never stored, a battle reads it when it starts.
        /// </summary>
        public MK.Sim.War.WorldFields Fields
        {
            get => _fields;
            set => _fields = value ?? throw new ArgumentNullException(nameof(value));
        }

        private MK.Sim.War.WorldFields _fields = MK.Sim.War.WorldFields.Empty;

        /// <summary>
        /// «Вести» of the player, their timed county modifiers, battle edges and the reigns of the player's line (17 §6.2, §7.1;
        /// play/sim-life; hashed, tag 15).
        /// </summary>
        public MK.Sim.Events.EventState Events { get; } = new MK.Sim.Events.EventState();

        /// <summary>
        /// The «Вести» of the pack compiled for play and its coastal counties (static content set by the loader). Not hashed: it never
        /// changes during play; <see cref="MK.Sim.Events.EventCatalog.Checksum"/> identifies it.
        /// </summary>
        public MK.Sim.Events.EventCatalog EventCatalog
        {
            get => _eventCatalog;
            set => _eventCatalog = value ?? throw new ArgumentNullException(nameof(value));
        }

        private MK.Sim.Events.EventCatalog _eventCatalog = MK.Sim.Events.EventCatalog.Empty;

        /// <summary>
        /// Journal sink of the life cycle (set by <see cref="Simulation"/> when it runs the life cycle) so that commands can record
        /// arranged marriages and the like; not hashed (a by-product, like <see cref="MK.Sim.Life.LifeLog"/> itself).
        /// </summary>
        public MK.Sim.Life.LifeLog? LifeLog { get; set; }

        /// <summary>
        /// Whether the role-play layer (doc 18, <c>MK.Sim.Roleplay</c>) runs in this world: set by the loader when the pack has
        /// personalities (bi-867). When false every role-play system is silent, opinion falls back to the war-ext proxy and the
        /// hash has no tag 16.
        /// </summary>
        public bool RoleplayEnabled { get; set; }

        /// <summary>
        /// The balance tables this world is played with, for the rules that get only the world (role-play layer): set by the
        /// world loader and by <see cref="Simulation"/>, not hashed, never changed by the game. Null in a hand-built world.
        /// </summary>
        public MK.Sim.Balance.BalanceTables? Tables { get; set; }

        /// <summary>The role-play state (hashed, tag 16, only when <see cref="RoleplayEnabled"/>).</summary>
        public MK.Sim.Roleplay.RoleplayState Roleplay { get; } = new MK.Sim.Roleplay.RoleplayState();

        /// <summary>Static role-play content (trait catalogue, personalities of the pack); not hashed, <see cref="MK.Sim.Roleplay.RoleplayContent.Checksum"/>.</summary>
        public MK.Sim.Roleplay.RoleplayContent RpContent
        {
            get => _rpContent;
            set => _rpContent = value ?? throw new ArgumentNullException(nameof(value));
        }

        private MK.Sim.Roleplay.RoleplayContent _rpContent = MK.Sim.Roleplay.RoleplayContent.Empty;

        /// <summary>By-product of the role-play layer: chronicle lines, toasts and metrics (not hashed; rebuilt by journal replay).</summary>
        public MK.Sim.Roleplay.RpLog RpLog { get; } = new MK.Sim.Roleplay.RpLog();

        /// <summary>«Главы» and «Дела» of the player's line (21 «Завязка»; hashed, tag 17, only when switched on by the host).</summary>
        public MK.Sim.Deeds.DeedState Deeds { get; } = new MK.Sim.Deeds.DeedState();

        /// <summary>
        /// Chapters and deeds of the pack compiled for play (static content set by the loader). Not hashed: it never changes during
        /// play; <see cref="MK.Sim.Deeds.DeedCatalog.Checksum"/> identifies it.
        /// </summary>
        public MK.Sim.Deeds.DeedCatalog DeedCatalog
        {
            get => _deedCatalog;
            set => _deedCatalog = value ?? throw new ArgumentNullException(nameof(value));
        }

        private MK.Sim.Deeds.DeedCatalog _deedCatalog = MK.Sim.Deeds.DeedCatalog.Empty;

        /// <summary>Derived reverse indexes (not hashed).</summary>
        public WorldIndexes Indexes { get; } = new WorldIndexes();

        /// <summary>
        /// Report of the gold moved by the war systems through <see cref="MK.Sim.Economy.Treasury"/> (integ/war): the
        /// flows since the last economy pulse and world totals. Not hashed: the movements themselves are in
        /// <see cref="RulerRow.Gold"/>.
        /// </summary>
        public MK.Sim.Economy.TreasuryBook GoldFlows { get; } = new MK.Sim.Economy.TreasuryBook();

        /// <summary>
        /// County adjacency for movement and war (static content from <c>adjacency.yaml</c>, set by the loader). Not
        /// hashed by <see cref="ComputeHash"/>: it never changes during play; <see cref="CountyGraph.Checksum"/> identifies it.
        /// </summary>
        public CountyGraph Adjacency
        {
            get => _adjacency;
            set => _adjacency = value ?? throw new ArgumentNullException(nameof(value));
        }

        private CountyGraph _adjacency = CountyGraph.Empty;

        /// <summary>Creates a character and indexes it under its parents and liege.</summary>
        public CharacterId CreateCharacter(in CharacterRow row)
        {
            CharacterId id = Characters.Create(row);
            Indexes.AddCharacter(this, id);
            return id;
        }

        /// <summary>
        /// Deletes a character: removes it from the indexes, drops its ruler entry and the index lists it
        /// owns. References to it held by other rows become dangling (INV-DANGLING) and must be cleared by
        /// the caller first.
        /// </summary>
        public void DeleteCharacter(CharacterId id)
        {
            Indexes.RemoveCharacter(this, id);
            Indexes.Children.ClearParent(id.Index);
            Indexes.Vassals.ClearParent(id.Index);
            Indexes.HeldTitles.ClearParent(id.Index);
            Rulers.Remove(id);
            Characters.Delete(id);
        }

        /// <summary>
        /// Sets the liege of <paramref name="id"/> and updates the vassal index. Autonomy (20 §9.5) is a term with one liege: under
        /// another one, or without any, the vassal is ordinary; only the succession of the liege carries it over (<c>Succession</c>).
        /// </summary>
        public void SetLiege(CharacterId id, CharacterId liege)
        {
            ref CharacterRow c = ref Characters.Get(id);
            if (c.Liege == liege)
            {
                return;
            }

            if (Rulers.Contains(id))
            {
                SetAutonomy(id, VassalAutonomy.Ordinary, TitleId.None);
            }

            if (Characters.Contains(c.Liege))
            {
                Indexes.Vassals.Remove(c.Liege.Index, id);
            }

            c.Liege = liege;
            if (Characters.Contains(liege))
            {
                Indexes.Vassals.Add(liege.Index, id);
            }
        }

        /// <summary>Sets father and mother of <paramref name="id"/> and updates the children index.</summary>
        public void SetParents(CharacterId id, CharacterId father, CharacterId mother)
        {
            Indexes.RemoveCharacter(this, id);
            ref CharacterRow c = ref Characters.Get(id);
            c.Father = father;
            c.Mother = mother;
            Indexes.AddCharacter(this, id);
        }

        /// <summary>Creates a title and indexes it under its holder.</summary>
        public TitleId CreateTitle(in TitleRow row)
        {
            TitleId id = Titles.Create(row);
            Indexes.AddTitle(this, id);
            return id;
        }

        /// <summary>
        /// Sets the terms of the vassal <paramref name="id"/> with his liege (20 §9.5) and the title they belong to; ordinary terms
        /// belong to none.
        /// </summary>
        public void SetAutonomy(CharacterId id, VassalAutonomy autonomy, TitleId title)
        {
            ref RulerRow r = ref Rulers.Get(id);
            r.Autonomy = autonomy;
            r.AutonomyTitle = autonomy == VassalAutonomy.Ordinary ? TitleId.None : title;
        }

        /// <summary>
        /// Sets the holder of <paramref name="title"/> and updates the held-titles index. Terms of autonomy (20 §9.5) belong to the
        /// title, not to the man: who loses it is an ordinary vassal from then on; only an inheritance carries them over (<c>Succession</c>).
        /// </summary>
        public void SetTitleHolder(TitleId title, CharacterId holder)
        {
            CharacterId old = Titles.Get(title).Holder;
            if (old != holder && Rulers.Contains(old) && Rulers.Get(old).AutonomyTitle == title)
            {
                SetAutonomy(old, VassalAutonomy.Ordinary, TitleId.None);
            }

            Indexes.RemoveTitle(this, title);
            Titles.Get(title).Holder = holder;
            Indexes.AddTitle(this, title);
        }

        /// <summary>
        /// Returns the ruler entry of <paramref name="id"/>, creating a default one (zero treasury, default
        /// contract and court) when absent. A stale entry left in the slot by a deleted character is dropped.
        /// </summary>
        public ref RulerRow EnsureRuler(CharacterId id)
        {
            if (!Characters.Contains(id))
            {
                throw new StaleEntityIdException("Cannot make a ruler of stale or unknown id " + id);
            }

            if (Rulers.Contains(id))
            {
                return ref Rulers.Get(id);
            }

            Rulers.RemoveAt(id.Index);
            Rulers.Add(id, default(RulerRow));
            return ref Rulers.Get(id);
        }

        /// <summary>Highest tier among the titles held by <paramref name="id"/> (<see cref="TitleTier.None"/> if landless).</summary>
        public TitleTier TopTier(CharacterId id)
        {
            TitleTier top = TitleTier.None;
            ReadOnlySpan<TitleId> titles = Indexes.TitlesOf(this, id);
            for (int i = 0; i < titles.Length; i++)
            {
                TitleTier t = Titles.Get(titles[i]).Tier;
                if (t > top)
                {
                    top = t;
                }
            }

            return top;
        }

        /// <summary>Recomputes <see cref="Indexes"/> from the tables (after bulk edits of rows).</summary>
        public void RebuildIndexes() => Indexes.Rebuild(this);

        /// <summary>
        /// Deterministic xxHash64 of the whole state (07 §4.4). Canonical order: layout version, seed, date,
        /// then tables in a fixed order (characters, dynasties, houses, titles, counties, holdings, armies),
        /// then the ruler side table (tag 8, <see cref="RulerTable.AppendTo"/>), the name table (tag 9,
        /// <see cref="NameTable.AppendTo"/>), the pregnancies (tag 10, <see cref="PregnancyTable.AppendTo"/>), the Great
        /// works (tag 11, <see cref="MK.Sim.Economy.GreatWorkTable.AppendTo"/>), the war state with its war-ext part
        /// (tag 12, <see cref="WarState.AppendTo"/>), the construction state (tag 13, <see cref="MK.Sim.Works.WorksState.AppendTo"/>),
        /// the «Вести» with the player's line (tag 15, <see cref="MK.Sim.Events.EventState.AppendTo"/>; tag 14 is unused) and, when
        /// <see cref="RoleplayEnabled"/>, the role-play state (tag 16, <see cref="MK.Sim.Roleplay.RoleplayState.AppendTo"/>) and, when
        /// the deeds are on, «Главы» and «Дела» (tag 17, <see cref="MK.Sim.Deeds.DeedState.AppendTo"/>).
        /// Derived indexes are excluded.
        /// For each table: a tag, the slot count, every slot's generation and liveness, the row of every live
        /// slot (<see cref="IHashableRow.AppendTo"/>), and the free list (it determines future handles).
        /// Dead rows are excluded (they are zeroed on delete anyway).
        /// </summary>
        public ulong ComputeHash()
        {
            var hash = new XxHash64(HashSeed);
            hash.Append(HashLayoutVersion);
            hash.Append(Seed);
            hash.Append(Date);
            AppendTable(hash, 1, Characters);
            AppendTable(hash, 2, Dynasties);
            AppendTable(hash, 3, Houses);
            AppendTable(hash, 4, Titles);
            AppendTable(hash, 5, Counties);
            AppendTable(hash, 6, Holdings);
            AppendTable(hash, 7, Armies);
            hash.Append((byte)8);
            Rulers.AppendTo(hash);
            hash.Append((byte)9);
            Names.AppendTo(hash);
            hash.Append((byte)10);
            Pregnancies.AppendTo(hash);
            hash.Append((byte)11);
            GreatWorks.AppendTo(hash);
            hash.Append((byte)12);
            Wars.AppendTo(hash);
            hash.Append((byte)13);
            Works.AppendTo(hash);
            hash.Append((byte)15);
            Events.AppendTo(hash);
            if (RoleplayEnabled)
            {
                hash.Append((byte)16);
                Roleplay.AppendTo(hash);
            }

            if (Deeds.Enabled)
            {
                hash.Append((byte)17);
                Deeds.AppendTo(hash);
            }

            return hash.Finish();
        }

        /// <summary>Hash of one table, using the same encoding as <see cref="ComputeHash"/>.</summary>
        public static void AppendTable<TId, TRow>(XxHash64 hash, byte tag, EntityTable<TId, TRow> table)
            where TId : struct, IEntityId<TId>
            where TRow : struct, IHashableRow
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            if (table is null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            hash.Append(tag);
            hash.Append(table.SlotCount);
            for (int i = 0; i < table.SlotCount; i++)
            {
                bool alive = table.IsSlotAlive(i);
                hash.Append(table.GenerationAt(i));
                hash.Append(alive);
                if (alive)
                {
                    // Constrained call on the generic struct: no boxing.
                    table.RowAt(i).AppendTo(hash);
                }
            }

            ReadOnlySpan<int> free = table.FreeList;
            hash.Append(free.Length);
            for (int i = 0; i < free.Length; i++)
            {
                hash.Append(free[i]);
            }
        }
    }
}
