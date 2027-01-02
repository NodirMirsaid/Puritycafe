using System;

namespace MK.Sim.War
{
    /// <summary>
    /// A unit card on the table (22 §2): what the rules of the line need to know about one card. Built once per battle from a
    /// kind of <c>units.yaml</c> (<see cref="LineBuild.Card"/>) and never changed: where the card stands is in <see cref="LineState"/>.
    /// </summary>
    public sealed class LineCard
    {
        /// <summary>Id of the card (<see cref="ArmyUnitRow.Id"/> in the world; any number in a sandbox).</summary>
        public int Id { get; set; }

        /// <summary>Kind id (<c>u.fyrd</c>).</summary>
        public string KindId { get; set; } = string.Empty;

        /// <summary>Name on the card.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>Род войск: index in <see cref="LineRules.Suits"/>.</summary>
        public int Suit { get; set; }

        /// <summary>Table traits.</summary>
        public LineTrait Traits { get; set; }

        /// <summary>Men.</summary>
        public int Men { get; set; }

        /// <summary>Выучка of the shire of the card.</summary>
        public int Drill { get; set; }

        /// <summary>Снаряжение of the shire of the card.</summary>
        public int Gear { get; set; }

        /// <summary>Мощь in units of 1/<see cref="LineBuild.PowerUnit"/> (not rounded; <see cref="LineBuild.Shown"/> gives the number on the card).</summary>
        public long Power { get; set; }

        /// <summary>Удаль of the noble who leads the card, or the Воинское of the commander who stands with it; 0 — nobody (22 §4.5 «Вожак»).</summary>
        public int LeaderSkill { get; set; }

        /// <summary>Name of that man (may be empty).</summary>
        public string LeaderNameRu { get; set; } = string.Empty;

        /// <summary>The ruler stands with this card («Колонна государя»).</summary>
        public bool Ruler { get; set; }

        /// <summary>Loss multiplier of the kind (22 §4.10 п. 4).</summary>
        public MK.Core.Fx LossMult { get; set; } = MK.Core.Fx.One;

        /// <summary>Приёмы the kind grants (<c>units.yaml → grants</c>).</summary>
        public string[] Grants { get; set; } = Array.Empty<string>();

        /// <summary>True when the card has the trait.</summary>
        public bool Has(LineTrait trait) => (Traits & trait) != 0;
    }

    /// <summary>One side of a battle of the line: its cards and what does not change during the battle.</summary>
    public sealed class LineSide
    {
        /// <summary>Name of the side («Великое войско»).</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Cards; the index of a card here is its number in the orders and in <see cref="LineState.Col"/>.</summary>
        public LineCard[] Cards { get; set; } = Array.Empty<LineCard>();

        /// <summary>Воинское of the commander (the size of the hand).</summary>
        public int Martial { get; set; }

        /// <summary>A bishop is among the nobles («Благословение епископа»).</summary>
        public bool Bishop { get; set; }

        /// <summary>True when the ruler stands with one of the cards.</summary>
        public bool HasRuler
        {
            get
            {
                for (int i = 0; i < Cards.Length; i++)
                {
                    if (Cards[i].Ruler)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    /// <summary>Kinds of a Наказ (22 §4.7). «Пусть решает воевода» is not here: the commander's choice is one of these.</summary>
    public enum LineOrderKind : byte
    {
        /// <summary>«Без Наказа».</summary>
        None = 0,

        /// <summary>«Ввести отряд»: a card of the Запас into a column.</summary>
        Unit = 1,

        /// <summary>«Навалиться».</summary>
        Press = 2,

        /// <summary>«Упереться».</summary>
        Brace = 3,

        /// <summary>A Приём of the hand.</summary>
        Card = 4,

        /// <summary>«Отступить».</summary>
        Retreat = 5,
    }

    /// <summary>A Наказ of one side for one round (22 §4.7).</summary>
    public readonly struct LineOrder : IEquatable<LineOrder>
    {
        private LineOrder(LineOrderKind kind, int col, int unit, int card)
        {
            Kind = kind;
            Col = col;
            Unit = unit;
            Card = card;
        }

        /// <summary>Kind.</summary>
        public LineOrderKind Kind { get; }

        /// <summary>Column (−1 — none).</summary>
        public int Col { get; }

        /// <summary>Card of the Запас: index in <see cref="LineSide.Cards"/> (−1 — none).</summary>
        public int Unit { get; }

        /// <summary>Приём: index in <see cref="LineRules.Cards"/> (−1 — none).</summary>
        public int Card { get; }

        /// <summary>«Без Наказа».</summary>
        public static LineOrder None => new LineOrder(LineOrderKind.None, -1, -1, -1);

        /// <summary>«Отступить».</summary>
        public static LineOrder Retreat => new LineOrder(LineOrderKind.Retreat, -1, -1, -1);

        /// <summary>«Ввести отряд» <paramref name="unit"/> into column <paramref name="col"/>.</summary>
        public static LineOrder Enter(int unit, int col) => new LineOrder(LineOrderKind.Unit, col, unit, -1);

        /// <summary>«Навалиться» on column <paramref name="col"/>.</summary>
        public static LineOrder Press(int col) => new LineOrder(LineOrderKind.Press, col, -1, -1);

        /// <summary>«Упереться» in column <paramref name="col"/>.</summary>
        public static LineOrder Brace(int col) => new LineOrder(LineOrderKind.Brace, col, -1, -1);

        /// <summary>Приём <paramref name="card"/> on column <paramref name="col"/> (−1 for a Приём without a column).</summary>
        public static LineOrder Play(int card, int col = -1) => new LineOrder(LineOrderKind.Card, col, -1, card);

        /// <inheritdoc/>
        public bool Equals(LineOrder other) => Kind == other.Kind && Col == other.Col && Unit == other.Unit && Card == other.Card;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is LineOrder o && Equals(o);

        /// <inheritdoc/>
        public override int GetHashCode() => unchecked(((int)Kind * 7919) ^ (Col * 31) ^ (Unit * 131) ^ (Card * 8191));
    }

    /// <summary>What is true of the field in this battle (22 §3.2 rule 2, §3.1 Берег, §3.2 Мост).</summary>
    [Flags]
    public enum LineFieldFlags : byte
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>The works of man help the defence: the defender is the owner of the county, his ally or a holder of 30 days.</summary>
        WorksHelp = 1,

        /// <summary>The attacker came from the water (Берег).</summary>
        FromWater = 2,

        /// <summary>The attacker is the owner of the county (Мост).</summary>
        AttackerOwnsField = 4,

        /// <summary>The defence holds the river against the attacker (the order «Заслон на реке»): «Место» of a Брод grows (22 §15.1).</summary>
        RiverHeld = 8,
    }

    /// <summary>Flags of a battle of the line.</summary>
    [Flags]
    public enum LineFlags : ushort
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>The battle is over.</summary>
        Decided = 1,

        /// <summary>A line broke (Дух ≤ 0).</summary>
        Broken = 2,

        /// <summary>A side retreated.</summary>
        Retreated = 4,

        /// <summary>An equal Дух at the end is the attacker's (a Приём with <c>wins_tie</c>).</summary>
        WinsTieAttacker = 8,

        /// <summary>An equal Дух at the end is the defender's by a Приём (it is his anyway unless only the attacker has one).</summary>
        WinsTieDefender = 16,
    }

    /// <summary>
    /// State of a sandbox battle on the line (22 §4, §11.1): the columns and their tiles, where every card stands, the Запас,
    /// the Дух, the marks, the hands and the round. Side 0 is the attacker, side 1 the defender. The state is plain data:
    /// <see cref="LineRound.Play"/> returns a new one and never touches the world.
    /// </summary>
    public sealed class LineState
    {
        /// <summary>The attacking side.</summary>
        public const int Attacker = 0;

        /// <summary>The defending side.</summary>
        public const int Defender = 1;

        /// <summary>The value of <see cref="Col"/> for a card in the Запас.</summary>
        public const byte ReserveCol = 3;

        /// <summary>The value of <see cref="Entered"/> for a card that did not come from the Запас.</summary>
        public const byte NotEntered = 255;

        /// <summary>Slots of a hand.</summary>
        public const int HandSlots = 4;

        /// <summary>Columns: 1 (Стычка) or 3.</summary>
        public int Columns { get; set; } = LineRules.MaxColumns;

        /// <summary>Tiles under the columns, left to right from the side of the defence: indexes in <see cref="LineGround.Tiles"/>.</summary>
        public byte[] Tiles { get; private set; } = new byte[LineRules.MaxColumns];

        /// <summary>Works on the tiles: indexes in <see cref="LineGround.Works"/>, <see cref="LineField.NoWork"/> — none.</summary>
        public byte[] Works { get; private set; } = { LineField.NoWork, LineField.NoWork, LineField.NoWork };

        /// <summary>Flags of the field.</summary>
        public LineFieldFlags Field { get; set; }

        /// <summary>The sides (shared by the copies of the state: never changed during a battle).</summary>
        public LineSide[] Sides { get; private set; } = { new LineSide(), new LineSide() };

        /// <summary>Where a card stands: <c>Col[side][card]</c> — a column 0…2 or <see cref="ReserveCol"/>.</summary>
        public byte[][] Col { get; private set; } = { Array.Empty<byte>(), Array.Empty<byte>() };

        /// <summary>The round in which a card came from the Запас; <see cref="NotEntered"/> otherwise.</summary>
        public byte[][] Entered { get; private set; } = { Array.Empty<byte>(), Array.Empty<byte>() };

        /// <summary>Дух now.</summary>
        public int[] Morale { get; private set; } = new int[2];

        /// <summary>Дух at the start.</summary>
        public int[] MoraleStart { get; private set; } = new int[2];

        /// <summary>«Дрогнула»: bits of the columns, per side.</summary>
        public byte[] Shaken { get; private set; } = new byte[2];

        /// <summary>«Стойкие» already spent: bits of the columns, per side.</summary>
        public byte[] SteadyUsed { get; private set; } = new byte[2];

        /// <summary>Columns that were «опрокинуты» (the leader rolls his fate with a Дурной знак): bits, per side.</summary>
        public byte[] Routed { get; private set; } = new byte[2];

        /// <summary>Columns whose leader rolls his fate after the battle because of a Приём with <c>fate_on_1</c>: bits, per side.</summary>
        public byte[] Fated { get; private set; } = new byte[2];

        /// <summary>Hands: <c>Hand[side][slot]</c> — index in <see cref="LineRules.Cards"/>, −1 — empty.</summary>
        public int[][] Hand { get; private set; } = { NewHand(), NewHand() };

        /// <summary>Played Приёмы: bits of the slots, per side.</summary>
        public byte[] HandUsed { get; private set; } = new byte[2];

        /// <summary>Bonus of the pursuit from the Приёмы of the template chase, per side.</summary>
        public int[] Chase { get; private set; } = new int[2];

        /// <summary>Rounds in which a side won fewer rolls than the enemy (22 §4.10 п. 3: «проигранный Круг»), per side.</summary>
        public byte[] LostRounds { get; private set; } = new byte[2];

        /// <summary>The Дух the rolls took from a side (22 §4.10 п. 3: «потерянный Дух»), per side.</summary>
        public int[] LostMorale { get; private set; } = new int[2];

        /// <summary>«Слава»: the natural twenties of a side (for the defence — the attacker's ones), per side.</summary>
        public byte[] Glory { get; private set; } = new byte[2];

        /// <summary>Rolls won by a column: index <c>side × 3 + column</c> (22 §4.10 п. 5; read by package 5).</summary>
        public byte[] Won { get; private set; } = new byte[2 * LineRules.MaxColumns];

        /// <summary>The round to be played: 0 Сшибка, 1 Сеча, 2 Перелом; <see cref="LineRules.RoundCount"/> after the last.</summary>
        public int Round { get; set; }

        /// <summary>Flags.</summary>
        public LineFlags Flags { get; set; }

        /// <summary>The winner once <see cref="Decided"/>: 0 the attacker, 1 the defender; −1 before.</summary>
        public int Winner { get; set; } = -1;

        /// <summary>True when the battle is over.</summary>
        public bool Decided => (Flags & LineFlags.Decided) != 0;

        /// <summary>
        /// A new battle: the field, the sides and where their cards stand (<paramref name="colAttacker"/>,
        /// <paramref name="colDefender"/>: a column or <see cref="ReserveCol"/> per card), the Дух at the start. The line is
        /// not checked here: <see cref="LineRound.CheckDeploy"/> does it.
        /// </summary>
        public static LineState Create(int columns, byte[] tiles, byte[] works, LineFieldFlags field, LineSide attacker, LineSide defender, byte[] colAttacker, byte[] colDefender, int moraleAttacker, int moraleDefender)
        {
            if (attacker is null || defender is null || tiles is null || works is null || colAttacker is null || colDefender is null)
            {
                throw new ArgumentNullException(attacker is null ? nameof(attacker) : defender is null ? nameof(defender) : nameof(tiles));
            }

            if (columns != 1 && columns != LineRules.MaxColumns)
            {
                throw new ArgumentOutOfRangeException(nameof(columns), "a battle has one column (Стычка) or three");
            }

            if (tiles.Length < columns || works.Length < columns || colAttacker.Length != attacker.Cards.Length || colDefender.Length != defender.Cards.Length)
            {
                throw new ArgumentException("the tiles, the works and the places of the cards must match the columns and the cards");
            }

            var s = new LineState { Columns = columns, Field = field };
            for (int c = 0; c < columns; c++)
            {
                s.Tiles[c] = tiles[c];
                s.Works[c] = works[c];
            }

            s.Sides = new[] { attacker, defender };
            s.Col = new[] { (byte[])colAttacker.Clone(), (byte[])colDefender.Clone() };
            s.Entered = new[] { Filled(colAttacker.Length), Filled(colDefender.Length) };
            s.Morale[Attacker] = s.MoraleStart[Attacker] = moraleAttacker;
            s.Morale[Defender] = s.MoraleStart[Defender] = moraleDefender;
            return s;
        }

        /// <summary>A copy that shares only the sides (they never change).</summary>
        public LineState Clone()
        {
            return new LineState
            {
                Columns = Columns,
                Tiles = (byte[])Tiles.Clone(),
                Works = (byte[])Works.Clone(),
                Field = Field,
                Sides = Sides,
                Col = new[] { (byte[])Col[0].Clone(), (byte[])Col[1].Clone() },
                Entered = new[] { (byte[])Entered[0].Clone(), (byte[])Entered[1].Clone() },
                Morale = (int[])Morale.Clone(),
                MoraleStart = (int[])MoraleStart.Clone(),
                Shaken = (byte[])Shaken.Clone(),
                SteadyUsed = (byte[])SteadyUsed.Clone(),
                Routed = (byte[])Routed.Clone(),
                Fated = (byte[])Fated.Clone(),
                Hand = new[] { (int[])Hand[0].Clone(), (int[])Hand[1].Clone() },
                HandUsed = (byte[])HandUsed.Clone(),
                Chase = (int[])Chase.Clone(),
                LostRounds = (byte[])LostRounds.Clone(),
                LostMorale = (int[])LostMorale.Clone(),
                Glory = (byte[])Glory.Clone(),
                Won = (byte[])Won.Clone(),
                Round = Round,
                Flags = Flags,
                Winner = Winner,
            };
        }

        /// <summary>
        /// Appends everything that decides the rest of the battle and its outcome (22 §11.1): the field, the Дух, the marks,
        /// the hands, the round, the flags, the winner, the fates, the pursuit bonus, the cards of both sides with their places,
        /// the counters of the losses. The names and the pictures of the cards are content and stay out.
        /// </summary>
        public void AppendTo(MK.Core.Hashing.XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append((byte)Columns);
            for (int c = 0; c < LineRules.MaxColumns; c++)
            {
                hash.Append(Tiles[c]);
                hash.Append(Works[c]);
            }

            hash.Append((byte)Field);
            for (int side = 0; side < 2; side++)
            {
                hash.Append(Morale[side]);
                hash.Append(MoraleStart[side]);
                hash.Append(Shaken[side]);
                hash.Append(SteadyUsed[side]);
                for (int k = 0; k < HandSlots; k++)
                {
                    hash.Append(Hand[side][k]);
                }

                hash.Append(HandUsed[side]);
            }

            hash.Append((byte)Round);
            hash.Append((ushort)Flags);
            hash.Append(Winner);
            for (int side = 0; side < 2; side++)
            {
                hash.Append(Routed[side]);
                hash.Append(Fated[side]);
                hash.Append(Chase[side]);
                LineSide s = Sides[side];
                hash.Append(s.Martial);
                hash.Append(s.Bishop);
                hash.Append(s.HasRuler);
                hash.Append(s.Cards.Length);
                for (int i = 0; i < s.Cards.Length; i++)
                {
                    LineCard card = s.Cards[i];
                    hash.Append(card.Id);
                    hash.Append(card.Men);
                    hash.Append(card.Power);
                    hash.Append(card.Suit);
                    hash.Append((uint)card.Traits);
                    hash.Append(card.LeaderSkill);
                    hash.Append(card.Ruler);
                    hash.Append(Col[side][i]);
                    hash.Append(Entered[side][i]);
                }

                hash.Append(LostRounds[side]);
                hash.Append(LostMorale[side]);
                hash.Append(Glory[side]);
                for (int c = 0; c < LineRules.MaxColumns; c++)
                {
                    hash.Append(Won[(side * LineRules.MaxColumns) + c]);
                }
            }
        }

        /// <summary>True when column <paramref name="col"/> of <paramref name="side"/> is «Дрогнула».</summary>
        public bool IsShaken(int side, int col) => (Shaken[side] & (1 << col)) != 0;

        /// <summary>True when <paramref name="side"/> has spent «Стойкие» in column <paramref name="col"/>.</summary>
        public bool IsSteadyUsed(int side, int col) => (SteadyUsed[side] & (1 << col)) != 0;

        /// <summary>Number of cards of <paramref name="side"/> in the Запас.</summary>
        public int ReserveCount(int side)
        {
            int n = 0;
            byte[] col = Col[side];
            for (int i = 0; i < col.Length; i++)
            {
                n += col[i] == ReserveCol ? 1 : 0;
            }

            return n;
        }

        /// <summary>The slot of Приём <paramref name="card"/> that <paramref name="side"/> still holds; −1 when it has none.</summary>
        public int HandSlot(int side, int card)
        {
            int[] hand = Hand[side];
            for (int i = 0; i < hand.Length; i++)
            {
                if (hand[i] == card && card >= 0 && (HandUsed[side] & (1 << i)) == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int[] NewHand()
        {
            var h = new int[HandSlots];
            for (int i = 0; i < h.Length; i++)
            {
                h[i] = -1;
            }

            return h;
        }

        private static byte[] Filled(int n)
        {
            var a = new byte[n];
            for (int i = 0; i < n; i++)
            {
                a[i] = NotEntered;
            }

            return a;
        }
    }
}
