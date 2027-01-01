using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>Regression tests of the war-core review (docs/dev/w-war-core.md, «Ревью»), on the hand-built <see cref="WarWorld"/>.</summary>
public class WarReviewTests
{
    private static WarRules R => WarWorld.Rules;

    // The knight becomes a count under A, holding A2.
    private static void KnightHoldsA2(WarWorld x)
    {
        x.W.SetTitleHolder(x.W.Counties.Get(x.A2).Title, x.Knight);
        x.W.EnsureRuler(x.Knight);
        x.W.Characters.Get(x.Knight).Flags |= CharacterFlags.Ruler;
        x.W.Characters.Get(x.Knight).PrimaryTitle = x.W.Counties.Get(x.A2).Title;
    }

    [Fact]
    public void Independence_SurvivesCleanup_RebelLevyLeavesTheLiege_AndPeaceFreesTheVassal()
    {
        var x = WarWorld.Build();
        KnightHoldsA2(x);

        // A: 300 (A1) + 300 × 0,25 (the knight's share under «Равновесие») = 375 before the war.
        Assert.Equal(375, Mobilization.RealmLevyMen(x.W, TestPaths.Balance, R, x.A));
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.Knight, CasusBelli.Independence, TitleId.None, out CharacterId liege));
        Assert.Equal(x.A, liege);
        WarId war = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.Knight, CasusBelli.Independence, TitleId.None, liege);

        // The rebel no longer sends levy: A has its own 300, and its strength at the declaration counts no rebel share.
        Assert.Equal(300, Mobilization.RealmLevyMen(x.W, TestPaths.Balance, R, x.A));
        Assert.Equal(300 + 200, x.W.Wars.Wars.Get(war).DefenderStrength);

        // The vassal is inside the liege's realm by definition: the end-of-day cleanup keeps the war.
        new WarSystem(TestPaths.Balance).Clean(x.W);
        Assert.True(x.W.Wars.Wars.Contains(war));
        Assert.True(WarSystem.LeadersValid(x.W, x.W.Wars.Wars.Get(war)));

        WarDiplomacy.MakePeace(x.W, TestPaths.Balance, R, war, WarOutcome.AttackerWon);
        Assert.True(x.W.Characters.Get(x.Knight).Liege.IsNone);
        Assert.True(x.W.Wars.HasTruce(x.A, x.Knight, x.W.Date));
    }

    [Fact]
    public void LeadersValid_OtherWarsEndWhenTheLeadersShareARealm()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        Assert.True(WarSystem.LeadersValid(x.W, x.W.Wars.Wars.Get(war)));
        x.W.SetLiege(x.B, x.A);
        Assert.False(WarSystem.LeadersValid(x.W, x.W.Wars.Wars.Get(war)));
        new WarSystem(TestPaths.Balance).Clean(x.W);
        Assert.False(x.W.Wars.Wars.Contains(war));
    }

    [Fact]
    public void Knights_AreCourtiersAndVassals_NotTheRulerHimself()
    {
        var x = WarWorld.Build();
        var knights = new List<CharacterId>();
        Mobilization.Knights(x.W, R, x.A, knights);

        // 05 §14.3 «придворные/вассалы-рыцари»: the king (prowess 8) is not his own knight.
        Assert.Equal(new[] { x.Knight }, knights);
    }

    [Fact]
    public void Forecast_CountsKnights_LikeTheBattle()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        ArmyId mine = x.Army(x.A, x.A1, 1000);
        x.Army(x.B, x.A2, 1000);
        var ai = new ArmyAi(TestPaths.Balance, R);

        // 19 §4.4: the nobles are kept on the army (chosen at the muster); this army is made by hand, so it is given its noble.
        x.W.Armies.Get(mine).SetNoble(0, x.Knight);

        // 22 §4.9: a noble of Удаль ≥ 8 stands with a card and lifts the Дух of his side by one; the forecast counts him
        // as the battle does. (The old +120 of power for his Удаль left with the old battle.)
        Fx chance = ai.Forecast(x.W, war, WarSide.Attacker, x.A1, x.A2);
        x.W.Armies.Get(mine).SetNoble(0, CharacterId.None);
        Fx bare = ai.Forecast(x.W, war, WarSide.Attacker, x.A1, x.A2);
        Assert.True(bare < chance, "the noble changed nothing: " + bare + " and " + chance);
        Assert.InRange(chance - bare, Fx.FromRatio(3, 100), Fx.FromRatio(30, 100));
        Assert.True(bare < Fx.FromRatio(60, 100));
    }

    [Fact]
    public void March_FractionalDaysCarryOver_OnAContinuousMarch()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        ArmyId id = x.Army(x.A, x.B1, 1000);
        var sys = new WarSystem(TestPaths.Balance);

        // B1 → B2 → B1 on broken ground with a road: 7,2 + 7,2 = 14,4 → 15 days (not 8 + 8 = 16).
        ref ArmyRow a = ref x.W.Armies.Get(id);
        ArmyAi.Order(ref a, ArmyOrder.Path, x.B1, ArmyId.None);
        a.SetWaypoint(0, x.B2);
        a.WaypointIndex = 0;
        for (int day = 1; day <= 14; day++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            sys.MarchOne(x.W, id);
        }

        Assert.Equal(x.B1, x.W.Armies.Get(id).NextCounty);
        x.W.Date = x.W.Date.AddDays(1);
        sys.MarchOne(x.W, id);
        Assert.Equal(x.B1, x.W.Armies.Get(id).Location);
        Assert.Equal(Fx.Zero, x.W.Armies.Get(id).StepProgress);
    }

    [Fact]
    public void March_EnemyOnTheReverseStep_IsAwaitedInsteadOfPassed()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        ArmyId a = x.Army(x.A, x.A2, 1000);
        ArmyId b = x.Army(x.B, x.B1, 1000);
        ArmyAi.Order(ref x.W.Armies.Get(a), ArmyOrder.Move, x.B1, ArmyId.None);
        ArmyAi.Order(ref x.W.Armies.Get(b), ArmyOrder.Move, x.A2, ArmyId.None);
        var sys = new WarSystem(TestPaths.Balance);
        for (int day = 1; day <= 6; day++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            sys.MarchOne(x.W, a);
            sys.MarchOne(x.W, b);
            Assert.True(day == 6 || x.W.Armies.Get(b).NextCounty.IsNone);
        }

        // A crossed the river into B1 where B waited: both stand there for the day's battle (B, setting out only now,
        // still counts at B1 until it arrives).
        Assert.Equal(x.B1, x.W.Armies.Get(a).Location);
        Assert.Equal(x.B1, x.W.Armies.Get(b).Location);
    }

    [Fact]
    public void Defend_SalliesAgainstABeatableNeighbour_Only()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        ArmyId guard = x.Army(x.B, x.B1, 2000);
        ArmyAi.Order(ref x.W.Armies.Get(guard), ArmyOrder.Defend, x.B1, ArmyId.None);
        ArmyId enemy = x.Army(x.A, x.A2, 500);
        var sys = new WarSystem(TestPaths.Balance);

        // 200 power against 50 + A's knight 120 = 170, A holds A2 (walls 1: +2): R = 200 / (170 × 1,08) = 1,089 →
        // 1,187 / 2,187 = 0,543 ≥ «Равно» (0,40): sally to A2.
        Assert.Equal(x.A2, sys.Sally(x.W, x.B, x.B1));
        x.W.Date = x.W.Date.AddDays(1);
        sys.MarchOne(x.W, guard);
        Assert.Equal(x.A2, x.W.Armies.Get(guard).NextCounty);

        // Against 3000 the guards stay home.
        x.W.Armies.Get(enemy).LevyMen = 3000;
        x.W.Armies.Get(enemy).RecountMen();
        Assert.True(sys.Sally(x.W, x.B, x.B1).IsNone);
    }

    [Fact]
    public void Attrition_TheSupplyLimitFeedsAllArmiesOfTheCountyTogether()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();

        // Two armies of 1500 in A1 in June: load 3000 over a limit of 2000 → excess 0,5 → 2 % each.
        ArmyId a = x.Army(x.A, x.A1, 1500);
        ArmyId b = x.Army(x.A, x.A1, 1500);
        x.W.Date = GameDate.FromYmd(867, 6, 1);
        new WarSystem(TestPaths.Balance).Attrition(x.W);
        Assert.Equal(1470, x.W.Armies.Get(a).Men);
        Assert.Equal(1470, x.W.Armies.Get(b).Men);
    }

    [Fact]
    public void Battle_WinnerLosesAtMostTheEnemyMen_AndARoutedRemnantIsDestroyed()
    {
        // «Числом» of the line stops at +5 (22 §4.4), so 5000 against 40 is no longer a sure thing: the forty hold their own
        // capital now and then. Whoever wins, he cannot lose more men than the beaten side lost; when the five thousand win,
        // the remnant of the forty (< 10 % of the winner) is gone.
        int won = 0;
        const int Seeds = 40;
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            var x = WarWorld.Build(seed);
            WarId war = x.DeclareDeJure();
            ArmyId a = x.Army(x.A, x.B1, 5000);
            x.Army(x.B, x.B1, 40);
            BattleReport report = Battles.Fight(x.W, TestPaths.Balance, R, war, x.B1, new List<CharacterId>())!;
            if (!report.AttackerWon)
            {
                // The forty held: the host is thrown back, not cut down (it loses no more men than the winner had).
                Assert.InRange(report.AttackerLosses, 0, 40);
                Assert.InRange(report.DefenderLosses, 0, Math.Min(40, report.AttackerLosses));
                Assert.True(x.W.Armies.Contains(a));
                continue;
            }

            won++;
            Assert.InRange(report.AttackerLosses, 0, 40);
            Assert.Equal(40, report.DefenderLosses);
            Assert.Equal(1, x.W.Armies.Count);
            Assert.True(x.W.Armies.Contains(a));
        }

        // Measured: 20 of 40 (a Стычка of three rolls, the defender at his capital with Дух 10 against 8).
        Assert.True(won * 100 >= Seeds * 40, "5000 beat 40 in only " + won + " of " + Seeds + " battles");
    }

    [Fact]
    public void ArmyAi_RaisesTheRecoveredLevy_EvenWithARemnantInTheField()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        x.Army(x.B, x.B1, 20);
        new ArmyAi(TestPaths.Balance, R).Plan(x.W, x.B);

        // B's levy is 600 with 20 in the field: 580 ≥ 50 % at home → the banners are raised again.
        int armies = 0;
        foreach (ArmyId id in x.W.Armies)
        {
            armies += x.W.Armies.Get(id).Owner == x.B ? 1 : 0;
        }

        Assert.True(armies > 1);
        Assert.InRange(x.W.Rulers.Get(x.B).RaisedLevy, 598, 600);
    }

    [Fact]
    public void Refuge_NeutralGroundIsFriendly_EnemyGroundIsNot()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        CharacterId c = x.W.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("test.neutral"),
            Birth = GameDate.FromYmd(830, 1, 1),
            Faith = WarWorld.ChrUnited,
            Flags = CharacterFlags.Ruler,
            Health = Fx16.FromInt(7),
        });
        x.W.RebuildIndexes();
        x.W.SetTitleHolder(x.W.Counties.Get(x.A2).Title, c);

        Assert.True(WarQueries.IsFriendly(x.W, x.B, x.A2));
        Assert.False(WarQueries.IsFriendly(x.W, x.B, x.A1));
        Assert.True(WarQueries.IsFriendly(x.W, x.B, x.B2));
    }
}
