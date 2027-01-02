using System.Diagnostics;
using MK.Sim.War;
using Xunit.Abstractions;

namespace MK.Sim.Tests.Line;

/// <summary>22 §9.1: the one forecast — exact, agrees with played battles, fits the budget, and does not reward splitting cards.</summary>
public class LineOddsTests
{
    private const int Battles = 200_000;

    private readonly ITestOutputHelper _out;

    public LineOddsTests(ITestOutputHelper output) => _out = output;

    private static double Pct(LineChance c) => 100.0 * c.Win / c.Total;

    /// <summary>Plays the «уставный бой» of 22 §9.1 many times with the real dice: no Наказы, the Запас settled as the forecast settles it.</summary>
    private static double Played(LineState start, int battles, ulong seed)
    {
        LineRules rules = LineKit.Rules;
        LineState settled = LineOdds.Settle(rules, start);
        int wins = 0;
        for (int i = 0; i < battles; i++)
        {
            LineState s = settled.Clone();
            var dice = new LineDice(DiceKey.Sandbox(seed, (ulong)i));
            while (!s.Decided)
            {
                LineRound.Apply(rules, s, LineOrder.None, LineOrder.None, dice);
            }

            wins += s.Winner == LineState.Attacker ? 1 : 0;
        }

        return 100.0 * wins / battles;
    }

    public static IEnumerable<object[]> Scenes()
    {
        yield return new object[] { "mirror" };
        yield return new object[] { "great_army_flat" };
        yield return new object[] { "great_army_winchester" };
        yield return new object[] { "ford_stakes_rampart" };
        yield return new object[] { "skirmish" };
        yield return new object[] { "second_round_shaken" };
    }

    private static LineState Scene(string id)
    {
        switch (id)
        {
            case "mirror":
                return LineKit.Mirror();
            case "great_army_flat":
                return LineKit.GreatArmyAtWessex();
            case "great_army_winchester":
                return LineKit.GreatArmyAtWessex("marsh,field,hill");
            case "ford_stakes_rampart":
                return LineKit.GreatArmyAtWessex("marsh+stakes,field+rampart,ford");
            case "skirmish":
                return LineKit.Skirmish(LineKit.Card("u.band", 180), LineKit.Card("u.thegns", 120, 8), 8, "hill");
            default:
                // A battle caught in the middle: the second round, marks on both sides, a spent «Стойкие».
                LineState s = LineKit.GreatArmyAtWessex("field,hill,field");
                s.Round = 1;
                s.Morale[0] = 6;
                s.Morale[1] = 7;
                s.Shaken[0] = 1 << LineKit.Right;
                s.Shaken[1] = 1 << LineKit.Mid;
                s.SteadyUsed[1] = 1 << LineKit.Left;
                return s;
        }
    }

    [Theory]
    [MemberData(nameof(Scenes))]
    public void LineOdds_AgreesWithMonteCarlo(string scene)
    {
        LineState start = Scene(scene);
        LineChance chance = LineOdds.Chance(LineKit.Rules, start);
        double exact = Pct(chance);
        double played = Played(start, Battles, 867);
        _out.WriteLine(scene + ": exact " + exact.ToString("F2") + " %, played " + played.ToString("F2") + " % of " + Battles);
        Console.WriteLine("line-odds: " + scene + ": exact " + exact.ToString("F2") + " %, played " + played.ToString("F2") + " %");
        Assert.True(Math.Abs(exact - played) <= 1.0, scene + ": exact " + exact.ToString("F2") + " vs played " + played.ToString("F2"));
    }

    [Fact]
    public void LineOdds_IsExact_OnACountedCase()
    {
        // One column, one round left, «Надо 11+», Дух 1 : 1: the attacker wins on 11…20 — ten faces of twenty.
        LineState s = LineKit.Skirmish(LineKit.Card("u.fyrd", 300), LineKit.Card("u.fyrd", 300), 1);
        s.Round = LineRules.RoundCount - 1;
        LineChance c = LineOdds.Chance(LineKit.Rules, s);
        Assert.Equal(c.Total, c.Win * 2);
        Assert.Equal(50, c.Percent);

        // Дух 2 : 1: the defender breaks on any won roll; the attacker survives a lost one only when it costs 1 (faces 6…10),
        // and then the higher Дух… is equal 1 : 1 — the field stays with the defence. So still ten faces of twenty.
        s.Morale[0] = 2;
        Assert.Equal(500, LineOdds.Chance(LineKit.Rules, s).PerMille);

        // Дух 3 : 1: faces 6…10 leave 2 : 1 — the attacker's field. Fifteen faces of twenty.
        s.Morale[0] = 3;
        Assert.Equal(750, LineOdds.Chance(LineKit.Rules, s).PerMille);

        // A decided battle has no chance left to count.
        s.Flags |= LineFlags.Decided;
        s.Winner = LineState.Defender;
        Assert.Equal(0, LineOdds.Chance(LineKit.Rules, s).Percent);
    }

    [Fact]
    public void LineOdds_CountsEveryOutcome_AndSpendsNoState()
    {
        LineRules rules = LineKit.Rules;
        LineState s = LineKit.GreatArmyAtWessex("marsh,field,ford");
        LineState before = s.Clone();
        LineOddsInput input = LineOdds.Statutory(rules, s);
        LineChance direct = LineOdds.Compute(rules, input);
        LineChance cached = LineOdds.Chance(rules, s);
        LineChance again = LineOdds.Chance(rules, s);
        Assert.Equal(direct, cached);
        Assert.Equal(cached, again);

        // Nine rolls, one of them under a sign (the ford in the Сшибка): 20⁸ × 400 outcomes, none lost.
        ulong total = 400;
        for (int i = 0; i < 8; i++)
        {
            total *= 20;
        }

        Assert.Equal(total, direct.Total);
        Assert.Equal(before.Col[0], s.Col[0]);
        Assert.Equal(before.Col[1], s.Col[1]);
        Assert.Equal(before.Morale, s.Morale);
        Assert.Equal(LineOdds.Statutory(rules, s), input);
    }

    [Fact]
    public void LineOdds_StaysInBounds_WhenEveryRollHasASign()
    {
        // Nine rolls under a sign are 400⁹ outcomes — more than 64 bits hold: the count is scaled down on the way and must
        // stay a chance, ordered as the signs order it.
        LineRules rules = LineKit.Rules;
        double At(int sign)
        {
            LineOddsInput input = LineOdds.Statutory(rules, LineKit.Mirror(10));
            for (int i = 0; i < input.Signs.Length; i++)
            {
                input.Signs[i] = sign;
            }

            LineChance c = LineOdds.Compute(rules, input);
            Assert.True(c.Win <= c.Total && c.Total >= 1UL << 38, sign + ": " + c.Win + " of " + c.Total);
            return Pct(c);
        }

        double bad = At(-1);
        double none = At(0);
        double good = At(1);
        _out.WriteLine("signs −1 / 0 / +1: " + bad.ToString("F2") + " / " + none.ToString("F2") + " / " + good.ToString("F2"));
        Assert.True(bad < 15 && none > 40 && none < 50 && good > 85, bad + " / " + none + " / " + good);

        // A sign each way mirrors the battle but for the tie, which is the defender's: P(+1) + P(−1) < 100.
        Assert.InRange(100 - good - bad, 0.0, 6.0);
    }

    [Fact]
    public void LineOdds_MovesWithTheField()
    {
        // 22 §9.3 №13–15: every tile and work on the defender's side costs the attacker chances.
        LineRules rules = LineKit.Rules;
        double flat = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex()));
        double ditch = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex("field,field+ditch,field")));
        double hill = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex("hill,field,field")));
        double rampart = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex("field,field+rampart,field")));
        double morale = Pct(LineOdds.Chance(rules, LineKit.Battle("field,field,field", LineKit.GreatArmy(), LineKit.Wessex(), 9, 9)));
        string line = "flat " + flat.ToString("F1") + ", ditch " + ditch.ToString("F1") + ", hill " + hill.ToString("F1") + ", rampart " + rampart.ToString("F1")
            + ", Дух 9:9 " + morale.ToString("F1") + "; mirror " + Pct(LineOdds.Chance(rules, LineKit.Mirror())).ToString("F1");
        _out.WriteLine(line);
        Console.WriteLine("line-odds: " + line);
        Assert.True(ditch < flat && hill < flat && rampart <= ditch, line);
        Assert.True(morale > flat, line);
    }

    [Fact]
    public void Split_ChangesNothing()
    {
        // 22 §2.4, §9.3 №17: cutting every fyrd in two halves that stand in the same columns moves the forecast by ≤ 3 п.п.
        LineRules rules = LineKit.Rules;
        double whole = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex()));
        double split = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex(split: true)));
        double wholeLine = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex(withReserve: false)));
        double splitLine = Pct(LineOdds.Chance(rules, LineKit.GreatArmyAtWessex(split: true, withReserve: false)));
        string line = "whole " + whole.ToString("F2") + " %, split " + split.ToString("F2") + " % (Δ " + Math.Abs(whole - split).ToString("F2")
            + "); all in the line: whole " + wholeLine.ToString("F2") + " %, split " + splitLine.ToString("F2") + " % (Δ " + Math.Abs(wholeLine - splitLine).ToString("F2") + ")";
        _out.WriteLine(line);
        Console.WriteLine("line-split: " + line);
        Assert.True(Math.Abs(whole - split) <= 3.0, line);
        Assert.True(Math.Abs(wholeLine - splitLine) <= 3.0, line);
    }

    [Fact]
    [Trait("Category", "Perf")]
    public void LineOdds_Perf()
    {
        // 22 §9.1: 500 µs a call without the cache, on the full battle (three rounds, three columns, a tile with a sign).
        LineRules rules = LineKit.Rules;
        LineOddsInput[] inputs =
        {
            LineOdds.Statutory(rules, LineKit.GreatArmyAtWessex("marsh,field,ford")),
            LineOdds.Statutory(rules, LineKit.GreatArmyAtWessex()),
            LineOdds.Statutory(rules, LineKit.Mirror(10)),
        };
        ulong sink = 0;
        for (int i = 0; i < 60; i++)
        {
            sink += LineOdds.Compute(rules, inputs[i % inputs.Length]).Win;
        }

        const int n = 150;
        double best = double.MaxValue;
        for (int batch = 0; batch < 7; batch++)
        {
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < n; i++)
            {
                sink += LineOdds.Compute(rules, inputs[i % inputs.Length]).Win;
            }

            sw.Stop();
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds * 1000.0 / n);
        }

        // The whole forecast from a state: settle the Запас, read the Надбавки, count (no cache hit: Compute is called directly).
        LineState state = LineKit.GreatArmyAtWessex("marsh,field,ford");
        var sw2 = Stopwatch.StartNew();
        for (int i = 0; i < n; i++)
        {
            sink += LineOdds.Compute(rules, LineOdds.Statutory(rules, state)).Win;
        }

        sw2.Stop();
        double whole = sw2.Elapsed.TotalMilliseconds * 1000.0 / n;
        _out.WriteLine("LineOdds.Compute " + best.ToString("F1") + " µs (best of 7 runs), with Statutory " + whole.ToString("F1") + " µs");
        Console.WriteLine("perf: LineOdds.Compute " + best.ToString("F1") + " µs, with Statutory " + whole.ToString("F1") + " µs");
        Assert.True(sink > 0);
        Assert.True(best <= 500, "LineOdds.Compute took " + best.ToString("F1") + " µs (budget 500)");
    }
}
