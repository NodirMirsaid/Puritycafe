using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>Declaration, levy, march, battle, siege, peace and cleanup on the hand-built <see cref="WarWorld"/>.</summary>
public class WarFlowTests
{
    private static WarRules R => WarWorld.Rules;

    private static void NoWarViolations(World w)
    {
        List<InvariantViolation> v = WorldInvariants.Check(w);
        Assert.DoesNotContain(v, x => x.Code == InvariantCodes.War || x.Code == InvariantCodes.DeadLink);
    }

    [Fact]
    public void Declare_RulesOfTheRightOfTheSword()
    {
        var x = WarWorld.Build();

        // De jure: A holds the kingdom de jure above B1. Holy war: DB held by a norse ruler bordering A.
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.DeJure, x.TB1, out CharacterId d1));
        Assert.Equal(x.B, d1);
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.HolyWar, x.DB, out CharacterId d2));
        Assert.Equal(x.B, d2);

        // B has no de jure title above A1; claim and conquest need a claim or a custom; own county is not a target.
        Assert.NotNull(WarDiplomacy.CheckDeclare(x.W, R, x.B, CasusBelli.DeJure, x.TA1, out _));
        Assert.Contains("no claim", WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Claim, x.TB1, out _));
        Assert.NotNull(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Conquest, x.KB, out _));
        Assert.NotNull(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.DeJure, x.TA1, out _));

        // Same faith family: no holy war.
        x.W.Characters.Get(x.B).Faith = WarWorld.ChrUnited;
        Assert.NotNull(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.HolyWar, x.DB, out _));
    }

    [Fact]
    public void Declare_PaysCost_RecordsGoalAndStrength_ThenRefusesSecondWar()
    {
        var x = WarWorld.Build();
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.HolyWar, x.DB, out CharacterId def));
        WarId war = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.A, CasusBelli.HolyWar, x.DB, def);

        // Holy war: 200 piety (05 §15.5); goal = both counties of DB; strength A = 600 levy + 200 heavy cavalry, B = 600.
        Assert.Equal(Fx.FromInt(100), x.W.Rulers.Get(x.A).Piety);
        Assert.Equal(2, WarDiplomacy.TargetCount(x.W, war));
        Assert.True(WarDiplomacy.IsTarget(x.W, war, x.B1) && WarDiplomacy.IsTarget(x.W, war, x.B2));
        Assert.Equal(800, x.W.Wars.Wars.Get(war).AttackerStrength);
        Assert.Equal(600, x.W.Wars.Wars.Get(war).DefenderStrength);
        Assert.Equal(WarSide.Attacker, x.W.Wars.DirectSide(war, x.A));
        Assert.Equal(WarSide.Defender, WarQueries.SideOf(x.W, war, x.B));
        Assert.Contains("already at war", WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.DeJure, x.TB1, out _));
        NoWarViolations(x.W);
    }

    [Fact]
    public void Levy_Formula_DevelopmentControlAndVassalShare()
    {
        var x = WarWorld.Build();

        // Two castles: 2 × 300 × 1 × (1 + 0) × 1 = 600.
        Assert.Equal(600, Mobilization.RealmLevyMen(x.W, TestPaths.Balance, R, x.A));

        // Development 20, control 50 at A1: 300 × 1,2 × 0,5 = 180 → 180 + 300 = 480.
        x.W.Counties.Get(x.A1).Development = 20;
        x.W.Counties.Get(x.A1).Control = 50;
        Assert.Equal(180, WarMath.CountyLevy(x.W, TestPaths.Balance, R, x.A1).RoundToInt());
        Assert.Equal(480, Mobilization.RealmLevyMen(x.W, TestPaths.Balance, R, x.A));

        // A2 granted to the knight as a vassal under «Равновесие»: 180 + 300 × 0,25 = 255; «Знамёна» 0,40 → 300.
        x.W.SetTitleHolder(x.W.Counties.Get(x.A2).Title, x.Knight);
        x.W.EnsureRuler(x.Knight);
        Assert.Equal(255, Mobilization.RealmLevyMen(x.W, TestPaths.Balance, R, x.A));
        x.W.Rulers.Get(x.A).TaxLevel = VassalContract.Banners;
        Assert.Equal(300, Mobilization.RealmLevyMen(x.W, TestPaths.Balance, R, x.A));
    }

    [Fact]
    public void Raise_FormsArmiesAtMusterPoints_WithDelayAndUpkeepBase()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        int formed = Mobilization.Raise(x.W, TestPaths.Balance, R, x.A);

        // 23 §2.5: one muster point — the capital A1; the levy of both counties gathers there as cards that come on their
        // own day (7…40 days by the road) and are not yet in the counters. 23 §10.1: the men-at-arms are free at once, as
        // an army of their own, and the called levy is a «Подмога» that follows them.
        Assert.Equal(1, formed);
        var ids = new List<ArmyId>();
        var armies = new List<ArmyRow>();
        foreach (ArmyId id in x.W.Armies)
        {
            ids.Add(id);
            armies.Add(x.W.Armies.Get(id));
        }

        Assert.Equal(2, armies.Count);
        int called = armies[0].State == ArmyState.Mustering ? 0 : 1;
        int court = 1 - called;
        Assert.All(armies, a => Assert.Equal(x.A1, a.Location));
        Assert.Equal(0, armies[called].LevyMen);
        Assert.Equal(0, armies[called].Men);
        Assert.Equal(600, ArmyUnits.PendingMen(x.W, ids[called], UnitClass.Levy));
        Assert.Equal(ArmyState.Mustering, armies[called].State);
        Assert.True((armies[called].Flags & ArmyFlags.Relief) != 0 && armies[called].Order == ArmyOrder.Follow && armies[called].OrderArmy == ids[court]);
        Assert.InRange(armies[called].ReadyOn.Days - x.W.Date.Days, R.Catalog.ReadyDaysMin, R.Catalog.ReadyDaysMax);
        Assert.Equal(200, armies[court].HeavyCavalry);
        Assert.Equal(200, armies[court].Men);
        Assert.Equal(ArmyState.Idle, armies[court].State);

        // Best martial commands first: the king (10) leads the men-at-arms, then the knight (5) the called levy.
        Assert.Equal(x.A, armies[court].Commander);
        Assert.Equal(x.Knight, armies[called].Commander);
        Assert.Equal(600, x.W.Rulers.Get(x.A).RaisedLevy);
        Assert.Equal(0, Mobilization.AvailableLevy(x.W, TestPaths.Balance, R, x.A));

        // The cards come: the counters fill.
        x.W.Date = armies[called].ReadyOn;
        ArmyUnits.Daily(x.W, R);
        Assert.Equal(600, x.W.Armies.Get(ids[called]).LevyMen);
        Assert.Equal(600, x.W.Armies.Get(ids[called]).Men);
        Assert.Equal(200, x.W.Armies.Get(ids[court]).Men);
        Assert.Equal(600, x.W.Rulers.Get(x.A).RaisedLevy);
        NoWarViolations(x.W);
    }

    [Fact]
    public void March_TravelDays_RiverFlag_AndArrival()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        ArmyId id = x.Army(x.A, x.A1, 1000);
        var sys = new WarSystem(TestPaths.Balance);
        ref ArmyRow a = ref x.W.Armies.Get(id);
        ArmyAi.Order(ref a, ArmyOrder.Move, x.B1, ArmyId.None);

        // A1 → A2: 6 days; A2 → B1 across the river: 6 more.
        for (int day = 1; day <= 6; day++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            sys.MarchOne(x.W, id);
        }

        Assert.Equal(x.A2, x.W.Armies.Get(id).Location);
        for (int day = 7; day <= 12; day++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            sys.MarchOne(x.W, id);
        }

        ArmyRow arrived = x.W.Armies.Get(id);
        Assert.Equal(x.B1, arrived.Location);
        Assert.True(arrived.StepRiver);
        Assert.Equal(x.W.Date, arrived.ArrivedOn);
        Assert.Equal(ArmyOrder.None, arrived.Order);
        Assert.Equal(ArmyState.Idle, arrived.State);

        // B1 → B2 is broken ground with a road: 8 × 0,9 = 7,2 → 8 daily steps.
        ref ArmyRow b = ref x.W.Armies.Get(id);
        ArmyAi.Order(ref b, ArmyOrder.Move, x.B2, ArmyId.None);
        for (int day = 1; day <= 7; day++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            sys.MarchOne(x.W, id);
        }

        Assert.Equal(x.B1, x.W.Armies.Get(id).Location);
        x.W.Date = x.W.Date.AddDays(1);
        sys.MarchOne(x.W, id);
        Assert.Equal(x.B2, x.W.Armies.Get(id).Location);
    }

    [Fact]
    public void Forecast_OfTheLine_NumbersAndTheFord()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        x.Army(x.A, x.B1, 2000);
        x.Army(x.B, x.B1, 1000);
        var att = new BattleSide();
        var def = new BattleSide();
        Battles.Gather(x.W, R, war, WarSide.Attacker, x.B1, false, att);
        Battles.Gather(x.W, R, war, WarSide.Defender, x.B1, false, def);

        // 22 §4.4: twice the men of the same kind is «Числом» for the attacker, the mirror is the other way round. The
        // defender stands at his capital (Дух +2, 22 §4.9), so the meeting is near even, not a walk-over.
        Fx chance = MK.Sim.Views.WarViews.WarForecasts.Line(x.W, R, war, x.B1, att, def, WarSide.Defender).Chance;
        Fx mirror = MK.Sim.Views.WarViews.WarForecasts.Line(x.W, R, war, x.B1, def, att, WarSide.Attacker).Chance;
        Assert.InRange(chance, Fx.FromRatio(35, 100), Fx.FromRatio(65, 100));
        Assert.InRange(mirror, Fx.FromRatio(15, 100), Fx.FromRatio(35, 100));
        Assert.True(chance > mirror + Fx.FromRatio(10, 100), "twice the men gave no edge");

        // The walls and the works of the field are not in this package (22 §6): the fort of the county adds nothing yet.
        // A river crossed into the battle is the tile «Брод» of the field, not a number of the side.
        LineSetup dry = LineWorld.Build(x.W, R, war, x.B1, att, def, DiceKey.Sandbox(1, 1), -1, false);
        LineSetup wet = LineWorld.Build(x.W, R, war, x.B1, att, def, DiceKey.Sandbox(1, 1), -1, true);
        Assert.Equal(dry.A.MoraleStart, wet.A.MoraleStart);
        Assert.Equal(dry.State.Columns, wet.State.Columns);
    }

    [Fact]
    public void Battle_CasualtiesScoreRetreat_AndDeterminism()
    {
        BattleReport Run(out WarWorld x, out WarId war)
        {
            x = WarWorld.Build();
            war = x.DeclareDeJure();
            x.Army(x.A, x.B1, 3000, 200, x.A);
            x.Army(x.B, x.B1, 1000, 0, x.B);
            var deaths = new List<CharacterId>();
            return Battles.Fight(x.W, TestPaths.Balance, R, war, x.B1, deaths)!;
        }

        BattleReport r1 = Run(out WarWorld w1, out WarId war1);
        BattleReport r2 = Run(out _, out _);
        Assert.Equal(r1.AttackerWon, r2.AttackerWon);
        Assert.Equal(r1.AttackerLosses, r2.AttackerLosses);
        Assert.Equal(r1.DefenderLosses, r2.DefenderLosses);

        // Losses inside the corridors of 19 §5.8 (the winner never loses more than the beaten side).
        int winnerMen = r1.AttackerWon ? r1.AttackerMen : r1.DefenderMen;
        int loserMen = r1.AttackerWon ? r1.DefenderMen : r1.AttackerMen;
        int winnerLoss = r1.AttackerWon ? r1.AttackerLosses : r1.DefenderLosses;
        int loserLoss = r1.AttackerWon ? r1.DefenderLosses : r1.AttackerLosses;
        Assert.InRange(winnerLoss, 0, Math.Min(loserLoss, (winnerMen * 20 / 100) + 1));
        Assert.InRange(loserLoss, (loserMen * 20 / 100) - 1, loserMen);
        Assert.InRange(r1.Score, Fx.Zero, Fx.FromInt(25));
        Assert.Equal(LineAftermath.Days(R.Attacks, r1.Chance, r1.Line!.Skirmish), r1.Days);
        Assert.NotNull(r1.Line);
        Assert.InRange(r1.Line!.Rounds.Count, 1, 3);

        // Losses are recorded at the owners: levy lost + scattered = levy losses; the loser retreats or is gone.
        World w = w1.W;
        ref WarRow row = ref w.Wars.Wars.Get(war1);
        Assert.Equal(r1.Score, r1.AttackerWon ? row.AttackerBattleScore : row.DefenderBattleScore);
        CharacterId loser = r1.AttackerWon ? w1.B : w1.A;
        foreach (ArmyId id in w.Armies)
        {
            ArmyRow a = w.Armies.Get(id);
            Assert.Equal(a.LevyMen + a.MenAtArms, a.Men);
            if (a.Owner == loser)
            {
                Assert.Equal(ArmyState.Retreating, a.State);
            }

            Assert.Equal(w.Date.AddDays(r1.Days), a.BusyUntil);
        }

        ref RulerRow lr = ref w.Rulers.Get(loser);
        Assert.True(lr.LevyLost + lr.LevyScattered > 0);
        NoWarViolations(w);
    }

    [Fact]
    public void Siege_Level1_2000Men_FallsOnDay32_WithLootAndScore()
    {
        var x = WarWorld.Build();

        // A player besieger: since 16 §2.6.3 the fork comes at U ≥ 1, and an AI would storm at half progress.
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        WarId war = x.DeclareDeJure();
        ArmyId id = x.Army(x.A, x.B1, 2000);
        ref ArmyRow a = ref x.W.Armies.Get(id);
        ArmyAi.Order(ref a, ArmyOrder.Siege, x.B1, ArmyId.None);
        Fx goldBefore = x.W.Rulers.Get(x.A).Gold;
        Fx income = EconomyMath.CountyIncome(x.W, TestPaths.Balance, x.B1);

        // 45 × 1 × √(1000/2000) = 31,82 days → falls on day 32.
        int day = 0;
        bool fell = false;
        while (!fell && day < 100)
        {
            day++;
            x.W.Date = x.W.Date.AddDays(1);
            fell = Sieges.Advance(x.W, TestPaths.Balance, R, war, WarSide.Attacker, x.B1);
        }

        Assert.Equal(32, day);
        CountyWarRow cw = x.W.Wars.PeekCounty(x.B1.Index);
        Assert.Equal(x.A, cw.Occupier);
        Assert.Equal(war, cw.OccupiedIn);
        Assert.Equal(goldBefore + (income * 2), x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(WarSide.Attacker, WarQueries.ControllerSide(x.W, war, x.B1));

        // The single goal county: 40 % (05 §14.8).
        Assert.Equal(Fx.FromInt(40), WarDiplomacy.Score(x.W, R, war));
        NoWarViolations(x.W);
    }

    [Fact]
    public void Siege_BelowGarrisonMinimum_DoesNotProgress()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        ArmyId id = x.Army(x.A, x.B1, 299);
        ref ArmyRow a = ref x.W.Armies.Get(id);
        ArmyAi.Order(ref a, ArmyOrder.Siege, x.B1, ArmyId.None);

        // Garrison 200 × 1,5 = 300 > 299.
        x.W.Date = x.W.Date.AddDays(1);
        Assert.False(Sieges.Advance(x.W, TestPaths.Balance, R, war, WarSide.Attacker, x.B1));
        Assert.Equal(Fx.Zero, x.W.Wars.PeekCounty(x.B1.Index).SiegeProgress);
    }

    [Fact]
    public void Siege_Fork_AiAssaults_PlayerDecidesByCommand()
    {
        // Walls 2 → garrison 400; 2000 ≥ 400 × 3: the AI storms at half progress (day 32 of 63,6).
        var x = WarWorld.Build();
        x.W.Counties.Get(x.B1).FortLevel = 2;
        WarId war = x.DeclareDeJure();
        ArmyId id = x.Army(x.A, x.B1, 2000);
        ref ArmyRow a = ref x.W.Armies.Get(id);
        ArmyAi.Order(ref a, ArmyOrder.Siege, x.B1, ArmyId.None);
        int day = 0;
        bool fell = false;
        while (!fell && day < 100)
        {
            day++;
            x.W.Date = x.W.Date.AddDays(1);
            fell = Sieges.Advance(x.W, TestPaths.Balance, R, war, WarSide.Attacker, x.B1);
        }

        Assert.Equal(32, day);
        Assert.Equal(x.A, x.W.Wars.PeekCounty(x.B1.Index).Occupier);
        int men = x.W.Armies.Get(id).Men;
        Assert.InRange(men, 2000 - 700, 2000 - 400);

        // The same siege by a player: the fork waits for a decision; a bribe needs 25 × 2 × 0 + 50 = 50 gold.
        var y = WarWorld.Build();
        y.W.Counties.Get(y.B1).FortLevel = 2;
        y.W.Characters.Get(y.A).Flags |= CharacterFlags.Player;
        WarId war2 = y.DeclareDeJure();
        ArmyId id2 = y.Army(y.A, y.B1, 1000);
        ref ArmyRow a2 = ref y.W.Armies.Get(id2);
        ArmyAi.Order(ref a2, ArmyOrder.Siege, y.B1, ArmyId.None);
        for (int d = 0; d < 46; d++)
        {
            y.W.Date = y.W.Date.AddDays(1);
            Sieges.Advance(y.W, TestPaths.Balance, R, war2, WarSide.Attacker, y.B1);
        }

        CountyWarRow cw = y.W.Wars.PeekCounty(y.B1.Index);
        Assert.True(cw.ForkReached);
        Assert.False(cw.ForkResolved);
        // 1000 men against garrison × 3 — the garrison left after a breach (16 §2.6.2), if one opened at 50 %.
        if (1000 < 3 * Sieges.EffectiveGarrison(y.W, R, y.B1))
        {
            Assert.Contains("assault", Sieges.CheckDecision(y.W, R, y.A, y.B1, SiegeChoice.Assault));
        }
        else
        {
            Assert.True(cw.Breach);
            Assert.Null(Sieges.CheckDecision(y.W, R, y.A, y.B1, SiegeChoice.Assault));
        }

        Assert.Null(Sieges.CheckDecision(y.W, R, y.A, y.B1, SiegeChoice.Bribe));
        Assert.NotNull(Sieges.CheckDecision(y.W, R, y.B, y.B1, SiegeChoice.Wait));
        Fx gold = y.W.Rulers.Get(y.A).Gold;
        Fx progress = cw.SiegeProgress;
        Fx loot = EconomyMath.CountyIncome(y.W, TestPaths.Balance, y.B1) * 2;
        bool taken = Sieges.Decide(y.W, TestPaths.Balance, R, y.B1, SiegeChoice.Bribe);
        Assert.Equal(gold - Fx.FromInt(50) + (taken ? loot : Fx.Zero), y.W.Rulers.Get(y.A).Gold);
        if (taken)
        {
            Assert.Equal(y.A, y.W.Wars.PeekCounty(y.B1.Index).Occupier);
        }
        else
        {
            Assert.Equal(progress - Fx.FromRatio(20, 100), y.W.Wars.PeekCounty(y.B1.Index).SiegeProgress);
            Assert.True(y.W.Wars.PeekCounty(y.B1.Index).ForkResolved);
        }
    }

    [Fact]
    public void Peace_Enforced_TransfersGoal_TruceAndDisband()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        x.Army(x.A, x.A1, 500);
        ref CountyWarRow cw = ref x.W.Wars.County(x.B1.Index);
        cw.Occupier = x.A;
        cw.OccupiedIn = war;

        // 40 % from the goal county: too little to demand (≥ 50); with 60 battle points = 100 %: enforced.
        Assert.Contains("below", WarDiplomacy.CheckOffer(x.W, R, x.A, war, PeaceKind.Demand));
        x.W.Wars.Wars.Get(war).AttackerBattleScore = Fx.FromInt(60);
        Assert.Null(WarDiplomacy.CheckOffer(x.W, R, x.A, war, PeaceKind.Demand));
        WarDiplomacy.MakePeace(x.W, TestPaths.Balance, R, war, WarOutcome.AttackerWon);

        Assert.Equal(x.A, x.W.Titles.Get(x.TB1).Holder);
        Assert.Equal(CountyTenure.Direct, x.W.Counties.Get(x.B1).Tenure);
        Assert.True(x.W.Counties.Get(x.B1).Control <= 25);
        Assert.Equal(0, x.W.Wars.Wars.Count);
        Assert.Empty(x.W.Wars.Participants);
        Assert.Empty(x.W.Wars.Targets);
        Assert.True(x.W.Wars.PeekCounty(x.B1.Index).IsEmpty);
        Assert.Equal(0, x.W.Armies.Count);
        Assert.Equal(0, x.W.Rulers.Get(x.A).RaisedLevy);
        Assert.True(x.W.Wars.HasTruce(x.A, x.B, x.W.Date.AddYears(5).AddDays(-1)));
        Assert.False(x.W.Wars.HasTruce(x.A, x.B, x.W.Date.AddYears(5)));
        Assert.Contains("truce", WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.HolyWar, x.DB, out _));
        Assert.Equal(x.KB, x.W.Characters.Get(x.B).PrimaryTitle);
        NoWarViolations(x.W);
    }

    [Fact]
    public void Peace_AttackerDefeat_PaysTheCostAgain_AndRansom()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        Assert.Equal(Fx.FromInt(200), x.W.Rulers.Get(x.A).Prestige);

        // The defender holds the attacker: +50; A pays 12 × МД12 20 × king 1,0 × ruler 1,0 = 240.
        Battles.Capture(x.W, R, war, x.A, x.B);
        Assert.Equal(Fx.FromInt(50), WarDiplomacy.Parts(x.W, R, war, WarSide.Defender).Prisoners);
        x.W.Rulers.Get(x.A).Md12 = Fx.FromInt(20);
        Fx goldA = x.W.Rulers.Get(x.A).Gold;
        Fx goldB = x.W.Rulers.Get(x.B).Gold;
        WarDiplomacy.MakePeace(x.W, TestPaths.Balance, R, war, WarOutcome.DefenderWon);

        Assert.Equal(Fx.FromInt(100), x.W.Rulers.Get(x.A).Prestige);
        Assert.Equal(goldA - Fx.FromInt(240), x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(goldB + Fx.FromInt(240), x.W.Rulers.Get(x.B).Gold);
        Assert.Equal((CharacterFlags)0, x.W.Characters.Get(x.A).Flags & CharacterFlags.Prisoner);
        Assert.Empty(x.W.Wars.Prisoners);
        Assert.Equal(x.B, x.W.Titles.Get(x.TB1).Holder);
    }

    [Fact]
    public void AiAcceptance_WhitePeace_And_Exhaustion()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();

        // A white peace offered by the defender at score 0: the AI attacker accepts (0 + exhaustion ≥ 0).
        Assert.Null(WarDiplomacy.CheckOffer(x.W, R, x.B, war, PeaceKind.White));

        // Defender leads by 30: the AI defender refuses A's white peace (A's score −30 + exhaustion 0 < 0),
        // while the AI attacker accepts B's (B's score 30 + 0 ≥ 0).
        x.W.Wars.Wars.Get(war).DefenderBattleScore = Fx.FromInt(30);
        Assert.NotNull(WarDiplomacy.CheckOffer(x.W, R, x.A, war, PeaceKind.White));
        Assert.Null(WarDiplomacy.CheckOffer(x.W, R, x.B, war, PeaceKind.White));

        // Exhaustion: +1 per month, capped at 25.
        x.W.Date = x.W.Date.AddDays(30 * 10);
        Assert.Equal(Fx.FromInt(10), WarDiplomacy.Exhaustion(x.W, R, war));
        x.W.Date = x.W.Date.AddDays(30 * 40);
        Assert.Equal(Fx.FromInt(25), WarDiplomacy.Exhaustion(x.W, R, war));

        // A concession is always accepted; an outsider cannot offer.
        Assert.Null(WarDiplomacy.CheckOffer(x.W, R, x.A, war, PeaceKind.Concede));
        Assert.NotNull(WarDiplomacy.CheckOffer(x.W, R, x.Knight, war, PeaceKind.White));
    }

    [Fact]
    public void Cleanup_DeadLeaderWithoutSuccessor_InvalidatesWar_AndDisbands()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        x.Army(x.B, x.B1, 500);
        x.Army(x.A, x.A1, 500);
        LifeRules.Kill(x.W, x.B, x.W.Date, LifeEventKind.Death, null);
        var sys = new WarSystem(TestPaths.Balance);
        sys.Clean(x.W);

        Assert.False(x.W.Wars.Wars.Contains(war));
        Assert.Equal(0, x.W.Armies.Count);
        Assert.False(x.W.Wars.HasTruce(x.A, x.B, x.W.Date));
        NoWarViolations(x.W);
    }

    [Fact]
    public void Invariants_DetectOccupationOutsideWar_AndBadArmyMen()
    {
        var x = WarWorld.Build();
        ref CountyWarRow cw = ref x.W.Wars.County(x.B1.Index);
        cw.Occupier = x.A;
        cw.OccupiedIn = new WarId(0, 1);
        ArmyId id = x.Army(x.A, x.A1, 100);
        x.W.Armies.Get(id).Men = 150;
        List<InvariantViolation> v = WorldInvariants.Check(x.W);
        Assert.Equal(2, v.Count(e => e.Code == InvariantCodes.War));
    }

    [Fact]
    public void Attrition_And_MonthlyRecovery()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();

        // 6000 men in A1 in January: limit (2000 + 0) × 0,5 = 1000; excess 5 → 10 steps → 20 %: 1200 lost.
        ArmyId id = x.Army(x.A, x.A1, 6000);
        x.W.Date = GameDate.FromYmd(868, 1, 1);
        var sys = new WarSystem(TestPaths.Balance);
        sys.Attrition(x.W);
        Assert.Equal(4800, x.W.Armies.Get(id).Men);
        Assert.Equal(1200, x.W.Rulers.Get(x.A).LevyLost);
        Assert.Equal(Fx16.FromRatio(1000, 6000), x.W.Armies.Get(id).Supply);

        // Recovery: +10 % of the full levy (600) a month → 60.
        sys.Recover(x.W);
        Assert.Equal(1140, x.W.Rulers.Get(x.A).LevyLost);

        // Men-at-arms: 2 regiments × 100, +10 % = 20 a month.
        x.W.Rulers.Get(x.A).SetLost(RegimentKind.HeavyCavalry, 50);
        sys.Recover(x.W);
        Assert.Equal(30, x.W.Rulers.Get(x.A).GetLost(RegimentKind.HeavyCavalry));
    }
}
