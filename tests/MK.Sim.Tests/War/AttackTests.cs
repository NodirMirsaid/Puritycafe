using MK.Sim.Life;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>play/sim-attacks (16 §2) on the [ИГРА] test realms: raids, the alert ladder, local levy, battles by phases, peace, prisoners, sieges.</summary>
public class AttackTests
{
    private static WarRules R => WarWorld.Rules;

    private static AttackRules Atk => R.Attacks;

    private static WarExt Logic(WarWorld x) => WarExt.Of(x.W, TestPaths.Balance, R);

    // B (Norse) raids A's county A2 from B1; B is flagged a player so that no AI packs up early or asks for silver.
    private static (WarWorld X, ArmyId Army) RaidAtA2(int men = 400, RaidIntent intent = RaidIntent.Plunder, CountyId at = default)
    {
        var x = WarWorld.Build();
        x.W.Characters.Get(x.B).Flags |= CharacterFlags.Player;
        ref CountyRow c = ref x.W.Counties.Get(x.A2);
        c.Development = 20;
        c.Control = 100;
        ArmyId army = x.Army(x.B, at.IsNone ? x.A2 : at, men);
        x.W.Wars.Ext.Raids.Add(new RaidRow { Army = army, Raider = x.B, Target = x.A2, Home = x.B1, Phase = RaidPhase.Out, Began = x.W.Date, Intent = intent });
        return (x, army);
    }

    private static void Besiege(WarWorld x, ArmyId army, CountyId at)
    {
        ref ArmyRow a = ref x.W.Armies.Get(army);
        ArmyAi.Order(ref a, ArmyOrder.Siege, at, ArmyId.None);
    }

    private static RaidRow Raid(WarWorld x) => x.W.Wars.Ext.Raids[0];

    // Ages the raid past the «Слух» days (V-07): from then on it can be «Замечены» by distance.
    private static void PastRumor(WarWorld x)
    {
        RaidRow r = x.W.Wars.Ext.Raids[0];
        r.Began = r.Began.AddDays(-Atk.RumorDays);
        x.W.Wars.Ext.Raids[0] = r;
    }

    private static void Day(WarWorld x)
    {
        x.W.Date = x.W.Date.AddDays(1);
        Logic(x).RaidDaily(x.W);
    }

    private static int Count(WarWorld x, WarEventKind kind)
    {
        int n = 0;
        foreach (WarEvent e in x.W.Wars.Log.Events)
        {
            n += e.Kind == kind ? 1 : 0;
        }

        return n;
    }

    [Fact]
    public void Plunder_TakesTheLootOverItsDays_PacksThreeDays_AndCountsTheDamageOnce()
    {
        (WarWorld x, _) = RaidAtA2();
        Logic(x).RaidDaily(x.W);
        Assert.Equal(RaidPhase.Pillaging, Raid(x).Phase);
        Assert.Equal(AlertStage.Pillaging, Raid(x).Stage);
        Fx countyLoot = Raid(x).CountyLoot;
        Assert.True(countyLoot > Fx.Zero);
        Assert.Equal(Atk.Intent(RaidIntent.Plunder).Days, Raid(x).PillageDays);

        for (int d = 0; d < 60 && Raid(x).Phase == RaidPhase.Pillaging; d++)
        {
            Day(x);
        }

        // «Сбор обоза» (16 §2.2.1): three days more in the county before the raid can leave.
        Assert.Equal(RaidPhase.Packing, Raid(x).Phase);
        Assert.Equal(countyLoot, Raid(x).LootHere);
        GameDate packed = x.W.Date;
        Assert.Equal(packed.AddDays(Atk.PackDays), Raid(x).Until);
        for (int d = 1; d < Atk.PackDays; d++)
        {
            Day(x);
            Assert.Equal(0, Count(x, WarEventKind.RaidPillaged));
        }

        Day(x);
        Assert.Equal(1, Count(x, WarEventKind.RaidPillaged));
        Assert.Equal(countyLoot, Raid(x).Loot);

        // Development lost is the intent's total (not the base plus the intent); control loses the base.
        Assert.Equal(20 - Atk.Intent(RaidIntent.Plunder).Development, x.W.Counties.Get(x.A2).Development);
        Assert.Equal(100 - R.Ext.RaidControlLoss - Atk.Intent(RaidIntent.Plunder).Control, x.W.Counties.Get(x.A2).Control);

        // «Гарь» for the map, works stalled for the intent's days.
        List<BurntView> burnt = WarThreats.Burnt(x.W);
        Assert.Single(burnt);
        Assert.Equal(x.A2, burnt[0].County);
        Assert.True(burnt[0].Fresh);
        Assert.Equal("гарь", burnt[0].LabelRu);
        Assert.Equal(Atk.Intent(RaidIntent.Plunder).Development, burnt[0].Development);
    }

    [Fact]
    public void Ravage_LosesMoreLand_ButTakesLessLoot()
    {
        (WarWorld p, _) = RaidAtA2();
        (WarWorld r, _) = RaidAtA2(intent: RaidIntent.Ravage);
        Logic(p).RaidDaily(p.W);
        Logic(r).RaidDaily(r.W);
        Assert.True(Raid(r).CountyLoot <= Raid(p).CountyLoot);
        for (int d = 0; d < 60 && Raid(r).Phase != RaidPhase.Home && Count(r, WarEventKind.RaidPillaged) == 0; d++)
        {
            Day(r);
        }

        Assert.Equal(20 - Atk.Intent(RaidIntent.Ravage).Development, r.W.Counties.Get(r.A2).Development);
        Assert.Equal(100 - R.Ext.RaidControlLoss - Atk.Intent(RaidIntent.Ravage).Control, r.W.Counties.Get(r.A2).Control);
    }

    [Fact]
    public void Flight_LeavesHalfOfTheCountysLoot_AndDamagesInProportion()
    {
        (WarWorld x, ArmyId army) = RaidAtA2();
        Logic(x).RaidDaily(x.W);
        for (int d = 0; d < 10; d++)
        {
            Day(x);
        }

        Fx here = Raid(x).LootHere;
        Assert.True(here > Fx.Zero && here < Raid(x).CountyLoot);
        int done = Raid(x).PillageDone;
        x.W.Armies.Get(army).NextCounty = x.B1;
        Day(x);
        Assert.Equal(here * (Fx.One - Atk.FleeLoss), Raid(x).Loot);
        int lost = (Fx.FromInt(Atk.Intent(RaidIntent.Plunder).Development) * Fx.FromRatio(done, Raid(x).PillageDays + 0)).FloorToInt();
        Assert.Equal(20 - lost, x.W.Counties.Get(x.A2).Development);
    }

    [Fact]
    public void AlertLadder_RumorSpottedPillaging_AsWorldEvents_AndAView()
    {
        (WarWorld x, ArmyId army) = RaidAtA2(men: 437, at: default);
        x.W.Armies.Get(army).Location = x.B2;
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;

        Logic(x).RaidDaily(x.W);
        Assert.Equal(AlertStage.Rumor, Raid(x).Stage);
        Assert.Equal(1, Count(x, WarEventKind.RaidRumor));
        List<AlertView> alerts = WarThreats.Alerts(x.W, x.A);
        Assert.Single(alerts);
        Assert.Equal("Слух", alerts[0].LabelRu);
        Assert.True(alerts[0].Location.IsNone);
        Assert.Equal(400, alerts[0].Men);
        Assert.Empty(WarThreats.Alerts(x.W, x.B));

        x.W.Armies.Get(army).Location = x.B1;
        Day(x);

        // V-07 (play/fix): a raid next to the realm is still a «Слух» for its first days.
        Assert.True(Atk.RumorDays > 0);
        Assert.Equal(AlertStage.Rumor, Raid(x).Stage);
        PastRumor(x);
        Day(x);
        Assert.Equal(AlertStage.Spotted, Raid(x).Stage);
        Assert.Equal(1, Count(x, WarEventKind.RaidSpotted));
        alerts = WarThreats.Alerts(x.W, x.A);
        Assert.Equal("Замечены", alerts[0].LabelRu);
        Assert.Equal(x.B1, alerts[0].Location);
        Assert.Equal(437, alerts[0].Men);

        // «Успеете / не успеете»: the forecast is a pure function and agrees with its own numbers.
        RaidEtaView eta = WarForecasts.RaidEta(x.W, TestPaths.Balance, x.A, army)!.Value;
        Assert.True(eta.RaidArrives > 0 && eta.RaidLeaves > eta.RaidArrives);
        Assert.True(eta.LevyMen > 0);
        Assert.Equal(eta.LevyDays <= eta.RaidLeaves, eta.InTime);
        Assert.Contains("успеете", eta.LabelRu, StringComparison.Ordinal);

        x.W.Armies.Get(army).Location = x.A2;
        Day(x);
        Assert.Equal(AlertStage.Pillaging, Raid(x).Stage);
        Assert.Equal("Грабят", WarThreats.Alerts(x.W, x.A)[0].LabelRu);
    }

    [Fact]
    public void LocalLevy_Command37_NeedsAThreat_RaisesOnce()
    {
        (WarWorld x, ArmyId army) = RaidAtA2();
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        x.W.Armies.Get(army).Location = x.B1;
        var cmd = new RaiseLocalLevyCommand(x.A, x.A2);

        // Not spotted yet: in peace the command would raise «Стража края» of the shire (19 §10.6), not the levy of the
        // land against raiders; at war there is no guard and the levy needs a threat.
        Assert.Null(cmd.Validate(x.W, TestPaths.Balance));
        x.DeclareDeJure();
        Assert.NotNull(cmd.Validate(x.W, TestPaths.Balance));
        PastRumor(x);
        Logic(x).RaidDaily(x.W);
        Assert.Equal(AlertStage.Spotted, Raid(x).Stage);

        Assert.NotNull(new RaiseLocalLevyCommand(x.A, x.B1).Validate(x.W, TestPaths.Balance));
        int expected = Logic(x).LocalLevyMen(x.W, x.A, x.A2, out int days);
        Assert.True(expected > 0 && days == Atk.LocalLevyHomeDays && days <= Atk.LocalLevyDaysMax); // 23 §2.8: the card of the county itself stands first
        Assert.Null(cmd.Validate(x.W, TestPaths.Balance));
        cmd.Apply(x.W, TestPaths.Balance);
        Assert.Single(x.W.Wars.Ext.Attack.LocalLevies);
        ArmyId levy = x.W.Wars.Ext.Attack.LocalLevies[0].Army;
        Assert.Equal(x.A2, x.W.Armies.Get(levy).Location);
        Assert.Equal(expected, x.W.Armies.Get(levy).Men + ArmyUnits.PendingMen(x.W, levy, -1));
        Assert.True(x.W.Wars.Ext.IsAutonomous(levy));
        Assert.Equal(1, Count(x, WarEventKind.LocalLevyRaised));
        Assert.NotNull(cmd.Validate(x.W, TestPaths.Balance));
    }

    // A battle of the table: A (the player) meets the raid of B at A2 with «Все мои».
    private static (WarWorld X, int Id, List<CharacterId> Deaths) TableBattle(int men = 1200, int raidMen = 400, int step = -1)
    {
        (WarWorld x, _) = RaidAtA2(raidMen);
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        Logic(x).RaidDaily(x.W);
        x.W.Characters.Get(x.B).Flags &= ~CharacterFlags.Player; // the raider fights as the AI
        x.W.Wars.Ext.Attack.SetCardMode(x.A, "all"); // a small battle goes to the table only with «Все мои» (19 §5.1)
        if (step >= 0)
        {
            new SetBattleStepCommand(x.A, step).Apply(x.W, TestPaths.Balance);
        }

        ArmyId mine = x.Army(x.A, x.A2, men, 0, x.A);

        // The armies of the test world are made by hand: their men are laid onto unit cards as the daily tick would do.
        ArmyUnits.Reconcile(x.W, R, mine);
        foreach (ArmyId id in x.W.Armies)
        {
            ArmyUnits.Reconcile(x.W, R, id);
        }

        var deaths = new List<CharacterId>();
        Logic(x).FightRaid(x.W, 0, x.A2, deaths);
        PendingBattleView pend = Assert.Single(WarThreats.Battles(x.W, x.A));
        return (x, pend.Id, deaths);
    }

    private static PhasedBattleRow Row(WarWorld x) => x.W.Wars.Ext.Attack.Battles[0];

    private static void RunOut(WarWorld x, List<CharacterId> deaths, Action<PhasedBattleRow>? eachDay = null)
    {
        for (int d = 0; d < 40 && x.W.Wars.Ext.Attack.Battles.Count > 0; d++)
        {
            eachDay?.Invoke(Row(x));
            x.W.Date = x.W.Date.AddDays(1);
            Logic(x).PhasedDaily(x.W, deaths);
        }

        Assert.Empty(x.W.Wars.Ext.Attack.Battles);
    }

    [Fact]
    public void TableBattle_AwaitsTheLine_ThenPlaysEachRoundOnItsDay_NeverIsInstant()
    {
        (WarWorld x, int id, List<CharacterId> deaths) = TableBattle();
        Assert.Equal(1, Count(x, WarEventKind.BattleStarted));
        Assert.Empty(x.W.Wars.Log.Battles);
        PhasedBattleRow row = Row(x);
        LineRules line = R.Line!;
        Assert.Equal(line.StartStep, row.Step);
        Assert.True(row.AwaitsDeploy);
        Assert.Equal(0, row.Line.Round);

        // 22 §11.2: no Наказ before the line; a foreign battle, a foreign author.
        Assert.Equal("the battle awaits the line", new BattleOrderCommand(x.A, id, 0, "none").Validate(x.W, TestPaths.Balance));
        Assert.Equal("no such battle", new BattleDeployCommand(x.A, id + 1).Validate(x.W, TestPaths.Balance));
        Assert.NotNull(new BattleDeployCommand(x.Knight, id).Validate(x.W, TestPaths.Balance)); // not a ruler, not in the battle

        var deploy = new BattleDeployCommand(x.A, id);
        Assert.Null(deploy.Validate(x.W, TestPaths.Balance));
        deploy.Apply(x.W, TestPaths.Balance);
        row = Row(x);
        Assert.False(row.AwaitsDeploy);
        Assert.Equal("the battle does not await the line", deploy.Validate(x.W, TestPaths.Balance));

        // The cards of the armies know their places while the battle goes on (22 §11.1).
        int placed = 0;
        foreach (ArmyUnitRow u in x.W.Wars.Units)
        {
            placed += u.Col != ArmyUnitRow.NoPlace ? 1 : 0;
        }

        Assert.True(placed > 0, "no card of an army learnt its column");

        // A Наказ waits for the day of its round: nothing is rolled by the command.
        Assert.Equal("not the current round", new BattleOrderCommand(x.A, id, 1, "none").Validate(x.W, TestPaths.Balance));
        Assert.Equal("retreat only from «Сеча»", new BattleOrderCommand(x.A, id, 0, "retreat").Validate(x.W, TestPaths.Balance));
        var order = new BattleOrderCommand(x.A, id, 0, "none");
        Assert.Null(order.Validate(x.W, TestPaths.Balance));
        order.Apply(x.W, TestPaths.Balance);
        Assert.True(Row(x).Given);
        Assert.Empty(x.W.Wars.Log.LiveLine(id)!.Rounds);
        Assert.Equal(0, Row(x).Line.Round);

        var roundDays = new List<int>();
        int seen = 0;
        RunOut(x, deaths, r =>
        {
            LineBattleRecord live = x.W.Wars.Log.LiveLine(id)!;
            if (live.Rounds.Count > seen)
            {
                seen = live.Rounds.Count;
                roundDays.Add(x.W.Date.Days);
            }

            Assert.True(x.W.Date < r.PhaseEnds || r.Line.Decided, "a round whose day has come was not played");
        });

        Assert.Empty(x.W.Wars.Ext.Attack.BattleArmies);
        BattleReport rep = Assert.Single(x.W.Wars.Log.Battles);
        Assert.NotNull(rep.Line);
        Assert.Equal(0, rep.Line!.ReportIndex);
        Assert.InRange(rep.Line.Rounds.Count, 1, LineRules.RoundCount);
        Assert.Null(x.W.Wars.Log.LiveLine(id));
        Assert.Equal(1, Count(x, WarEventKind.DiceCards));
        Assert.Equal(rep.Line.Rounds.Count, Count(x, WarEventKind.DiceRound));
        Assert.True(x.W.Date.Days - row.Started.Days >= 2, "the battle of the table ended in a day");

        // Outside a battle no card keeps a place.
        Assert.All(x.W.Wars.Units, u => Assert.True(u.Col == ArmyUnitRow.NoPlace && u.EnteredRound == ArmyUnitRow.NoPlace));

        // «Никогда» (command 62, or the old 41 on): the next battle is fought at once by the same code.
        (WarWorld y, _) = RaidAtA2();
        y.W.Characters.Get(y.A).Flags |= CharacterFlags.Player;
        y.W.Characters.Get(y.B).Flags &= ~CharacterFlags.Player;
        var never = new SetCardBattlesCommand(y.A, "never");
        Assert.Null(never.Validate(y.W, TestPaths.Balance));
        Assert.NotNull(new SetCardBattlesCommand(y.A, "some").Validate(y.W, TestPaths.Balance));
        never.Apply(y.W, TestPaths.Balance);
        Assert.Equal("never", y.W.Wars.Ext.Attack.CardMode(y.A));
        new SetAutoBattleCommand(y.A, false).Apply(y.W, TestPaths.Balance);
        Assert.Equal("all", y.W.Wars.Ext.Attack.CardMode(y.A));
        new SetAutoBattleCommand(y.A, true).Apply(y.W, TestPaths.Balance);
        Assert.Equal("never", y.W.Wars.Ext.Attack.CardMode(y.A));
        Logic(y).RaidDaily(y.W);
        y.Army(y.A, y.A2, 1200);
        Logic(y).FightRaid(y.W, 0, y.A2, deaths);
        Assert.Empty(y.W.Wars.Ext.Attack.Battles);
        BattleReport instant = Assert.Single(y.W.Wars.Log.Battles);
        Assert.NotNull(instant.Line);
        Assert.True(instant.Line!.Rounds.Count >= 1);
    }

    // An army held by a battle of the table stands «Idle» for all its days. «Подмога» used to be folded into its main army
    // in the middle of such a battle: the side left the field and the battle was gone without an outcome (22 §4.13).
    [Fact]
    public void Relief_HeldByATableBattle_IsNotFoldedIntoItsMainArmy()
    {
        (WarWorld x, int id, List<CharacterId> deaths) = TableBattle();
        AttackState s = x.W.Wars.Ext.Attack;
        ArmyId held = ArmyId.None;
        foreach (BattleArmyRow r in s.BattleArmies)
        {
            held = x.W.Armies.Get(r.Army).Owner == x.A ? r.Army : held;
        }

        // «Подмога» in the battle, its main army beside it.
        ArmyId other = x.Army(x.A, x.A2, 500, 0, x.A);
        ArmyUnits.Reconcile(x.W, R, other);
        ref ArmyRow a = ref x.W.Armies.Get(held);
        a.Flags |= ArmyFlags.Relief;
        ArmyAi.Order(ref a, ArmyOrder.Follow, CountyId.None, other);
        WarSystem.Musters(x.W, R);
        Assert.True(x.W.Armies.Contains(held), "the army of the battle was folded into another");
        Assert.Equal(id, s.BattleOf(held));

        // The main army in the battle, «Подмога» come to it.
        a = ref x.W.Armies.Get(held);
        a.Flags &= ~ArmyFlags.Relief;
        ArmyAi.Order(ref a, ArmyOrder.None, CountyId.None, ArmyId.None);
        ref ArmyRow o = ref x.W.Armies.Get(other);
        o.Flags |= ArmyFlags.Relief;
        ArmyAi.Order(ref o, ArmyOrder.Follow, CountyId.None, held);
        int men = x.W.Armies.Get(held).Men;
        WarSystem.Musters(x.W, R);
        Assert.True(x.W.Armies.Contains(other), "men were added to an army in the middle of its battle");
        Assert.Equal(men, x.W.Armies.Get(held).Men);

        // The battle is played to its end and leaves its report; then the two join.
        RunOut(x, deaths);
        Assert.Single(x.W.Wars.Log.Battles);
        Assert.Equal(0, Count(x, WarEventKind.BattleOff));
        if (x.W.Armies.Contains(held) && x.W.Armies.Contains(other) && x.W.Armies.Get(held).State == ArmyState.Idle)
        {
            WarSystem.Musters(x.W, R);
            Assert.False(x.W.Armies.Contains(other));
        }
    }

    // A side that leaves the field of a battle on the table (peace, its army gone) ends it with nothing decided: the same
    // day, with a line in the log, the armies free — never in silence.
    [Fact]
    public void TableBattle_WhoseSideIsGone_BreaksUpAtOnce_AndTheLogSaysSo()
    {
        (WarWorld x, int id, List<CharacterId> deaths) = TableBattle();
        AttackState s = x.W.Wars.Ext.Attack;
        ArmyId mine = ArmyId.None;
        foreach (BattleArmyRow r in s.BattleArmies)
        {
            if (x.W.Armies.Get(r.Army).Owner == x.A)
            {
                mine = r.Army;
            }
            else
            {
                ref ArmyRow foe = ref x.W.Armies.Get(r.Army);
                foe.LevyMen = 0;
                for (int t = 0; t < UnitClass.Count - 1; t++)
                {
                    foe.SetRegimentMen((RegimentKind)t, 0);
                }

                foe.RecountMen();
            }
        }

        Assert.True(x.W.Armies.Get(mine).BusyUntil > x.W.Date);
        x.W.Date = x.W.Date.AddDays(1);
        Assert.True(x.W.Date < Row(x).PhaseEnds, "the day of Сшибка has come: the test proves nothing");
        Logic(x).PhasedDaily(x.W, deaths);
        Assert.Empty(s.Battles);
        Assert.Empty(s.BattleArmies);
        Assert.Empty(x.W.Wars.Log.Battles);
        Assert.Null(x.W.Wars.Log.LiveLine(id));
        WarEvent off = default;
        foreach (WarEvent e in x.W.Wars.Log.Events)
        {
            off = e.Kind == WarEventKind.BattleOff ? e : off;
        }

        Assert.Equal(WarEventKind.BattleOff, off.Kind);
        Assert.Equal(id, off.Value.FloorToInt());
        Assert.Equal(x.A2, off.County);
        Assert.True(x.W.Armies.Get(mine).BusyUntil <= x.W.Date, "the army is still held by a battle that is gone");
        Assert.All(x.W.Wars.Units, u => Assert.True(u.Col == ArmyUnitRow.NoPlace));
    }

    // 23 §4.1 п. 8, «Manual_EqualsAuto_NoArray»: no строй is set. The battle played by the moves of the commander — his line
    // taken by hand, his advice given as the Наказ of every round — is the battle of one touch («Как советует воевода», auto:
    // true), and the battle fought without the table (one column here; three — LineArrayTests).
    [Theory]
    [InlineData(1200, 400)]
    [InlineData(1500, 1400)]
    [InlineData(700, 900)]
    public void Manual_EqualsAuto_NoArray(int men, int raidMen)
    {
        (WarWorld manual, int id, List<CharacterId> d1) = TableBattle(men, raidMen);
        (WarWorld touch, int id2, List<CharacterId> d2) = TableBattle(men, raidMen);
        Assert.Equal(id, id2);
        Assert.Equal(manual.W.ComputeHash(), touch.W.ComputeHash());

        // By hand: the line of the commander card by card, then his advice as the order of each round.
        LineState byCommander = Logic(manual).CommanderLine(manual.W, id)!;
        int me = WarExt.BattleSideOf(manual.W, id, manual.A) == WarSide.Attacker ? LineState.Attacker : LineState.Defender;
        var cols = new List<IReadOnlyList<int>>();
        var reserve = new List<int>();
        for (int c = 0; c < byCommander.Columns; c++)
        {
            cols.Add(new List<int>());
        }

        LineCard[] cards = byCommander.Sides[me].Cards;
        bool realCards = true;
        for (int i = 0; i < cards.Length; i++)
        {
            realCards &= cards[i].Id > 0;
            if (byCommander.Col[me][i] == LineState.ReserveCol)
            {
                reserve.Add(cards[i].Id);
            }
            else
            {
                ((List<int>)cols[byCommander.Col[me][i]]).Add(cards[i].Id);
            }
        }

        Command deploy = realCards ? new BattleDeployCommand(manual.A, id, cols, reserve) : new BattleDeployCommand(manual.A, id);
        Assert.Null(deploy.Validate(manual.W, TestPaths.Balance));
        Command.Decode(Stamp(deploy)).Apply(manual.W, TestPaths.Balance);
        new BattleDeployCommand(touch.A, id).Apply(touch.W, TestPaths.Balance);
        Assert.Equal(touch.W.ComputeHash(), manual.W.ComputeHash());

        int given = 0;
        RunOut(manual, d1, r =>
        {
            LineOrder? advice = Logic(manual).Advice(manual.W, id);
            if (advice is not { } o || r.Given)
            {
                return;
            }

            LineRules line = R.Line!;
            string kind = o.Kind switch
            {
                LineOrderKind.Press => "press",
                LineOrderKind.Brace => "brace",
                LineOrderKind.Unit => "unit",
                LineOrderKind.Card => "card",
                LineOrderKind.Retreat => "retreat",
                _ => "none",
            };
            var cmd = new BattleOrderCommand(manual.A, id, r.Line.Round, kind, o.Col, o.Kind == LineOrderKind.Unit ? r.Line.Sides[me].Cards[o.Unit].Id : 0, o.Kind == LineOrderKind.Card ? line.Cards[o.Card].Id : null);
            if (o.Kind == LineOrderKind.Retreat || (o.Kind == LineOrderKind.Unit && r.Line.Sides[me].Cards[o.Unit].Id <= 0))
            {
                return; // «Отступить» ends the battle on the day of the command; a class card has no id to name
            }

            Assert.Null(cmd.Validate(manual.W, TestPaths.Balance));
            Command.Decode(Stamp(cmd)).Apply(manual.W, TestPaths.Balance);
            given++;
        });
        RunOut(touch, d2);
        Assert.True(given >= 1, "no order was given by hand");
        Assert.Equal(touch.W.ComputeHash(), manual.W.ComputeHash());
        Assert.Equal(d2, d1);

        // And the code is one (22 §5.3): the same battle played out at once on the same key ends the same way.
        BattleReport rep = Assert.Single(touch.W.Wars.Log.Battles);
        (WarWorld again, _, _) = TableBattle(men, raidMen);
        new BattleDeployCommand(again.A, id).Apply(again.W, TestPaths.Balance);
        PhasedBattleRow row = Row(again);
        var rounds = new List<LineRoundRecord>();
        LineState end = LineBattle.PlayOut(R.Line!, LineBattle.Open(R.Line!, row.Setup.State, DiceKey.Phased(again.W.Seed, row.Id), row.Step), DiceKey.Phased(again.W.Seed, row.Id), row.Master, row.Step, rounds);
        Assert.Equal(rep.AttackerWon, end.Winner == LineState.Attacker);
        Assert.Equal(rep.Line!.Rounds.Count, rounds.Count);
        Assert.Equal(rep.Line.MoraleEnd[0], end.Morale[0]);
        Assert.Equal(rep.Line.MoraleEnd[1], end.Morale[1]);
    }

    private static string Stamp(Command c)
    {
        c.ExecuteOn = GameDate.FromYmd(867, 3, 1);
        c.Seq = 1;
        return c.Encode();
    }

    // 22 §11.2, §17 «BattleCard_OldJournal_Replays»: a line of an old journal with the card of the old battle is read and
    // equals battle_order {order: auto}; «retreat» is «Отступить».
    [Fact]
    public void BattleCard_OldJournal_Replays()
    {
        (WarWorld old, int id, List<CharacterId> d1) = TableBattle();
        (WarWorld now, _, List<CharacterId> d2) = TableBattle();
        Command card = Command.Decode("867-03-01 1 " + old.A.Packed.ToString(System.Globalization.CultureInfo.InvariantCulture) + " BattleCard battle=" + id + " phase=0 card=shield_wall");
        Assert.IsType<BattleCardCommand>(card);
        Assert.Null(card.Validate(old.W, TestPaths.Balance));
        card.Apply(old.W, TestPaths.Balance);
        Assert.Equal(now.W.ComputeHash(), old.W.ComputeHash());

        new BattleDeployCommand(old.A, id).Apply(old.W, TestPaths.Balance);
        new BattleDeployCommand(now.A, id).Apply(now.W, TestPaths.Balance);
        new BattleOrderCommand(old.A, id, 0, "none").Apply(old.W, TestPaths.Balance);
        Assert.True(Row(old).Given);
        card.Apply(old.W, TestPaths.Balance); // the card takes the order back: the commander decides
        Assert.False(Row(old).Given);
        new BattleOrderCommand(now.A, id, 0, "auto").Apply(now.W, TestPaths.Balance);
        Assert.Equal(now.W.ComputeHash(), old.W.ComputeHash());

        // «retreat»: refused in «Сшибка», ends the battle from «Сеча».
        Command retreat = new BattleCardCommand(old.A, id, 0, "retreat");
        Assert.NotNull(retreat.Validate(old.W, TestPaths.Balance));
        for (int d = 0; d < 20 && old.W.Wars.Ext.Attack.Battles.Count > 0 && Row(old).Line.Round == 0; d++)
        {
            old.W.Date = old.W.Date.AddDays(1);
            Logic(old).PhasedDaily(old.W, d1);
        }

        if (old.W.Wars.Ext.Attack.Battles.Count > 0)
        {
            Assert.Null(retreat.Validate(old.W, TestPaths.Balance));
            retreat.Apply(old.W, TestPaths.Balance);
            Assert.True(Row(old).Line.Decided);
            Logic(old).PhasedDaily(old.W, d1);
            Assert.Empty(old.W.Wars.Ext.Attack.Battles);
            BattleReport rep = Assert.Single(old.W.Wars.Log.Battles);
            Assert.True(rep.Line!.Retreat);
        }
    }

    // 22 §8.2: an order the step has not opened is refused. 23 §4.1 п. 10, «Deploy_OpenAtStepZero»: the line is the player's from
    // the first battle.
    [Fact]
    public void Deploy_OpenAtStepZero_TheStepClosesOnlyTheOrders()
    {
        LineRules line = R.Line!;
        Assert.Equal("unknown battle step", new SetBattleStepCommand(WarWorld.Build().A, line.FullStep + 1).Validate(WarWorld.Build().W, TestPaths.Balance));
        (WarWorld x, int id, _) = TableBattle(step: 0);
        PhasedBattleRow row = Row(x);
        Assert.Equal(0, row.Step);
        Assert.Equal(0, line.DeployStep);
        Assert.True(row.AwaitsDeploy);
        Assert.Equal("no formation in a skirmish", new BattleDeployCommand(x.A, id, "even").Validate(x.W, TestPaths.Balance)); // one column
        LineCard[] own = row.Line.Sides[row.Master].Cards;
        var even = new BattleDeployCommand(x.A, id, new IReadOnlyList<int>[] { own.Select(c => c.Id).ToArray() }, Array.Empty<int>());
        Assert.Null(even.Validate(x.W, TestPaths.Balance));
        even.Apply(x.W, TestPaths.Balance);
        Assert.False(Row(x).AwaitsDeploy);
        Assert.Null(new BattleOrderCommand(x.A, id, 0, "none").Validate(x.W, TestPaths.Balance));
        Assert.Null(new BattleOrderCommand(x.A, id, 0, "auto").Validate(x.W, TestPaths.Balance));
        Assert.Equal("the battle step does not open this order", new BattleOrderCommand(x.A, id, 0, "brace", 0).Validate(x.W, TestPaths.Balance));

        // The step of the game is hashed and frozen in the battle that began.
        ulong before = x.W.ComputeHash();
        new SetBattleStepCommand(x.A, line.FullStep).Apply(x.W, TestPaths.Balance);
        Assert.NotEqual(before, x.W.ComputeHash());
        Assert.Equal(0, Row(x).Step);
    }

    [Fact]
    public void BuyPeace_WithADeadLeader_IsRefused_AndGivesNoRulerEntryBack()
    {
        // play/fix (mk-sim 50 y, seed 46: INV-DEADLINK): the defender died this month, the war is not cleaned yet.
        var x = WarWorld.Build();
        x.W.EnsureRuler(x.A).Gold = Fx.FromInt(5000);
        WarId war = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.B, CasusBelli.GreatHost, x.TA1, x.A);
        x.W.Date = x.W.Date.AddDays(400);
        WarExt ext = Logic(x);
        LifeRules.Kill(x.W, x.A, x.W.Date, LifeEventKind.Death, null);
        x.W.Rulers.Remove(x.A);
        Assert.Equal("a war leader is dead", ext.CheckBuyPeace(x.W, x.A, war));
        Assert.False(x.W.Rulers.Contains(x.A));
    }

    [Fact]
    public void BuyPeace_FollowsTheDocFormula_GrowsHalfAgain_AndEndsTheWar()
    {
        var x = WarWorld.Build();
        x.W.EnsureRuler(x.A).Md12 = Fx.FromInt(20);
        x.W.EnsureRuler(x.A).Gold = Fx.FromInt(5000);
        x.W.EnsureRuler(x.B).Md12 = Fx.FromInt(5);
        WarId war = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.B, CasusBelli.GreatHost, x.TA1, x.A);
        WarExt ext = Logic(x);
        Assert.Equal("too early to talk", ext.CheckBuyPeace(x.W, x.A, war));
        Assert.NotNull(ext.CheckBuyPeace(x.W, x.B, war));

        x.W.Date = x.W.Date.AddDays(120);
        Fx score = WarDiplomacy.ScoreFor(x.W, R, war, WarSide.Attacker);
        Fx price = Atk.BuyPeaceBase * Fx.FromInt(20) * (Fx.One + (Fx.Max(Fx.Zero, score) / Atk.BuyPeaceScoreDivisor)) * TestPaths.Balance.Economy.PriceIndexAt(x.W.Date.Year);
        Assert.Equal(price, ext.BuyPeaceCost(x.W, x.A, war));

        PeaceQuoteView q = WarForecasts.BuyPeace(x.W, TestPaths.Balance, x.A, war)!.Value;
        Assert.Equal(price, q.Price);
        Assert.True(q.Accepts);
        Assert.True(q.Affordable);
        Assert.Equal(Atk.BuyPeaceTruceYears, q.TruceYears);
        Assert.True(q.KeepChance > Fx.Zero && q.KeepChance < Fx.One);

        // Command 26 with kind buy_peace.
        var offer = new OfferPeaceCommand(x.A, war, PeaceKind.BuyPeace);
        Assert.Null(offer.Validate(x.W, TestPaths.Balance));
        Fx goldA = x.W.Rulers.Get(x.A).Gold;
        Fx goldB = x.W.Rulers.Get(x.B).Gold;
        offer.Apply(x.W, TestPaths.Balance);
        Assert.False(x.W.Wars.Wars.Contains(war));
        Assert.Equal(goldA - price, x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(goldB + price, x.W.Rulers.Get(x.B).Gold);
        Assert.Equal(1, Count(x, WarEventKind.BuyPeace));
        Assert.Contains(x.W.Wars.Truces, t => ((t.A == x.A && t.B == x.B) || (t.A == x.B && t.B == x.A)) && t.Until == x.W.Date.AddYears(Atk.BuyPeaceTruceYears));

        // The next peace bought from the same house costs half as much again (1,5^(n−1)).
        WarId again = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.B, CasusBelli.GreatHost, x.TA1, x.A);
        Fx score2 = WarDiplomacy.ScoreFor(x.W, R, again, WarSide.Attacker);
        Assert.Equal(score, score2);
        Assert.Equal(price * Atk.BuyPeaceGrowth, ext.BuyPeaceCost(x.W, x.A, again));
    }

    [Fact]
    public void Danegeld_FollowsThePriceIndex()
    {
        var x = WarWorld.Build();
        x.W.EnsureRuler(x.A).Md12 = Fx.FromInt(10);
        WarExt ext = Logic(x);
        foreach (int year in new[] { 867, 900, 1000 })
        {
            x.W.Date = GameDate.FromYmd(year, 6, 1);
            Fx expected = R.Ext.DanegeldBase * Fx.FromInt(10) * TestPaths.Balance.Economy.PriceIndexAt(year);
            Assert.Equal(expected, ext.DanegeldCost(x.W, x.A, x.B));
            PeaceQuoteView q = WarForecasts.Danegeld(x.W, TestPaths.Balance, x.A, x.B);
            Assert.Equal(expected, q.Price);
            Assert.Equal(R.Ext.DanegeldTruceYears, q.TruceYears);
        }
    }

    [Fact]
    public void Prisoner_Command42_RansomKeepReleaseExchange()
    {
        var x = WarWorld.Build();
        x.W.EnsureRuler(x.A).Md12 = Fx.FromInt(5);
        Battles.Capture(x.W, R, WarId.None, x.Knight, x.B);
        Assert.True(x.W.Wars.PrisonerIndex(x.Knight) >= 0);

        Assert.NotNull(new PrisonerDecisionCommand(x.A, x.Knight, PrisonerAction.Release).Validate(x.W, TestPaths.Balance));
        Assert.Null(new PrisonerDecisionCommand(x.B, x.Knight, PrisonerAction.Keep).Validate(x.W, TestPaths.Balance));
        Assert.NotNull(new PrisonerDecisionCommand(x.B, x.Knight, PrisonerAction.Exchange).Validate(x.W, TestPaths.Balance));

        Fx ransom = Logic(x).RansomOf(x.W, x.Knight);
        Assert.True(ransom > Fx.Zero);
        Fx goldA = x.W.Rulers.Get(x.A).Gold;
        Fx goldB = x.W.Rulers.Get(x.B).Gold;
        var cmd = new PrisonerDecisionCommand(x.B, x.Knight, PrisonerAction.Ransom);
        Assert.Null(cmd.Validate(x.W, TestPaths.Balance));
        cmd.Apply(x.W, TestPaths.Balance);
        Assert.Equal(-1, x.W.Wars.PrisonerIndex(x.Knight));
        Assert.Equal(goldA - ransom, x.W.Rulers.Get(x.A).Gold);
        Assert.Equal(goldB + ransom, x.W.Rulers.Get(x.B).Gold);
        Assert.Equal(1, Count(x, WarEventKind.PrisonerDecided));
    }

    [Fact]
    public void Siege_DaysFollowU_TheFortHookAndTheStores()
    {
        // 16 §2.6.2: 45 × max(U; 0,5) × √(1000 / max(n, 500)).
        Assert.Equal(Fx.FromInt(45), Sieges.SiegeDaysU(R, Fx.One, 1000, false, 0));
        Assert.Equal(Fx.FromRatio(45, 2), Sieges.SiegeDaysU(R, Fx.FromRatio(1, 4), 1000, false, 0));
        Assert.Equal(Fx.FromInt(90), Sieges.SiegeDaysU(R, Fx.FromInt(2), 1000, false, 0));

        var x = WarWorld.Build();
        x.W.Counties.Get(x.B1).Development = 20;
        Assert.Equal(Fx.FromInt(WarQueries.FortLevel(x.W, R, x.B1)), AttackQueries.FortU(x.W, R, x.B1));
        Assert.Equal(60 + 30 + 10, Sieges.SupplyDays(x.W, R, x.B1, Fx.One));

        // The construction stream's burh U plugs in through the hook (unhashed wiring).
        x.W.Wars.FortU = (w, c) => c == x.B1 ? Fx.FromRatio(5, 2) : Fx.Zero;
        Assert.Equal(Fx.FromRatio(5, 2), AttackQueries.FortU(x.W, R, x.B1));
        Assert.Equal(Fx.Zero, AttackQueries.FortU(x.W, R, x.B2));

        // U = 0: an unwalled county is occupied after a few days of presence.
        WarId war = x.DeclareDeJure();
        x.W.Wars.FortU = (w, c) => Fx.Zero;
        Besiege(x, x.Army(x.A, x.B1, 1500), x.B1);
        int day = 0;
        bool fell = false;
        while (!fell && day < 30)
        {
            day++;
            fell = Sieges.Advance(x.W, TestPaths.Balance, R, war, WarSide.Attacker, x.B1);
            x.W.Date = x.W.Date.AddDays(1);
        }

        Assert.True(fell);
        Assert.Equal(Atk.OccupyDays, day);
    }

    [Fact]
    public void SiegeForecast_ShowsTheFork()
    {
        var x = WarWorld.Build();
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        WarId war = x.DeclareDeJure();
        x.W.Wars.FortU = (w, c) => c == x.B1 ? Fx.FromInt(2) : Fx.Zero;
        Besiege(x, x.Army(x.A, x.B1, 3000), x.B1);
        Assert.Null(WarForecasts.Siege(x.W, TestPaths.Balance, x.B1));
        Sieges.Advance(x.W, TestPaths.Balance, R, war, WarSide.Attacker, x.B1);
        SiegeForecastView s = WarForecasts.Siege(x.W, TestPaths.Balance, x.B1)!.Value;
        Assert.Equal(Fx.FromInt(2), s.FortU);
        Assert.Equal(3000, s.Besiegers);
        Assert.True(s.DaysLeft > 0 && s.Supplies > 0);
        Assert.False(s.AtFork);
        for (int d = 0; d < 200 && !WarForecasts.Siege(x.W, TestPaths.Balance, x.B1)!.Value.AtFork; d++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            Sieges.Advance(x.W, TestPaths.Balance, R, war, WarSide.Attacker, x.B1);
        }

        s = WarForecasts.Siege(x.W, TestPaths.Balance, x.B1)!.Value;
        Assert.True(s.AtFork);
        Assert.True(s.AssaultChance > Fx.Zero && s.AssaultChance <= Fx.One);
        Assert.True(s.BribeCost > Fx.Zero);
        Assert.Equal(Fx.FromInt(s.Besiegers) >= R.AssaultRatio * s.Garrison, s.AssaultAllowed);
    }

    [Fact]
    public void Commands_RoundTripThroughTheCodec()
    {
        var x = WarWorld.Build();
        Command[] cmds =
        {
            new RaiseLocalLevyCommand(x.A, x.A2),
            new RespondPeaceCommand(x.A, x.B, WarId.None, true),
            new BlockRiverCommand(x.A, ArmyId.None, false),
            new BattleCardCommand(x.A, 7, 1, "shield_wall"),
            new BattleDeployCommand(x.A, 412),
            new BattleDeployCommand(x.A, 412, new IReadOnlyList<int>[] { new[] { 7003, 7004 }, new[] { 7001 }, new[] { 7000 } }, new[] { 7005 }),
            new BattleDeployCommand(x.A, 412, new IReadOnlyList<int>[] { new[] { 7003 }, Array.Empty<int>(), new[] { 7000 } }, Array.Empty<int>()),
            new BattleOrderCommand(x.A, 412, 0, "none"),
            new BattleOrderCommand(x.A, 412, 1, "press", 2),
            new BattleOrderCommand(x.A, 412, 2, "unit", 1, 7005),
            new BattleOrderCommand(x.A, 412, 1, "card", 0, 0, "shield_wall"),
            new BattleOrderCommand(x.A, 412, 1, "auto"),
            new BattleOrderCommand(x.A, 412, 1, "retreat"),
            new SetBattleStepCommand(x.A, 3),
            new SetAutoBattleCommand(x.A, true),
            new PrisonerDecisionCommand(x.A, x.Knight, PrisonerAction.Exchange),
            new SetRaidIntentCommand(x.B, ArmyId.None, RaidIntent.SeekLand),
        };
        foreach (Command c in cmds)
        {
            c.ExecuteOn = GameDate.FromYmd(867, 3, 1);
            c.Seq = 1;
            string line = c.Encode();
            Command back = Command.Decode(line);
            Assert.Equal(c.Type, back.Type);
            Assert.Equal(line, back.Encode());
        }
    }
}
