using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.Events
{
    /// <summary>A «Весть» waiting for the player's choice (17 §6.2, S13): which event, whose, when it closes and what it is about.</summary>
    public struct EventInstance
    {
        /// <summary>Instance number (unique in a game, from <see cref="EventState.NextId"/>); the argument of command 48.</summary>
        public int Id;

        /// <summary>Content key of the event (FNV-1a 64 of its ID).</summary>
        public ulong Def;

        /// <summary>The character who must choose (the player's character when it fired).</summary>
        public CharacterId Owner;

        /// <summary>Day it fired.</summary>
        public GameDate Fired;

        /// <summary>Last day to choose; the next day the default option applies.</summary>
        public GameDate Expires;

        /// <summary>The county it is about (coast, siege, raid, thriving county), if any.</summary>
        public CountyId County;

        /// <summary>The other party (enemy, raider), if any.</summary>
        public CharacterId Other;

        /// <summary>The army it is about (levy in the field), if any.</summary>
        public ArmyId Army;

        internal readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Id);
            hash.Append(Def);
            hash.Append(Owner.Packed);
            hash.Append(Fired);
            hash.Append(Expires);
            hash.Append(County.Packed);
            hash.Append(Other.Packed);
            hash.Append(Army.Packed);
        }
    }

    /// <summary>A resolved «Весть»: which option, chosen or applied on expiry, and which effects could not apply.</summary>
    public struct EventRecordRow
    {
        /// <summary>Instance number.</summary>
        public int Id;

        /// <summary>Content key of the event.</summary>
        public ulong Def;

        /// <summary>Who chose.</summary>
        public CharacterId Owner;

        /// <summary>Day it fired.</summary>
        public GameDate Fired;

        /// <summary>Day it was resolved.</summary>
        public GameDate Resolved;

        /// <summary>Index of the option applied.</summary>
        public byte Option;

        /// <summary>True when the window closed and the default option applied.</summary>
        public bool Expired;

        /// <summary>Bit i set: effect i of the option could not apply (target gone, war refused…).</summary>
        public byte Skipped;

        /// <summary>The county of the instance.</summary>
        public CountyId County;

        internal readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Id);
            hash.Append(Def);
            hash.Append(Owner.Packed);
            hash.Append(Fired);
            hash.Append(Resolved);
            hash.Append(Option);
            hash.Append(Expired);
            hash.Append(Skipped);
            hash.Append(County.Packed);
        }
    }

    /// <summary>Kind of a timed county modifier of a «Весть».</summary>
    public enum CountyModifierKind : byte
    {
        /// <summary>Контроль ± per month.</summary>
        Control = 1,

        /// <summary>Обжитость ± tenths of a point per month.</summary>
        Development = 2,
    }

    /// <summary>A timed county modifier applied on the 1st of every month until <see cref="Until"/>.</summary>
    public struct CountyModifier
    {
        /// <summary>County.</summary>
        public CountyId County;

        /// <summary>Kind.</summary>
        public CountyModifierKind Kind;

        /// <summary>Amount per month (control points, or tenths of an Обжитость point).</summary>
        public int Amount;

        /// <summary>Last day it acts.</summary>
        public GameDate Until;

        /// <summary>Event that set it.</summary>
        public ulong Source;

        internal readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(County.Packed);
            hash.Append((byte)Kind);
            hash.Append(Amount);
            hash.Append(Until);
            hash.Append(Source);
        }
    }

    /// <summary>
    /// «Перевес духа» of a «Весть» (Ashdown, 871): a bonus of the owner's next battle until <see cref="Until"/>. Stored for the
    /// battle system to read (<see cref="EventState.BattleEdge"/>); the battle phases of 16 §2.7 are another stream's work.
    /// </summary>
    public struct BattleEdgeRow
    {
        /// <summary>Owner.</summary>
        public CharacterId Owner;

        /// <summary>Bonus (± points of the battle roll).</summary>
        public int Amount;

        /// <summary>Last day.</summary>
        public GameDate Until;

        internal readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Owner.Packed);
            hash.Append(Amount);
            hash.Append(Until);
        }
    }

    /// <summary>One finished reign of the player's line (17 §7.1, S16 «итог правления»: years, counties, prestige).</summary>
    public struct ReignRow
    {
        /// <summary>The ruler.</summary>
        public CharacterId Ruler;

        /// <summary>First day of the reign as the player.</summary>
        public GameDate From;

        /// <summary>Day of death.</summary>
        public GameDate To;

        /// <summary>Counties of the realm on the day of death.</summary>
        public int Counties;

        /// <summary>Prestige on the day of death (whole points).</summary>
        public int Prestige;

        /// <summary>Treasury on the day of death (whole gold, may be negative).</summary>
        public int Gold;

        /// <summary>Who carries the player's flag next (none: «Конец рода»).</summary>
        public CharacterId Successor;

        internal readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Ruler.Packed);
            hash.Append(From);
            hash.Append(To);
            hash.Append(Counties);
            hash.Append(Prestige);
            hash.Append(Gold);
            hash.Append(Successor.Packed);
        }
    }

    /// <summary>
    /// Game state of the «Вести» and of the player's line (play/sim-life; hashed, tag 15): open instances, the resolved ones
    /// (once / cooldown rules and the chronicle), timed county modifiers, battle edges, the reigns of the player's line and the
    /// start of the current reign. Lists keep insertion order (no unordered enumeration).
    /// </summary>
    public sealed class EventState
    {
        /// <summary>Open «Вести», in firing order.</summary>
        public List<EventInstance> Active { get; } = new List<EventInstance>();

        /// <summary>Resolved «Вести», in resolution order.</summary>
        public List<EventRecordRow> History { get; } = new List<EventRecordRow>();

        /// <summary>Timed county modifiers.</summary>
        public List<CountyModifier> CountyModifiers { get; } = new List<CountyModifier>();

        /// <summary>Battle edges.</summary>
        public List<BattleEdgeRow> Edges { get; } = new List<BattleEdgeRow>();

        /// <summary>Finished reigns of the player's line.</summary>
        public List<ReignRow> Reigns { get; } = new List<ReignRow>();

        /// <summary>Next instance number.</summary>
        public int NextId { get; set; } = 1;

        /// <summary>Day the last system «Весть» fired (the budget of 05 §3: one per 1.2–2 years).</summary>
        public GameDate LastSystemFired { get; set; }

        /// <summary>First day of the current player character's reign (set by <see cref="MK.Sim.Life.PlayerControl"/>).</summary>
        public GameDate ReignFrom { get; set; }

        /// <summary>The open instance <paramref name="id"/> (index into <see cref="Active"/>; −1 when none).</summary>
        public int IndexOf(int id)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                if (Active[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Sum of the battle edges of <paramref name="owner"/> still active on <paramref name="date"/>.</summary>
        public int BattleEdge(CharacterId owner, GameDate date)
        {
            int sum = 0;
            for (int i = 0; i < Edges.Count; i++)
            {
                if (Edges[i].Owner == owner && Edges[i].Until >= date)
                {
                    sum += Edges[i].Amount;
                }
            }

            return sum;
        }

        /// <summary>Consumes the battle edges of <paramref name="owner"/> (the battle system calls it when the edge was used).</summary>
        public void ConsumeBattleEdge(CharacterId owner)
        {
            for (int i = Edges.Count - 1; i >= 0; i--)
            {
                if (Edges[i].Owner == owner)
                {
                    Edges.RemoveAt(i);
                }
            }
        }

        /// <summary>Appends the state in a fixed order (tag 15 of <see cref="World.ComputeHash"/>).</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(NextId);
            hash.Append(LastSystemFired);
            hash.Append(ReignFrom);
            hash.Append(Active.Count);
            for (int i = 0; i < Active.Count; i++)
            {
                Active[i].AppendTo(hash);
            }

            hash.Append(History.Count);
            for (int i = 0; i < History.Count; i++)
            {
                History[i].AppendTo(hash);
            }

            hash.Append(CountyModifiers.Count);
            for (int i = 0; i < CountyModifiers.Count; i++)
            {
                CountyModifiers[i].AppendTo(hash);
            }

            hash.Append(Edges.Count);
            for (int i = 0; i < Edges.Count; i++)
            {
                Edges[i].AppendTo(hash);
            }

            hash.Append(Reigns.Count);
            for (int i = 0; i < Reigns.Count; i++)
            {
                Reigns[i].AppendTo(hash);
            }
        }
    }
}
