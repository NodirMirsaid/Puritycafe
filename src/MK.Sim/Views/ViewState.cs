using System;
using System.Collections.Generic;
using MK.Core;
using MK.Sim.Commands;

namespace MK.Sim.Views
{
    /// <summary>
    /// What the views remember between calls and the world does not hold (17 §5.2): dismissed advice (back after 2 game years),
    /// first actions already done, and the host's own state (pause, pending Scrolls and Events). Owned by the host; never hashed
    /// and never read by the simulation.
    /// </summary>
    public sealed class ViewState
    {
        private readonly Dictionary<string, GameDate> _dismissed = new Dictionary<string, GameDate>(StringComparer.Ordinal);
        private readonly HashSet<string> _done = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>True while the game clock is paused (A-01, A-03).</summary>
        public bool Paused { get; set; } = true;

        /// <summary>Scrolls and Events waiting for an answer (17 §5.2 rule 1.2; the host counts them).</summary>
        public int PendingDecisions { get; set; }

        /// <summary>Hides advice <paramref name="id"/> until <paramref name="today"/> + <paramref name="years"/> years (rule 4: 2 years).</summary>
        public void Dismiss(string id, GameDate today, int years = 2) => _dismissed[id] = today.AddYears(years);

        /// <summary>Hides advice <paramref name="id"/> until <paramref name="until"/> (per-entry dismissal, play/fix).</summary>
        public void DismissUntil(string id, GameDate until) => _dismissed[id] = until;

        /// <summary>True while advice <paramref name="id"/> is dismissed.</summary>
        public bool IsDismissed(string id, GameDate today) => _dismissed.TryGetValue(id, out GameDate until) && today < until;

        /// <summary>Marks a first action (an advice lesson) as done: it is not advised again.</summary>
        public void MarkDone(string id) => _done.Add(id);

        /// <summary>True when the first action <paramref name="id"/> was done.</summary>
        public bool IsDone(string id) => _done.Contains(id);

        /// <summary>Marks the lessons a command completes (17 §6: the ten first actions).</summary>
        public void NoteCommand(CommandType type)
        {
            switch (type)
            {
                case CommandType.StartConstruction:
                case CommandType.FoundHolding:
                    MarkDone("A-02");
                    break;
                case CommandType.AppointCouncil:
                case CommandType.SetCouncilTask:
                    MarkDone("A-04");
                    break;
                case CommandType.RaiseArmy:
                    MarkDone("A-07");
                    break;
                case CommandType.MoveArmy:
                    MarkDone("A-08");
                    break;
                case CommandType.GrantTitle:
                    MarkDone("A-09");
                    break;
            }
        }

        /// <summary>Ids of the dismissed advice with their return day, for the host's save (sorted by id).</summary>
        public List<KeyValuePair<string, GameDate>> Dismissed()
        {
            var list = new List<KeyValuePair<string, GameDate>>(_dismissed);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }
    }
}
