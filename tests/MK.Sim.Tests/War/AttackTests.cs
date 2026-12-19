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
        Assert.True(expected > 0 && days >= Atk.LocalLevyDaysMin && days <= Atk.LocalLevyDaysMax);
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

    [Fact]
    public void PhasedBattle_ScoutingSide_SeesTheEnemyCardActuallyPlayed_AndTheHandIsFrozen()
    {
        (WarWorld x, ArmyId raid) = RaidAtA2();
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        Logic(x).RaidDaily(x.W);
        x.W.Characters.Get(x.B).Flags &= ~CharacterFlags.Player;
        x.W.Wars.Ext.Attack.SetCardMode(x.A, "all");
        x.W.Characters.Get(x.A).Martial = 20; // ours scouts (≥ enemy + 3, 19 §5.5)
        x.W.Characters.Get(x.B).Martial = 1;
        x.Army(x.A, x.A2, 1200, 0, x.A);
        var deaths = new List<CharacterId>();
        Logic(x).FightRaid(x.W, 0, x.A2, deaths);
        PendingBattleView pend = Assert.Single(WarThreats.Battles(x.W, x.A));
        bool att = pend.Attacker;
        int id = pend.Id;
        int rounds = 0;
        while (x.W.Wars.Ext.Attack.Battles.Count > 0 && !x.W.Wars.Ext.Attack.Battles[0].Dice.Decided && rounds < 3)
        {
            PhasedBattleRow row = x.W.Wars.Ext.Attack.Battles[0];
            int round = row.Dice.Round;
            int known = WarExt.KnownEnemyCard(row, att);
            Assert.True(known >= 0, "the scouting side sees the enemy card of round " + round);
            Assert.Equal(WarExt.NoCard, WarExt.KnownEnemyCard(row, !att)); // the enemy does not see ours in advance

            // The hand is frozen when the round opens: the same cards before and after a night.
            List<CardView> hand = WarThreats.Hand(x.W, TestPaths.Balance, id, x.A);
            x.W.Date = x.W.Date.AddDays(1);
            List<CardView> later = WarThreats.Hand(x.W, TestPaths.Balance, id, x.A);
            Assert.Equal(hand.Select(c => c.Index), later.Select(c => c.Index));

            var play = new BattleCardCommand(x.A, id, round, hand[0].Id);
            Assert.Null(play.Validate(x.W, TestPaths.Balance));
            play.Apply(x.W, TestPaths.Balance);
            Assert.Equal(known, x.W.Wars.Ext.Attack.Battles[0].Card(!att, Math.Min(2, round)));
            rounds++;
        }

        Assert.True(rounds >= 1);
    }

    [Fact]
    public void PhasedBattle_CardRollsTheRound_ThenEndsOnItsDay_NeverIsInstant()
    {
        (WarWorld x, ArmyId raid) = RaidAtA2();
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        Logic(x).RaidDaily(x.W);
        x.W.Characters.Get(x.B).Flags &= ~CharacterFlags.Player; // the raider fights as the AI
        x.W.Wars.Ext.Attack.SetCardMode(x.A, "all"); // a small battle goes to the table only with «Все мои» (19 §5.1)
        ArmyId mine = x.Army(x.A, x.A2, 1200);
        var deaths = new List<CharacterId>();

        BattleForecastView f = WarForecasts.Battle(x.W, TestPaths.Balance, mine, raid)!.Value;
        Assert.True(f.Raid);
        Assert.Equal(1200, f.OwnMen);
        Assert.True(f.Chance > Fx.Half);

        Logic(x).FightRaid(x.W, 0, x.A2, deaths);
        Assert.Single(x.W.Wars.Ext.Attack.Battles);
        Assert.Equal(1, Count(x, WarEventKind.BattleStarted));
        Assert.Empty(x.W.Wars.Log.Battles);
        List<PendingBattleView> pending = WarThreats.Battles(x.W, x.A);
        Assert.Single(pending);
        PhasedBattleRow row = x.W.Wars.Ext.Attack.Battles[0];
        int round = row.Dice.Round;
        Assert.False(pending[0].Played);

        int id = pending[0].Id;
        List<CardView> hand = WarThreats.Hand(x.W, TestPaths.Balance, id, x.A);
        Assert.InRange(hand.Count, 1, Atk.HandSize);
        Assert.All(hand, c => Assert.InRange(c.Value, 0, 100));
        Assert.NotNull(new BattleCardCommand(x.A, id, round + 1, hand[0].Id).Validate(x.W, TestPaths.Balance));
        Assert.NotNull(new BattleCardCommand(x.B, id + 1, round, hand[0].Id).Validate(x.W, TestPaths.Balance));
        if (round == 0)
        {
            Assert.NotNull(new BattleCardCommand(x.A, id, 0, "retreat").Validate(x.W, TestPaths.Balance));
        }

        // The card rolls its round at once (19 §5.7): the commander answers, the dice are in the record.
        var play = new BattleCardCommand(x.A, id, round, hand[0].Id);
        Assert.Null(play.Validate(x.W, TestPaths.Balance));
        play.Apply(x.W, TestPaths.Balance);
        bool aAttacks = pending[0].Attacker;
        PhasedBattleRow after = x.W.Wars.Ext.Attack.Battles[0];
        Assert.Equal(hand[0].Index, after.Card(aAttacks, Math.Min(2, round)));
        Assert.True(after.Card(!aAttacks, Math.Min(2, round)) >= 0);
        Assert.True(after.Dice.Decided || after.Dice.Round == round + 1);
        DiceRecord live = Assert.IsType<DiceRecord>(x.W.Wars.Log.LiveDice(id));
        Assert.Single(live.Rounds);
        Assert.NotNull(play.Validate(x.W, TestPaths.Balance));

        for (int d = 0; d < 30 && x.W.Wars.Ext.Attack.Battles.Count > 0; d++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            Logic(x).PhasedDaily(x.W, deaths);
        }

        Assert.Empty(x.W.Wars.Ext.Attack.Battles);
        Assert.Empty(x.W.Wars.Ext.Attack.BattleArmies);
        BattleReport rep = Assert.Single(x.W.Wars.Log.Battles);
        Assert.NotNull(rep.Dice);
        Assert.Equal(0, rep.Dice!.ReportIndex);
        Assert.True(rep.Dice.Rounds.Count >= 1);
        Assert.Null(x.W.Wars.Log.LiveDice(id));
        Assert.Equal(1, Count(x, WarEventKind.DiceCards));
        Assert.Equal(rep.Dice.Rounds.Count, Count(x, WarEventKind.DiceRound));

        // «Никогда» (command 62, or the old 41 on): the next battle is fought at once on the same rules.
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
        Assert.NotNull(instant.Dice);
        Assert.True(instant.Dice!.Rounds.Count >= 1);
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
