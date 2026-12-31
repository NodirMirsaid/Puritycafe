using MK.Sim.War;
using Xunit.Abstractions;

namespace MK.Sim.Tests.Line;

/// <summary>22 §4.3–4.11: the round — the roll, the rungs, «Дрогнула», the Наказы, the Приёмы of the first release, the end.</summary>
public class LineRoundTests
{
    private static readonly LineOrder None = LineOrder.None;

    private readonly ITestOutputHelper _out;

    public LineRoundTests(ITestOutputHelper output) => _out = output;

    private static LineRules Rules => LineKit.Rules;

    private static LineRoll One(LineState s, int die, LineOrder a = default, LineOrder d = default)
    {
        // The only column of a Стычка rolls the die of the centre.
        return Assert.Single(Round(s, a, d, 0, die).Rolls);
    }

    private static LineRoundRecord Round(LineState s, LineOrder a, LineOrder d, params int[] dice)
    {
        var faces = new int[18];
        Array.Copy(dice, 0, faces, s.Round * 6, dice.Length);
        var record = new LineRoundRecord { WithParts = true };
        LineRound.Apply(Rules, s, a, d, LineDice.Fixed(faces), record);
        return record;
    }

    [Theory]
    // «Надо 11+»: equal cards.
    [InlineData(300, 300, 11, 0, 1, "pushed", 1, false)]
    [InlineData(300, 300, 15, 0, 5, "pushed", 1, false)]
    [InlineData(300, 300, 16, 0, 6, "crushed", 2, true)]
    [InlineData(300, 300, 19, 0, 9, "crushed", 2, true)]
    [InlineData(300, 300, 20, 0, 10, "crushed", 3, true)]       // Слава: one more
    [InlineData(300, 300, 10, 1, 1, "pushed", 1, false)]
    [InlineData(300, 300, 6, 1, 5, "pushed", 1, false)]
    [InlineData(300, 300, 5, 1, 6, "crushed", 2, true)]
    [InlineData(300, 300, 2, 1, 9, "crushed", 2, true)]
    [InlineData(300, 300, 1, 1, 10, "crushed", 3, true)]        // Смятение: one more
    // «Надо 6+»: ten to one, «Числом +5».
    [InlineData(3000, 300, 6, 0, 1, "pushed", 1, false)]
    [InlineData(3000, 300, 15, 0, 10, "crushed", 2, true)]
    [InlineData(3000, 300, 16, 0, 11, "routed", 3, true)]
    [InlineData(3000, 300, 20, 0, 15, "routed", 4, true)]
    [InlineData(3000, 300, 5, 1, 1, "pushed", 1, false)]
    [InlineData(3000, 300, 1, 1, 5, "pushed", 2, false)]        // a 1 always fails
    // «Надо 16+»: one to ten.
    [InlineData(300, 3000, 15, 1, 1, "pushed", 1, false)]
    [InlineData(300, 3000, 5, 1, 11, "routed", 3, true)]
    [InlineData(300, 3000, 1, 1, 15, "routed", 4, true)]
    [InlineData(300, 3000, 16, 0, 1, "pushed", 1, false)]
    [InlineData(300, 3000, 20, 0, 5, "pushed", 2, false)]       // a 20 always wins
    public void Rungs_Table(int menAttacker, int menDefender, int die, int winner, int over, string rung, int loss, bool shaken)
    {
        // 22 §4.6: сверх 1–5 «Потеснили» −1; 6–10 «Смяли» −2 и «Дрогнула»; 11+ «Опрокинули» −3, «Дрогнула», судьба вожака.
        LineState s = LineKit.Skirmish(LineKit.Card("u.fyrd", menAttacker), LineKit.Card("u.fyrd", menDefender));
        LineRoll roll = One(s, die);
        int loser = 1 - winner;
        Assert.Equal(winner, roll.Winner);
        Assert.Equal(over, roll.Over);
        Assert.Equal(rung, Rules.Rungs[roll.Rung].Id);
        Assert.Equal(roll.RungRolled, roll.Rung);
        Assert.Equal(loss, roll.Loss);
        Assert.Equal(8 - loss, s.Morale[loser]);
        Assert.Equal(8, s.Morale[winner]);
        Assert.Equal(shaken, roll.ShakenSet);
        Assert.Equal(shaken, s.IsShaken(loser, 0));
        Assert.False(s.IsShaken(winner, 0));
        Assert.Equal(rung == "routed" ? 1 : 0, s.Routed[loser]);
        Assert.Equal(0, s.Routed[winner]);
        Assert.Equal(die == 20 || die == 1 ? die : 0, roll.Natural);
        Assert.Equal(1, s.Round);
        Assert.False(s.Decided);
    }

    [Fact]
    public void Rungs_Table_IsTheDataOfTheRules()
    {
        LineRules rules = Rules;
        Assert.Equal(new[] { "Потеснили", "Смяли", "Опрокинули" }, rules.Rungs.ConvertAll(r => r.NameRu));
        for (int over = 1; over <= 25; over++)
        {
            Assert.Equal(over <= 5 ? 0 : over <= 10 ? 1 : 2, rules.RungOf(over));
        }

        // Every face of the die: a 20 wins and a 1 fails whatever is needed; «сверх» is never below 1.
        for (int need = 2; need <= 20; need++)
        {
            for (int d = 1; d <= 20; d++)
            {
                bool win = LineRound.Wins(need, d, out int over);
                Assert.Equal(d == 20 || (d >= need && d != 1), win);
                Assert.Equal(win ? d - need + 1 : need - d, over);
                Assert.True(over >= 1);
            }
        }
    }

    [Fact]
    public void Shaken_ClearsOnWin()
    {
        // 22 §4.6: a column that wins its roll takes its «Дрогнула» off; losing again does not.
        LineState s = LineKit.Mirror();
        LineRoundRecord r = Round(s, None, None, 5, 11, 11);
        Assert.True(r.Rolls[0].ShakenSet);
        Assert.True(s.IsShaken(0, 0));
        Assert.Equal(new[] { 6, 6 }, s.Morale);

        // The mark is a line of the Надбавка: −2 to the attacker's column, he needs 13+ there now.
        r = Round(s, None, None, 12, 10, 10);
        Assert.Equal(13, r.Rolls[0].Need);
        Assert.Contains(r.Rolls[0].Parts, p => p.Kind == LinePartKind.Shaken && p.Side == 0 && p.Value == -2 && p.NameRu == "Дрогнула");
        Assert.Equal(1, r.Rolls[0].Winner);                 // 12 is not enough: he lost again, the mark stays
        Assert.False(r.Rolls[0].ShakenCleared);
        Assert.True(s.IsShaken(0, 0));
        Assert.Equal(new[] { 3, 6 }, s.Morale);

        r = Round(s, None, None, 13, 11, 10);
        Assert.Equal(13, r.Rolls[0].Need);
        Assert.Equal(0, r.Rolls[0].Winner);
        Assert.True(r.Rolls[0].ShakenCleared);
        Assert.False(s.IsShaken(0, 0));
        Assert.Equal(0, LineBuild.Margin(Rules, s, 0, None, None));

        // The loser's mark does not help the loser: the defender's mark is +2 for the attacker.
        LineState d = LineKit.Mirror();
        Round(d, None, None, 16, 11, 11);
        Assert.True(d.IsShaken(1, 0));
        r = Round(d, None, None, 9, 10, 10);
        Assert.Equal(9, r.Rolls[0].Need);
        Assert.Equal(0, r.Rolls[0].Winner);
        Assert.True(d.IsShaken(1, 0));
    }

    [Fact]
    public void Steady_TakesTheFirstMark_OncePerColumn()
    {
        // 22 §4.6 «Стойкие»: the first «Дрогнула» of the battle is not set on a column whose main card has the trait.
        LineState s = LineKit.Skirmish(LineKit.Card("u.fyrd", 300), LineKit.Card("u.thegns", 228));    // 57 against 57
        LineRoll roll = One(s, 16);
        Assert.Equal("crushed", Rules.Rungs[roll.Rung].Id);
        Assert.False(roll.ShakenSet);
        Assert.True(roll.SteadySpent);
        Assert.False(s.IsShaken(1, 0));
        Assert.True(s.IsSteadyUsed(1, 0));
        Assert.Equal(6, s.Morale[1]);                      // the Дух is lost all the same

        roll = One(s, 16);
        Assert.True(roll.ShakenSet);
        Assert.False(roll.SteadySpent);
        Assert.True(s.IsShaken(1, 0));
    }

    [Fact]
    public void Orders_PressAndBrace()
    {
        // 22 §4.7 «Навалиться»: +2 to the column, −1 to the two others. «Упереться»: a lost roll is one rung softer.
        LineState s = LineKit.Mirror();
        var needs = new int[3];
        LineBuild.NeedsIf(Rules, s, 0, LineOrder.Press(1), needs);
        Assert.Equal(new[] { 12, 9, 12 }, needs);
        LineBuild.NeedsIf(Rules, s, 1, LineOrder.Press(1), needs);
        Assert.Equal(new[] { 10, 13, 10 }, needs);
        LineBuild.Needs(Rules, s, LineOrder.Press(0), LineOrder.Press(0), needs);
        Assert.Equal(new[] { 11, 11, 11 }, needs);

        LineRoundRecord r = Round(s, LineOrder.Press(1), LineOrder.Brace(1), 11, 20, 3);
        Assert.Equal(new[] { 12, 9, 12 }, r.Rolls.ConvertAll(x => x.Need));
        Assert.Contains(r.Rolls[1].Parts, p => p.Kind == LinePartKind.Press && p.Side == 0 && p.Value == 2 && p.NameRu == "Навалиться");
        Assert.Contains(r.Rolls[0].Parts, p => p.Kind == LinePartKind.Press && p.Side == 0 && p.Value == -1);

        // The middle: a 20 against 9+ is «сверх 12» — «Опрокинули»; the defence braced: «Смяли» (−2, the mark) and the Слава (−1).
        Assert.Equal(2, r.Rolls[1].RungRolled);
        Assert.Equal(1, r.Rolls[1].Rung);
        Assert.Equal(3, r.Rolls[1].Loss);
        Assert.True(s.IsShaken(1, 1));
        Assert.Equal(0, s.Routed[1]);

        // The wings paid for the press: 11 is not 12+ any more; a 3 against 12+ is «сверх 9» — «Смяли», nobody braced there.
        Assert.Equal(1, r.Rolls[0].Winner);
        Assert.Equal(2, r.Rolls[2].Loss);
        Assert.Equal(new[] { 8 - 1 - 2, 8 - 3 }, s.Morale);

        // «Упереться» never goes below «Потеснили» and softens only a lost roll of its own column.
        LineState b = LineKit.Mirror();
        r = Round(b, LineOrder.Brace(0), None, 10, 5, 11);
        Assert.Equal(0, r.Rolls[0].Rung);
        Assert.Equal(1, r.Rolls[0].Loss);
        Assert.Equal(1, r.Rolls[1].Rung);
        Assert.Equal(new[] { 8 - 1 - 2, 7 }, b.Morale);
    }

    [Fact]
    public void Orders_ReserveEntersFresh_AndLiftsTheMark()
    {
        // 22 §4.7 «Ввести отряд»: the card stays in the column, counts in «Числом», gives «Свежие силы» +1 / +2 / +3 by the
        // round of entry when it is at least a quarter of the enemy column, and takes «Дрогнула» off.
        (LineCard, int)[] Line(int reserveMen) => new[]
        {
            (LineKit.Card("u.fyrd", 300), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2), (LineKit.Card("u.fyrd", reserveMen), LineKit.Reserve),
        };

        for (int round = 0; round < 3; round++)
        {
            LineState s = LineKit.Battle("field,field,field", Line(100), Line(50), 9, 9);
            s.Round = round;
            s.Shaken[0] = 1 << 2;
            var needs = new int[3];
            LineBuild.NeedsIf(Rules, s, 0, LineOrder.Enter(3, 2), needs);

            // 400 against 300 is 1,33: «Числом +1»; «Свежие силы» by the round; the mark is gone.
            Assert.Equal(new[] { 11, 11, 11 - 1 - (round + 1) }, needs);
            Assert.True(s.IsShaken(0, 2));                 // a preview changes nothing

            LineRoundRecord r = Round(s, LineOrder.Enter(3, 2), LineOrder.Enter(3, 0), 11, 11, 11);
            Assert.Equal(2, s.Col[0][3]);
            Assert.Equal(round, s.Entered[0][3]);
            Assert.False(s.IsShaken(0, 2));
            Assert.Equal(0, s.ReserveCount(0));
            Assert.Contains(r.Rolls[2].Parts, p => p.Kind == LinePartKind.Fresh && p.Side == 0 && p.Value == round + 1 && p.NameRu == "Свежие силы");

            // The defender's 50 men are 9,5 of Мощь — below a quarter of 57: no «Свежие силы», and 350 : 300 is no «Числом».
            Assert.Equal(11, r.Rolls[0].Need);
            Assert.DoesNotContain(r.Rolls[0].Parts, p => p.Kind == LinePartKind.Fresh);
        }

        // In the next round the fresh forces are just a part of the column.
        LineState next = LineKit.Battle("field,field,field", Line(100), Line(50), 9, 9);
        Round(next, LineOrder.Enter(3, 2), None, 11, 11, 11);
        LineRoundRecord after = Round(next, None, None, 11, 11, 11);
        Assert.Equal(10, after.Rolls[2].Need);
    }

    /// <summary>
    /// 22 §4.5: the quarter of «Свежие силы» is of the enemy column as it stood before the entries of the round — the same for
    /// both sides, so the enemy's hidden Наказ does not take away what the table promised.
    /// </summary>
    [Fact]
    public void Fresh_QuarterIsOfTheColumnBeforeTheEntries()
    {
        (LineCard, int)[] Line() => new[]
        {
            (LineKit.Card("u.fyrd", 1000), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2), (LineKit.Card("u.fyrd", 260), LineKit.Reserve),
        };

        // 260 is a quarter of 1000, but not of the 1260 that stand there once both have entered.
        LineState s = LineKit.Battle("field,field,field", Line(), Line(), 9, 9);
        LineRoundRecord r = Round(s, LineOrder.Enter(3, 0), LineOrder.Enter(3, 0), 11, 11, 11);
        Assert.Contains(r.Rolls[0].Parts, p => p.Kind == LinePartKind.Fresh && p.Side == 0);
        Assert.Contains(r.Rolls[0].Parts, p => p.Kind == LinePartKind.Fresh && p.Side == 1);
        Assert.Equal(11, r.Rolls[0].Need);
    }

    [Fact]
    public void Cards_OfTheFirstRelease()
    {
        LineRules rules = Rules;
        Assert.Equal(new[] { "shield_wall", "slope", "arrow_rain", "lid_charge", "royal_banner", "blessing", "rally", "run_down" }, rules.Cards.ConvertAll(c => c.Id));
        int wall = LineKit.CardIndex("shield_wall");
        int slope = LineKit.CardIndex("slope");
        int rain = LineKit.CardIndex("arrow_rain");
        int charge = LineKit.CardIndex("lid_charge");
        int banner = LineKit.CardIndex("royal_banner");
        int blessing = LineKit.CardIndex("blessing");
        int rally = LineKit.CardIndex("rally");
        int chase = LineKit.CardIndex("run_down");

        LineState Start()
        {
            LineState s = LineKit.Battle(
                "hill,field,field",
                new[] { (LineKit.Card("u.fyrd", 300), 0), (LineKit.Card("u.n_bow", 300), 0), (LineKit.Card("u.hired", 190, 0, true), 1), (LineKit.Card("u.landfyrd", 634), 2) },
                new[] { (LineKit.Card("u.fyrd", 379), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) },
                9,
                9);
            for (int side = 0; side < 2; side++)
            {
                s.Hand[side][0] = wall;
                s.Hand[side][1] = side == 0 ? rain : slope;
                s.Hand[side][2] = side == 0 ? charge : blessing;
                s.Hand[side][3] = side == 0 ? banner : rally;
            }

            return s;
        }

        // «Стена щитов» (guard 2): only where the main card has the trait; a lost roll is two rungs softer.
        LineState s = Start();
        Assert.Equal(LineRefusal.None, LineRound.Check(rules, s, 0, LineOrder.Play(wall, 0)));
        Assert.Equal(LineRefusal.WrongColumn, LineRound.Check(rules, s, 0, LineOrder.Play(wall, 2)));        // ополчение без стены
        Assert.Equal(LineRefusal.NoColumn, LineRound.Check(rules, s, 0, LineOrder.Play(wall)));
        Assert.Equal(LineRefusal.NotInHand, LineRound.Check(rules, s, 0, LineOrder.Play(slope, 0)));
        Assert.Equal(LineRefusal.WrongRound, LineRound.Check(rules, s, 1, LineOrder.Play(blessing, 0)));     // Сеча only
        Assert.Equal(LineRefusal.WrongRound, LineRound.Check(rules, s, 1, LineOrder.Play(rally)));           // Перелом only
        Assert.Equal(LineRefusal.WrongColumn, LineRound.Check(rules, s, 1, LineOrder.Play(slope, 1)));       // not a hill
        Assert.Equal(LineRefusal.WrongColumn, LineRound.Check(rules, s, 0, LineOrder.Play(rain, 1)));        // no shooters there
        Assert.Equal(LineRefusal.WrongColumn, LineRound.Check(rules, s, 0, LineOrder.Play(charge, 0)));      // the main card is not a Дружина
        Assert.Equal(LineRefusal.WrongColumn, LineRound.Check(rules, s, 0, LineOrder.Play(banner, 0)));      // the king is in the middle

        // The left wing: «Ливень стрел» (Обстрел 1 + 2 against a shield wall) for the attacker, «Склон за нами» for the
        // defence on its hill. 57 + 52,5 against 72: «Числом +1»; the hill +1 → the attacker needs 11 − 1 − 3 + 1 = 8+.
        LineRoundRecord r = Round(s, LineOrder.Play(rain, 0), LineOrder.Play(slope, 0), 19, 11, 11, 7, 0, 0);
        Assert.Equal(8, r.Rolls[0].Need);
        Assert.Equal(3, r.Rolls[0].Parts.Find(p => p.Kind == LinePartKind.Volley).Value);
        Assert.Equal(-1, r.Rolls[0].Sign);
        Assert.Equal(7, r.Rolls[0].Kept);
        Assert.Equal(1, r.Rolls[0].Winner);
        Assert.Equal(-1, s.HandSlot(0, rain));              // played once
        Assert.Equal(-1, s.HandSlot(1, slope));
        Assert.Equal(LineRefusal.NotInHand, LineRound.Check(rules, s, 0, LineOrder.Play(rain, 0)));

        // The Сеча. «Натиск дружины» (+2) in the middle, where the king's household is the main card; the defence answers
        // with the «Стена щитов»: a 1 is «сверх 8» against «Надо 9+» — «Смяли» softened to «Потеснили», no mark; the
        // Смятение still costs one more; and the leader of the charge goes to his fate (fate_on_1).
        r = Round(s, LineOrder.Play(charge, 1), LineOrder.Play(wall, 1), 11, 20, 11);
        Assert.Equal(9, r.Rolls[1].Need);
        Assert.Contains(r.Rolls[1].Parts, p => p.Kind == LinePartKind.Card && p.Side == 0 && p.Value == 2 && p.Note == "Натиск дружины");
        Assert.Equal(0, r.Rolls[1].Winner);
        Assert.Equal(2, r.Rolls[1].RungRolled);             // a 20 against 9+: «сверх 12»
        Assert.Equal(0, r.Rolls[1].Rung);
        Assert.Equal(2, r.Rolls[1].Loss);
        Assert.False(s.IsShaken(1, 1));
        Assert.Equal(0, s.Fated[0]);

        // The Перелом: «Собраться у стяга» — Дух +2, not above the start, every own mark off; the Приём has no column.
        s.Shaken[1] = 0b101;
        int before = s.Morale[1];
        Assert.True(before <= 7);
        Assert.Equal(LineRefusal.WrongRound, LineRound.Check(rules, s, 0, LineOrder.Play(banner, 1)));
        r = Round(s, None, LineOrder.Play(rally), 2, 2, 2);
        Assert.Equal(before + 2, r.MoraleAfter[1]);
        Assert.Equal(0, s.Shaken[1]);
        Assert.True(s.Decided);

        // «Королевский стяг» (+2 to the king's column; a won roll gives Дух +1, not above the start) and a 1 under it.
        s = Start();
        s.Morale[0] = 8;
        r = Round(s, LineOrder.Play(banner, 1), None, 11, 11, 11);
        Assert.Equal(9, r.Rolls[1].Need);
        Assert.Equal(1, r.Rolls[1].Gain);
        Assert.Equal(9, s.Morale[0]);
        s = Start();
        r = Round(s, LineOrder.Play(banner, 1), None, 11, 1, 11);
        Assert.Equal(0, r.Rolls[1].Gain);
        Assert.Equal(1 << 1, s.Fated[0]);
        s = Start();
        r = Round(s, LineOrder.Play(banner, 1), None, 11, 11, 11);
        Assert.Equal(0, r.Rolls[1].Gain);                   // already at the start
        Assert.Equal(9, s.Morale[0]);

        // «Благословение епископа»: a Благой знак in the column and Дух +1 at once. «Гнать до стана»: the pursuit +4.
        s = Start();
        s.Round = 1;
        s.Morale[1] = 5;
        r = Round(s, None, LineOrder.Play(blessing, 2), 11, 11, 15, 0, 0, 4);
        Assert.Equal(-1, r.Rolls[2].Sign);
        Assert.Equal(4, r.Rolls[2].Kept);
        Assert.Equal(6 - 1 - 1, s.Morale[1]);
        s.Hand[0][3] = chase;
        Assert.Equal(LineRefusal.None, LineRound.Check(rules, s, 0, LineOrder.Play(chase)));
        Round(s, LineOrder.Play(chase), None, 11, 11, 11);
        Assert.Equal(4, s.Chase[0]);
        Assert.Equal(0, s.Chase[1]);
    }

    [Fact]
    public void Orders_LegalList_AndRefusals()
    {
        LineRules rules = Rules;
        LineState s = LineKit.GreatArmyAtWessex("marsh,field,hill");
        var orders = new List<LineOrder>();
        LineRound.LegalOrders(rules, s, 0, orders, withRetreat: true);

        // No hand yet: none, three «Упереться», three «Навалиться», the ship crew of the Запас into three columns; no retreat in the Сшибка.
        Assert.Equal(10, orders.Count);
        Assert.Equal(None, orders[0]);
        Assert.Equal(LineOrder.Brace(0), orders[1]);
        Assert.Equal(LineOrder.Press(0), orders[4]);
        Assert.Equal(LineOrder.Enter(10, 0), orders[7]);
        foreach (LineOrder o in orders)
        {
            Assert.Equal(LineRefusal.None, LineRound.Check(rules, s, 0, o));
        }

        Assert.Equal(LineRefusal.TooEarly, LineRound.Check(rules, s, 0, LineOrder.Retreat));
        Assert.Equal(LineRefusal.NotInReserve, LineRound.Check(rules, s, 0, LineOrder.Enter(0, 1)));
        Assert.Equal(LineRefusal.NoColumn, LineRound.Check(rules, s, 0, LineOrder.Enter(10, 3)));
        Assert.Equal(LineRefusal.NoColumn, LineRound.Check(rules, s, 0, LineOrder.Press(-1)));
        Assert.Throws<InvalidOperationException>(() => LineRound.Play(rules, s, LineOrder.Retreat, None, LineDice.Fixed(11, 11, 11)));

        // The hands are dealt once, by the key: of the Приёмы whose conditions hold; three, or four for a great commander.
        LineState dealt = LineRound.Deal(rules, s, DiceKey.Sandbox(867, 1));
        Assert.Equal(dealt.Hand[0], LineRound.Deal(rules, s, DiceKey.Sandbox(867, 1)).Hand[0]);
        Assert.Equal(new[] { -1, -1, -1, -1 }, s.Hand[0]);
        for (int side = 0; side < 2; side++)
        {
            var seen = new List<int>();
            for (int slot = 0; slot < LineState.HandSlots; slot++)
            {
                int card = dealt.Hand[side][slot];
                Assert.Equal(slot < 3, card >= 0);
                if (card >= 0)
                {
                    Assert.True(LineRound.CanHold(rules, s, side, rules.Cards[card]), rules.Cards[card].Id);
                    Assert.DoesNotContain(card, seen);
                    seen.Add(card);
                }
            }
        }

        // The Danes have no king, no bishop and no hill to defend; Wessex has no shooters and attacks nothing.
        string[] Can(int side) => rules.Cards.FindAll(c => LineRound.CanHold(rules, s, side, c)).ConvertAll(c => c.Id).ToArray();
        Assert.Equal(new[] { "shield_wall", "arrow_rain", "lid_charge", "rally", "run_down" }, Can(0));
        Assert.Equal(new[] { "shield_wall", "slope", "lid_charge", "royal_banner", "rally", "run_down" }, Can(1));
        s.Sides[1].Bishop = true;
        s.Sides[1].Martial = 14;
        Assert.Contains("blessing", Can(1));
        LineState four = LineRound.Deal(rules, s, DiceKey.Sandbox(867, 2));
        Assert.True(four.Hand[1][3] >= 0);
        Assert.Equal(-1, four.Hand[0][3]);

        // The shuffle depends on the key: over many keys every allowed Приём comes to the hand.
        var met = new SortedSet<int>();
        for (ulong k = 0; k < 40; k++)
        {
            foreach (int card in LineRound.Deal(rules, s, DiceKey.Sandbox(867, k)).Hand[0])
            {
                met.Add(card);
            }
        }

        Assert.Equal(5, met.Count - (met.Contains(-1) ? 1 : 0));

        // The Приёмы of the hand join the list where they fit; from the Сеча one may retreat.
        dealt.Round = 1;
        orders.Clear();
        LineRound.LegalOrders(rules, dealt, 0, orders, withRetreat: true);
        Assert.Equal(LineOrder.Retreat, orders[orders.Count - 1]);
        foreach (LineOrder o in orders)
        {
            Assert.Equal(LineRefusal.None, LineRound.Check(rules, dealt, 0, o));
        }

        // A Стычка has nothing to press on.
        LineState sk = LineKit.Skirmish(LineKit.Card("u.fyrd", 300), LineKit.Card("u.fyrd", 300));
        Assert.Equal(LineRefusal.NoPressInSkirmish, LineRound.Check(rules, sk, 0, LineOrder.Press(0)));
        orders.Clear();
        LineRound.LegalOrders(rules, sk, 1, orders);
        Assert.Equal(new[] { None, LineOrder.Brace(0) }, orders);
    }

    [Fact]
    public void Deploy_Rules()
    {
        // 22 §4.2: every column has a card; the Запас holds at most two cards and a third of the Мощь.
        LineRules rules = Rules;
        LineState s = LineKit.GreatArmyAtWessex();
        Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(rules, s, 0));
        Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(rules, s, 1));

        s.Col[0][7] = s.Col[0][8] = s.Col[0][9] = LineKit.Mid;
        Assert.Equal(LineDeployRefusal.EmptyColumn, LineRound.CheckDeploy(rules, s, 0));
        s.Col[0][7] = LineKit.Right;
        s.Col[0][8] = s.Col[0][9] = LineKit.Reserve;
        Assert.Equal(LineDeployRefusal.ReserveCards, LineRound.CheckDeploy(rules, s, 0));

        // Wessex (Мощь 614): the court (120) and the fyrd of 371 (70) in the Запас are 31 % — allowed; the court and the
        // fyrd of 480 (91) are 34 % — too much.
        s.Col[1][0] = LineKit.Reserve;
        Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(rules, s, 1));
        s.Col[1][s.Col[1].Length - 1] = LineKit.Right;
        s.Col[1][4] = LineKit.Reserve;
        Assert.Equal(LineDeployRefusal.ReservePower, LineRound.CheckDeploy(rules, s, 1));
        s.Col[1][7] = 3 + 1;
        Assert.Equal(LineDeployRefusal.NoColumn, LineRound.CheckDeploy(rules, s, 1));
    }

    [Fact]
    public void End_OfTheBattle()
    {
        LineRules rules = Rules;

        // 22 §4.10 п. 1: a broken line loses at the end of the round; of two broken lines the lower one; equal — the defence.
        LineState s = LineKit.Mirror(1);
        Round(s, None, None, 11, 10, 11);
        Assert.True(s.Decided);
        Assert.Equal(LineFlags.Decided | LineFlags.Broken, s.Flags);
        Assert.Equal(new[] { 0, -1 }, s.Morale);
        Assert.Equal(LineState.Attacker, s.Winner);
        Assert.Equal(LineRefusal.BattleOver, LineRound.Check(rules, s, 0, None));
        var orders = new List<LineOrder>();
        LineRound.LegalOrders(rules, s, 0, orders);
        Assert.Empty(orders);

        s = LineKit.Mirror(1);
        Round(s, None, None, 10, 10, 16);
        Assert.Equal(new[] { -1, -1 }, s.Morale);
        Assert.Equal(LineState.Defender, s.Winner);

        s = LineKit.Mirror(2);
        Round(s, None, None, 11, 11, 10);
        Assert.Equal(new[] { 1, 0 }, s.Morale);
        Assert.Equal(LineState.Attacker, s.Winner);
        Assert.Equal(1, s.Round);

        // п. 2: after the Перелом the higher Дух takes the field; equal — the defence, unless a Приём gave the tie away.
        s = LineKit.Mirror();
        Round(s, None, None, 11, 11, 10);
        Round(s, None, None, 10, 10, 11);
        Assert.False(s.Decided);
        LineState tie = s.Clone();
        Round(s, None, None, 16, 10, 10);
        Assert.Equal(new[] { 3, 3 }, s.Morale);
        Assert.Equal(LineFlags.Decided, s.Flags);
        Assert.Equal(LineState.Defender, s.Winner);
        Assert.Equal(3, s.Round);

        tie.Flags |= LineFlags.WinsTieAttacker;
        Round(tie, None, None, 16, 10, 10);
        Assert.Equal(LineState.Attacker, tie.Winner);

        // «Отступить» — from the Сеча: an immediate defeat, no roll.
        s = LineKit.Mirror();
        Round(s, None, None, 11, 11, 11);
        LineRoundRecord r = Round(s, None, LineOrder.Retreat);
        Assert.Empty(r.Rolls);
        Assert.Equal(LineFlags.Decided | LineFlags.Retreated, s.Flags);
        Assert.Equal(LineState.Attacker, s.Winner);
        Assert.Equal(new[] { 8, 5 }, s.Morale);

        // The weights of the losses (22 §4.10 п. 4): men × the kind × 1,5 in a column that ended «Дрогнула» × 0,5 in the Запас.
        s = LineKit.GreatArmyAtWessex();
        s.Shaken[0] = 1 << LineKit.Left;
        Assert.Equal(MK.Core.Fx.FromInt(450), LineBuild.LossWeight(rules, s, 0, 0));
        Assert.Equal(MK.Core.Fx.FromInt(300), LineBuild.LossWeight(rules, s, 0, 4));
        Assert.Equal(MK.Core.Fx.FromInt(150), LineBuild.LossWeight(rules, s, 0, 10));
    }

    [Fact]
    public void Play_IsPure_AndTheDiceDoNotDependOnTheOrder()
    {
        LineRules rules = Rules;
        LineState start = LineRound.Deal(rules, LineKit.GreatArmyAtWessex("marsh,field,ford"), DiceKey.Sandbox(867, 7));
        var dice = new LineDice(DiceKey.Sandbox(867, 7));
        LineState copy = start.Clone();
        var first = new LineRoundRecord();
        LineState next = LineRound.Play(rules, start, None, None, dice, first);

        // The given state is not touched; the same call gives the same state and the same dice.
        Assert.Equal(copy.Morale, start.Morale);
        Assert.Equal(0, start.Round);
        var again = new LineRoundRecord();
        LineState next2 = LineRound.Play(rules, start, None, None, dice, again);
        Assert.Equal(next.Morale, next2.Morale);
        Assert.Equal(next.Shaken, next2.Shaken);
        Assert.Equal(first.Rolls.ConvertAll(x => x.Kept), again.Rolls.ConvertAll(x => x.Kept));

        // 22 §11.3: the die of column k is slot Круг × 16 + 9 + k, side 0; the second die of a sign 12 + k.
        DiceKey key = DiceKey.Sandbox(867, 7);
        for (int c = 0; c < 3; c++)
        {
            Assert.Equal(Dice.D20(key, Dice.Slot(0, 9 + c), 0), first.Rolls[c].First);
        }

        Assert.Equal(-1, first.Rolls[2].Sign);
        Assert.Equal(Dice.D20(key, Dice.Slot(0, 14), 0), first.Rolls[2].Second);
        Assert.Equal(Math.Min(first.Rolls[2].First, first.Rolls[2].Second), first.Rolls[2].Kept);

        // Another Наказ in the first round does not move the dice of the second one.
        LineState pressed = LineRound.Play(rules, start, LineOrder.Press(0), LineOrder.Brace(2), dice);
        var a = new LineRoundRecord();
        var b = new LineRoundRecord();
        if (!next.Decided && !pressed.Decided)
        {
            LineRound.Play(rules, next, None, None, dice, a);
            LineRound.Play(rules, pressed, None, None, dice, b);
            Assert.Equal(a.Rolls.ConvertAll(x => x.First), b.Rolls.ConvertAll(x => x.First));
            Assert.Equal(Dice.D20(key, Dice.Slot(1, 10), 0), a.Rolls[1].First);
        }

        // A Стычка rolls the die of the centre.
        LineState sk = LineKit.Skirmish(LineKit.Card("u.fyrd", 300), LineKit.Card("u.fyrd", 300));
        var one = new LineRoundRecord();
        LineRound.Play(rules, sk, None, None, dice, one);
        Assert.Equal(Dice.D20(key, Dice.Slot(0, 10), 0), Assert.Single(one.Rolls).First);
    }

    [Fact]
    public void Sandbox_DoesNotTouchTheWorld()
    {
        // Package 1 is a sandbox: a battle of the line reads the balance and its own state only; the hash of a world is the
        // same before and after it.
        (World world, _) = WorldFixture.Build(867);
        ulong before = world.ComputeHash();
        LineRules rules = Rules;
        LineState s = LineRound.Deal(rules, LineKit.GreatArmyAtWessex("marsh,field,hill"), DiceKey.Sandbox(world.Seed, 1));
        var dice = new LineDice(DiceKey.Sandbox(world.Seed, 1));
        int chance = LineOdds.Chance(rules, s).Percent;
        var orders = new List<LineOrder>();
        while (!s.Decided)
        {
            orders.Clear();
            LineRound.LegalOrders(rules, s, 0, orders);
            LineOrder pick = orders[(s.Round * 7) % orders.Count];
            s = LineRound.Play(rules, s, pick, None, dice);
        }

        Assert.InRange(chance, 1, 99);
        Assert.Equal(before, world.ComputeHash());
    }

    [Fact]
    public void Example_DanesAtWilton()
    {
        // 22 §4.14, played with the dice of the example (they are given there from the defender's side: 21 − d here).
        // Two things differ from the page of the example, both by the tables of 22 §4.8, which are the rule:
        //  — «Благословение епископа» gives Дух +1 (the example counts only its sign), so the end is 1 : 6, not 1 : 5;
        //  — «Стена щитов» is played in the first two rounds, so in the Перелом the defence gives no Наказ (the roll it
        //    covered was won anyway), and the Danes' sign in the middle is given here as the die it produced.
        LineRules rules = Rules;
        LineState s = LineKit.Battle(
            "field,field+ditch,ford",
            new[]
            {
                (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.n_bow", 300), 0),
                (LineKit.Card("u.crew", 300), 1), (LineKit.Card("u.crew", 300), 1), (LineKit.Card("u.retinue", 120, 14), 1),
                (LineKit.Card("u.crew", 300), 2), (LineKit.Card("u.crew", 300), LineKit.Reserve),
            },
            new[]
            {
                (LineKit.Card("u.fyrd", 400), 0), (LineKit.Card("u.town", 280), 0),
                (LineKit.Card("u.fyrd", 430, 8), 1), (LineKit.Card("u.thegns", 130), 1),
                (LineKit.Card("u.hired", 400, 8, true), 2), (LineKit.Card("u.fyrd", 480), LineKit.Reserve),
            },
            9,
            9);
        int wall = LineKit.CardIndex("shield_wall");
        int blessing = LineKit.CardIndex("blessing");
        s.Hand[0][0] = wall;
        s.Hand[1][0] = blessing;
        s.Hand[1][1] = wall;

        var needs = new int[3];
        LineBuild.Needs(rules, s, None, None, needs);
        Assert.Equal(new[] { 13, 12, 8 }, Array.ConvertAll(needs, LineBuild.NeedOfDefender));
        double chance = 100.0 * LineOdds.Chance(rules, s).Win / LineOdds.Chance(rules, s).Total;
        _out.WriteLine("22 §4.14: the attacker's chance " + chance.ToString("F1") + " % (the page: we hold the field in 60 of 100)");
        Console.WriteLine("line-example: the attacker's chance at Wilton " + chance.ToString("F1") + " %");

        // Сшибка: the fyrd of Hampshire enters the middle; the Danes cover the ford with the «Стена щитов».
        LineBuild.NeedsIf(rules, s, 1, LineOrder.Enter(5, 1), needs);
        Assert.Equal(9, LineBuild.NeedOfDefender(needs[1]));
        LineRoundRecord r = Round(s, LineOrder.Play(wall, 2), LineOrder.Enter(5, 1), 5, 15, 7, 0, 0, 12);
        Assert.Equal(new[] { 13, 9, 8 }, r.Rolls.ConvertAll(x => LineBuild.NeedOfDefender(x.Need)));
        Assert.Equal(new[] { 16, 6, 14 }, r.Rolls.ConvertAll(x => LineBuild.DieOfDefender(x.Kept)));
        Assert.Equal(new[] { 1, 0, 1 }, r.Rolls.ConvertAll(x => x.Winner));
        Assert.Equal(new[] { "pushed", "pushed", "pushed" }, r.Rolls.ConvertAll(x => rules.Rungs[x.Rung].Id));
        Assert.Equal(1, r.Rolls[2].RungRolled);            // «Смяли» by the die; the wall made it «Потеснили»
        Assert.Equal(new[] { 7, 8 }, s.Morale);

        // Сеча: the blessing on the left; the Danes' sixth crew enters on the right.
        r = Round(s, LineOrder.Enter(7, 2), LineOrder.Play(blessing, 0), 17, 9, 9, 19, 0, 0);
        Assert.Equal(new[] { 13, 10, 12 }, r.Rolls.ConvertAll(x => LineBuild.NeedOfDefender(x.Need)));
        Assert.Equal(new[] { 4, 12, 12 }, r.Rolls.ConvertAll(x => LineBuild.DieOfDefender(x.Kept)));
        Assert.Equal("crushed", rules.Rungs[r.Rolls[0].Rung].Id);
        Assert.True(s.IsShaken(1, 0));
        Assert.Equal(new[] { 5, 7 }, s.Morale);

        // Перелом: the shaken left wing needs 15+, rolls 20: «Смяли» and the Слава.
        r = Round(s, None, None, 1, 9, 16);
        Assert.Equal(new[] { 15, 10, 10 }, r.Rolls.ConvertAll(x => LineBuild.NeedOfDefender(x.Need)));
        Assert.Equal(new[] { 20, 12, 5 }, r.Rolls.ConvertAll(x => LineBuild.DieOfDefender(x.Kept)));
        Assert.Equal("crushed", rules.Rungs[r.Rolls[0].Rung].Id);
        Assert.Equal(3, r.Rolls[0].Loss);
        Assert.True(r.Rolls[0].ShakenCleared);
        Assert.Equal(new[] { 1, 6 }, s.Morale);
        Assert.True(s.Decided);
        Assert.Equal(LineState.Defender, s.Winner);
        Assert.Equal(LineFlags.Decided, s.Flags);
    }
}
