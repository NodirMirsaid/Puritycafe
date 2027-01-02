using MK.Core;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>
/// 22 §5, §9.4: the commander — his line and his Наказы, the price of skill against a random player, the battle without a
/// table. The scenes are those of the report <c>mk-sim battle-lab</c> (<c>balance/tests/battle_lab.yaml</c>).
/// </summary>
public class LinePolicyTests
{
    private const int Battles = 6000;
    private const ulong Seed = 867;

    private static readonly Lazy<(LineRules Rules, List<LineLabScene> Scenes)> Lab = new(() =>
    {
        // Tables of its own: the lab changes the rules while it counts.
        WarRules war = BalanceLoader.LoadDirectory(TestPaths.BalanceDir).War!;
        return (war.Line!, BalanceLoader.LoadBattleLab(TestPaths.BalanceDir, war.Line!, war.Catalog));
    });

    private static readonly Dictionary<string, int> Counted = new(StringComparer.Ordinal);

    /// <summary>Chance of the attacker, tenths of a percent.</summary>
    private static int Chance(string id)
    {
        lock (Counted)
        {
            if (!Counted.TryGetValue(id, out int v))
            {
                v = LineLab.PerMille(Lab.Value.Rules, Lab.Value.Scenes.Single(s => s.Id == id), Battles, Seed);
                Counted.Add(id, v);
            }

            return v;
        }
    }

    [Theory]
    [InlineData("mirror_none")]
    [InlineData("mirror_commander")]
    [InlineData("mixed")]
    public void Mirror_IsNearEven(string scene) => Assert.InRange(Chance(scene), 450, 520);

    /// <summary>22 §9.4: against random Наказы, and against a random line with random Наказы, the commander is worth 8 points or more.</summary>
    [Fact]
    public void Commander_BeatsRandom_867()
    {
        int even = Chance("s867");
        Assert.True(Chance("s867_def_random") - even >= 80, "defence, orders " + (Chance("s867_def_random") - even));
        Assert.True(even - Chance("s867_att_random") >= 80, "attack, orders " + (even - Chance("s867_att_random")));
        Assert.True(Chance("s867_def_random_all") - even >= 80, "defence, line and orders");
        Assert.True(even - Chance("s867_att_random_all") >= 80, "attack, line and orders");
    }

    [Fact]
    public void Commander_BeatsRandom_Mixed()
    {
        int even = Chance("mixed");
        Assert.True(Chance("mixed_def_random_all") - even >= 120, "defence " + (Chance("mixed_def_random_all") - even));
        Assert.True(even - Chance("mixed_att_random_all") >= 120, "attack " + (even - Chance("mixed_att_random_all")));
    }

    /// <summary>22 §9.4: more Мощь — more chance, in the corridors of the table.</summary>
    [Fact]
    public void Strength_IsWorthWhatTheTableSays()
    {
        Assert.InRange(Chance("all_125"), 580, 650);
        Assert.InRange(Chance("all_2"), 750, 820);
        Assert.InRange(Chance("all_4"), 920, 960);
    }

    /// <summary>
    /// 22 §9.1: on 200 random pairs of armies the forecast and the full play of two commanders. The 4 points of the spec hold on
    /// the average only: the forecast knows no Наказы and no hands (the measure is in the CHANGELOG of the balance). Until the
    /// owner of the spec settles the goal, the share of the pairs beyond 4 points and the worst pair are fenced, so that they
    /// do not grow unseen.
    /// </summary>
    [Fact]
    public void LineOdds_TracksCommanderPlay()
    {
        const int Pairs = 200;
        const int Plays = 1000;
        const int OverAllowed = 40;
        const int WorstAllowed = 150;
        LineRules rules = LineKit.Rules;
        string[] kinds = { "u.fyrd", "u.fyrd", "u.crew", "u.thegns", "u.retinue", "u.bow", "u.town", "u.scouts" };
        long gap = 0;
        long lean = 0;
        int over = 0;
        int worst = 0;
        for (int pair = 0; pair < Pairs; pair++)
        {
            Rng rng = DiceKey.Sandbox(1, (ulong)pair).For(0, 0);
            var deck = new (LineCard, int)[2][];
            for (int side = 0; side < 2; side++)
            {
                deck[side] = new (LineCard, int)[4 + rng.NextInt(7)];
                for (int i = 0; i < deck[side].Length; i++)
                {
                    deck[side][i] = (LineKit.Card(kinds[rng.NextInt(kinds.Length)], 100 + (20 * rng.NextInt(16)), i == 0 ? 8 : 0), i % 3);
                }
            }

            LineState s = LinePolicy.Deploy(rules, LineKit.Battle("field,field,field", deck[0], deck[1], 8 + rng.NextInt(3), 8 + rng.NextInt(3)));
            int forecast = LineOdds.Chance(rules, s).PerMille;
            int won = 0;
            for (int i = 0; i < Plays; i++)
            {
                DiceKey key = DiceKey.Sandbox((ulong)(1000 + pair), (ulong)i);
                won += LineBattle.PlayOut(rules, LineRound.Deal(rules, s, key), key).Winner == LineState.Attacker ? 1 : 0;
            }

            int g = (won * 1000 / Plays) - forecast;
            gap += Math.Abs(g);
            lean += g;
            over += Math.Abs(g) > 40 ? 1 : 0;
            worst = Math.Max(worst, Math.Abs(g));
        }

        string measured = $"mean gap {gap / Pairs}, lean {lean / Pairs}, over 4 points {over} of {Pairs}, worst {worst} (per mille)";
        Assert.True(gap <= 40L * Pairs, measured);
        Assert.True(over <= OverAllowed, measured);
        Assert.True(worst <= WorstAllowed, measured);
    }

    /// <summary>The line is legal, the same every time, and never worse than the cards dealt in turn.</summary>
    [Fact]
    public void Arrange_IsLegal_Deterministic_AndBetterThanEven()
    {
        LineRules rules = LineKit.Rules;
        foreach (string field in new[] { "field,field,field", "marsh,field,hill", "field,field+ditch,ford" })
        {
            LineState start = LineKit.GreatArmyAtWessex(field);
            LineState a = LinePolicy.Deploy(rules, start);
            LineState b = LinePolicy.Deploy(rules, start);
            for (int side = 0; side < 2; side++)
            {
                Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(rules, a, side));
                Assert.Equal(a.Col[side], b.Col[side]);
                Assert.Equal(1, a.ReserveCount(side));
                int held = Array.IndexOf(a.Col[side], LineState.ReserveCol);
                Assert.False(a.Sides[side].Cards[held].Has(LineTrait.Volley));

                // Each side is measured against what it stood against (22 §5.1 step 5): the defence — the even attacker, not the
                // line that has answered it since.
                LineState mine = a.Clone();
                if (side == LineState.Defender)
                {
                    LinePolicy.EvenLine(mine, LineState.Attacker);
                }

                LineState even = mine.Clone();
                LinePolicy.EvenLine(even, side);
                even.Col[side][held] = LineState.ReserveCol;
                Assert.True(LinePolicy.LineWorth(rules, mine, side) >= LinePolicy.LineWorth(rules, even, side), field + ", side " + side);
            }
        }

        // Four cards: nobody waits.
        LineCard F() => LineKit.Card("u.fyrd", 300);
        LineState few = LinePolicy.Deploy(rules, LineKit.Battle("field,field,field", new[] { (F(), 0), (F(), 1), (F(), 2), (F(), 0) }, new[] { (F(), 0), (F(), 1), (F(), 2) }, 8, 8));
        Assert.Equal(0, few.ReserveCount(LineState.Attacker));
    }

    /// <summary>22 §5.1 step 1: a card with a leader does not wait in the Запас, even when it is the weakest that is heavy enough.</summary>
    [Fact]
    public void Arrange_KeepsTheLeadersInTheLine()
    {
        LineLabScene merged = Lab.Value.Scenes.Single(s => s.Id == "merged");
        LineState s = LineLab.Place(Lab.Value.Rules, merged);
        for (int side = 0; side < 2; side++)
        {
            LineCard held = s.Sides[side].Cards[Array.IndexOf(s.Col[side], LineState.ReserveCol)];
            Assert.False(held.Ruler);
            Assert.Equal(0, held.LeaderSkill);
        }
    }

    /// <summary>22 §5.1 step 4: at home the attacker finds the line of the model (Σ G = 1,24), not the hollow of 0,93 next to it.</summary>
    [Fact]
    public void Arrange_FindsTheLineOfTheModel()
    {
        LineState s = LineLab.Place(Lab.Value.Rules, Lab.Value.Scenes.Single(x => x.Id == "home"));
        Assert.True(LinePolicy.LineWorth(Lab.Value.Rules, s, LineState.Attacker) >= 24800);
    }

    /// <summary>22 §5.1: the ford is priced by the worse die in one round of three — not the same for every column, and nothing once the Сшибка is over.</summary>
    [Fact]
    public void Ford_IsPricedByTheKeptDie()
    {
        LineRules rules = LineKit.Rules;
        long Toll(int men, int round)
        {
            long Worth(string field)
            {
                LineCard F(int n) => LineKit.Card("u.fyrd", n);
                LineState s = LineKit.Battle(field, new[] { (F(400), 0), (F(400), 1), (F(men), 2) }, new[] { (F(400), 0), (F(400), 1), (F(400), 2) }, 8, 8);
                s.Round = round;
                Assert.Equal(LinePolicy.LineWorth(rules, s, LineState.Attacker), -LinePolicy.LineWorth(rules, s, LineState.Defender));
                return LinePolicy.LineWorth(rules, s, LineState.Attacker);
            }

            return Worth("field,field,field") - Worth("field,field,ford");
        }

        Assert.True(Toll(400, 0) > 0);
        Assert.NotEqual(Toll(400, 0), Toll(1600, 0));
        Assert.Equal(0, Toll(400, 1));
    }

    /// <summary>22 §9.4: the same men in fewer or in more cards — not more than 3 points.</summary>
    [Fact]
    public void SplitAndMerged_ChangeLittle()
    {
        Assert.InRange(Chance("split") - Chance("home"), -30, 30);
        Assert.InRange(Chance("merged") - Chance("home"), -30, 30);
    }

    /// <summary>A scene of the lab changes the rules only while it is counted, and «Вал +3» is not cut to +2 by the cap of «Место».</summary>
    [Fact]
    public void Lab_PutsTheRulesBack()
    {
        (LineRules rules, List<LineLabScene> scenes) = Lab.Value;
        int cap = rules.Ground.PlaceCap;
        LineLabScene three = scenes.Single(s => s.Id == "rampart_3");
        int dealt = Chance("rampart_3");
        Assert.True(dealt < Chance("rampart_2") - 20, "Вал +3 " + dealt + ", Вал +2 " + Chance("rampart_2"));
        LineLab.PerMille(rules, three, 10, Seed, LineLabHand.Proposed);
        LineLab.PerMille(rules, three, 10, Seed, LineLabHand.Model);
        Assert.Equal(cap, rules.Ground.PlaceCap);
        Assert.Equal(8, rules.Cards.Count);
        Assert.Equal(0, rules.Cards[rules.CardIndex("blessing")].MoraleNow);
        Assert.Equal(0, rules.Cards[rules.CardIndex("royal_banner")].MoraleOnWin);
    }

    /// <summary>The commander does not look at what is hidden: the Запас and the hand of the enemy do not change his Наказ.</summary>
    [Fact]
    public void Choose_DoesNotReadTheHidden()
    {
        LineRules rules = LineKit.Rules;
        for (ulong i = 0; i < 40; i++)
        {
            DiceKey key = DiceKey.Sandbox(5, i);
            LineState s = LineRound.Deal(rules, LinePolicy.Deploy(rules, LineKit.GreatArmyAtWessex()), key);
            LineOrder chosen = LinePolicy.Choose(rules, s, LineState.Defender, key);
            LineState other = s.Clone();
            for (int slot = 0; slot < LineState.HandSlots; slot++)
            {
                other.Hand[LineState.Attacker][slot] = -1;
            }

            Assert.Equal(chosen, LinePolicy.Choose(rules, other, LineState.Defender, key));

            // Quite another card in the enemy's Запас: archers, riders, the strongest household.
            int held = Array.IndexOf(s.Col[LineState.Attacker], LineState.ReserveCol);
            Assert.True(held >= 0);
            LineCard was = s.Sides[LineState.Attacker].Cards[held];
            foreach (string kind in new[] { "u.n_bow", "u.scouts", "u.hired" })
            {
                s.Sides[LineState.Attacker].Cards[held] = LineKit.Card(kind, 900, 14);
                Assert.Equal(chosen, LinePolicy.Choose(rules, s, LineState.Defender, key));
            }

            s.Sides[LineState.Attacker].Cards[held] = was;
        }
    }

    /// <summary>A commander of low martial errs now and then; the player's own never does.</summary>
    [Fact]
    public void LowMartial_TakesTheSecondBest_AQuarterOfTheTime()
    {
        LineRules rules = LineKit.Rules;
        LineState s = LinePolicy.Deploy(rules, LineKit.GreatArmyAtWessex());
        LineOrder best = LinePolicy.Choose(rules, s, LineState.Defender, DiceKey.Sandbox(1, 1));
        s.Sides[LineState.Defender].Martial = rules.CommanderSecondBestBelowMartial - 1;
        int other = 0;
        for (ulong i = 0; i < 4000; i++)
        {
            DiceKey key = DiceKey.Sandbox(2, i);
            Assert.Equal(best, LinePolicy.Choose(rules, s, LineState.Defender, key, true));
            other += LinePolicy.Choose(rules, s, LineState.Defender, key).Equals(best) ? 0 : 1;
        }

        Assert.InRange(other, 4000 * (rules.CommanderSecondBestPct - 3) / 100, 4000 * (rules.CommanderSecondBestPct + 3) / 100);
    }

    /// <summary>22 §5.3: every Наказ left to the commander at the table gives the battle without a table, die for die.</summary>
    [Fact]
    public void Manual_EqualsAuto()
    {
        LineRules rules = LineKit.Rules;
        for (ulong i = 0; i < 60; i++)
        {
            DiceKey key = DiceKey.Sandbox(3, i);
            var records = new List<LineRoundRecord>();
            LineState auto = LineBattle.ResolveInstant(rules, LineKit.GreatArmyAtWessex(), key, -1, records);
            LineState s = LineRound.Deal(rules, LinePolicy.Deploy(rules, LineKit.GreatArmyAtWessex()), key);
            while (!s.Decided)
            {
                LineOrder a = LinePolicy.Choose(rules, s, LineState.Attacker, key);
                LineOrder d = LinePolicy.Choose(rules, s, LineState.Defender, key);
                s = LineRound.Play(rules, s, a, d, new LineDice(key));
            }

            Assert.Equal(auto.Winner, s.Winner);
            Assert.Equal(auto.Morale, s.Morale);
            Assert.Equal(auto.Round, s.Round);
            Assert.Equal(auto.Col[0], s.Col[0]);
            Assert.Equal(auto.Col[1], s.Col[1]);
            Assert.InRange(records.Count, 1, LineRules.RoundCount);
        }
    }
}
