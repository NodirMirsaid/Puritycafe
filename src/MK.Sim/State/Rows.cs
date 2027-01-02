using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>
    /// Hot part of a character (07 §5.2.1). Cold data (relations, secrets, extra spouses, children index)
    /// lives in side tables that are not part of Sprint 1.
    /// </summary>
    public struct CharacterRow : IHashableRow
    {
        /// <summary>FNV-1a 64 of the content id (e.g. <c>ch.alfred</c>); 0 for generated characters.</summary>
        public ulong ContentKey;

        /// <summary>Birth date.</summary>
        public GameDate Birth;

        /// <summary>Death date; meaningful only with <see cref="CharacterFlags.Dead"/>.</summary>
        public GameDate Death;

        /// <summary>Bit flags.</summary>
        public CharacterFlags Flags;

        /// <summary>House (branch); <see cref="HouseId.None"/> for lowborn.</summary>
        public HouseId House;

        /// <summary>Legal father.</summary>
        public CharacterId Father;

        /// <summary>Mother.</summary>
        public CharacterId Mother;

        /// <summary>Biological father (differs from <see cref="Father"/> for the "bastard" secret).</summary>
        public CharacterId RealFather;

        /// <summary>Primary spouse; others go to a side table.</summary>
        public CharacterId PrimarySpouse;

        /// <summary>Liege (сеньор).</summary>
        public CharacterId Liege;

        /// <summary>Court the character lives at.</summary>
        public CharacterId Court;

        /// <summary>Primary title.</summary>
        public TitleId PrimaryTitle;

        /// <summary>Current location.</summary>
        public CountyId Location;

        /// <summary>Faith definition index.</summary>
        public ushort Faith;

        /// <summary>Culture definition index.</summary>
        public ushort Culture;

        /// <summary>Given name: 1-based index into <see cref="World.Names"/> (0 = no usable given name, e.g. an unnamed historical person).</summary>
        public ushort Name;

        /// <summary>Nickname index (0 = none).</summary>
        public ushort Nickname;

        /// <summary>Skill: diplomacy, 0..30.</summary>
        public byte Diplomacy;

        /// <summary>Skill: martial, 0..30.</summary>
        public byte Martial;

        /// <summary>Skill: stewardship, 0..30.</summary>
        public byte Stewardship;

        /// <summary>Skill: intrigue, 0..30.</summary>
        public byte Intrigue;

        /// <summary>Skill: learning, 0..30.</summary>
        public byte Learning;

        /// <summary>Skill: prowess, 0..30.</summary>
        public byte Prowess;

        /// <summary>Health, 0..10.</summary>
        public Fx16 Health;

        /// <summary>Fertility, 0..100 %.</summary>
        public byte Fertility;

        /// <summary>Stress (Смятение), 0..300.</summary>
        public short Stress;

        /// <summary>Trait bits 0..63.</summary>
        public ulong TraitsLo;

        /// <summary>Trait bits 64..127.</summary>
        public ulong TraitsHi;

        /// <summary>AI level of detail: 0 full, 1 medium, 2 light, 3 dormant.</summary>
        public byte AiLod;

        /// <summary>Index into the gene table.</summary>
        public uint Dna;

        /// <summary>True unless <see cref="CharacterFlags.Dead"/> is set.</summary>
        public readonly bool IsAlive => (Flags & CharacterFlags.Dead) == 0;

        /// <summary>True when <see cref="CharacterFlags.Female"/> is set.</summary>
        public readonly bool IsFemale => (Flags & CharacterFlags.Female) != 0;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(ContentKey);
            hash.Append(Birth);
            hash.Append(Death);
            hash.Append((uint)Flags);
            hash.Append(House.Packed);
            hash.Append(Father.Packed);
            hash.Append(Mother.Packed);
            hash.Append(RealFather.Packed);
            hash.Append(PrimarySpouse.Packed);
            hash.Append(Liege.Packed);
            hash.Append(Court.Packed);
            hash.Append(PrimaryTitle.Packed);
            hash.Append(Location.Packed);
            hash.Append(Faith);
            hash.Append(Culture);
            hash.Append(Name);
            hash.Append(Nickname);
            hash.Append(Diplomacy);
            hash.Append(Martial);
            hash.Append(Stewardship);
            hash.Append(Intrigue);
            hash.Append(Learning);
            hash.Append(Prowess);
            hash.Append(Health);
            hash.Append(Fertility);
            hash.Append(unchecked((ushort)Stress));
            hash.Append(TraitsLo);
            hash.Append(TraitsHi);
            hash.Append(AiLod);
            hash.Append(Dna);
        }
    }

    /// <summary>Dynasty (07 §5.2.3).</summary>
    public struct DynastyRow : IHashableRow
    {
        /// <summary>FNV-1a 64 of the content id; 0 for dynasties created in play.</summary>
        public ulong ContentKey;

        /// <summary>Name index.</summary>
        public ushort Name;

        /// <summary>Founder; may be none (legendary founder, 12 §2).</summary>
        public CharacterId Founder;

        /// <summary>Current head.</summary>
        public CharacterId Head;

        /// <summary>Renown (Слава рода).</summary>
        public Fx Renown;

        /// <summary>Legacy bits: 7 lines × 4 levels.</summary>
        public uint Legacy;

        /// <summary>Cached number of living members.</summary>
        public int MemberCountAlive;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(ContentKey);
            hash.Append(Name);
            hash.Append(Founder.Packed);
            hash.Append(Head.Packed);
            hash.Append(Renown);
            hash.Append(Legacy);
            hash.Append(MemberCountAlive);
        }
    }

    /// <summary>House (branch of a dynasty, 07 §5.2.3).</summary>
    public struct HouseRow : IHashableRow
    {
        /// <summary>FNV-1a 64 of the content id.</summary>
        public ulong ContentKey;

        /// <summary>Name index.</summary>
        public ushort Name;

        /// <summary>Parent dynasty (required for a live house).</summary>
        public DynastyId Dynasty;

        /// <summary>Founder.</summary>
        public CharacterId Founder;

        /// <summary>Current head.</summary>
        public CharacterId Head;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(ContentKey);
            hash.Append(Name);
            hash.Append(Dynasty.Packed);
            hash.Append(Founder.Packed);
            hash.Append(Head.Packed);
        }
    }

    /// <summary>Landed title (07 §5.2.4). Holder history is a side table (not in Sprint 1).</summary>
    public struct TitleRow : IHashableRow
    {
        /// <summary>FNV-1a 64 of the content id.</summary>
        public ulong ContentKey;

        /// <summary>Tier.</summary>
        public TitleTier Tier;

        /// <summary>De jure parent; none for top-level titles.</summary>
        public TitleId DejureParent;

        /// <summary>Holder; none when vacant.</summary>
        public CharacterId Holder;

        /// <summary>Capital county.</summary>
        public CountyId Capital;

        /// <summary>Succession law definition index.</summary>
        public byte SuccessionLaw;

        /// <summary>Gender law definition index.</summary>
        public byte GenderLaw;

        /// <summary>Crown authority level.</summary>
        public byte CrownAuthority;

        /// <summary>Bit flags.</summary>
        public TitleFlags Flags;

        /// <summary>Name index.</summary>
        public ushort Name;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(ContentKey);
            hash.Append((byte)Tier);
            hash.Append(DejureParent.Packed);
            hash.Append(Holder.Packed);
            hash.Append(Capital.Packed);
            hash.Append(SuccessionLaw);
            hash.Append(GenderLaw);
            hash.Append(CrownAuthority);
            hash.Append((ushort)Flags);
            hash.Append(Name);
        }
    }

    /// <summary>A малая работа of a county (22 §3.2, 24 §4.3): a ditch, stakes or an abatis, under way or finished.</summary>
    public struct FieldWorkRow
    {
        /// <summary>Index in <see cref="MK.Sim.War.LineGround.Works"/> + 1; 0 — the slot is empty.</summary>
        public byte Work;

        /// <summary>Column: 0 — the left wing, 1 — the centre, 2 — the right wing, from the side of the defence.</summary>
        public byte Col;

        /// <summary>Months still to go; 0 — finished.</summary>
        public byte MonthsLeft;

        /// <summary>Months of the whole work.</summary>
        public byte MonthsTotal;

        /// <summary>Why it stood at the last pulse (a work under way only).</summary>
        public MK.Sim.Works.StallReason Stall;

        /// <summary>Gold paid at the order.</summary>
        public int Paid;

        /// <summary>The day of the order.</summary>
        public MK.Core.GameDate StartedOn;

        /// <summary>No work in the slot.</summary>
        public readonly bool IsEmpty => Work == 0;

        /// <summary>The work stands on the field.</summary>
        public readonly bool IsDone => Work != 0 && MonthsLeft == 0;

        /// <summary>Appends the row to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Work);
            hash.Append(Col);
            hash.Append(MonthsLeft);
            hash.Append(MonthsTotal);
            hash.Append((byte)Stall);
            hash.Append(Paid);
            hash.Append(StartedOn);
        }
    }

    /// <summary>County (07 §5.2.5). Holdings are referenced by up to five fixed slots.</summary>
    public struct CountyRow : IHashableRow
    {
        /// <summary>Number of малые работы of a county.</summary>
        public const int FieldWorkSlots = 2;

        /// <summary>Number of holding slots.</summary>
        public const int HoldingSlots = 5;

        /// <summary>FNV-1a 64 of the content id.</summary>
        public ulong ContentKey;

        /// <summary>County-tier title of this county.</summary>
        public TitleId Title;

        /// <summary>Terrain definition index.</summary>
        public byte Terrain;

        /// <summary>Development (обжитость), 0..100.</summary>
        public byte Development;

        /// <summary>Control, 0..100.</summary>
        public byte Control;

        /// <summary>Faith definition index.</summary>
        public ushort Faith;

        /// <summary>Culture definition index.</summary>
        public ushort Culture;

        /// <summary>Holding slot 0.</summary>
        public HoldingId Holding0;

        /// <summary>Holding slot 1.</summary>
        public HoldingId Holding1;

        /// <summary>Holding slot 2.</summary>
        public HoldingId Holding2;

        /// <summary>Holding slot 3.</summary>
        public HoldingId Holding3;

        /// <summary>Holding slot 4.</summary>
        public HoldingId Holding4;

        /// <summary>Garrison size.</summary>
        public int Garrison;

        /// <summary>Fort level.</summary>
        public byte FortLevel;

        /// <summary>
        /// Fractional development growth accumulated by the yearly development system (11 §4.6), in [0, 1).
        /// Whole points move into <see cref="Development"/>.
        /// </summary>
        public Fx DevelopmentProgress;

        /// <summary>Tenure of the county by its title holder (ADR-S3-01): direct domain or abstract holding.</summary>
        public CountyTenure Tenure;

        /// <summary>Economic region for the era multiplier of development growth (11 §4.6).</summary>
        public EconomicRegion Region;

        /// <summary>«Доверить стройки» for this county (16 §1.9, SetBuildAutomation 36): the treasurer AI builds here for the holder.</summary>
        public bool AutoBuild;

        /// <summary>
        /// Day of the last change of <see cref="Tenure"/> by its holder's order (command 63, 20 §3.4);
        /// <c>default</c> (year 1) when it was never changed by an order. SetCountyTenure writes it; a county taken in a war or
        /// granted to a new holder starts clean.
        /// </summary>
        public MK.Core.GameDate TenureChangedOn;

        /// <summary>First малая работа (22 §11.1); the field of the county itself is not stored.</summary>
        public FieldWorkRow FieldWork0;

        /// <summary>Second малая работа.</summary>
        public FieldWorkRow FieldWork1;

        /// <summary>The day an enemy began to hold the county without a break; <c>default</c> — nobody does (22 §3.2 rules 2, 3).</summary>
        public MK.Core.GameDate EnemyHoldsSince;

        /// <summary>The малая работа in slot <paramref name="slot"/> (0, 1).</summary>
        public readonly FieldWorkRow GetFieldWork(int slot)
            => slot == 0 ? FieldWork0 : slot == 1 ? FieldWork1 : throw new System.ArgumentOutOfRangeException(nameof(slot));

        /// <summary>Sets the малая работа in slot <paramref name="slot"/> (0, 1).</summary>
        public void SetFieldWork(int slot, in FieldWorkRow work)
        {
            switch (slot)
            {
                case 0: FieldWork0 = work; break;
                case 1: FieldWork1 = work; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>Holding in slot <paramref name="slot"/> (0..4).</summary>
        public readonly HoldingId GetHolding(int slot)
        {
            switch (slot)
            {
                case 0: return Holding0;
                case 1: return Holding1;
                case 2: return Holding2;
                case 3: return Holding3;
                case 4: return Holding4;
                default: throw new System.ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>Sets the holding in slot <paramref name="slot"/> (0..4).</summary>
        public void SetHolding(int slot, HoldingId id)
        {
            switch (slot)
            {
                case 0: Holding0 = id; break;
                case 1: Holding1 = id; break;
                case 2: Holding2 = id; break;
                case 3: Holding3 = id; break;
                case 4: Holding4 = id; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(ContentKey);
            hash.Append(Title.Packed);
            hash.Append(Terrain);
            hash.Append(Development);
            hash.Append(Control);
            hash.Append(Faith);
            hash.Append(Culture);
            hash.Append(Holding0.Packed);
            hash.Append(Holding1.Packed);
            hash.Append(Holding2.Packed);
            hash.Append(Holding3.Packed);
            hash.Append(Holding4.Packed);
            hash.Append(Garrison);
            hash.Append(FortLevel);
            hash.Append(DevelopmentProgress);
            hash.Append((byte)Tenure);
            hash.Append((byte)Region);
            hash.Append(AutoBuild);
            hash.Append(TenureChangedOn);
            FieldWork0.AppendTo(hash);
            FieldWork1.AppendTo(hash);
            hash.Append(EnemyHoldsSince);
        }
    }

    /// <summary>
    /// Holding inside a county (07 §5.2.5). Up to <see cref="BuildingSlots"/> buildings, each packed as
    /// <c>(line &lt;&lt; 8) | level</c> where <c>line</c> is the row index in <c>balance/buildings.csv</c>
    /// and level 0 means an empty slot. Construction progress comes with ECO-06.
    /// </summary>
    public struct HoldingRow : IHashableRow
    {
        /// <summary>Number of building slots (11 §4.1: at most 4).</summary>
        public const int BuildingSlots = 4;

        /// <summary>Owning county (back reference of <see cref="CountyRow.GetHolding"/>).</summary>
        public CountyId County;

        /// <summary>Type.</summary>
        public HoldingKind Kind;

        /// <summary>Level.</summary>
        public byte Level;

        /// <summary>Owner for towns and temples; none means the county holder.</summary>
        public CharacterId Owner;

        /// <summary>Building slot 0 (packed line/level).</summary>
        public ushort Building0;

        /// <summary>Building slot 1 (packed line/level).</summary>
        public ushort Building1;

        /// <summary>Building slot 2 (packed line/level).</summary>
        public ushort Building2;

        /// <summary>Building slot 3 (packed line/level).</summary>
        public ushort Building3;

        /// <summary>Site number in <see cref="World.Sites"/> (1-based; 0: a generic holding without a site of <c>holdings.yaml</c>).</summary>
        public ushort Site;

        /// <summary>Hides assigned to the burh (16 §1.4.1.1 «Гайды на вал», SetBurhHides 34); meaningful with a burh level of the walls.</summary>
        public ushort BurhHides;

        /// <summary>Packs a building line index and level into a slot value.</summary>
        public static ushort PackBuilding(int line, int level)
        {
            if (line < 0 || line > byte.MaxValue || level < 0 || level > byte.MaxValue)
            {
                throw new System.ArgumentOutOfRangeException(nameof(line), "line and level must fit in a byte");
            }

            return (ushort)((line << 8) | level);
        }

        /// <summary>Packed building in slot <paramref name="slot"/> (0..3).</summary>
        public readonly ushort GetBuilding(int slot)
        {
            switch (slot)
            {
                case 0: return Building0;
                case 1: return Building1;
                case 2: return Building2;
                case 3: return Building3;
                default: throw new System.ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>Sets the packed building in slot <paramref name="slot"/> (0..3).</summary>
        public void SetBuilding(int slot, ushort packed)
        {
            switch (slot)
            {
                case 0: Building0 = packed; break;
                case 1: Building1 = packed; break;
                case 2: Building2 = packed; break;
                case 3: Building3 = packed; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(County.Packed);
            hash.Append((byte)Kind);
            hash.Append(Level);
            hash.Append(Owner.Packed);
            hash.Append(Building0);
            hash.Append(Building1);
            hash.Append(Building2);
            hash.Append(Building3);
            hash.Append(Site);
            hash.Append(BurhHides);
        }
    }

    /// <summary>
    /// Army (07 §5.2.9, 05 §14): owner, commander, composition (levy and six men-at-arms types, men per type), location,
    /// standing order and the current march step. Knights are not stored: they are chosen at battle time (05 §14.3).
    /// Rows are created and changed by <see cref="War.WarSystem"/> and the war commands only.
    /// </summary>
    public struct ArmyRow : IHashableRow
    {
        /// <summary>Owner (required for a live army).</summary>
        public CharacterId Owner;

        /// <summary>Commander; none means no commander.</summary>
        public CharacterId Commander;

        /// <summary>Current county.</summary>
        public CountyId Location;

        /// <summary>State.</summary>
        public ArmyState State;

        /// <summary>Total men: <see cref="LevyMen"/> plus all men-at-arms (kept equal by <see cref="RecountMen"/>).</summary>
        public int Men;

        /// <summary>Supply ratio of the last check (05 §14.5): min(1, supply limit / men in the county); 1 when within the limit.</summary>
        public Fx16 Supply;

        /// <summary>Levy men (ополчение, 05 §14.1).</summary>
        public int LevyMen;

        /// <summary>Men-at-arms: spearmen (men, 100 per regiment).</summary>
        public int Spearmen;

        /// <summary>Men-at-arms: heavy infantry (men).</summary>
        public int HeavyInfantry;

        /// <summary>Men-at-arms: archers (men).</summary>
        public int Archers;

        /// <summary>Men-at-arms: light cavalry (men).</summary>
        public int LightCavalry;

        /// <summary>Men-at-arms: heavy cavalry (men).</summary>
        public int HeavyCavalry;

        /// <summary>Men-at-arms: siege engines (men).</summary>
        public int SiegeEngines;

        /// <summary>Standing order (05 §14.5).</summary>
        public War.ArmyOrder Order;

        /// <summary>Target county of the order (siege, defend, move; the last waypoint of a manual path).</summary>
        public CountyId OrderCounty;

        /// <summary>Target army of the order (attack, follow).</summary>
        public ArmyId OrderArmy;

        /// <summary>Manual path waypoint 0 (05 §14.5 «Ручной путь»).</summary>
        public CountyId Waypoint0;

        /// <summary>Manual path waypoint 1.</summary>
        public CountyId Waypoint1;

        /// <summary>Manual path waypoint 2.</summary>
        public CountyId Waypoint2;

        /// <summary>Manual path waypoint 3.</summary>
        public CountyId Waypoint3;

        /// <summary>Index of the next manual waypoint (0..4; 4 = path done).</summary>
        public byte WaypointIndex;

        /// <summary>County the army is marching to on the current step; none when not on a step.</summary>
        public CountyId NextCounty;

        /// <summary>Length of the current step in days (05 §14.5 travel days).</summary>
        public Fx StepDays;

        /// <summary>Days already marched on the current step.</summary>
        public Fx StepProgress;

        /// <summary>The current (or last finished) step crosses a major river (05 §14.6 «переправа»).</summary>
        public bool StepRiver;

        /// <summary>Day the army entered <see cref="Location"/> (decides who attacks in a battle).</summary>
        public GameDate ArrivedOn;

        /// <summary>Muster end (05 §14.1: 30–60 days); meaningful in <see cref="ArmyState.Mustering"/>.</summary>
        public GameDate ReadyOn;

        /// <summary>Battle lock: the army fights (or waits to retreat) until this day inclusive (05 §14.6 phases).</summary>
        public GameDate BusyUntil;

        /// <summary>The army AI must re-plan at the next war step (05 §14.10: after a battle or a siege).</summary>
        public bool ReplanDue;

        /// <summary>Noble of slot 1 (19 §4.4 «знать»: named men with the army besides the commander); none.</summary>
        public CharacterId Noble0;

        /// <summary>Noble of slot 2.</summary>
        public CharacterId Noble1;

        /// <summary>Noble of slot 3.</summary>
        public CharacterId Noble2;

        /// <summary>Kind flags (19 §4.5–4.6): the household, a relief («Подмога»), the guard of a shire.</summary>
        public War.ArmyFlags Flags;

        /// <summary>
        /// The day of the call that formed the army (23 §2.5, §7.1): «свой припас» is counted from it while the army stands
        /// at its muster point. The default date — the army is not from a call, or it has left the point.
        /// </summary>
        public GameDate MusteredOn;

        /// <summary>
        /// The строй of the army outside a battle (23 §4.1, §7.1): 0 — not set, 1… — the Готовый строй number (the index in
        /// <c>battle.yaml → formations.list</c> + 1), <see cref="ManualFormation"/> — by hand, as <c>ArmyUnitRow.March</c> of its
        /// cards says. Written by commands 72 and 65 only.
        /// </summary>
        public byte Formation;

        /// <summary>The value of <see cref="Formation"/> of a строй laid by hand.</summary>
        public const byte ManualFormation = 255;

        /// <summary>Noble of slot <paramref name="i"/> (0..2).</summary>
        public readonly CharacterId GetNoble(int i)
        {
            switch (i)
            {
                case 0: return Noble0;
                case 1: return Noble1;
                case 2: return Noble2;
                default: throw new System.ArgumentOutOfRangeException(nameof(i));
            }
        }

        /// <summary>Sets the noble of slot <paramref name="i"/> (0..2).</summary>
        public void SetNoble(int i, CharacterId who)
        {
            switch (i)
            {
                case 0: Noble0 = who; break;
                case 1: Noble1 = who; break;
                case 2: Noble2 = who; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(i));
            }
        }

        /// <summary>True when <paramref name="who"/> is the commander or a noble of the army.</summary>
        public readonly bool Carries(CharacterId who) => !who.IsNone && (Commander == who || Noble0 == who || Noble1 == who || Noble2 == who);

        /// <summary>Men of a men-at-arms type.</summary>
        public readonly int GetRegimentMen(RegimentKind kind)
        {
            switch (kind)
            {
                case RegimentKind.Spearmen: return Spearmen;
                case RegimentKind.HeavyInfantry: return HeavyInfantry;
                case RegimentKind.Archers: return Archers;
                case RegimentKind.LightCavalry: return LightCavalry;
                case RegimentKind.HeavyCavalry: return HeavyCavalry;
                case RegimentKind.SiegeEngines: return SiegeEngines;
                default: throw new System.ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>Sets the men of a men-at-arms type (call <see cref="RecountMen"/> afterwards).</summary>
        public void SetRegimentMen(RegimentKind kind, int men)
        {
            switch (kind)
            {
                case RegimentKind.Spearmen: Spearmen = men; break;
                case RegimentKind.HeavyInfantry: HeavyInfantry = men; break;
                case RegimentKind.Archers: Archers = men; break;
                case RegimentKind.LightCavalry: LightCavalry = men; break;
                case RegimentKind.HeavyCavalry: HeavyCavalry = men; break;
                case RegimentKind.SiegeEngines: SiegeEngines = men; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>Waypoint <paramref name="i"/> (0..3).</summary>
        public readonly CountyId GetWaypoint(int i)
        {
            switch (i)
            {
                case 0: return Waypoint0;
                case 1: return Waypoint1;
                case 2: return Waypoint2;
                case 3: return Waypoint3;
                default: throw new System.ArgumentOutOfRangeException(nameof(i));
            }
        }

        /// <summary>Sets waypoint <paramref name="i"/> (0..3).</summary>
        public void SetWaypoint(int i, CountyId county)
        {
            switch (i)
            {
                case 0: Waypoint0 = county; break;
                case 1: Waypoint1 = county; break;
                case 2: Waypoint2 = county; break;
                case 3: Waypoint3 = county; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(i));
            }
        }

        /// <summary>Men-at-arms of all types.</summary>
        public readonly int MenAtArms => Spearmen + HeavyInfantry + Archers + LightCavalry + HeavyCavalry + SiegeEngines;

        /// <summary>Sets <see cref="Men"/> to levy plus men-at-arms.</summary>
        public void RecountMen() => Men = LevyMen + MenAtArms;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Owner.Packed);
            hash.Append(Commander.Packed);
            hash.Append(Location.Packed);
            hash.Append((byte)State);
            hash.Append(Men);
            hash.Append(Supply);
            hash.Append(LevyMen);
            hash.Append(Spearmen);
            hash.Append(HeavyInfantry);
            hash.Append(Archers);
            hash.Append(LightCavalry);
            hash.Append(HeavyCavalry);
            hash.Append(SiegeEngines);
            hash.Append((byte)Order);
            hash.Append(OrderCounty.Packed);
            hash.Append(OrderArmy.Packed);
            hash.Append(Waypoint0.Packed);
            hash.Append(Waypoint1.Packed);
            hash.Append(Waypoint2.Packed);
            hash.Append(Waypoint3.Packed);
            hash.Append(WaypointIndex);
            hash.Append(NextCounty.Packed);
            hash.Append(StepDays);
            hash.Append(StepProgress);
            hash.Append(StepRiver);
            hash.Append(ArrivedOn);
            hash.Append(ReadyOn);
            hash.Append(BusyUntil);
            hash.Append(ReplanDue);
            hash.Append(Noble0.Packed);
            hash.Append(Noble1.Packed);
            hash.Append(Noble2.Packed);
            hash.Append((byte)Flags);
            hash.Append(MusteredOn);
            hash.Append(Formation);
        }
    }
}
