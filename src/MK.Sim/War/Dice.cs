using System;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>
    /// Key of the dice of one battle (19 §5.12). Every die is a pure function of the key, the slot and the side, so the
    /// order in which the rounds are rolled (a card played early or late) never changes a die.
    /// </summary>
    public readonly struct DiceKey
    {
        /// <summary>Creates a key.</summary>
        public DiceKey(ulong seed, ulong stream, ulong a, ulong b, bool instant)
        {
            Seed = seed;
            Stream = stream;
            A = a;
            B = b;
            Instant = instant;
        }

        /// <summary>World seed.</summary>
        public ulong Seed { get; }

        /// <summary>Stream (<see cref="Dice.StreamPhased"/> or <see cref="Dice.StreamInstant"/>; another for a sandbox).</summary>
        public ulong Stream { get; }

        /// <summary>Phased: the battle id. Instant: <c>war.Packed ^ (county.Packed &lt;&lt; 1)</c>.</summary>
        public ulong A { get; }

        /// <summary>Instant: the day of the battle (unused for phased).</summary>
        public ulong B { get; }

        /// <summary>True for the instant layout <c>(A, B, slot × 2 + side)</c>; false for <c>(A, slot, side)</c>.</summary>
        public bool Instant { get; }

        /// <summary>The key of a phased battle: <c>Rng.For(seed, StreamPhased, battleId, slot, side)</c>.</summary>
        public static DiceKey Phased(ulong seed, int battleId) => new DiceKey(seed, Dice.StreamPhased, (ulong)battleId, 0, false);

        /// <summary>The key of an instant battle: <c>Rng.For(seed, StreamInstant, war ^ (county &lt;&lt; 1), day, slot × 2 + side)</c>.</summary>
        public static DiceKey InstantOf(ulong seed, ulong warKey, ulong countyPacked, int day) => new DiceKey(seed, Dice.StreamInstant, warKey ^ (countyPacked << 1), (ulong)day, true);

        /// <summary>A sandbox key (the tale of 19 §9, tests): a separate stream, the phased layout.</summary>
        public static DiceKey Sandbox(ulong seed, ulong id) => new DiceKey(seed, Dice.StreamSandbox, id, 0, false);

        /// <summary>The generator of one slot and side.</summary>
        public Rng For(int slot, int side) => Instant
            ? Rng.For(Seed, Stream, A, B, (ulong)((slot * 2) + side))
            : Rng.For(Seed, Stream, A, (ulong)slot, (ulong)side);
    }

    /// <summary>The kept die and both dice of a roll with a sign (19 §5.2: «Благой знак» — the better of 2к20, «Дурной» — the worse).</summary>
    public readonly struct DiceRoll
    {
        /// <summary>Creates a roll.</summary>
        public DiceRoll(int first, int second, int kept)
        {
            First = first;
            Second = second;
            Kept = kept;
        }

        /// <summary>First die.</summary>
        public int First { get; }

        /// <summary>Second die (0 when the sign was 0).</summary>
        public int Second { get; }

        /// <summary>The die that counts.</summary>
        public int Kept { get; }
    }

    /// <summary>Dice of the battle table (19 §5.12): streams, slots, к20 with a sign.</summary>
    public static class Dice
    {
        /// <summary>Stream of the phased battles ('WARDICE1').</summary>
        public const ulong StreamPhased = 0x57415244_49434531UL;

        /// <summary>Stream of the instant battles ('WARDICE2').</summary>
        public const ulong StreamInstant = 0x57415244_49434532UL;

        /// <summary>Stream of the sandbox (the tale, 'WARDICE3'): never used by the world.</summary>
        public const ulong StreamSandbox = 0x57415244_49434533UL;

        /// <summary>Slot index of the main die in a round.</summary>
        public const int Main = 0;

        /// <summary>Slot index of the second die of a sign.</summary>
        public const int Second = 1;

        /// <summary>Slot index of the duel die («Поединок витязей»).</summary>
        public const int Duel = 2;

        /// <summary>Slot index of the second duel die.</summary>
        public const int Duel2 = 3;

        /// <summary>Slot index of the pursuit.</summary>
        public const int Pursuit = 4;

        /// <summary>Slot index of «Ночной уход».</summary>
        public const int NightSlip = 5;

        /// <summary>Slot index of the 70/30 choice of the AI.</summary>
        public const int Choice = 6;

        /// <summary>Slot index of the shuffle of a hand (instant battles; phased hands use <see cref="WarExt.StreamHand"/>).</summary>
        public const int Hand = 8;

        /// <summary>Slot of die <paramref name="k"/> in round <paramref name="round"/>: <c>round · 16 + k</c>.</summary>
        public static int Slot(int round, int k) => (round * 16) + k;

        /// <summary>
        /// Slot of a fate die: person <paramref name="person"/> of a side, die <paramref name="die"/> (0 first, 1 second of a
        /// sign, 2 the second throw of a winner on 1). The first die of the first 9 people sits at <c>3 · 16 + 7 + i</c>
        /// (19 §5.12); others go past the round slots (256 + 4i + k).
        /// </summary>
        public static int FateSlot(int person, int die) => die == 0 && person < 9 ? Slot(3, 7 + person) : 256 + (person * 4) + die;

        /// <summary>к20 of a slot and side: <c>1 + rng.NextInt(20)</c>.</summary>
        public static int D20(in DiceKey key, int slot, int side)
        {
            Rng rng = key.For(slot, side);
            return 1 + rng.NextInt(20);
        }

        /// <summary>
        /// к20 with a sign (−1 the worse of two, 0 one die, +1 the better of two): the first die from
        /// <c>(round, <see cref="Main"/>)</c>, the second from <c>(round, <see cref="Second"/>)</c>.
        /// </summary>
        public static DiceRoll Roll(in DiceKey key, int round, int side, int sign)
        {
            int a = D20(key, Slot(round, Main), side);
            if (sign == 0)
            {
                return new DiceRoll(a, 0, a);
            }

            int b = D20(key, Slot(round, Second), side);
            return new DiceRoll(a, b, sign > 0 ? Math.Max(a, b) : Math.Min(a, b));
        }

        /// <summary>к20 with a sign from two explicit slots (fates, the pursuit, checks).</summary>
        public static DiceRoll RollAt(in DiceKey key, int slot1, int slot2, int side, int sign)
        {
            int a = D20(key, slot1, side);
            if (sign == 0)
            {
                return new DiceRoll(a, 0, a);
            }

            int b = D20(key, slot2, side);
            return new DiceRoll(a, b, sign > 0 ? Math.Max(a, b) : Math.Min(a, b));
        }

        /// <summary>Weight (out of 400) of the kept die value <paramref name="v"/> (1…20) of a roll with sign <paramref name="sign"/>.</summary>
        public static int Weight400(int v, int sign) => sign > 0 ? (2 * v) - 1 : sign < 0 ? 41 - (2 * v) : 20;
    }
}
