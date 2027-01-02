using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.Life
{
    /// <summary>Kind of a life-cycle event.</summary>
    public enum LifeEventKind : byte
    {
        /// <summary>Natural death by the mortality table (05 §5.6).</summary>
        Death = 0,

        /// <summary>Historical natural death («Летопись» option, 12 §1.6.3).</summary>
        HistoricalDeath = 1,

        /// <summary>Birth of a child of a couple in play («Рождённый в летописи», 09 §C.0.3).</summary>
        Birth = 2,

        /// <summary>Historical birth (12 §1.5.3).</summary>
        HistoricalBirth = 3,

        /// <summary>Historical arrival (12 §1.5.4).</summary>
        Arrival = 4,

        /// <summary>Marriage arranged by the matchmaker «Сваха» (DYN-04).</summary>
        Marriage = 5,

        /// <summary>Marriage attested in the content.</summary>
        HistoricalMarriage = 6,

        /// <summary>A title passed to a new holder on the death of the previous one (<see cref="LifeEvent.Other"/>; none when vacated).</summary>
        TitleTransfer = 7,

        /// <summary>
        /// Summary of one succession (DYN-02, «succession_resolved» of DYN-05): <see cref="LifeEvent.Subject"/> the dead,
        /// <see cref="LifeEvent.Other"/> the main recipient (none when the titles became vacant), <see cref="LifeEvent.Title"/>
        /// the primary title; <see cref="LifeEvent.Detail"/> = law | (route &lt;&lt; 4) (<see cref="SuccessionLaw"/>, <see cref="SuccessionRoute"/>).
        /// </summary>
        Succession = 8,

        /// <summary>A «человек времени» (09 §C.0.3) arrived at a court as a spouse: <see cref="LifeEvent.Subject"/> the newcomer, <see cref="LifeEvent.Other"/> the future spouse.</summary>
        TimePerson = 9,

        /// <summary>
        /// The player's flag passed to the main heir (17 §7.1, closes L-09): <see cref="LifeEvent.Subject"/> the dead player
        /// character, <see cref="LifeEvent.Other"/> the new one, <see cref="LifeEvent.Title"/> the primary title received.
        /// </summary>
        PlayerHandover = 10,

        /// <summary>
        /// The player's house has no heir (17 §7.1 «Конец рода»): <see cref="LifeEvent.Subject"/> the dead player character, who keeps
        /// the player flag; <see cref="LifeEvent.Other"/> who took the titles (none when they became vacant).
        /// </summary>
        LineEnded = 11,

        /// <summary>A marriage made by a ruler's command «Женить» (45, 17 §6.1): <see cref="LifeEvent.Subject"/> husband, <see cref="LifeEvent.Other"/> wife.</summary>
        ArrangedMarriage = 12,
    }

    /// <summary>One life-cycle event: date, kind, subject, other party and title (for transfers).</summary>
    public readonly struct LifeEvent
    {
        /// <summary>Creates an event.</summary>
        public LifeEvent(GameDate date, LifeEventKind kind, CharacterId subject, CharacterId other, TitleId title, byte detail = 0)
        {
            Detail = detail;
            Date = date;
            Kind = kind;
            Subject = subject;
            Other = other;
            Title = title;
        }

        /// <summary>Day of the event.</summary>
        public GameDate Date { get; }

        /// <summary>Kind.</summary>
        public LifeEventKind Kind { get; }

        /// <summary>The character who died, was born, arrived or married (husband); for a transfer, the previous holder.</summary>
        public CharacterId Subject { get; }

        /// <summary>Wife, new holder of a title; none otherwise.</summary>
        public CharacterId Other { get; }

        /// <summary>Title of a transfer; none otherwise.</summary>
        public TitleId Title { get; }

        /// <summary>
        /// Extra detail by kind: <see cref="LifeEventKind.Succession"/> — law | (route &lt;&lt; 4); <see cref="LifeEventKind.Marriage"/> —
        /// 1 when one of the spouses was widowed (remarriage); 0 otherwise.
        /// </summary>
        public byte Detail { get; }

        /// <inheritdoc/>
        public override string ToString() => Date + " " + Kind + " " + Subject + (Other.IsNone ? string.Empty : " → " + Other) + (Title.IsNone ? string.Empty : " " + Title);
    }

    /// <summary>
    /// Append-only journal of life-cycle events in the order they happened (reports, chronicle feed, tests).
    /// Not part of the world state: it is a by-product of the deterministic simulation.
    /// </summary>
    public sealed class LifeLog
    {
        private readonly List<LifeEvent> _events = new List<LifeEvent>();

        /// <summary>All events so far.</summary>
        public IReadOnlyList<LifeEvent> Events => _events;

        /// <summary>When false, nothing is recorded (long soak runs).</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Appends an event.</summary>
        public void Add(in LifeEvent e)
        {
            if (Enabled)
            {
                _events.Add(e);
            }
        }

        /// <summary>Number of events of <paramref name="kind"/>.</summary>
        public int Count(LifeEventKind kind)
        {
            int n = 0;
            for (int i = 0; i < _events.Count; i++)
            {
                n += _events[i].Kind == kind ? 1 : 0;
            }

            return n;
        }
    }
}
