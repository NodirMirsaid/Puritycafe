using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.War
{
    /// <summary>Kind of a war journal entry.</summary>
    public enum WarEventKind : byte
    {
        /// <summary>War declared (<see cref="WarEvent.A"/> attacker, <see cref="WarEvent.B"/> defender).</summary>
        Declared = 1,

        /// <summary>Levy raised: an army formed at a muster point (<see cref="WarEvent.A"/> owner, <see cref="WarEvent.Value"/> men).</summary>
        Raised = 2,

        /// <summary>Battle (see <see cref="BattleReport"/>).</summary>
        Battle = 3,

        /// <summary>Siege started (<see cref="WarEvent.A"/> besieger).</summary>
        SiegeStarted = 4,

        /// <summary>County occupied (<see cref="WarEvent.A"/> occupier, <see cref="WarEvent.Value"/> loot).</summary>
        Occupied = 5,

        /// <summary>County liberated by its own side.</summary>
        Liberated = 6,

        /// <summary>Assault at the siege fork.</summary>
        Assault = 7,

        /// <summary>Bribe at the siege fork (<see cref="WarEvent.Value"/> 1 = success, 0 = failure).</summary>
        Bribe = 8,

        /// <summary>Peace (<see cref="WarEvent.Value"/> = <see cref="WarOutcome"/>).</summary>
        Peace = 9,

        /// <summary>Army disbanded (<see cref="WarEvent.Value"/> men).</summary>
        Disbanded = 10,

        /// <summary>Attrition (<see cref="WarEvent.Value"/> men lost in the county this month).</summary>
        Attrition = 11,

        /// <summary>A commander or knight died in battle (<see cref="WarEvent.A"/>).</summary>
        FellInBattle = 12,

        /// <summary>A commander was captured (<see cref="WarEvent.A"/> prisoner, <see cref="WarEvent.B"/> captor).</summary>
        Captured = 13,

        /// <summary>A prisoner was released at peace (<see cref="WarEvent.Value"/> ransom paid).</summary>
        Released = 14,

        /// <summary>A raid set out (16 §2.2: <see cref="WarEvent.A"/> raider, <see cref="WarEvent.B"/> victim, <see cref="WarEvent.County"/> target).</summary>
        RaidStarted = 15,

        /// <summary>«Слух»: raiders three steps or less from the realm (<see cref="WarEvent.B"/> victim).</summary>
        RaidRumor = 16,

        /// <summary>«Замечены»: raiders next to the realm.</summary>
        RaidSpotted = 17,

        /// <summary>«Грабят»: the pillage of <see cref="WarEvent.County"/> began.</summary>
        RaidPillageBegan = 18,

        /// <summary>A county was pillaged (<see cref="WarEvent.Value"/> loot taken there).</summary>
        RaidPillaged = 19,

        /// <summary>The raiders pack the baggage (3 days).</summary>
        RaidPacking = 20,

        /// <summary>A raid came home (<see cref="WarEvent.Value"/> loot delivered).</summary>
        RaidHome = 21,

        /// <summary>A raid was beaten (<see cref="WarEvent.A"/> raider, <see cref="WarEvent.B"/> winner, <see cref="WarEvent.Value"/> loot recovered).</summary>
        RaidIntercepted = 22,

        /// <summary>The raiders lost their ships to a river block (<see cref="WarEvent.B"/> blocker).</summary>
        ShipsLost = 23,

        /// <summary>A river was blocked at <see cref="WarEvent.County"/> (<see cref="WarEvent.A"/> blocker).</summary>
        RiverBlocked = 24,

        /// <summary>«Фирд края» raised at <see cref="WarEvent.County"/> (<see cref="WarEvent.Value"/> men).</summary>
        LocalLevyRaised = 25,

        /// <summary>Danegeld paid (<see cref="WarEvent.A"/> payer, <see cref="WarEvent.B"/> raider, <see cref="WarEvent.Value"/> gold).</summary>
        Danegeld = 26,

        /// <summary>A bought truce was broken (<see cref="WarEvent.A"/> raider, <see cref="WarEvent.B"/> payer).</summary>
        PeaceBroken = 27,

        /// <summary>A battle by phases began (<see cref="WarEvent.Value"/> battle id).</summary>
        BattleStarted = 28,

        /// <summary>A phase of a battle ended (<see cref="WarEvent.Value"/> the attacker's chance in the phase).</summary>
        BattlePhase = 29,

        /// <summary>A breach in the walls of <see cref="WarEvent.County"/>.</summary>
        Breach = 30,

        /// <summary>The garrison of <see cref="WarEvent.County"/> starves.</summary>
        Starvation = 31,

        /// <summary>The Great Army made camp at <see cref="WarEvent.County"/> (<see cref="WarEvent.A"/> leader).</summary>
        HostCamp = 32,

        /// <summary>The Great Army chose its prey (<see cref="WarEvent.B"/> target ruler).</summary>
        HostTarget = 33,

        /// <summary>Peace bought from an army (<see cref="WarEvent.A"/> payer, <see cref="WarEvent.B"/> army leader, <see cref="WarEvent.Value"/> gold).</summary>
        BuyPeace = 34,

        /// <summary>A peace or tribute offer was made (<see cref="WarEvent.A"/> author, <see cref="WarEvent.B"/> recipient, <see cref="WarEvent.Value"/> price).</summary>
        PeaceOffered = 35,

        /// <summary>A prisoner was ransomed, released or executed by decision (<see cref="WarEvent.Value"/> ransom).</summary>
        PrisonerDecided = 36,

        /// <summary>A round of «Ратный стол» was rolled (19 §11.3; <see cref="WarEvent.Value"/> the round, the record in <see cref="WarLog.LiveLine"/>).</summary>
        DiceRound = 37,

        /// <summary>The decks and the hands of a battle (19 §11.3; <see cref="WarEvent.Value"/> the battle id or −1 for an instant battle).</summary>
        DiceCards = 38,

        /// <summary>Fates and the pursuit of a battle (19 §11.3; <see cref="WarEvent.Value"/> the number of people rolled).</summary>
        DiceFate = 39,

        /// <summary>A man of the host left the map by the schedule of leaders (19 §4.6; <see cref="WarEvent.A"/> the man,
        /// <see cref="WarEvent.Value"/> the index of the step, whose <c>note_ru</c> is the news line).</summary>
        HostLeaderLeft = 40,

        /// <summary>A battle on the table broke up with nothing decided: a side left the field — peace was made or its army is
        /// gone (<see cref="WarEvent.A"/>, <see cref="WarEvent.B"/> the leads of the day it began, <see cref="WarEvent.Value"/>
        /// the battle id). No losses are applied.</summary>
        BattleOff = 41,

        /// <summary>The banners asked for with the declaration of a war were not called (23 §7.2, command 20 with
        /// <c>muster</c>): there was nobody to call. <see cref="WarEvent.A"/> the ruler, <see cref="WarEvent.B"/> the enemy.
        /// The war stands.</summary>
        MusterRefused = 42,
    }

    /// <summary>One war journal entry (07 §5.2.8 «летопись», 05 §14.6 battle card source).</summary>
    public readonly struct WarEvent
    {
        /// <summary>Creates an entry.</summary>
        public WarEvent(GameDate date, WarEventKind kind, WarId war, CountyId county, CharacterId a, CharacterId b, Fx value)
        {
            Date = date;
            Kind = kind;
            War = war;
            County = county;
            A = a;
            B = b;
            Value = value;
        }

        /// <summary>Day.</summary>
        public GameDate Date { get; }

        /// <summary>Kind.</summary>
        public WarEventKind Kind { get; }

        /// <summary>War (none for events outside a war).</summary>
        public WarId War { get; }

        /// <summary>County.</summary>
        public CountyId County { get; }

        /// <summary>First character.</summary>
        public CharacterId A { get; }

        /// <summary>Second character.</summary>
        public CharacterId B { get; }

        /// <summary>Amount (men, gold, outcome code).</summary>
        public Fx Value { get; }
    }

    /// <summary>Battle card data (05 §14.6 «Карточка битвы»): sides before and after, chance, phases, losses, prestige, score.</summary>
    public sealed class BattleReport
    {
        /// <summary>Day of the clash.</summary>
        public GameDate Date { get; set; }

        /// <summary>War the battle counted for.</summary>
        public WarId War { get; set; }

        /// <summary>County.</summary>
        public CountyId County { get; set; }

        /// <summary>Owner of the attacker's largest army.</summary>
        public CharacterId AttackerLead { get; set; }

        /// <summary>Owner of the defender's largest army.</summary>
        public CharacterId DefenderLead { get; set; }

        /// <summary>Attacker men before the battle.</summary>
        public int AttackerMen { get; set; }

        /// <summary>Defender men before the battle.</summary>
        public int DefenderMen { get; set; }

        /// <summary>Attacker losses.</summary>
        public int AttackerLosses { get; set; }

        /// <summary>Defender losses.</summary>
        public int DefenderLosses { get; set; }

        /// <summary>Attacker power P.</summary>
        public Fx AttackerPower { get; set; }

        /// <summary>Defender power P.</summary>
        public Fx DefenderPower { get; set; }

        /// <summary>Attacker advantage A.</summary>
        public int AttackerAdvantage { get; set; }

        /// <summary>Defender advantage A.</summary>
        public int DefenderAdvantage { get; set; }

        /// <summary>Win chance of the attacker before the ±10 % noise (the forecast).</summary>
        public Fx Chance { get; set; }

        /// <summary>True when the attacker won.</summary>
        public bool AttackerWon { get; set; }

        /// <summary>Total length in days (clash + melee + pursuit).</summary>
        public int Days { get; set; }

        /// <summary>War score gained by the winner.</summary>
        public Fx Score { get; set; }

        /// <summary>Prestige gained by each winning owner.</summary>
        public Fx Prestige { get; set; }

        /// <summary>Attacker knights' prowess sum.</summary>
        public int AttackerKnights { get; set; }

        /// <summary>Defender knights' prowess sum.</summary>
        public int DefenderKnights { get; set; }

        /// <summary>The attacker crossed a major river into the battle.</summary>
        public bool RiverCrossing { get; set; }

        /// <summary>The rounds, the dice, the pursuit and the fates of «Ратный стол» (19 §10.4); null for battles of old rules.</summary>
        public LineBattleRecord? Line { get; set; }
    }

    /// <summary>
    /// War journal: events and battle reports, in the order they happen. Output for reports and the chronicle; not part
    /// of the world hash (like <see cref="Life.LifeLog"/>), but deterministic.
    /// </summary>
    public sealed class WarLog
    {
        private readonly List<WarEvent> _events = new List<WarEvent>();
        private readonly List<BattleReport> _battles = new List<BattleReport>();
        private readonly Dictionary<int, LineBattleRecord> _live = new Dictionary<int, LineBattleRecord>();

        /// <summary>Events.</summary>
        public IReadOnlyList<WarEvent> Events => _events;

        /// <summary>Battle reports.</summary>
        public IReadOnlyList<BattleReport> Battles => _battles;

        /// <summary>Adds an event.</summary>
        public void Add(in WarEvent e) => _events.Add(e);

        /// <summary>
        /// The record of the phased battle <paramref name="battleId"/> in progress (rounds rolled so far; created on first use).
        /// Not hashed: after a load it is rebuilt by the replay.
        /// </summary>
        public LineBattleRecord Live(int battleId)
        {
            if (!_live.TryGetValue(battleId, out LineBattleRecord? r))
            {
                r = new LineBattleRecord { BattleId = battleId };
                _live[battleId] = r;
            }

            return r;
        }

        /// <summary>The record of a battle on the table in progress, or null.</summary>
        public LineBattleRecord? LiveLine(int battleId) => _live.TryGetValue(battleId, out LineBattleRecord? r) ? r : null;

        /// <summary>Forgets the record of a finished battle of the table (it lives on in its <see cref="BattleReport"/>).</summary>
        public void EndLine(int battleId) => _live.Remove(battleId);

        /// <summary>Adds a battle report (and a <see cref="WarEventKind.Battle"/> event).</summary>
        public void Add(BattleReport report)
        {
            if (report is null)
            {
                throw new System.ArgumentNullException(nameof(report));
            }

            _battles.Add(report);
            _events.Add(new WarEvent(report.Date, WarEventKind.Battle, report.War, report.County, report.AttackerLead, report.DefenderLead, report.AttackerWon ? Fx.One : Fx.Zero));
        }
    }
}
