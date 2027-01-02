using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Standing order of an army (05 §14.5).</summary>
    public enum ArmyOrder : byte
    {
        /// <summary>No order: the army stands (or the AI decides).</summary>
        None = 0,

        /// <summary>«Осадить X»: march to <see cref="ArmyRow.OrderCounty"/> and besiege it.</summary>
        Siege = 1,

        /// <summary>«Атаковать армию Y»: pursue <see cref="ArmyRow.OrderArmy"/>, battle on meeting.</summary>
        Attack = 2,

        /// <summary>«Оборонять край Z»: stand in <see cref="ArmyRow.OrderCounty"/>, sortie into neighbouring counties at a forecast ≥ «Равно».</summary>
        Defend = 3,

        /// <summary>«Следовать за»: follow <see cref="ArmyRow.OrderArmy"/>.</summary>
        Follow = 4,

        /// <summary>«Ручной путь»: march through the waypoints in order.</summary>
        Path = 5,

        /// <summary>Plain move to <see cref="ArmyRow.OrderCounty"/> (also used by a retreat).</summary>
        Move = 6,
    }

    /// <summary>Право меча (05 §15.5): the casus belli of a war.</summary>
    public enum CasusBelli : byte
    {
        /// <summary>По притязанию (needs claims: not available until the claim system exists).</summary>
        Claim = 1,

        /// <summary>Собирание земель (де-юре).</summary>
        DeJure = 2,

        /// <summary>Священная война.</summary>
        HolyWar = 3,

        /// <summary>Завоевание (needs the conqueror custom: not available yet).</summary>
        Conquest = 4,

        /// <summary>Независимость.</summary>
        Independence = 5,

        /// <summary>Свержение (needs a strong claim: not available yet).</summary>
        Overthrow = 6,

        /// <summary>Покорение.</summary>
        Subjugation = 7,

        /// <summary>«Возмездие» (war-ext): up to two counties of a raider, within the grievance term.</summary>
        Retaliation = 8,

        /// <summary>«Великое войско» (16 §2.1.1 <c>sw.great_host</c>): only the AI of a host; goal — the camp and tribute.</summary>
        GreatHost = 9,
    }

    /// <summary>Side of a war.</summary>
    public enum WarSide : byte
    {
        /// <summary>Not in the war.</summary>
        None = 0,

        /// <summary>Attacker side.</summary>
        Attacker = 1,

        /// <summary>Defender side.</summary>
        Defender = 2,
    }

    /// <summary>Kind of a peace offer (05 §14.8).</summary>
    public enum PeaceKind : byte
    {
        /// <summary>The author's side demands victory: war goal for an attacker, the attacker's defeat for a defender.</summary>
        Demand = 1,

        /// <summary>Белый мир: no conditions, by consent.</summary>
        White = 2,

        /// <summary>The author's side concedes (always accepted).</summary>
        Concede = 3,

        /// <summary>«Мир с войском» (16 §2.4.2): the defender pays the host to end the war; no war goal changes hands.</summary>
        BuyPeace = 4,
    }

    /// <summary>Outcome of a war (05 §14.8).</summary>
    public enum WarOutcome : byte
    {
        /// <summary>Attacker won: war goal enforced.</summary>
        AttackerWon = 1,

        /// <summary>Defender won: the attacker's defeat.</summary>
        DefenderWon = 2,

        /// <summary>White peace.</summary>
        White = 3,

        /// <summary>The war ended because a side's leader vanished (death without heir, landless).</summary>
        Invalidated = 4,

        /// <summary>«Мир с войском»: the defender paid; no goal changes hands (16 §2.4.2).</summary>
        BoughtPeace = 5,
    }

    /// <summary>Siege fork choice (05 §14.7).</summary>
    public enum SiegeChoice : byte
    {
        /// <summary>Ждать.</summary>
        Wait = 1,

        /// <summary>Штурм.</summary>
        Assault = 2,

        /// <summary>Подкупить коменданта («Переговоры»).</summary>
        Bribe = 3,
    }

    /// <summary>War row (07 §5.2.9 <c>War</c>): leaders, casus belli, target title, start date, strengths and score parts.</summary>
    public struct WarRow : IHashableRow
    {
        /// <summary>Attacker leader.</summary>
        public CharacterId Attacker;

        /// <summary>Defender leader.</summary>
        public CharacterId Defender;

        /// <summary>Casus belli.</summary>
        public CasusBelli CasusBelli;

        /// <summary>Target title (the de jure county, the duchy, the defender's primary title...).</summary>
        public TitleId Target;

        /// <summary>Declaration day.</summary>
        public GameDate Started;

        /// <summary>Attacker side's full strength at the declaration (levy + men-at-arms): denominator of the battle score.</summary>
        public int AttackerStrength;

        /// <summary>Defender side's full strength at the declaration.</summary>
        public int DefenderStrength;

        /// <summary>Accumulated battle score of the attacker side (each battle ≤ 25).</summary>
        public Fx AttackerBattleScore;

        /// <summary>Accumulated battle score of the defender side.</summary>
        public Fx DefenderBattleScore;

        /// <summary>Score of holding the war goal, attacker side (+1/month, ≤ 30).</summary>
        public Fx AttackerHold;

        /// <summary>Score of holding the war goal, defender side.</summary>
        public Fx DefenderHold;

        /// <summary>Prestige paid at the declaration (the defeat penalty of 05 §14.8 repeats it).</summary>
        public Fx PrestigeCost;

        /// <summary>Piety paid at the declaration.</summary>
        public Fx PietyCost;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Attacker.Packed);
            hash.Append(Defender.Packed);
            hash.Append((byte)CasusBelli);
            hash.Append(Target.Packed);
            hash.Append(Started);
            hash.Append(AttackerStrength);
            hash.Append(DefenderStrength);
            hash.Append(AttackerBattleScore);
            hash.Append(DefenderBattleScore);
            hash.Append(AttackerHold);
            hash.Append(DefenderHold);
            hash.Append(PrestigeCost);
            hash.Append(PietyCost);
        }
    }

    /// <summary>A war participant (07 §5.2.9 «стороны»): leaders and joined allies.</summary>
    public readonly struct WarParticipant
    {
        /// <summary>Creates a record.</summary>
        public WarParticipant(WarId war, CharacterId character, WarSide side)
        {
            War = war;
            Character = character;
            Side = side;
        }

        /// <summary>War.</summary>
        public WarId War { get; }

        /// <summary>Participant.</summary>
        public CharacterId Character { get; }

        /// <summary>Side.</summary>
        public WarSide Side { get; }
    }

    /// <summary>A war-goal county of a war (fixed at the declaration).</summary>
    public readonly struct WarTarget
    {
        /// <summary>Creates a record.</summary>
        public WarTarget(WarId war, CountyId county)
        {
            War = war;
            County = county;
        }

        /// <summary>War.</summary>
        public WarId War { get; }

        /// <summary>County.</summary>
        public CountyId County { get; }
    }

    /// <summary>Truce between two rulers (05 §14.8: 5 years after a war).</summary>
    public readonly struct Truce
    {
        /// <summary>Creates a truce; the pair is stored with the lower slot first.</summary>
        public Truce(CharacterId a, CharacterId b, GameDate until)
        {
            bool swap = b.Index < a.Index;
            A = swap ? b : a;
            B = swap ? a : b;
            Until = until;
        }

        /// <summary>First ruler (lower slot).</summary>
        public CharacterId A { get; }

        /// <summary>Second ruler.</summary>
        public CharacterId B { get; }

        /// <summary>Last day of the truce.</summary>
        public GameDate Until { get; }
    }

    /// <summary>Prisoner of war (05 §14.6 «захваченные пленники», §14.8 score).</summary>
    public readonly struct PrisonerRecord
    {
        /// <summary>Creates a record.</summary>
        public PrisonerRecord(CharacterId prisoner, CharacterId captor, WarId war, Fx score)
        {
            Prisoner = prisoner;
            Captor = captor;
            War = war;
            Score = score;
        }

        /// <summary>The prisoner.</summary>
        public CharacterId Prisoner { get; }

        /// <summary>Who holds the prisoner.</summary>
        public CharacterId Captor { get; }

        /// <summary>The war of the capture.</summary>
        public WarId War { get; }

        /// <summary>War score of holding the prisoner (enemy ruler 50, heir 25, others 0).</summary>
        public Fx Score { get; }
    }

    /// <summary>War state of one county (07 §5.2.9 <c>Siege</c> and occupation): occupier, siege in progress.</summary>
    public struct CountyWarRow
    {
        /// <summary>Occupier (a participant of <see cref="OccupiedIn"/>); none when not occupied.</summary>
        public CharacterId Occupier;

        /// <summary>War of the occupation.</summary>
        public WarId OccupiedIn;

        /// <summary>Lead besieger (owner of the largest besieging army); none when no siege.</summary>
        public CharacterId Besieger;

        /// <summary>War of the siege.</summary>
        public WarId SiegeWar;

        /// <summary>Siege progress 0..1.</summary>
        public Fx SiegeProgress;

        /// <summary>The fork point was reached (05 §14.7: once, at half progress).</summary>
        public bool ForkReached;

        /// <summary>The fork was decided (assault, bribe or wait).</summary>
        public bool ForkResolved;

        /// <summary>Days of supplies left to the defenders (16 §2.3.2); set at the start of the siege.</summary>
        public int Supplies;

        /// <summary>Breach checks already made (bit per check of <see cref="AttackRules.BreachChecks"/>).</summary>
        public byte BreachChecks;

        /// <summary>The walls are breached (16 §2.3.3 «Пролом»): the assault is open.</summary>
        public bool Breach;

        /// <summary>Share of the garrison lost in the siege (breaches).</summary>
        public Fx GarrisonLoss;

        /// <summary>True when the row holds nothing.</summary>
        public readonly bool IsEmpty => Occupier.IsNone && Besieger.IsNone && SiegeProgress == Fx.Zero && !ForkReached && !ForkResolved && OccupiedIn.IsNone && SiegeWar.IsNone
            && Supplies == 0 && BreachChecks == 0 && !Breach && GarrisonLoss == Fx.Zero;

        /// <summary>Clears the siege part.</summary>
        public void ClearSiege()
        {
            Besieger = CharacterId.None;
            SiegeWar = WarId.None;
            SiegeProgress = Fx.Zero;
            ForkReached = false;
            ForkResolved = false;
            Supplies = 0;
            BreachChecks = 0;
            Breach = false;
            GarrisonLoss = Fx.Zero;
        }

        /// <summary>Appends the row to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Occupier.Packed);
            hash.Append(OccupiedIn.Packed);
            hash.Append(Besieger.Packed);
            hash.Append(SiegeWar.Packed);
            hash.Append(SiegeProgress);
            hash.Append(ForkReached);
            hash.Append(ForkResolved);
            hash.Append(Supplies);
            hash.Append(BreachChecks);
            hash.Append(Breach);
            hash.Append(GarrisonLoss);
        }
    }

    /// <summary>
    /// War side tables of the world (07 §5.2.9): wars, participants, war-goal counties, county occupation and sieges,
    /// truces and prisoners. Hashed by <see cref="World.ComputeHash"/> (tag 12, <see cref="AppendTo"/>). Lists keep
    /// insertion order, which is deterministic (commands and systems run in a total order).
    /// </summary>
    public sealed class WarState
    {
        private CountyWarRow[] _counties = new CountyWarRow[16];

        /// <summary>Wars (live rows are active wars; a war is deleted at peace).</summary>
        public EntityTable<WarId, WarRow> Wars { get; } = new EntityTable<WarId, WarRow>();

        /// <summary>Participants of the active wars.</summary>
        public List<WarParticipant> Participants { get; } = new List<WarParticipant>();

        /// <summary>War-goal counties of the active wars.</summary>
        public List<WarTarget> Targets { get; } = new List<WarTarget>();

        /// <summary>Truces.</summary>
        public List<Truce> Truces { get; } = new List<Truce>();

        /// <summary>Prisoners of war.</summary>
        public List<PrisonerRecord> Prisoners { get; } = new List<PrisonerRecord>();

        /// <summary>Unit cards of all armies (19 §4.1, «Ратный стол»), in creation order; hashed after the war-ext state.</summary>
        public List<ArmyUnitRow> Units { get; } = new List<ArmyUnitRow>();

        /// <summary>Next unit card id.</summary>
        public int NextUnitId { get; set; } = 1;

        /// <summary>
        /// «В поле из шира» (23 §2.4 п. 1, §7.1): men of the levy cards of each source of each ruler in the field, by owner
        /// slot and shire slot; rows with no men are not kept. Written by <see cref="Mobilization.SyncRaisedLevy(World, CharacterId)"/>;
        /// hashed at the end of the layout (16).
        /// </summary>
        public List<ShireOutRow> ShireOut { get; } = new List<ShireOutRow>();

        /// <summary>The war rules last used with this world (not hashed; wiring for the counts that are called without them).</summary>
        public WarRules? MusterRules { get; set; }

        /// <summary>War journal (battle reports, sieges, peace): output only, not hashed.</summary>
        public WarLog Log { get; } = new WarLog();

        /// <summary>State of the war extension (claims, alliances, raids, companies); hashed after the core state.</summary>
        public WarExtState Ext { get; } = new WarExtState();

        /// <summary>The war-ext logic of this world (not hashed; see <see cref="WarExt.Of"/>).</summary>
        public WarExt? Logic { get; set; }

        /// <summary>
        /// Fortification provider (16 §1, the construction stream's burh U, Fx 0..3) — wiring, not state: the provider must
        /// read hashed state only. Null: the integer fort level of the core (<see cref="WarQueries.FortLevel"/>) is used.
        /// </summary>
        public Func<World, CountyId, Fx>? FortU { get; set; }

        /// <summary>«Летопись» mode (17 §, AC-P-32): set by the simulation from the life rules; wiring, not state.</summary>
        public bool ChronicleMode { get; set; }

        /// <summary>Company definitions (not hashed: built at load from content and balance).</summary>
        public WarCatalog Catalog { get; set; } = new WarCatalog();

        /// <summary>Number of county slots covered by <see cref="County"/>.</summary>
        public int CountySlots => _counties.Length;

        /// <summary>War state of the county slot <paramref name="index"/> (grows on demand).</summary>
        public ref CountyWarRow County(int index)
        {
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            if (index >= _counties.Length)
            {
                int n = _counties.Length;
                while (n <= index)
                {
                    n *= 2;
                }

                Array.Resize(ref _counties, n);
            }

            return ref _counties[index];
        }

        /// <summary>War state of a county without growing the table (default row when out of range).</summary>
        public CountyWarRow PeekCounty(int index) => index >= 0 && index < _counties.Length ? _counties[index] : default;

        /// <summary>Side of <paramref name="character"/> as a direct participant of <paramref name="war"/>.</summary>
        public WarSide DirectSide(WarId war, CharacterId character)
        {
            for (int i = 0; i < Participants.Count; i++)
            {
                if (Participants[i].War == war && Participants[i].Character == character)
                {
                    return Participants[i].Side;
                }
            }

            return WarSide.None;
        }

        /// <summary>True when <paramref name="character"/> takes part in any active war.</summary>
        public bool IsAtWar(CharacterId character)
        {
            for (int i = 0; i < Participants.Count; i++)
            {
                if (Participants[i].Character == character)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when a truce binds <paramref name="a"/> and <paramref name="b"/> on <paramref name="date"/>.</summary>
        public bool HasTruce(CharacterId a, CharacterId b, GameDate date)
        {
            var t = new Truce(a, b, date);
            for (int i = 0; i < Truces.Count; i++)
            {
                if (Truces[i].A == t.A && Truces[i].B == t.B && Truces[i].Until > date)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Index of the prisoner record of <paramref name="prisoner"/>; −1 when free.</summary>
        public int PrisonerIndex(CharacterId prisoner)
        {
            for (int i = 0; i < Prisoners.Count; i++)
            {
                if (Prisoners[i].Prisoner == prisoner)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Appends the war state to a state hash (07 §4.4): wars table, then the lists, then non-empty county rows.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            World.AppendTable(hash, 1, Wars);
            hash.Append(Participants.Count);
            for (int i = 0; i < Participants.Count; i++)
            {
                hash.Append(Participants[i].War.Packed);
                hash.Append(Participants[i].Character.Packed);
                hash.Append((byte)Participants[i].Side);
            }

            hash.Append(Targets.Count);
            for (int i = 0; i < Targets.Count; i++)
            {
                hash.Append(Targets[i].War.Packed);
                hash.Append(Targets[i].County.Packed);
            }

            hash.Append(Truces.Count);
            for (int i = 0; i < Truces.Count; i++)
            {
                hash.Append(Truces[i].A.Packed);
                hash.Append(Truces[i].B.Packed);
                hash.Append(Truces[i].Until);
            }

            hash.Append(Prisoners.Count);
            for (int i = 0; i < Prisoners.Count; i++)
            {
                hash.Append(Prisoners[i].Prisoner.Packed);
                hash.Append(Prisoners[i].Captor.Packed);
                hash.Append(Prisoners[i].War.Packed);
                hash.Append(Prisoners[i].Score);
            }

            int used = 0;
            for (int i = 0; i < _counties.Length; i++)
            {
                used += _counties[i].IsEmpty ? 0 : 1;
            }

            hash.Append(used);
            for (int i = 0; i < _counties.Length; i++)
            {
                if (!_counties[i].IsEmpty)
                {
                    hash.Append(i);
                    _counties[i].AppendTo(hash);
                }
            }

            Ext.AppendTo(hash);

            // 19 §4.1: the unit cards, a tag of their own at the end (layout 12).
            hash.Append((byte)0x55);
            hash.Append(NextUnitId);
            hash.Append(Units.Count);
            for (int i = 0; i < Units.Count; i++)
            {
                Units[i].AppendTo(hash);
            }

            // 23 §7.1: «в поле из шира», a tag of its own at the end (layout 16).
            hash.Append((byte)0x56);
            hash.Append(ShireOut.Count);
            for (int i = 0; i < ShireOut.Count; i++)
            {
                ShireOut[i].AppendTo(hash);
            }
        }
    }
}
