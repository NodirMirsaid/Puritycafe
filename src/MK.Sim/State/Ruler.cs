using System;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>
    /// Ruler data (07 §5.2.2 <c>RulerData</c>): realm treasury and the realm-level settings that the
    /// economy needs. Exists for title holders (created on demand by <see cref="World.EnsureRuler"/>) and
    /// survives the loss of all titles (a landless ruler keeps the gold).
    /// </summary>
    public struct RulerRow : IHashableRow
    {
        /// <summary>Gold (казна державы).</summary>
        public Fx Gold;

        /// <summary>Current prestige.</summary>
        public Fx Prestige;

        /// <summary>Current piety.</summary>
        public Fx Piety;

        /// <summary>Government (уклад): row index in <c>balance/governments.csv</c>; 0 is feudal.</summary>
        public byte Government;

        /// <summary>Vassal contract of this ruler's realm (Ряд).</summary>
        public VassalContract TaxLevel;

        /// <summary>True after the first change of <see cref="TaxLevel"/> (enables the cooldown).</summary>
        public bool TaxLevelChanged;

        /// <summary>Date of the last change of <see cref="TaxLevel"/>; meaningful with <see cref="TaxLevelChanged"/>.</summary>
        public GameDate TaxLevelChangedOn;

        /// <summary>Court splendour.</summary>
        public CourtPomp Court;

        /// <summary>Retinue regiments: spearmen.</summary>
        public byte Spearmen;

        /// <summary>Retinue regiments: heavy infantry.</summary>
        public byte HeavyInfantry;

        /// <summary>Retinue regiments: archers.</summary>
        public byte Archers;

        /// <summary>Retinue regiments: light cavalry.</summary>
        public byte LightCavalry;

        /// <summary>Retinue regiments: heavy cavalry.</summary>
        public byte HeavyCavalry;

        /// <summary>Retinue regiments: siege engines.</summary>
        public byte SiegeEngines;

        /// <summary>Levy currently raised (men); pays upkeep 11 §6.6.2 while non-zero.</summary>
        public int RaisedLevy;

        /// <summary>Last monthly domain income (after stewardship and domain-limit penalty).</summary>
        public Fx LastDomainIncome;

        /// <summary>Last monthly income from vassals.</summary>
        public Fx LastVassalIncome;

        /// <summary>Last monthly payment to the liege.</summary>
        public Fx LastPaidToLiege;

        /// <summary>Last monthly expenses (retinue, raised levy, court).</summary>
        public Fx LastExpenses;

        /// <summary>Last monthly balance (net change of <see cref="Gold"/>).</summary>
        public Fx LastBalance;

        /// <summary>
        /// МД12: average monthly net income over 12 months (00 glossary), kept as a 12-month moving average of the
        /// recurring net (gross − liege − retinue − levy − court; construction and deeds excluded), 11 §8.1, §10.4.
        /// </summary>
        public Fx Md12;

        /// <summary>Debt stage after the last monthly pulse (11 §8.1).</summary>
        public DebtStage DebtStage;

        /// <summary>Number of defaults (reaching the debt limit, 11 §8.3 minimal) of this ruler.</summary>
        public byte Defaults;

        /// <summary>Date of the last default; meaningful when <see cref="Defaults"/> &gt; 0.</summary>
        public GameDate LastDefaultOn;

        /// <summary>Date of the last great feast (11 §6.6.6) the ruler held; <c>default</c> (year 1) when none.</summary>
        public GameDate LastFeastOn;

        /// <summary>«Доверить стройки» for the whole realm (16 §1.9, SetBuildAutomation 36).</summary>
        public bool AutoBuild;

        /// <summary>Council seat: envoy (Посланник, 05 §12).</summary>
        public CouncilSeat Envoy;

        /// <summary>Council seat: marshal (Воевода).</summary>
        public CouncilSeat Marshal;

        /// <summary>Council seat: treasurer (Казначей).</summary>
        public CouncilSeat Treasurer;

        /// <summary>Council seat: spymaster (Соглядатай).</summary>
        public CouncilSeat Spymaster;

        /// <summary>Council seat: chaplain (Духовник).</summary>
        public CouncilSeat Chaplain;

        /// <summary>Levy men lost in war and not yet replenished (05 §14.1: +10 %/month of the full levy).</summary>
        public int LevyLost;

        /// <summary>Levy men scattered in lost battles (05 §14.6): they come back on <see cref="LevyScatteredReturn"/>.</summary>
        public int LevyScattered;

        /// <summary>Day the scattered levy returns; meaningful when <see cref="LevyScattered"/> &gt; 0.</summary>
        public GameDate LevyScatteredReturn;

        /// <summary>Men-at-arms lost, spearmen (men, replenished monthly; war.yaml <c>men_at_arms.reinforce_per_month</c>).</summary>
        public int SpearmenLost;

        /// <summary>Men-at-arms lost, heavy infantry.</summary>
        public int HeavyInfantryLost;

        /// <summary>Men-at-arms lost, archers.</summary>
        public int ArchersLost;

        /// <summary>Men-at-arms lost, light cavalry.</summary>
        public int LightCavalryLost;

        /// <summary>Men-at-arms lost, heavy cavalry.</summary>
        public int HeavyCavalryLost;

        /// <summary>Men-at-arms lost, siege engines.</summary>
        public int SiegeEnginesLost;

        /// <summary>
        /// Autonomy under the current liege (20 §9.5). Ordinary for everybody but the vassals the content marks; meaningless
        /// (and reset) without a liege. Part of the world hash since layout 13.
        /// </summary>
        public VassalAutonomy Autonomy;

        /// <summary>
        /// The title the terms of <see cref="Autonomy"/> belong to (Cornwall): they hold while the vassal holds it, and end with it
        /// (<see cref="World.SetTitleHolder"/>). None for an ordinary vassal. Part of the world hash since layout 13.
        /// </summary>
        public TitleId AutonomyTitle;

        /// <summary>Highest construction queue size (11 §5.1: 3 projects at once, +1 «Зодчий земли»).</summary>
        public const int ConstructionSlots = 4;

        /// <summary>Number of council seats (05 §12).</summary>
        public const int CouncilSeats = 5;

        /// <summary>Total regiments of all kinds.</summary>
        public readonly int TotalRegiments => Spearmen + HeavyInfantry + Archers + LightCavalry + HeavyCavalry + SiegeEngines;

        /// <summary>Council seat <paramref name="seat"/>.</summary>
        public readonly CouncilSeat GetSeat(CouncilSeatKind seat)
        {
            switch (seat)
            {
                case CouncilSeatKind.Envoy: return Envoy;
                case CouncilSeatKind.Marshal: return Marshal;
                case CouncilSeatKind.Treasurer: return Treasurer;
                case CouncilSeatKind.Spymaster: return Spymaster;
                case CouncilSeatKind.Chaplain: return Chaplain;
                default: throw new ArgumentOutOfRangeException(nameof(seat));
            }
        }

        /// <summary>Sets council seat <paramref name="seat"/>.</summary>
        public void SetSeat(CouncilSeatKind seat, CouncilSeat value)
        {
            switch (seat)
            {
                case CouncilSeatKind.Envoy: Envoy = value; break;
                case CouncilSeatKind.Marshal: Marshal = value; break;
                case CouncilSeatKind.Treasurer: Treasurer = value; break;
                case CouncilSeatKind.Spymaster: Spymaster = value; break;
                case CouncilSeatKind.Chaplain: Chaplain = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(seat));
            }
        }

        /// <summary>Men-at-arms men lost of <paramref name="kind"/> (05 §14.2, not yet replenished).</summary>
        public readonly int GetLost(RegimentKind kind)
        {
            switch (kind)
            {
                case RegimentKind.Spearmen: return SpearmenLost;
                case RegimentKind.HeavyInfantry: return HeavyInfantryLost;
                case RegimentKind.Archers: return ArchersLost;
                case RegimentKind.LightCavalry: return LightCavalryLost;
                case RegimentKind.HeavyCavalry: return HeavyCavalryLost;
                case RegimentKind.SiegeEngines: return SiegeEnginesLost;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>Sets the men-at-arms men lost of <paramref name="kind"/>.</summary>
        public void SetLost(RegimentKind kind, int men)
        {
            switch (kind)
            {
                case RegimentKind.Spearmen: SpearmenLost = men; break;
                case RegimentKind.HeavyInfantry: HeavyInfantryLost = men; break;
                case RegimentKind.Archers: ArchersLost = men; break;
                case RegimentKind.LightCavalry: LightCavalryLost = men; break;
                case RegimentKind.HeavyCavalry: HeavyCavalryLost = men; break;
                case RegimentKind.SiegeEngines: SiegeEnginesLost = men; break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>Number of regiments of <paramref name="kind"/>.</summary>
        public readonly int GetRegiments(RegimentKind kind)
        {
            switch (kind)
            {
                case RegimentKind.Spearmen: return Spearmen;
                case RegimentKind.HeavyInfantry: return HeavyInfantry;
                case RegimentKind.Archers: return Archers;
                case RegimentKind.LightCavalry: return LightCavalry;
                case RegimentKind.HeavyCavalry: return HeavyCavalry;
                case RegimentKind.SiegeEngines: return SiegeEngines;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>Sets the number of regiments of <paramref name="kind"/>.</summary>
        public void SetRegiments(RegimentKind kind, byte count)
        {
            switch (kind)
            {
                case RegimentKind.Spearmen: Spearmen = count; break;
                case RegimentKind.HeavyInfantry: HeavyInfantry = count; break;
                case RegimentKind.Archers: Archers = count; break;
                case RegimentKind.LightCavalry: LightCavalry = count; break;
                case RegimentKind.HeavyCavalry: HeavyCavalry = count; break;
                case RegimentKind.SiegeEngines: SiegeEngines = count; break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Gold);
            hash.Append(Prestige);
            hash.Append(Piety);
            hash.Append(Government);
            hash.Append((byte)TaxLevel);
            hash.Append(TaxLevelChanged);
            hash.Append(TaxLevelChangedOn);
            hash.Append((byte)Court);
            hash.Append(Spearmen);
            hash.Append(HeavyInfantry);
            hash.Append(Archers);
            hash.Append(LightCavalry);
            hash.Append(HeavyCavalry);
            hash.Append(SiegeEngines);
            hash.Append(RaisedLevy);
            hash.Append(LastDomainIncome);
            hash.Append(LastVassalIncome);
            hash.Append(LastPaidToLiege);
            hash.Append(LastExpenses);
            hash.Append(LastBalance);
            hash.Append(Md12);
            hash.Append((byte)DebtStage);
            hash.Append(Defaults);
            hash.Append(LastDefaultOn);
            hash.Append(LastFeastOn);
            hash.Append(AutoBuild);
            Envoy.AppendTo(hash);
            Marshal.AppendTo(hash);
            Treasurer.AppendTo(hash);
            Spymaster.AppendTo(hash);
            Chaplain.AppendTo(hash);
            hash.Append(LevyLost);
            hash.Append(LevyScattered);
            hash.Append(LevyScatteredReturn);
            hash.Append(SpearmenLost);
            hash.Append(HeavyInfantryLost);
            hash.Append(ArchersLost);
            hash.Append(LightCavalryLost);
            hash.Append(HeavyCavalryLost);
            hash.Append(SiegeEnginesLost);
            hash.Append((byte)Autonomy);
            hash.Append(AutonomyTitle.Packed);
        }
    }

    /// <summary>
    /// Side table <see cref="CharacterId"/> → <see cref="RulerRow"/> (07 §4.2 <c>SideTable</c>), stored
    /// densely by character slot index. Each entry remembers the full handle (index + generation) of its
    /// owner, so an entry whose character slot was reused is detected as stale. Enumeration is in slot
    /// order and does not allocate.
    /// </summary>
    public sealed class RulerTable
    {
        private CharacterId[] _owners;
        private RulerRow[] _rows;
        private int _count;

        /// <summary>Creates an empty table.</summary>
        public RulerTable(int initialCapacity = 16)
        {
            _owners = new CharacterId[Math.Max(1, initialCapacity)];
            _rows = new RulerRow[_owners.Length];
        }

        /// <summary>Number of entries.</summary>
        public int Count => _count;

        /// <summary>Upper bound (exclusive) of slot indexes that may hold an entry.</summary>
        public int Capacity => _owners.Length;

        /// <summary>True when <paramref name="owner"/> has an entry (same index and generation).</summary>
        public bool Contains(CharacterId owner)
            => !owner.IsNone && owner.Index < _owners.Length && _owners[owner.Index] == owner;

        /// <summary>Owner stored at slot <paramref name="index"/> (<see cref="CharacterId.None"/> when empty).</summary>
        public CharacterId OwnerAt(int index) => index < _owners.Length ? _owners[index] : CharacterId.None;

        /// <summary>Row stored at slot <paramref name="index"/> (no owner check).</summary>
        public ref RulerRow RowAt(int index) => ref _rows[index];

        /// <summary>Reference to the entry of <paramref name="owner"/>; throws when absent.</summary>
        public ref RulerRow Get(CharacterId owner)
        {
            if (!Contains(owner))
            {
                throw new StaleEntityIdException("No ruler entry for " + owner);
            }

            return ref _rows[owner.Index];
        }

        /// <summary>
        /// Adds an entry with <paramref name="row"/> for <paramref name="owner"/>. Throws when the slot is
        /// taken by another (possibly stale) owner: stale entries must be removed explicitly.
        /// </summary>
        public void Add(CharacterId owner, RulerRow row)
        {
            if (owner.IsNone)
            {
                throw new ArgumentException("owner is none", nameof(owner));
            }

            EnsureCapacity(owner.Index + 1);
            if (!_owners[owner.Index].IsNone)
            {
                throw new InvalidOperationException("Ruler slot " + owner.Index + " is taken by " + _owners[owner.Index]);
            }

            _owners[owner.Index] = owner;
            _rows[owner.Index] = row;
            _count++;
        }

        /// <summary>Removes the entry at slot <paramref name="index"/> whatever its owner; false when empty.</summary>
        public bool RemoveAt(int index)
        {
            if (index >= _owners.Length || _owners[index].IsNone)
            {
                return false;
            }

            _owners[index] = CharacterId.None;
            _rows[index] = default;
            _count--;
            return true;
        }

        /// <summary>Removes the entry of <paramref name="owner"/>; false when absent.</summary>
        public bool Remove(CharacterId owner) => Contains(owner) && RemoveAt(owner.Index);

        /// <summary>Appends the table to a state hash: entry count, then (index, owner, row) in slot order.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(_count);
            for (int i = 0; i < _owners.Length; i++)
            {
                if (!_owners[i].IsNone)
                {
                    hash.Append(i);
                    hash.Append(_owners[i].Packed);
                    _rows[i].AppendTo(hash);
                }
            }
        }

        /// <summary>Allocation-free enumeration of owners in ascending slot order.</summary>
        public Enumerator GetEnumerator() => new Enumerator(this);

        private void EnsureCapacity(int size)
        {
            if (size <= _owners.Length)
            {
                return;
            }

            int n = _owners.Length;
            while (n < size)
            {
                n *= 2;
            }

            Array.Resize(ref _owners, n);
            Array.Resize(ref _rows, n);
        }

        /// <summary>Enumerator over owners in slot order.</summary>
        public struct Enumerator
        {
            private readonly RulerTable _table;
            private int _index;

            internal Enumerator(RulerTable table)
            {
                _table = table;
                _index = -1;
            }

            /// <summary>Current owner.</summary>
            public CharacterId Current => _table._owners[_index];

            /// <summary>Advances to the next entry.</summary>
            public bool MoveNext()
            {
                while (++_index < _table._owners.Length)
                {
                    if (!_table._owners[_index].IsNone)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
