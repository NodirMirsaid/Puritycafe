using System;
using MK.Core;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>19 §5.2–5.7, §14 «DiceBattleTests»: the round, the end of the battle, the chips, the skirmish and the signs.</summary>
public class DiceBattleTests
{
    [Fact]
    public void Round_DamageIsWeightTimesOnePlusDiffOverFive()
    {
        // 15 + 2 against 9 + 1: diff 7 → weight 2 × (1 + 1) = 4.
        int w = RoundMath.Resolve(15, 9, new RoundSide { Mod = 2 }, new RoundSide { Mod = 1 }, 2, out int la, out int ld);
        Assert.Equal(1, w);
        Assert.Equal(0, la);
        Assert.Equal(4, ld);

        // The defender wins by 12: weight 1 × (1 + 2) = 3.
        w = RoundMath.Resolve(3, 15, default, default, 1, out la, out ld);
        Assert.Equal(-1, w);
        Assert.Equal(3, la);
        Assert.Equal(0, ld);
    }

    [Fact]
    public void Round_TieCostsBoth_Natural20And1()
    {
        int w = RoundMath.Resolve(10, 10, default, default, 2, out int la, out int ld);
        Assert.Equal(0, w);
        Assert.Equal(1, la);
        Assert.Equal(1, ld);

        // «Слава»: a natural 20 of the winner adds 2; «Смятение»: a natural 1 costs its side 1 more.
        RoundMath.Resolve(20, 1, default, default, 1, out la, out ld);
        Assert.Equal(0, la);
        Assert.Equal((1 * (1 + (19 / 5))) + 2 + 1, ld);

        // A natural 1 of the winner: still −1 to the winner.
        RoundMath.Resolve(1, 2, new RoundSide { Mod = 5 }, default, 1, out la, out ld);
        Assert.Equal(1, la);
        Assert.Equal(1, ld);
    }

    [Fact]
    public void Round_CardBonusesAndReductions()
    {
        // «Двумя полками»: +1 damage when won; «Держать строй»: −1 to own loss (not under 1); «Ложное бегство»: +2 to own loss.
        RoundMath.Resolve(12, 10, new RoundSide { DmgBonus = 1 }, new RoundSide { LossReduce = 1 }, 1, out _, out int ld);
        Assert.Equal(1, ld);
        RoundMath.Resolve(12, 10, default, new RoundSide { SelfOnLoss = 2 }, 1, out _, out ld);
        Assert.Equal(3, ld);
    }

    [Fact]
    public void End_TieGoesToTheDefender_UnlessTheAttackerHoldsTheField()
    {
        Assert.Equal(-1, RoundMath.ByMorale(5, 5, false, false));
        Assert.Equal(1, RoundMath.ByMorale(5, 5, true, false));
        Assert.Equal(-1, RoundMath.ByMorale(5, 5, true, true));
        Assert.Equal(1, RoundMath.ByMorale(6, 5, false, true));
        Assert.Equal(-1, RoundMath.ByBreak(0, 0));
        Assert.Equal(1, RoundMath.ByBreak(1, -2));
    }

    [Theory]
    [InlineData(100, 100, 0)]
    [InlineData(125, 100, 2)]
    [InlineData(150, 100, 3)]
    [InlineData(200, 100, 5)]
    [InlineData(300, 100, 8)]
    [InlineData(400, 100, 10)]
    [InlineData(900, 100, 10)]
    [InlineData(2500000, 1000000, 7)]
    public void PowerChip_5_2(int strong, int weak, int chip)
    {
        Assert.Equal(chip, DiceBuild.PowerChip(Fx.FromInt(strong), Fx.FromInt(weak)));
    }

    [Theory]
    [InlineData(10, 10, 0)]
    [InlineData(12, 10, 1)]
    [InlineData(16, 10, 2)]
    [InlineData(30, 5, 4)]
    [InlineData(5, 15, 0)]
    public void CommanderChip_5_2(int own, int enemy, int chip)
    {
        Assert.Equal(chip, DiceBuild.CommanderChip(own, enemy));
    }

    [Fact]
    public void BaseChips_GroundAndWalls_GoToTheDefender()
    {
        var t = new DiceTable();
        t.S.Terrain = BattleSetup.Hills;
        t.S.Fort = 2;
        t.Unit(true, "u.fyrd", 1000).Unit(false, "u.fyrd", 1000);
        BattleSetup s = t.Done();
        Assert.Contains(s.D.Mods, c => c.Id == "terrain" && c.V == 2);
        Assert.Contains(s.D.Mods, c => c.Id == "fort" && c.V == 2);
        Assert.DoesNotContain(s.A.Mods, c => c.Id == "terrain" || c.Id == "fort");
        Assert.Equal(4, s.D.ModStatic);

        // A camp (level 1, set by DiceBuild.Build from the world) is named «Стан».
        var c2 = new DiceTable();
        c2.S.Camp = true;
        c2.S.Fort = 1;
        c2.Unit(true, "u.fyrd", 1000).Unit(false, "u.fyrd", 1000);
        Assert.Contains(c2.Done().D.Mods, c => c.Id == "fort" && c.V == 1 && c.Ru == "Стан");
    }

    [Fact]
    public void Morale_5_3_FromTheParts()
    {
        var t = new DiceTable();
        t.Unit(true, "u.hired", 400).Unit(true, "u.fyrd", 400)
            .Person(true, "ch.aethelred_i", 14, 5, commander: true, ruler: true).Person(true, "ch.alfred", 5, 9).Person(true, "ch.aelfstan_dux", 5, 8)
            .Unit(false, "u.fyrd", 800).Person(false, "ch.halfdan", 5, 5, commander: true);
        t.Home();
        BattleSetup s = t.Done();

        // 6 + полководец 2 (≥ 14) + знать 2 + отряды round((400·2 + 0) / 800) = 1 + правитель 1 + «Король при стяге» 1 = 13 → 12.
        Assert.Equal(12, s.A.MoraleStart);
        Assert.Contains(s.A.MoraleParts, c => c.Id == "cmd" && c.V == 2);
        Assert.Contains(s.A.MoraleParts, c => c.Id == "nobles" && c.V == 2);

        // The defender at home: 6 + дом 1.
        Assert.Equal(7, s.D.MoraleStart);
        Assert.Contains(s.D.MoraleParts, c => c.Id == "home" && c.V == 1);
    }

    [Fact]
    public void Skirmish_IsOneRoundOfSechaOfWeightTwo()
    {
        var t = new DiceTable();
        t.Unit(true, "u.band", 300).Unit(false, "u.fyrd", 400);
        BattleSetup s = t.Done();
        Assert.True(s.Skirmish);
        for (int i = 0; i < 50; i++)
        {
            DiceTable.Rekey(s, 9, (ulong)i);
            var rec = new DiceRecord();
            DiceOutcome o = DiceBattle.ResolveInstant(s, rec);
            Assert.Single(rec.Rounds);
            Assert.Equal(1, rec.Rounds[0].N);
            Assert.Equal(2, rec.Rounds[0].Weight);
            Assert.True(o.Days >= 1);
        }
    }

    [Fact]
    public void River_GivesTheAttackerABadSignInTheFirstRound()
    {
        var t = new DiceTable();
        t.Unit(true, "u.fyrd", 1000).Unit(false, "u.fyrd", 1000);
        BattleSetup s = t.Done();
        DiceState plain = DiceBattle.Start(s);
        int sign0 = DiceBattle.SignOf(s, plain, 0, true, null, null, null);
        s.A.River = true;
        DiceState wet = DiceBattle.Start(s);
        Assert.True(wet.Has(DiceFlags.River));
        Assert.Equal(sign0 - 1, DiceBattle.SignOf(s, wet, 0, true, null, null, null));
        Assert.Equal(sign0, DiceBattle.SignOf(s, wet, 1, true, null, null, null));
        Assert.True(DiceBattle.Odds(s, wet, true, 0, -1) < DiceBattle.Odds(s, plain, true, 0, -1));
    }

    [Fact]
    public void Stances_PushBeatsFlankBeatsWallBeatsPush()
    {
        Assert.True(DiceBattle.Beats(CardStance.Push, CardStance.Flank));
        Assert.True(DiceBattle.Beats(CardStance.Flank, CardStance.Wall));
        Assert.True(DiceBattle.Beats(CardStance.Wall, CardStance.Push));
        Assert.False(DiceBattle.Beats(CardStance.Flank, CardStance.Push));
        Assert.False(DiceBattle.Beats(CardStance.Push, CardStance.Push));
    }

    [Fact]
    public void Hand_HasHistoricalCardOfAGreatBattle_AndAlwaysANonWall()
    {
        BattleSetup s = DiceScenarios.Reading();
        int sortie = s.Rules.Attacks.CardIndex("sortie");
        Span<int> hand = stackalloc int[8];
        for (int i = 0; i < 100; i++)
        {
            DiceTable.Rekey(s, 4, (ulong)i);
            int n = DiceBattle.Hand(s, 0, false, 0, hand);
            Assert.True(hand.Slice(0, n).IndexOf(sortie) >= 0);
            bool nonWall = false;
            for (int k = 0; k < n; k++)
            {
                nonWall |= s.Rules.Attacks.Cards[hand[k]].Stance != CardStance.Wall;
            }

            Assert.True(nonWall);
        }
    }

    [Fact]
    public void Uphill_TakesTheHill_WhenItsRoundIsWon()
    {
        BattleSetup s = DiceScenarios.Ashdown();
        int uphill = s.Rules.Attacks.CardIndex("uphill");
        int hold = DiceBattle.HoldLine(s);
        int taken = 0;
        for (int i = 0; i < 200; i++)
        {
            DiceTable.Rekey(s, 8, (ulong)i);
            DiceState st = DiceBattle.Start(s);
            DiceRoundRecord r = DiceBattle.RollRound(s, ref st, uphill, hold);
            Assert.Equal(r.Winner > 0, st.Has(DiceFlags.Uphill));
            if (st.Has(DiceFlags.Uphill) && !st.Decided)
            {
                taken++;
                Assert.Equal(0, DiceBattle.ModOf(s, st, 1, false, null, null, null) - s.D.ModStatic + 2);
            }
        }

        Assert.True(taken > 20);
    }
}
