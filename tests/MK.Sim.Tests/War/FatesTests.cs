using System.Collections.Generic;
using System.Linq;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 22 §4.10 п. 5 (19 §5.8), §17 «FatesTests»: the fates of the leaders did not move with the new battle. A noble of the losers
/// falls ≈ 10 % (1–2), a guarded commander ≈ 1 % (the better of two), a noble of the winners ≈ 2,5 % (a 1, then 1–10); in a
/// great battle the losers fall on 1–3. The numbers are those of <c>battle.yaml → aftermath.fates</c>.
/// </summary>
public class FatesTests
{
    private const int N = 20000;

    private static CharacterId Man(WarWorld x, string key, CharacterId liege)
        => x.W.Characters.Create(new CharacterRow
        {
            ContentKey = MK.Core.Hashing.Fnv1a64.Hash(key),
            Birth = GameDate.FromYmd(840, 1, 1),
            Faith = WarWorld.Norse,
            Health = Fx16.FromInt(7),
            Martial = 5,
            Prowess = 5,
            Liege = liege,
            Court = liege,
        });

    // A (the attacker, the winner) with a noble; B (the defender, the loser) with a commander who is not the ruler (a ruler
    // rolls the better of two whatever the guards) and a noble.
    private static (WarWorld X, LineSetup S, CharacterId NobleB, CharacterId CmdB) Field(bool guards)
    {
        var x = WarWorld.Build();
        CharacterId nobleB = Man(x, "test.noble_b", x.B);
        CharacterId cmdB = Man(x, "test.cmd_b", x.B);
        ArmyId a = x.Army(x.A, x.A2, 1000, 0, x.A);
        ArmyId b = x.Army(x.B, x.A2, 1000, 0, cmdB);
        x.W.Armies.Get(a).SetNoble(0, x.Knight);
        x.W.Armies.Get(b).SetNoble(0, nobleB);
        var att = new BattleSide();
        var def = new BattleSide();
        Battles.AddArmy(x.W, att, a);
        Battles.AddArmy(x.W, def, b);
        LineSetup s = LineWorld.Build(x.W, WarWorld.Rules, WarId.None, x.A2, att, def, DiceKey.Sandbox(1, 1), -1, false);
        s.A.Guards = guards;
        s.D.Guards = guards;
        return (x, s, nobleB, cmdB);
    }

    // Shares of «пал» among the noble and the commander of the losers (the defender) and the noble of the winners.
    private static (double LoserNoble, double LoserCmd, double WinnerNoble) Rates(bool guards, bool great)
    {
        (WarWorld x, LineSetup s, CharacterId nobleB, CharacterId cmdB) = Field(guards);
        if (great)
        {
            s.Great = WarWorld.Rules.Attacks.Great[0];
        }

        LineState st = LinePolicy.Deploy(s.Line, s.State);
        st.Winner = LineState.Attacker;
        st.Flags |= LineFlags.Decided;
        int ln = 0;
        int lc = 0;
        int wn = 0;
        var into = new List<LineFateRecord>();
        for (int i = 0; i < N; i++)
        {
            s.Key = DiceKey.Sandbox(21, (ulong)i);
            into.Clear();
            LineAftermath.Fates(s, st, false, into, out _);
            foreach (LineFateRecord f in into)
            {
                if (f.Fate != LineFate.Dead)
                {
                    continue;
                }

                wn += f.Who == x.Knight ? 1 : 0;
                lc += f.Who == cmdB ? 1 : 0;
                ln += f.Who == nobleB ? 1 : 0;
            }
        }

        return ((double)ln / N, (double)lc / N, (double)wn / N);
    }

    [Fact]
    public void Rates_OfAnOrdinaryBattle()
    {
        var (loserNoble, loserCmd, winnerNoble) = Rates(guards: false, great: false);
        Assert.InRange(loserNoble, 0.09, 0.11);
        Assert.InRange(loserCmd, 0.09, 0.11);
        Assert.InRange(winnerNoble, 0.020, 0.030);
    }

    [Fact]
    public void Guards_ShieldTheCommander()
    {
        var (loserNoble, loserCmd, _) = Rates(guards: true, great: false);
        Assert.InRange(loserNoble, 0.09, 0.11);
        Assert.InRange(loserCmd, 0.005, 0.016);
    }

    /// <summary>
    /// 22 §4.6 and 19 §5.8 together: the leader of a column that was «Опрокинули» rolls his fate with a Дурной знак — but the
    /// Благой знак of a guarded commander (of a ruler, of his kin) is not taken from him by it.
    /// </summary>
    [Fact]
    public void RoutedColumn_BadSignForItsLeader_ButNotForTheGuarded()
    {
        foreach (bool guards in new[] { false, true })
        {
            (WarWorld _, LineSetup s, CharacterId _, CharacterId cmdB) = Field(guards);
            LineState st = LinePolicy.Deploy(s.Line, s.State);
            st.Winner = LineState.Attacker;
            st.Flags |= LineFlags.Decided;
            st.Routed[LineState.Defender] = 0b111;
            var into = new List<LineFateRecord>();
            int dead = 0;
            for (int i = 0; i < N; i++)
            {
                s.Key = DiceKey.Sandbox(23, (ulong)i);
                into.Clear();
                LineAftermath.Fates(s, st, false, into, out _);
                LineFateRecord cmd = into.Single(f => f.Who == cmdB);
                Assert.Equal(guards ? 1 : -1, cmd.Sign);
                Assert.Equal(guards ? string.Empty : "Колонну опрокинули", cmd.Why);
                dead += cmd.Fate == LineFate.Dead ? 1 : 0;
            }

            // The worse of two dice at 1–2: 1 − 0,9² = 19 %; the better of two: 1 %.
            Assert.InRange((double)dead / N, guards ? 0.005 : 0.17, guards ? 0.016 : 0.21);
        }
    }

    [Fact]
    public void GreatBattle_LosersFallOnOneToThree()
    {
        var (loserNoble, _, winnerNoble) = Rates(guards: false, great: true);
        Assert.InRange(loserNoble, 0.135, 0.165);
        Assert.InRange(winnerNoble, 0.020, 0.030);
    }
}
