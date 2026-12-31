using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>22 §2.3–2.4, §4.4–4.5: Мощь, the main card, the arrows of the suits, the lines of the Надбавка, «Надо» and the sign.</summary>
public class LineBuildTests
{
    private static readonly LineOrder None = LineOrder.None;

    private static List<LinePart> Parts(LineState s, int col, LineOrder a, LineOrder d, out int margin)
    {
        var parts = new List<LinePart>();
        margin = LineBuild.Margin(LineKit.Rules, s, col, a, d, parts);
        return parts;
    }

    private static int Value(List<LinePart> parts, LinePartKind kind, int side)
    {
        int sum = 0;
        foreach (LinePart p in parts)
        {
            sum += p.Kind == kind && p.Side == side ? p.Value : 0;
        }

        return sum;
    }

    [Theory]
    [InlineData(1000, 1000, 0)]
    [InlineData(1188, 1000, 0)]
    [InlineData(1189, 1000, 1)]
    [InlineData(1681, 1000, 1)]
    [InlineData(1682, 1000, 2)]
    [InlineData(2377, 1000, 2)]
    [InlineData(2378, 1000, 3)]
    [InlineData(3363, 1000, 3)]
    [InlineData(3364, 1000, 4)]
    [InlineData(4756, 1000, 4)]
    [InlineData(4757, 1000, 5)]
    [InlineData(90000, 1000, 5)]
    [InlineData(500, 0, 5)]
    [InlineData(0, 0, 0)]
    public void Numbers_Thresholds(long strong, long weak, int expected)
    {
        // 22 §4.5: R ≥ 1,19 → +1; ≥ 1,68 → +2; ≥ 2,38 → +3; ≥ 3,36 → +4; ≥ 4,76 → +5 — a table in whole numbers, no logarithm.
        Assert.Equal(expected, LineBuild.Numbers(LineKit.Rules, strong, weak));
    }

    [Fact]
    public void Numbers_GoToTheStrongerColumn_WithTheHintOfTheNextStep()
    {
        // The left column of 22 §4.14: two ship crews and the shooters (184,5) against a fyrd and the townsmen (118) is
        // 1,56 — «Числом +1» and «Обстрел +1» to the attacker: he needs 9+, the defender sees «Надо 13+».
        LineState s = LineKit.Battle(
            "field,field,field",
            new[] { (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.n_bow", 300), 0), (LineKit.Card("u.crew", 300), 1), (LineKit.Card("u.crew", 300), 2) },
            new[] { (LineKit.Card("u.fyrd", 400), 0), (LineKit.Card("u.town", 280), 0), (LineKit.Card("u.crew", 300), 1), (LineKit.Card("u.crew", 900), 2) },
            9,
            9);
        List<LinePart> parts = Parts(s, 0, None, None, out int margin);
        Assert.Equal(2, parts.Count);
        LinePart numbers = parts[0];
        Assert.Equal(LinePartKind.Numbers, numbers.Kind);
        Assert.Equal("numbers", numbers.Id);
        Assert.Equal("Числом", numbers.NameRu);
        Assert.Equal(0, numbers.Side);
        Assert.Equal(1, numbers.Value);
        Assert.Equal(185, numbers.PowerOurs);
        Assert.Equal(118, numbers.PowerTheirs);
        Assert.Equal(LinePartKind.Volley, parts[1].Kind);
        Assert.Equal("Обстрел", parts[1].NameRu);
        Assert.Equal(1, parts[1].Value);
        Assert.Equal(2, margin);
        Assert.Equal(9, LineBuild.Need(LineKit.Rules, margin));
        Assert.Equal(13, LineBuild.NeedOfDefender(9));

        // «Ещё N Мощи — и число изменится» (22 §2.4): the rung +1 holds while 184,5 ≥ 1,189 × theirs, so 38 more of the
        // defender's Мощь (155,2) takes it away; 14 more of the attacker's (198,5 = 1,682 × 118) makes it +2.
        Assert.Equal(38, numbers.ToDrop);
        Assert.Equal(14, numbers.ToRaise);

        // An equal column has no line at all; the right column is the defender's by a wide margin (198 against 66 is 3,0: +3).
        Assert.Empty(Parts(s, 1, None, None, out margin));
        Assert.Equal(0, margin);
        LinePart right = Assert.Single(Parts(s, 2, None, None, out margin));
        Assert.Equal(1, right.Side);
        Assert.Equal(3, right.Value);
        Assert.Equal(-3, margin);
        Assert.Equal(14, LineBuild.Need(LineKit.Rules, margin));
        Assert.Equal(8, LineBuild.NeedOfDefender(14));
        Assert.Equal(20, LineBuild.DieOfDefender(1));
    }

    [Fact]
    public void Need_IsClamped_AndEqualSidesNeedEleven()
    {
        LineRules rules = LineKit.Rules;
        Assert.Equal(11, LineBuild.Need(rules, 0));
        Assert.Equal(2, LineBuild.Need(rules, 9));
        Assert.Equal(2, LineBuild.Need(rules, 30));
        Assert.Equal(20, LineBuild.Need(rules, -9));
        Assert.Equal(20, LineBuild.Need(rules, -30));
        Assert.Equal(11, LineBuild.NeedOfDefender(11));
    }

    [Fact]
    public void Arrows_Table()
    {
        // 22 §2.3: Копья → Конные +2; Конные → Стрелки +2, дозор +1; no other arrows; a main card below a third gets none.
        LineRules rules = LineKit.Rules;
        LineCard spears = LineKit.Card("u.fyrd", 400);
        LineCard riders = LineKit.Card("u.horse", 300);
        LineCard scouts = LineKit.Card("u.scouts", 100);
        LineCard shooters = LineKit.Card("u.bow", 150);
        LineCard household = LineKit.Card("u.hired", 200);
        LineCard engines = LineKit.Card("u.engines", 100);

        Assert.Equal(2, LineBuild.Arrow(rules, spears, riders, out string text));
        Assert.False(string.IsNullOrEmpty(text));
        Assert.Equal(0, LineBuild.Arrow(rules, riders, spears, out _));
        Assert.Equal(2, LineBuild.Arrow(rules, riders, shooters, out _));
        Assert.Equal(1, LineBuild.Arrow(rules, scouts, shooters, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, shooters, riders, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, shooters, spears, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, spears, shooters, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, spears, spears, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, household, riders, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, household, spears, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, spears, household, out _));
        Assert.Equal(0, LineBuild.Arrow(rules, engines, riders, out _));
        Assert.Equal(2, LineBuild.Arrow(rules, spears, scouts, out _));

        // The fair share: the arrow acts while our main card is at least 33 % of theirs.
        LineCard big = LineKit.Card("u.horse", 1000);            // Мощь 170
        Assert.Equal(2, LineBuild.Arrow(rules, LineKit.Card("u.fyrd", 296), big, out _));   // 56,24 ≥ 56,1
        Assert.Equal(0, LineBuild.Arrow(rules, LineKit.Card("u.fyrd", 295), big, out _));   // 56,05 < 56,1

        // The table is whole: the data has exactly these rows.
        Assert.Equal(2, rules.Arrows.Count);
    }

    [Theory]
    [InlineData("field", 2, 2)]
    [InlineData("hill", 2, 2)]
    [InlineData("wood", 0, 0)]
    [InlineData("steep", 0, 2)]
    [InlineData("field+rampart", 0, 0)]
    public void Arrows_AreDeniedToRidersByTheGround(string cell, int attackerArrow, int defenderArrow)
    {
        // 22 §3.1–3.2: no arrow for Конные in the Лес and at the Вал (either side), and for the attacker on the Круча.
        LineState attack = LineKit.Battle(
            cell + ",field,field",
            new[] { (LineKit.Card("u.horse", 200), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) },
            new[] { (LineKit.Card("u.bow", 300), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) },
            8,
            8);
        Assert.Equal(attackerArrow, Value(Parts(attack, 0, None, None, out _), LinePartKind.Arrow, 0));

        LineState defend = LineKit.Battle(
            cell + ",field,field",
            new[] { (LineKit.Card("u.bow", 300), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) },
            new[] { (LineKit.Card("u.horse", 200), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) },
            8,
            8);
        Assert.Equal(defenderArrow, Value(Parts(defend, 0, None, None, out _), LinePartKind.Arrow, 1));
    }

    [Fact]
    public void MainCard_IsStrongest()
    {
        // 22 §2.4: the main card is the strongest by Мощь; the suit and the arrow of the column are its suit and arrow.
        LineState s = LineKit.Battle(
            "field,field,field",
            new[]
            {
                (LineKit.Card("u.bow", 100), 0), (LineKit.Card("u.fyrd", 300), 0), (LineKit.Card("u.horse", 200), 0),      // 15 / 57 / 34
                (LineKit.Card("u.fyrd", 200), 1), (LineKit.Card("u.fyrd", 200), 1),                                        // equal: the earlier
                (LineKit.Card("u.horse", 400), 2), (LineKit.Card("u.fyrd", 300), 2), (LineKit.Card("u.fyrd", 300), LineKit.Reserve),
            },
            new[] { (LineKit.Card("u.horse", 300), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.bow", 300), 2) },
            8,
            8);
        LineRules rules = LineKit.Rules;
        Assert.Equal(1, LineBuild.MainCard(s, 0, 0));
        Assert.Equal(rules.SuitIndex("spears"), LineBuild.ColumnSuit(s, 0, 0));
        Assert.Equal(3, LineBuild.MainCard(s, 0, 1));
        Assert.Equal(5, LineBuild.MainCard(s, 0, 2));
        Assert.Equal(rules.SuitIndex("riders"), LineBuild.ColumnSuit(s, 0, 2));
        Assert.Equal(0, LineBuild.MainCard(s, 1, 0));

        // Мощь of a column is the plain sum, a card of the Запас is in no column.
        Assert.Equal(s.Sides[0].Cards[5].Power + s.Sides[0].Cards[6].Power, LineBuild.ColumnPower(s, 0, 2));
        Assert.Equal(68 + 57, LineBuild.Shown(LineBuild.ColumnPower(s, 0, 2)));

        // The arrow comes from the main card: Копья of the left column against Конные; Конные of the right column against Стрелки.
        Assert.Equal(2, Value(Parts(s, 0, None, None, out _), LinePartKind.Arrow, 0));
        Assert.Equal(2, Value(Parts(s, 2, None, None, out _), LinePartKind.Arrow, 0));

        // Cut the main fyrd of the left column in two: the horse becomes the main card and the arrow is gone (22 §2.4).
        LineState cut = LineKit.Battle(
            "field,field,field",
            new[]
            {
                (LineKit.Card("u.bow", 100), 0), (LineKit.Card("u.fyrd", 150), 0), (LineKit.Card("u.fyrd", 150), 0), (LineKit.Card("u.horse", 200), 0),
                (LineKit.Card("u.fyrd", 200), 1), (LineKit.Card("u.fyrd", 200), 2),
            },
            new[] { (LineKit.Card("u.horse", 300), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.bow", 300), 2) },
            8,
            8);
        Assert.Equal(3, LineBuild.MainCard(cut, 0, 0));
        Assert.Equal(0, Value(Parts(cut, 0, None, None, out _), LinePartKind.Arrow, 0));
    }

    [Fact]
    public void Power_FollowsTheFormula()
    {
        // 22 §2.4: люди / 100 × (атака + защита) / 2 × (1 + 0,10 × Выучка + 0,10 × Снаряжение); the numbers of 22 §9.2.
        Assert.Equal(120, LineBuild.Shown(LineKit.Card("u.hired", 400).Power));
        Assert.Equal(91, LineBuild.Shown(LineKit.Card("u.fyrd", 480).Power));
        Assert.Equal(82, LineBuild.Shown(LineKit.Card("u.fyrd", 430).Power));
        Assert.Equal(76, LineBuild.Shown(LineKit.Card("u.fyrd", 400).Power));
        Assert.Equal(70, LineBuild.Shown(LineKit.Card("u.fyrd", 371).Power));
        Assert.Equal(42, LineBuild.Shown(LineKit.Card("u.town", 280).Power));
        Assert.Equal(40, LineBuild.Shown(LineKit.Card("u.church", 234).Power));
        Assert.Equal(37, LineBuild.Shown(LineKit.Card("u.retinue", 120).Power));
        Assert.Equal(66, LineBuild.Shown(LineKit.Card("u.crew", 300).Power));
        Assert.Equal(16, LineBuild.Shown(LineKit.Card("u.scouts", 100).Power));
        Assert.Equal(19, LineBuild.Shown(LineKit.Card("u.dane_riders", 120).Power));
        Assert.Equal(20, LineBuild.Shown(LineKit.Card("u.guard", 120).Power));

        // Not rounded inside: a fyrd of 480 is 91,2.
        Assert.Equal(912L * LineBuild.PowerUnit / 10, LineKit.Card("u.fyrd", 480).Power);

        // Выучка and Снаряжение: +10 % a step, capped by the data (3 and 2).
        long plain = LineKit.Card("u.fyrd", 400).Power;
        Assert.Equal(plain * 110 / 100, LineKit.Card("u.fyrd", 400, drill: 1).Power);
        Assert.Equal(plain * 130 / 100, LineKit.Card("u.fyrd", 400, drill: 2, gear: 1).Power);
        Assert.Equal(plain * 150 / 100, LineKit.Card("u.fyrd", 400, drill: 9, gear: 9).Power);
    }

    [Fact]
    public void Volley_Rules()
    {
        // 22 §4.5 «Обстрел»: +2 against a main card without Стена щитов and Броня, else +1; −1 when the shooters are fewer
        // than a tenth of the enemy column; nothing when the enemy column has Конные of half our shooters; −1 in the Лес.
        int Volley(string cell, (LineCard, int)[] a, (LineCard, int)[] d)
        {
            var la = new List<(LineCard, int)>(a) { (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) };
            var ld = new List<(LineCard, int)>(d) { (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) };
            LineState s = LineKit.Battle(cell + ",field,field", la.ToArray(), ld.ToArray(), 8, 8);
            return Value(Parts(s, 0, None, None, out _), LinePartKind.Volley, 0);
        }

        (LineCard, int)[] shooters = { (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.n_bow", 300), 0) };
        Assert.Equal(1, Volley("field", shooters, new[] { (LineKit.Card("u.fyrd", 400), 0) }));                                  // Стена щитов
        Assert.Equal(2, Volley("field", shooters, new[] { (LineKit.Card("u.landfyrd", 900), 0) }));                              // nothing
        Assert.Equal(1, Volley("field", shooters, new[] { (LineKit.Card("u.hired", 300), 0) }));                                 // Броня
        Assert.Equal(1, Volley("wood", shooters, new[] { (LineKit.Card("u.landfyrd", 900), 0) }));                               // Лес −1
        Assert.Equal(0, Volley("wood", shooters, new[] { (LineKit.Card("u.fyrd", 400), 0) }));
        Assert.Equal(0, Volley("field", shooters, new[] { (LineKit.Card("u.fyrd", 400), 0), (LineKit.Card("u.horse", 150), 0) }));    // Конные ≥ half
        Assert.Equal(1, Volley("field", shooters, new[] { (LineKit.Card("u.fyrd", 400), 0), (LineKit.Card("u.horse", 149), 0) }));
        (LineCard, int)[] few = { (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.n_bow", 89), 0) };
        Assert.Equal(1, Volley("field", few, new[] { (LineKit.Card("u.landfyrd", 900), 0) }));                                   // 89 < 10 % of 900
        (LineCard, int)[] enough = { (LineKit.Card("u.crew", 300), 0), (LineKit.Card("u.n_bow", 90), 0) };
        Assert.Equal(2, Volley("field", enough, new[] { (LineKit.Card("u.landfyrd", 900), 0) }));
        Assert.Equal(0, Volley("field", new[] { (LineKit.Card("u.crew", 300), 0) }, new[] { (LineKit.Card("u.fyrd", 400), 0) }));    // no shooters
    }

    [Fact]
    public void Place_Leader_Walls()
    {
        // 22 §3, §4.5: the tile and the work go to the defence and are capped together; a work helps only its master;
        // «На стенах» is a line of its own; the best leader of a column counts once.
        (LineCard, int)[] attack = { (LineKit.Card("u.fyrd", 300, 14), 0), (LineKit.Card("u.fyrd", 10, 8), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.hired", 150), 2) };
        (LineCard, int)[] defend = { (LineKit.Card("u.guard", 475, 8), 0), (LineKit.Card("u.fyrd", 300, 7), 1), (LineKit.Card("u.fyrd", 300), 2) };
        LineState s = LineKit.Battle("hill+rampart,marsh,marsh", attack, defend, 8, 8);

        List<LinePart> left = Parts(s, 0, None, None, out int margin);
        Assert.Equal(2, Value(left, LinePartKind.Place, 1));                                     // Холм +1, Вал +1
        Assert.Equal(1, Value(left, LinePartKind.OnWalls, 1));
        Assert.Equal(2, Value(left, LinePartKind.Leader, 0));                                    // Удаль 14 → +2, once
        Assert.Equal(1, Value(left, LinePartKind.Leader, 1));
        Assert.Equal(2 - 1 - 2 - 1 - Value(left, LinePartKind.Numbers, 1), margin);
        Assert.Contains(left, p => p.Kind == LinePartKind.Place && p.Note == "Холм" && p.Value == 1);
        Assert.Contains(left, p => p.Kind == LinePartKind.Place && p.Note == "Вал" && p.Value == 1);

        Assert.Equal(1, Value(Parts(s, 1, None, None, out _), LinePartKind.Place, 1));           // Болото +1
        Assert.Equal(0, Value(Parts(s, 1, None, None, out _), LinePartKind.Leader, 1));          // Удаль 7 is below 8
        Assert.Equal(2, Value(Parts(s, 2, None, None, out _), LinePartKind.Place, 1));           // Болото against a Дружина: +1 more

        // The works of a stranger do not help him: only the tile is left, and the walls are not his.
        LineState stranger = LineKit.Battle("hill+rampart,marsh,marsh", attack, defend, 8, 8, LineFieldFlags.None);
        left = Parts(stranger, 0, None, None, out _);
        Assert.Equal(1, Value(left, LinePartKind.Place, 1));
        Assert.Equal(0, Value(left, LinePartKind.OnWalls, 1));

        // «Тесно» at the Вал: the attacker's «Числом» is at most +1; the cap of the «Место» is +2 even on the Круча.
        (LineCard, int)[] mass = { (LineKit.Card("u.fyrd", 3000), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) };
        (LineCard, int)[] thin = { (LineKit.Card("u.fyrd", 300), 0), (LineKit.Card("u.fyrd", 300), 1), (LineKit.Card("u.fyrd", 300), 2) };
        Assert.Equal(5, Value(Parts(LineKit.Battle("field,field,field", mass, thin, 8, 8), 0, None, None, out _), LinePartKind.Numbers, 0));
        List<LinePart> tight = Parts(LineKit.Battle("hill+rampart,field,field", mass, thin, 8, 8), 0, None, None, out _);
        Assert.Equal(1, Value(tight, LinePartKind.Numbers, 0));
        Assert.Contains(tight, p => p.Kind == LinePartKind.Numbers && p.Note == "Тесно");
        Assert.Equal(5, Value(Parts(LineKit.Battle("hill+rampart,field,field", mass, thin, 8, 8, LineFieldFlags.None), 0, None, None, out _), LinePartKind.Numbers, 0));
    }

    [Fact]
    public void Sign_ClampsToOne()
    {
        // 22 §4.4: the signs of the sides add up and are cut to −1…+1 a column.
        LineRules rules = LineKit.Rules;
        int slope = LineKit.CardIndex("slope");
        int blessing = LineKit.CardIndex("blessing");
        LineState s = LineKit.Mirror(8, "marsh+stakes,hill,ford");

        // The Сшибка: the stakes give the defence a Благой знак, the ford gives the attacker a Дурной one.
        Assert.Equal(-1, LineBuild.Sign(rules, s, 0, None, None));
        Assert.Equal(0, LineBuild.Sign(rules, s, 1, None, None));
        Assert.Equal(-1, LineBuild.Sign(rules, s, 2, None, None));

        // Two signs against the attacker are still one worse die; a sign each way is no sign.
        Assert.Equal(-1, LineBuild.Sign(rules, s, 0, None, LineOrder.Play(slope, 0)));
        Assert.Equal(-1, LineBuild.Sign(rules, s, 2, None, LineOrder.Play(slope, 2)));
        Assert.Equal(0, LineBuild.Sign(rules, s, 0, LineOrder.Play(blessing, 0), None));
        Assert.Equal(0, LineBuild.Sign(rules, s, 0, LineOrder.Play(blessing, 0), LineOrder.Play(blessing, 1)));
        Assert.Equal(1, LineBuild.Sign(rules, s, 1, LineOrder.Play(blessing, 1), None));
        Assert.Equal(-1, LineBuild.Sign(rules, s, 1, None, LineOrder.Play(slope, 1)));
        Assert.Equal(0, LineBuild.Sign(rules, s, 1, LineOrder.Play(blessing, 1), LineOrder.Play(slope, 1)));

        // From the Сеча on the ford and the stakes are silent.
        Assert.Equal(0, LineBuild.SignAt(rules, s, 0, 1, None, None));
        Assert.Equal(0, LineBuild.SignAt(rules, s, 2, 2, None, None));

        // The works of a stranger give no sign; the shore gives one only to those who came from the water; a bridge takes
        // the Дурной знак of the ford away.
        Assert.Equal(0, LineBuild.Sign(rules, LineKit.Mirror(8, "marsh+stakes,hill,ford").WithField(LineFieldFlags.None), 0, None, None));
        Assert.Equal(0, LineBuild.Sign(rules, LineKit.Mirror(8, "shore,field,field"), 0, None, None));
        Assert.Equal(-1, LineBuild.Sign(rules, LineKit.Mirror(8, "shore,field,field").WithField(LineFieldFlags.FromWater), 0, None, None));
        Assert.Equal(0, LineBuild.Sign(rules, LineKit.Mirror(8, "field,field,ford+bridge"), 2, None, None));

        // On the table a sign is two dice: the attacker keeps the worse one at the ford, the better one under a blessing.
        s.Hand[0][0] = blessing;
        s.Round = 1;
        var record = new LineRoundRecord();
        LineRound.Apply(rules, s, LineOrder.Play(blessing, 1), None, LineDice.Fixed(0, 0, 0, 0, 0, 0, 9, 4, 9, 0, 17, 0), record);
        Assert.Equal(1, record.Rolls[1].Sign);
        Assert.Equal(4, record.Rolls[1].First);
        Assert.Equal(17, record.Rolls[1].Second);
        Assert.Equal(17, record.Rolls[1].Kept);
        Assert.Equal(0, record.Rolls[0].Second);

        LineState ford = LineKit.Mirror(8, "field,field,ford");
        LineRound.Apply(rules, ford, None, None, LineDice.Fixed(9, 9, 18, 0, 0, 3), record);
        Assert.Equal(-1, record.Rolls[2].Sign);
        Assert.Equal(3, record.Rolls[2].Kept);
        Assert.Equal(1, record.Rolls[2].Winner);
    }

    [Fact]
    public void Explain_GivesThePageReadyNumbers()
    {
        // 22 §13.2: the sheet under «Надо N+» — the lines add up to the need; nothing is left for the page to count.
        LineRules rules = LineKit.Rules;
        LineState s = LineKit.GreatArmyAtWessex("marsh,field+ditch,ford");
        for (int c = 0; c < 3; c++)
        {
            LineNeedView view = LineBuild.Explain(rules, s, c, LineOrder.Press(1), LineOrder.Brace(0));
            int sum = 0;
            foreach (LinePart p in view.Parts)
            {
                Assert.False(string.IsNullOrEmpty(p.NameRu));
                Assert.False(string.IsNullOrEmpty(p.Id));
                Assert.NotEqual(0, p.Value);
                sum += p.Side == 0 ? p.Value : -p.Value;
            }

            Assert.Equal(view.Margin, sum);
            Assert.Equal(Math.Clamp(11 - sum, 2, 20), view.NeedAttacker);
            Assert.Equal(22 - view.NeedAttacker, view.NeedDefender);
            Assert.Equal(rules.ColumnNamesRu[c], view.ColumnNameRu);
            Assert.Equal(LineBuild.Shown(LineBuild.ColumnPower(s, 0, c)), view.PowerAttacker);
            Assert.Equal(c == 2 ? -1 : 0, view.Sign);
        }

        Assert.Equal("Середина", LineBuild.Explain(rules, LineKit.Skirmish(LineKit.Card("u.fyrd", 300), LineKit.Card("u.fyrd", 300)), 0, None, None).ColumnNameRu);
    }

    [Fact]
    public void MoraleStart_IsCapped_AndSkirmishIsRecognised()
    {
        // 22 §4.9: 8 + pluses (at most +2) − minuses (at most 2): 6…10.
        LineRules rules = LineKit.Rules;
        Assert.Equal(8, LineBuild.MoraleStart(rules, 0, 0, out bool capped));
        Assert.False(capped);
        Assert.Equal(10, LineBuild.MoraleStart(rules, 2, 0, out capped));
        Assert.False(capped);
        Assert.Equal(10, LineBuild.MoraleStart(rules, 5, 0, out capped));
        Assert.True(capped);
        Assert.Equal(6, LineBuild.MoraleStart(rules, 0, 4, out capped));
        Assert.True(capped);
        Assert.Equal(8, LineBuild.MoraleStart(rules, 3, 3, out _));

        // 22 §4.1: both sides below 500 men, or a side with fewer than three cards.
        Assert.True(LineBuild.IsSkirmish(rules, 499, 5, 499, 5));
        Assert.False(LineBuild.IsSkirmish(rules, 500, 5, 499, 5));
        Assert.True(LineBuild.IsSkirmish(rules, 3000, 2, 3000, 9));
        Assert.True(LineBuild.IsSkirmish(rules, 3000, 9, 3000, 2));
        Assert.False(LineBuild.IsSkirmish(rules, 3000, 3, 3000, 3));
    }
}

internal static class LineStateTestExtensions
{
    internal static LineState WithField(this LineState state, LineFieldFlags flags)
    {
        state.Field = flags;
        return state;
    }
}
