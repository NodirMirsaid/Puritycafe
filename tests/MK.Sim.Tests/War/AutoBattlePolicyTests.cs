using System;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §6, §14 «AutoBattlePolicyTests»: the commander's choice («Довериться полководцу», the AI of both sides) wins more often
/// than a random card from the same hand, on the same dice.
/// </summary>
public class AutoBattlePolicyTests
{
    private static BattleSetup Even()
    {
        var t = new DiceTable();
        foreach (bool a in new[] { true, false })
        {
            t.Unit(a, "u.hired", 300).Unit(a, "u.thegns", 500).Unit(a, "u.fyrd", 1400)
                .Person(a, a ? "ch.aelfstan_dux" : "ch.eadwulf_dux", 5, 5, commander: true).Person(a, a ? "ch.wigstan_dux" : "ch.aethelhun_dux", 5, 5);
        }

        return t.Done();
    }

    // The attacker plays random cards of its hand (or by the commander), the defender always by the commander.
    private static double Play(BattleSetup s, bool attackerRandom, int n)
    {
        int won = 0;
        Span<int> hand = stackalloc int[8];
        for (int i = 0; i < n; i++)
        {
            DiceTable.Rekey(s, 31, (ulong)i);
            DiceState st = DiceBattle.Start(s);
            var pick = new MK.Core.Rng(1000 + (ulong)i, 0x41494cUL);
            while (!st.Decided)
            {
                int a;
                if (attackerRandom)
                {
                    int h = DiceBattle.Hand(s, st.Round, true, st.LostUnit(true), hand);
                    hand[h++] = DiceBattle.HoldLine(s);
                    a = hand[pick.NextInt(h)];
                }
                else
                {
                    a = DiceBattle.Choose(s, st, true, -1);
                }

                int d = DiceBattle.Choose(s, st, false, -1);
                DiceBattle.RollRound(s, ref st, a, d);
            }

            won += st.Winner > 0 ? 1 : 0;
        }

        return (double)won / n;
    }

    [Fact]
    public void Commander_BeatsRandomCards()
    {
        BattleSetup s = Even();
        double byCommander = Play(s, false, 3000);
        double random = Play(s, true, 3000);
        Assert.True(byCommander > random + 0.03, "commander " + byCommander + " random " + random);
    }

    [Fact]
    public void MirrorBattle_IsNearEven()
    {
        // Equal sides, both by the commander: the defender keeps the tie (19 §5.4), so the attacker is a little under half.
        double p = Play(Even(), false, 4000);
        Assert.InRange(p, 0.40, 0.55);
    }
}
