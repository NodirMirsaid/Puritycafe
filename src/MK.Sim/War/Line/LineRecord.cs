using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.War
{
    /// <summary>The fate of a person after a battle (19 §5.8).</summary>
    public enum LineFate : byte
    {
        /// <summary>Unharmed.</summary>
        Ok = 0,

        /// <summary>Wounded.</summary>
        Wounded = 1,

        /// <summary>Taken prisoner.</summary>
        Captured = 2,

        /// <summary>Fell.</summary>
        Dead = 3,
    }

    /// <summary>The fate dice of one person.</summary>
    public sealed class LineFateRecord
    {
        /// <summary>The person.</summary>
        public CharacterId Who { get; set; }

        /// <summary>He fought for the attacker.</summary>
        public bool Attacker { get; set; }

        /// <summary>The sign of his first roll: +1 Благой, −1 Дурной, 0 one die.</summary>
        public int Sign { get; set; }

        /// <summary>The dice in the order they were rolled.</summary>
        public List<int> Rolls { get; } = new List<int>();

        /// <summary>The fate.</summary>
        public LineFate Fate { get; set; }

        /// <summary>Why the dice were special («Колонну опрокинули», «Натиск дружины»); empty otherwise.</summary>
        public string Why { get; set; } = string.Empty;
    }

    /// <summary>The roll of the pursuit (19 §5.8).</summary>
    public sealed class LinePursuitRecord
    {
        /// <summary>The die was rolled.</summary>
        public bool Rolled { get; set; }

        /// <summary>The attacker pursues.</summary>
        public bool ByAttacker { get; set; }

        /// <summary>The die.</summary>
        public int Roll { get; set; }

        /// <summary>The bonus of the pursuer.</summary>
        public int Mod { get; set; }

        /// <summary>What the roll had to reach.</summary>
        public int Threshold { get; set; }

        /// <summary>The beaten were caught.</summary>
        public bool Ok { get; set; }

        /// <summary>Why there was no pursuit (empty when rolled).</summary>
        public string WhyNot { get; set; } = string.Empty;
    }

    /// <summary>A card of a side in the record of a battle: «было → стало».</summary>
    public sealed class LineUnitRecord
    {
        /// <summary>Id of the unit card (0 — a class counter).</summary>
        public int Id { get; set; }

        /// <summary>Kind index of <c>units.yaml</c> (−1 — a class counter).</summary>
        public int Kind { get; set; } = -1;

        /// <summary>Unit class.</summary>
        public int Class { get; set; }

        /// <summary>Suit of the table.</summary>
        public int Suit { get; set; }

        /// <summary>The county the card came from.</summary>
        public CountyId Origin { get; set; }

        /// <summary>The leader who stood with the card (none without one).</summary>
        public CharacterId Leader { get; set; }

        /// <summary>The owner of its army.</summary>
        public CharacterId Owner { get; set; }

        /// <summary>The owner was a king on the day of the battle: the court of a king who fell in it is still «Королевский двор» in its record.</summary>
        public bool OwnerKing { get; set; }

        /// <summary>Мощь as shown on the card.</summary>
        public int Power { get; set; }

        /// <summary>Where the card ended the battle: a column, <see cref="LineState.ReserveCol"/> or 255 before the lines are set.</summary>
        public byte Col { get; set; } = LineState.NotEntered;

        /// <summary>Men before.</summary>
        public int Before { get; set; }

        /// <summary>Men after.</summary>
        public int After { get; set; }

        /// <summary>Men lost in the battle: <see cref="After"/> + this is what stood to the end; the rest of <see cref="Before"/> went by hunger and sickness.</summary>
        public int Lost { get; set; }
    }

    /// <summary>A side in the record of a battle.</summary>
    public sealed class LineSideRecord
    {
        /// <summary>The leader of the side (the owner of its first army).</summary>
        public CharacterId Lead { get; set; }

        /// <summary>The commander.</summary>
        public CharacterId Commander { get; set; }

        /// <summary>His Воинское.</summary>
        public int Martial { get; set; }

        /// <summary>Men at the start.</summary>
        public int Men { get; set; }

        /// <summary>The armies.</summary>
        public List<ArmyId> Armies { get; } = new List<ArmyId>();

        /// <summary>The cards, in the order of <see cref="LineSide.Cards"/>.</summary>
        public List<LineUnitRecord> Units { get; } = new List<LineUnitRecord>();

        /// <summary>The nobles and the card leaders (everybody but the commander).</summary>
        public List<CharacterId> Nobles { get; } = new List<CharacterId>();

        /// <summary>The Дух at the start.</summary>
        public int MoraleStart { get; set; }

        /// <summary>Its lines.</summary>
        public List<LineMoraleLine> MoraleParts { get; } = new List<LineMoraleLine>();

        /// <summary>The limit of ±2 cut a line off («больше +2 не считается»).</summary>
        public bool MoraleCapped { get; set; }

        /// <summary>A raid.</summary>
        public bool Raid { get; set; }

        /// <summary>The Great Host.</summary>
        public bool Host { get; set; }
    }

    /// <summary>
    /// The record of a battle of the world for the table and the journal (22 §11.1 <c>LineRecord</c>; not hashed): the sides,
    /// the rounds with their rolls and parts, the pursuit, the fates.
    /// </summary>
    public sealed class LineBattleRecord
    {
        /// <summary>Id of the battle on the table (−1 — fought without it).</summary>
        public int BattleId { get; set; } = -1;

        /// <summary>The war (none for a raid).</summary>
        public WarId War { get; set; }

        /// <summary>The county.</summary>
        public CountyId County { get; set; }

        /// <summary>The first day.</summary>
        public GameDate Start { get; set; }

        /// <summary>The last day.</summary>
        public GameDate End { get; set; }

        /// <summary>Стычка: one column.</summary>
        public bool Skirmish { get; set; }

        /// <summary>Columns: 1 or 3.</summary>
        public int Columns { get; set; } = LineRules.MaxColumns;

        /// <summary>Tiles of the columns (indexes of <c>ground.yaml</c>), from the side of the defence.</summary>
        public byte[] Tiles { get; } = new byte[LineRules.MaxColumns];

        /// <summary>Id of the great battle (empty for an ordinary one).</summary>
        public string Great { get; set; } = string.Empty;

        /// <summary>Its Russian name.</summary>
        public string GreatRu { get; set; } = string.Empty;

        /// <summary>Terrain index of the county.</summary>
        public int Terrain { get; set; }

        /// <summary>The attacker crossed a river.</summary>
        public bool River { get; set; }

        /// <summary>The attacker's chance before the first round (the one forecast, 22 §16 п. 3).</summary>
        public Fx Chance { get; set; }

        /// <summary>The attacker.</summary>
        public LineSideRecord A { get; } = new LineSideRecord();

        /// <summary>The defender.</summary>
        public LineSideRecord D { get; } = new LineSideRecord();

        /// <summary>The rounds played, with their rolls.</summary>
        public List<LineRoundRecord> Rounds { get; } = new List<LineRoundRecord>();

        /// <summary>True for a round in which the commander chose for the attacker (index = the round in <see cref="Rounds"/>).</summary>
        public List<bool> AutoA { get; } = new List<bool>();

        /// <summary>The same for the defender.</summary>
        public List<bool> AutoD { get; } = new List<bool>();

        /// <summary>The pursuit.</summary>
        public LinePursuitRecord Pursuit { get; set; } = new LinePursuitRecord();

        /// <summary>The fates.</summary>
        public List<LineFateRecord> Fates { get; } = new List<LineFateRecord>();

        /// <summary>The winner: 0 the attacker, 1 the defender; −1 while the battle goes on.</summary>
        public int Winner { get; set; } = -1;

        /// <summary>Дух at the end.</summary>
        public int[] MoraleEnd { get; } = new int[2];

        /// <summary>Share of the loser's men lost.</summary>
        public Fx LoserShare { get; set; }

        /// <summary>Share of the winner's men lost.</summary>
        public Fx WinnerShare { get; set; }

        /// <summary>The banner of the beaten was taken.</summary>
        public bool Banner { get; set; }

        /// <summary>A side left the field.</summary>
        public bool Retreat { get; set; }

        /// <summary>A line broke before the last round.</summary>
        public bool Broken { get; set; }

        /// <summary>The side a player fought on: 0, 1; −1 — neither. Kept from the first day: who belongs to whose realm changes later.</summary>
        public int Master { get; set; } = -1;

        /// <summary>The state after the last round, for the table of a past battle (null while the battle goes on).</summary>
        public LineState? Final { get; set; }

        /// <summary>Lines of the chronicle of the battle («Воевода решил за вас»).</summary>
        public List<string> Notes { get; } = new List<string>();

        /// <summary>Index of the report in <see cref="WarLog.Battles"/> (−1 before the end).</summary>
        public int ReportIndex { get; set; } = -1;
    }

    /// <summary>What a decided battle does to the world (19 §5.8): who won, the shares and the men lost by card, the days.</summary>
    public sealed class LineOutcome
    {
        /// <summary>The attacker won.</summary>
        public bool AttackerWon { get; set; }

        /// <summary>Share of the loser's men lost.</summary>
        public Fx LoserShare { get; set; }

        /// <summary>Share of the winner's men lost.</summary>
        public Fx WinnerShare { get; set; }

        /// <summary>Men lost by card: <c>[side][card]</c>, in the order of <see cref="LineSide.Cards"/>.</summary>
        public int[][] Men { get; set; } = { Array.Empty<int>(), Array.Empty<int>() };

        /// <summary>«Слава» of the attacker and of the defender.</summary>
        public int[] Glory { get; } = new int[2];

        /// <summary>The attacker's chance before the first round.</summary>
        public Fx Chance { get; set; }

        /// <summary>Days the battle took.</summary>
        public int Days { get; set; } = 1;

        /// <summary>The setup the battle was fought from.</summary>
        public LineSetup Setup { get; set; } = null!;

        /// <summary>The final state.</summary>
        public LineState Final { get; set; } = null!;

        /// <summary>The record.</summary>
        public LineBattleRecord Record { get; set; } = null!;
    }
}
