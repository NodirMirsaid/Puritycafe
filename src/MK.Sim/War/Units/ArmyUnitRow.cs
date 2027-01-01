using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Flags of a unit card (19 §4.1).</summary>
    [System.Flags]
    public enum UnitFlags : byte
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>The term of service is over («Срок вышел»).</summary>
        Overdue = 1,

        /// <summary>Scattered men coming back to their shire.</summary>
        ScatteredReturn = 2,

        /// <summary>Sent by a vassal by its contract (the leader is the vassal).</summary>
        FromVassal = 4,

        /// <summary>
        /// The card has reached the muster point and counts in the army's class counters (deviation of the sprint: the
        /// arrival is a flag, not only <see cref="ArmyUnitRow.ReadyOn"/>, so that the counters are reconciled exactly).
        /// </summary>
        Arrived = 8,
    }

    /// <summary>
    /// A unit card of an army (19 §4.1, «Ратный стол»): men of one kind from one shire under one leader. The cards are the
    /// source of truth; <see cref="ArmyRow.LevyMen"/> and the six men-at-arms counters are their cache by
    /// <see cref="Pool"/>, kept by <see cref="ArmyUnits"/>. Hashed in <see cref="WarState.AppendTo"/>.
    /// </summary>
    public struct ArmyUnitRow : IHashableRow
    {
        /// <summary>Stable id (<see cref="WarState.NextUnitId"/>), used by the commands.</summary>
        public int Id;

        /// <summary>The army.</summary>
        public ArmyId Army;

        /// <summary>Index of the kind in <see cref="UnitCatalog.Kinds"/>.</summary>
        public ushort Kind;

        /// <summary>Men.</summary>
        public int Men;

        /// <summary>Men at the muster («было → стало»).</summary>
        public int MenMax;

        /// <summary>Shire of origin (name, shire trait, the return of the scattered); none for a combined card.</summary>
        public CountyId Origin;

        /// <summary>Leader of the card; none.</summary>
        public CharacterId Leader;

        /// <summary>Day the card reaches the muster point.</summary>
        public GameDate ReadyOn;

        /// <summary>End of service (<see cref="ArmyUnits.Forever"/> — without end).</summary>
        public GameDate ServeUntil;

        /// <summary>Flags.</summary>
        public UnitFlags Flags;

        /// <summary>
        /// Where the men come from and go back to: <see cref="UnitClass.Levy"/> (the realm levy) or a men-at-arms type
        /// (<see cref="UnitClass.Of"/>). The cache counter of the card (deviation of the sprint: the household of Wessex is of
        /// the heavy class in battle but its men are the retinue regiments of spearmen).
        /// </summary>
        public byte Pool;

        /// <summary>
        /// Where the card stands in the battle of its army (22 §11.1): 0–2 a column, 3 the Запас; <see cref="NoPlace"/> outside
        /// a battle on the table. A mirror of <see cref="LineState.Col"/>, written only by the battle (<c>WarExt.MirrorLine</c>).
        /// </summary>
        public byte Col;

        /// <summary>The round the card came from the Запас in; <see cref="NoPlace"/> — it did not (or no battle).</summary>
        public byte EnteredRound;

        /// <summary>
        /// Where the card stands in the строй of its army outside a battle (23 §4.1, §7.1): 0–2 a column, 3 the Запас,
        /// <see cref="NoPlace"/> — «по строю войска». Read only when <see cref="ArmyRow.Formation"/> is
        /// <see cref="ArmyRow.ManualFormation"/>; written only by commands 72 and 65 («Запомнить строй»), never by a battle.
        /// </summary>
        public byte March;

        /// <summary>The value of <see cref="Col"/> and <see cref="EnteredRound"/> outside a battle.</summary>
        public const byte NoPlace = 255;

        /// <summary>True when the card has come to the army.</summary>
        public readonly bool Arrived => (Flags & UnitFlags.Arrived) != 0;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Id);
            hash.Append(Army.Packed);
            hash.Append(Kind);
            hash.Append(Men);
            hash.Append(MenMax);
            hash.Append(Origin.Packed);
            hash.Append(Leader.Packed);
            hash.Append(ReadyOn);
            hash.Append(ServeUntil);
            hash.Append((byte)Flags);
            hash.Append(Pool);
            hash.Append(Col);
            hash.Append(EnteredRound);
            hash.Append(March);
        }
    }
}
