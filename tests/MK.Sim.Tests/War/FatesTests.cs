using System;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §5.8, §14 «FatesTests»: a noble of the losers falls ≈ 10 % (1–2), a guarded commander ≈ 1 % (the better of two), a noble
/// of the winners ≈ 2,5 % (a 1, then 1–10); in a great battle the losers fall on 1–3.
/// </summary>
public class FatesTests
{
    private const int N = 20000;

    private static BattleSetup Field(bool guards, bool great)
    {
        var t = new DiceTable();
        t.Unit(true, "u.fyrd", 1000).Person(true, "ch.aethelred_i", 5, 5, commander: true).Person(true, "ch.alfred", 5, 5)
            .Unit(false, "u.fyrd", 1000).Person(false, "ch.halfdan", 5, 5, commander: true).Person(false, "ch.sidroc_old", 5, 5);
        if (great)
        {
            t.Great("basing");
        }

        BattleSetup s = t.Done();
        s.A.Guards = guards;
        s.D.Guards = guards;
        return s;
    }

    // Shares of «пал» among the noble and the commander of the losers (the defender) and the noble of the winners.
    private static (double loserNoble, double loserCmd, double winnerNoble) Rates(BattleSetup s)
    {
        int ln = 0;
        int lc = 0;
        int wn = 0;
        Span<int> none = stackalloc int[3] { -1, -1, -1 };
        var st = new DiceState { MoraleA = 5, MoraleD = 0, Winner = 1 };
        for (int i = 0; i < N; i++)
        {
            DiceTable.Rekey(s, 21, (ulong)i);
            var into = new System.Collections.Generic.List<DiceFateRecord>();
            DiceBattle.Fates(s, st, false, none, none, into, out _);
            foreach (DiceFateRecord f in into)
            {
                if (f.Fate != DiceFate.Dead)
                {
                    continue;
                }

                bool cmd = (f.Attacker ? s.A : s.D).People.Find(p => p.Id == f.Who)!.Commander;
                if (f.Attacker)
                {
                    wn += cmd ? 0 : 1;
                }
                else if (cmd)
                {
                    lc++;
                }
                else
                {
                    ln++;
                }
            }
        }

        return ((double)ln / N, (double)lc / N, (double)wn / N);
    }

    [Fact]
    public void Rates_OfAnOrdinaryBattle()
    {
        var (loserNoble, loserCmd, winnerNoble) = Rates(Field(guards: false, great: false));
        Assert.InRange(loserNoble, 0.09, 0.11);
        Assert.InRange(loserCmd, 0.09, 0.11);
        Assert.InRange(winnerNoble, 0.020, 0.030);
    }

    [Fact]
    public void Guards_ShieldTheCommander()
    {
        var (loserNoble, loserCmd, _) = Rates(Field(guards: true, great: false));
        Assert.InRange(loserNoble, 0.09, 0.11);
        Assert.InRange(loserCmd, 0.005, 0.016);
    }

    [Fact]
    public void GreatBattle_LosersFallOnOneToThree()
    {
        var (loserNoble, _, winnerNoble) = Rates(Field(guards: false, great: true));
        Assert.InRange(loserNoble, 0.135, 0.165);
        Assert.InRange(winnerNoble, 0.020, 0.030);
    }
}
