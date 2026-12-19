using MK.Core;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>19 §5.12, §14 «DiceTests»: к20 is uniform, the sign keeps the better or the worse die, every die is a pure function of its key.</summary>
public class DiceTests
{
    [Fact]
    public void D20_IsUniform_ChiSquare()
    {
        var counts = new int[21];
        const int n = 40000;
        for (int i = 0; i < n; i++)
        {
            DiceKey key = DiceKey.Sandbox(11, (ulong)i);
            int v = Dice.D20(key, Dice.Slot(i % 3, Dice.Main), i & 1);
            Assert.InRange(v, 1, 20);
            counts[v]++;
        }

        // χ² with 19 degrees of freedom: the 0,999 quantile is 43,8.
        long e = n / 20;
        long chi = 0;
        for (int v = 1; v <= 20; v++)
        {
            long d = counts[v] - e;
            chi += d * d;
        }

        Assert.True(chi < 43 * e, "χ² = " + ((double)chi / e));
    }

    [Fact]
    public void Sign_KeepsTheBetterOrTheWorseDie()
    {
        for (int i = 0; i < 500; i++)
        {
            DiceKey key = DiceKey.Sandbox(5, (ulong)i);
            DiceRoll plain = Dice.Roll(key, 1, 0, 0);
            DiceRoll good = Dice.Roll(key, 1, 0, 1);
            DiceRoll bad = Dice.Roll(key, 1, 0, -1);
            Assert.Equal(plain.First, plain.Kept);
            Assert.Equal(0, plain.Second);

            // The first die is the same with and without a sign: the sign only adds the second.
            Assert.Equal(plain.First, good.First);
            Assert.Equal(System.Math.Max(good.First, good.Second), good.Kept);
            Assert.Equal(System.Math.Min(bad.First, bad.Second), bad.Kept);
        }
    }

    [Fact]
    public void Weight400_IsADistribution()
    {
        foreach (int sign in new[] { -1, 0, 1 })
        {
            int sum = 0;
            for (int v = 1; v <= 20; v++)
            {
                sum += Dice.Weight400(v, sign);
            }

            Assert.Equal(400, sum);
        }

        Assert.Equal(39, Dice.Weight400(20, 1));
        Assert.Equal(1, Dice.Weight400(1, 1));
    }

    [Fact]
    public void Dice_ArePureFunctionsOfTheKey()
    {
        DiceKey a = DiceKey.Phased(42, 17);
        DiceKey b = DiceKey.Phased(42, 17);
        DiceKey other = DiceKey.Phased(42, 18);
        int same = 0;
        for (int slot = 0; slot < 64; slot++)
        {
            Assert.Equal(Dice.D20(a, slot, 0), Dice.D20(b, slot, 0));
            same += Dice.D20(a, slot, 0) == Dice.D20(other, slot, 0) ? 1 : 0;
        }

        Assert.True(same < 16);

        // Instant battles take their dice by war, county and day, phased ones by the battle id: the streams differ.
        DiceKey inst = DiceKey.InstantOf(42, 7, 9, 100);
        Assert.Equal(Dice.D20(inst, 3, 1), Dice.D20(DiceKey.InstantOf(42, 7, 9, 100), 3, 1));
        Assert.True(inst.Instant);
        Assert.False(a.Instant);
    }

    [Fact]
    public void FateSlots_DoNotMeetTheRoundSlots()
    {
        var seen = new System.Collections.Generic.HashSet<int>();
        for (int r = 0; r < 3; r++)
        {
            for (int k = 0; k <= Dice.Hand; k++)
            {
                Assert.True(seen.Add(Dice.Slot(r, k)));
            }
        }

        for (int p = 0; p < 12; p++)
        {
            for (int d = 0; d < 4; d++)
            {
                Assert.True(seen.Add(Dice.FateSlot(p, d)), "person " + p + " die " + d);
            }
        }
    }

    [Fact]
    public void InstantBattle_IsDeterministic()
    {
        BattleSetup s = DiceScenarios.Ashdown();
        for (int i = 0; i < 20; i++)
        {
            DiceTable.Rekey(s, 3, (ulong)i);
            var r1 = new DiceRecord();
            var r2 = new DiceRecord();
            DiceOutcome o1 = DiceBattle.ResolveInstant(s, r1);
            DiceOutcome o2 = DiceBattle.ResolveInstant(s, r2);
            Assert.Equal(o1.AttackerWon, o2.AttackerWon);
            Assert.Equal(o1.LoserShare, o2.LoserShare);
            Assert.Equal(r1.Rounds.Count, r2.Rounds.Count);
            for (int k = 0; k < r1.Rounds.Count; k++)
            {
                Assert.Equal(r1.Rounds[k].RollA.Kept, r2.Rounds[k].RollA.Kept);
                Assert.Equal(r1.Rounds[k].CardD, r2.Rounds[k].CardD);
            }

            Assert.Equal(r1.Fates.Count, r2.Fates.Count);
        }
    }
}
