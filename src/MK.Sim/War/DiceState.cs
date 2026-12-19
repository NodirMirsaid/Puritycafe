using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.War
{
    /// <summary>Bits of <see cref="DiceState.Flags"/>.</summary>
    public static class DiceFlags
    {
        /// <summary>The attacker crossed a river into the county on the day of the battle.</summary>
        public const int River = 1 << 0;

        /// <summary>The attacker was caught pillaging or packing.</summary>
        public const int ScatA = 1 << 1;

        /// <summary>The defender was caught pillaging or packing.</summary>
        public const int ScatD = 1 << 2;

        /// <summary>The attacker's «Клятва» (first loss −1) was used.</summary>
        public const int OathA = 1 << 3;

        /// <summary>The defender's «Клятва» was used.</summary>
        public const int OathD = 1 << 4;

        /// <summary>The attacker's reroll of a commander ability was used.</summary>
        public const int RerollA = 1 << 5;

        /// <summary>The defender's reroll was used.</summary>
        public const int RerollD = 1 << 6;

        /// <summary>The attacker's «Благословение епископа» reroll was used.</summary>
        public const int BlessUsedA = 1 << 7;

        /// <summary>The defender's blessing reroll was used.</summary>
        public const int BlessUsedD = 1 << 8;

        /// <summary>The attacker played «Дождаться конца мессы»: the defender has no stance sign in «Сеча».</summary>
        public const int MassA = 1 << 9;

        /// <summary>The defender played «Дождаться конца мессы».</summary>
        public const int MassD = 1 << 10;

        /// <summary>The attacker's ruler rolls a fate («Королевский стяг» on a 1).</summary>
        public const int RoyalFateA = 1 << 11;

        /// <summary>The defender's ruler rolls a fate.</summary>
        public const int RoyalFateD = 1 << 12;

        /// <summary>The attacker's retinue leader rolls a fate («Натиск дружины» on a 1).</summary>
        public const int LidFateA = 1 << 13;

        /// <summary>The defender's retinue leader rolls a fate.</summary>
        public const int LidFateD = 1 << 14;

        /// <summary>The attacker's champion lost the duel.</summary>
        public const int DuelLostA = 1 << 15;

        /// <summary>The defender's champion lost the duel.</summary>
        public const int DuelLostD = 1 << 16;

        /// <summary>The attacker's doubtful ally left the field.</summary>
        public const int GoneA = 1 << 17;

        /// <summary>The defender's doubtful ally left the field.</summary>
        public const int GoneD = 1 << 18;

        /// <summary>The attacker retreated («Отступить»).</summary>
        public const int RetreatA = 1 << 19;

        /// <summary>The defender retreated.</summary>
        public const int RetreatD = 1 << 20;

        /// <summary>The attacker played «Благословение епископа».</summary>
        public const int BlessA = 1 << 21;

        /// <summary>The defender played «Благословение епископа».</summary>
        public const int BlessD = 1 << 22;

        /// <summary>
        /// The attacker won a round with «Вверх по склону»: the defender has lost the hill (no ground chip and no «Склон за
        /// нами») to the end of the battle.
        /// </summary>
        public const int Uphill = 1 << 28;

        /// <summary>Shift of the attacker's Весть (2 bits).</summary>
        public const int EdgeAShift = 24;

        /// <summary>Shift of the defender's Весть (2 bits).</summary>
        public const int EdgeDShift = 26;

        /// <summary>Bit of a side: <paramref name="attackerBit"/> for the attacker, the next bit for the defender (pairs above).</summary>
        public static int Of(int attackerBit, bool attacker) => attacker ? attackerBit : attackerBit << 1;
    }

    /// <summary>
    /// State of a battle on the table between rounds (19 §5.7): morale, the rounds rolled, the winner when decided. Hashed as a
    /// part of <see cref="PhasedBattleRow"/>; an instant battle keeps it in memory.
    /// </summary>
    public struct DiceState
    {
        /// <summary>Attacker's morale now.</summary>
        public sbyte MoraleA;

        /// <summary>Defender's morale now.</summary>
        public sbyte MoraleD;

        /// <summary>Attacker's starting morale.</summary>
        public sbyte MoraleA0;

        /// <summary>Defender's starting morale.</summary>
        public sbyte MoraleD0;

        /// <summary>Bit per rolled round.</summary>
        public byte RolledMask;

        /// <summary>Next round to roll (0…2; 3 when the battle is decided).</summary>
        public byte Round;

        /// <summary>+1 the attacker won, −1 the defender, 0 not decided.</summary>
        public sbyte Winner;

        /// <summary>Round in which the battle was decided.</summary>
        public byte EndedRound;

        /// <summary>Morale lost by the attacker.</summary>
        public byte DmgA;

        /// <summary>Morale lost by the defender.</summary>
        public byte DmgD;

        /// <summary>Rounds lost by the attacker.</summary>
        public byte LostA;

        /// <summary>Rounds lost by the defender.</summary>
        public byte LostD;

        /// <summary>«Слава» rolled by the attacker as a round winner.</summary>
        public byte GloryA;

        /// <summary>«Слава» of the defender.</summary>
        public byte GloryD;

        /// <summary>The attacker holds the field («Удержать место сечи» in the last round).</summary>
        public byte HoldFieldA;

        /// <summary>The defender holds the field.</summary>
        public byte HoldFieldD;

        /// <summary>Bits of <see cref="DiceFlags"/>.</summary>
        public int Flags;

        /// <summary>Attacker's card that lost its traits («Смятение»), 0 none.</summary>
        public int LostUnitA;

        /// <summary>Defender's card that lost its traits.</summary>
        public int LostUnitD;

        /// <summary>True when decided.</summary>
        public readonly bool Decided => Winner != 0;

        /// <summary>Has the flag.</summary>
        public readonly bool Has(int flag) => (Flags & flag) != 0;

        /// <summary>Morale of a side.</summary>
        public readonly int Morale(bool attacker) => attacker ? MoraleA : MoraleD;

        /// <summary>Starting morale of a side.</summary>
        public readonly int Morale0(bool attacker) => attacker ? MoraleA0 : MoraleD0;

        /// <summary>Card of a side that lost its traits.</summary>
        public readonly int LostUnit(bool attacker) => attacker ? LostUnitA : LostUnitD;

        /// <summary>Весть of a side (0…3).</summary>
        public readonly int Edge(bool attacker) => (Flags >> (attacker ? DiceFlags.EdgeAShift : DiceFlags.EdgeDShift)) & 3;

        /// <summary>Sets the morale of a side (clamped to −20…20).</summary>
        public void SetMorale(bool attacker, int v)
        {
            sbyte m = (sbyte)System.Math.Max(-20, System.Math.Min(20, v));
            if (attacker)
            {
                MoraleA = m;
            }
            else
            {
                MoraleD = m;
            }
        }

        /// <summary>Appends the state to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append((byte)MoraleA);
            hash.Append((byte)MoraleD);
            hash.Append((byte)MoraleA0);
            hash.Append((byte)MoraleD0);
            hash.Append(RolledMask);
            hash.Append(Round);
            hash.Append((byte)Winner);
            hash.Append(EndedRound);
            hash.Append(DmgA);
            hash.Append(DmgD);
            hash.Append(LostA);
            hash.Append(LostD);
            hash.Append(GloryA);
            hash.Append(GloryD);
            hash.Append(HoldFieldA);
            hash.Append(HoldFieldD);
            hash.Append(Flags);
            hash.Append(LostUnitA);
            hash.Append(LostUnitD);
        }
    }

    /// <summary>Fate of a named man after the battle (19 §5.8).</summary>
    public enum DiceFate : byte
    {
        /// <summary>«Цел».</summary>
        Ok = 0,

        /// <summary>«Ранен».</summary>
        Wounded = 1,

        /// <summary>«В плену».</summary>
        Captured = 2,

        /// <summary>«Пал».</summary>
        Dead = 3,
    }

    /// <summary>One rolled round, for the table and the log (19 §10.3 <c>rounds[]</c>). Not hashed.</summary>
    public sealed class DiceRoundRecord
    {
        /// <summary>Round index (0 Сшибка, 1 Сеча, 2 Перелом).</summary>
        public int N { get; set; }

        /// <summary>Weight.</summary>
        public int Weight { get; set; }

        /// <summary>Card indexes (−1 none, −2 «Отступить»).</summary>
        public int CardA { get; set; } = -1;

        /// <summary>Defender card.</summary>
        public int CardD { get; set; } = -1;

        /// <summary>Signs.</summary>
        public int SignA { get; set; }

        /// <summary>Defender sign.</summary>
        public int SignD { get; set; }

        /// <summary>Why the attacker has its sign.</summary>
        public List<string> WhyA { get; } = new List<string>();

        /// <summary>Why the defender has its sign.</summary>
        public List<string> WhyD { get; } = new List<string>();

        /// <summary>Attacker dice.</summary>
        public DiceRoll RollA { get; set; }

        /// <summary>Defender dice.</summary>
        public DiceRoll RollD { get; set; }

        /// <summary>Attacker's Надбавка with the card.</summary>
        public int ModA { get; set; }

        /// <summary>Defender's Надбавка.</summary>
        public int ModD { get; set; }

        /// <summary>Chips of the attacker this round.</summary>
        public List<DiceChip> ChipsA { get; } = new List<DiceChip>();

        /// <summary>Chips of the defender this round.</summary>
        public List<DiceChip> ChipsD { get; } = new List<DiceChip>();

        /// <summary>+1 attacker won the round, −1 the defender, 0 a tie.</summary>
        public int Winner { get; set; }

        /// <summary>Morale lost by the attacker.</summary>
        public int DmgA { get; set; }

        /// <summary>Morale lost by the defender.</summary>
        public int DmgD { get; set; }

        /// <summary>Morale after the round.</summary>
        public int MoraleA { get; set; }

        /// <summary>Defender morale after.</summary>
        public int MoraleD { get; set; }

        /// <summary>Events («Поединок…», «Смятение…»).</summary>
        public List<string> Events { get; } = new List<string>();

        /// <summary>Who played the attacker's card: true — the commander (auto or a lapse).</summary>
        public bool AutoA { get; set; }

        /// <summary>Who played the defender's card.</summary>
        public bool AutoD { get; set; }
    }

    /// <summary>A fate roll (19 §5.8).</summary>
    public sealed class DiceFateRecord
    {
        /// <summary>The man.</summary>
        public CharacterId Who { get; set; }

        /// <summary>Side: true — attacker.</summary>
        public bool Attacker { get; set; }

        /// <summary>Dice (1–3).</summary>
        public List<int> Rolls { get; } = new List<int>();

        /// <summary>Fate.</summary>
        public DiceFate Fate { get; set; }

        /// <summary>Why the roll was made (empty — the end of the battle; «Поединок», «Королевский стяг»…).</summary>
        public string Why { get; set; } = string.Empty;
    }

    /// <summary>The pursuit (19 §5.8).</summary>
    public sealed class DicePursuitRecord
    {
        /// <summary>True when rolled.</summary>
        public bool Rolled { get; set; }

        /// <summary>Side of the winner (true — attacker).</summary>
        public bool ByAttacker { get; set; }

        /// <summary>The die.</summary>
        public int Roll { get; set; }

        /// <summary>Modifier.</summary>
        public int Mod { get; set; }

        /// <summary>Threshold.</summary>
        public int Threshold { get; set; }

        /// <summary>Success.</summary>
        public bool Ok { get; set; }

        /// <summary>Why there was no pursuit (empty when rolled).</summary>
        public string WhyNot { get; set; } = string.Empty;
    }

    /// <summary>A snapshot of one side for the log (names are made by the view).</summary>
    public sealed class DiceSideRecord
    {
        /// <summary>Lead (owner of the largest army).</summary>
        public CharacterId Lead { get; set; }

        /// <summary>Commander.</summary>
        public CharacterId Commander { get; set; }

        /// <summary>Commander's martial.</summary>
        public int Martial { get; set; }

        /// <summary>Men.</summary>
        public int Men { get; set; }

        /// <summary>Armies.</summary>
        public List<ArmyId> Armies { get; } = new List<ArmyId>();

        /// <summary>Cards: kind, origin, leader, men before.</summary>
        public List<DiceUnitRecord> Units { get; } = new List<DiceUnitRecord>();

        /// <summary>Nobles (people other than the commander).</summary>
        public List<CharacterId> Nobles { get; } = new List<CharacterId>();

        /// <summary>Morale at the start.</summary>
        public int MoraleStart { get; set; }

        /// <summary>Lines of the morale.</summary>
        public List<DiceChip> MoraleParts { get; } = new List<DiceChip>();

        /// <summary>Static chips.</summary>
        public List<DiceChip> Mods { get; } = new List<DiceChip>();

        /// <summary>A raid or foragers.</summary>
        public bool Raid { get; set; }

        /// <summary>The Great Army.</summary>
        public bool Host { get; set; }
    }

    /// <summary>A card of a side in the log.</summary>
    public sealed class DiceUnitRecord
    {
        /// <summary>Card id.</summary>
        public int Id { get; set; }

        /// <summary>Kind index (−1 — a class counter).</summary>
        public int Kind { get; set; }

        /// <summary>Class.</summary>
        public int Class { get; set; }

        /// <summary>Origin.</summary>
        public CountyId Origin { get; set; }

        /// <summary>Leader.</summary>
        public CharacterId Leader { get; set; }

        /// <summary>Owner of the army.</summary>
        public CharacterId Owner { get; set; }

        /// <summary>Men at the start.</summary>
        public int Before { get; set; }

        /// <summary>Men after the battle (−1 until applied).</summary>
        public int After { get; set; } = -1;
    }

    /// <summary>The record of one battle on the table (19 §11.3, WarLog 37–39): not hashed.</summary>
    public sealed class DiceRecord
    {
        /// <summary>Phased battle id (0 — instant).</summary>
        public int BattleId { get; set; }

        /// <summary>War.</summary>
        public WarId War { get; set; }

        /// <summary>County.</summary>
        public CountyId County { get; set; }

        /// <summary>First day.</summary>
        public GameDate Start { get; set; }

        /// <summary>Last day.</summary>
        public GameDate End { get; set; }

        /// <summary>Skirmish.</summary>
        public bool Skirmish { get; set; }

        /// <summary>The great battle id (empty — none).</summary>
        public string Great { get; set; } = string.Empty;

        /// <summary>Russian title of a great battle (empty — none).</summary>
        public string GreatRu { get; set; } = string.Empty;

        /// <summary>Terrain index.</summary>
        public int Terrain { get; set; }

        /// <summary>A river crossing.</summary>
        public bool River { get; set; }

        /// <summary>Walls level.</summary>
        public int Fort { get; set; }

        /// <summary>The attacker's chance at the start.</summary>
        public Fx Chance { get; set; }

        /// <summary>Attacker side.</summary>
        public DiceSideRecord A { get; } = new DiceSideRecord();

        /// <summary>Defender side.</summary>
        public DiceSideRecord D { get; } = new DiceSideRecord();

        /// <summary>Rounds.</summary>
        public List<DiceRoundRecord> Rounds { get; } = new List<DiceRoundRecord>();

        /// <summary>Pursuit.</summary>
        public DicePursuitRecord Pursuit { get; } = new DicePursuitRecord();

        /// <summary>Fates.</summary>
        public List<DiceFateRecord> Fates { get; } = new List<DiceFateRecord>();

        /// <summary>+1 the attacker won, −1 the defender.</summary>
        public int Winner { get; set; }

        /// <summary>Loser's share of losses.</summary>
        public Fx LoserShare { get; set; }

        /// <summary>Winner's share of losses.</summary>
        public Fx WinnerShare { get; set; }

        /// <summary>The «Ворон» banner was taken.</summary>
        public bool Banner { get; set; }

        /// <summary>Retreat (+1 attacker retreated, −1 the defender, 0 none).</summary>
        public int Retreat { get; set; }

        /// <summary>Index in <see cref="WarLog.Battles"/> once applied (−1 before).</summary>
        public int ReportIndex { get; set; } = -1;
    }

    /// <summary>The outcome of a battle on the table, given to <c>Battles.Resolve(…, DiceOutcome, …)</c>.</summary>
    public sealed class DiceOutcome
    {
        /// <summary>The attacker won.</summary>
        public bool AttackerWon { get; set; }

        /// <summary>Loser's share of losses (19 §5.8).</summary>
        public Fx LoserShare { get; set; }

        /// <summary>Winner's share.</summary>
        public Fx WinnerShare { get; set; }

        /// <summary>Days of the battle.</summary>
        public int Days { get; set; }

        /// <summary>The attacker's chance at the start.</summary>
        public Fx Chance { get; set; }

        /// <summary>Attacker's Надбавка (static) and the defender's.</summary>
        public int ModA { get; set; }

        /// <summary>Defender's static Надбавка.</summary>
        public int ModD { get; set; }

        /// <summary>Power.</summary>
        public Fx PowerA { get; set; }

        /// <summary>Defender power.</summary>
        public Fx PowerD { get; set; }

        /// <summary>The attacker's «Слава» and the defender's (prestige +5 each).</summary>
        public int GloryA { get; set; }

        /// <summary>Defender «Слава».</summary>
        public int GloryD { get; set; }

        /// <summary>The record.</summary>
        public DiceRecord Record { get; set; } = new DiceRecord();
    }
}
