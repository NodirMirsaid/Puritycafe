using MK.Core;
using MK.Sim.Balance;
using MK.Sim.Tests.War;
using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>23 §4.2, §6.6 row 11: the Готовые строи — a rule that lays the cards, without a Надбавка of its own.</summary>
public class LineFormationTests
{
    private const int Armies = 200;

    private static LineRules L => WarWorld.Rules.Line!;

    private static LineFormationDef Of(string id) => L.Formations[L.FormationIndex(id)];

    [Fact]
    public void Formations_AlwaysValid()
    {
        int laid = 0;
        for (int i = 0; i < Armies; i++)
        {
            (LineState s, _) = LineArrayTests.RandomField(i);
            for (int side = 0; side < 2; side++)
            {
                foreach (LineFormationDef f in L.Formations)
                {
                    if (LineFormations.Fits(L, f, s, side) != LineFormationRefusal.None)
                    {
                        continue;
                    }

                    LineState own = s.Clone();
                    LineFormations.Lay(L, f, own, side);
                    Assert.True(LineRound.CheckDeploy(L, own, side) == LineDeployRefusal.None, f.Id + " in battle " + i + ": " + LineRound.CheckDeploy(L, own, side));
                    Assert.Equal(s.Col[1 - side], own.Col[1 - side]);
                    laid++;
                }
            }
        }

        Assert.True(laid > Armies * 2 * 3, "laid " + laid);
    }

    [Fact]
    public void Formations_Deterministic()
    {
        for (int i = 0; i < Armies; i++)
        {
            (LineState s, _) = LineArrayTests.RandomField(i);
            foreach (LineFormationDef f in L.Formations)
            {
                // What stood before does not matter: the rule reads the cards and the ground only.
                LineState a = s.Clone();
                LineState b = s.Clone();
                Array.Fill(b.Col[0], (byte)2);
                LineFormations.Lay(L, f, a, 0);
                LineFormations.Lay(L, f, b, 0);
                Assert.Equal(a.Col[0], b.Col[0]);
            }
        }
    }

    // A строй changes the places and nothing else: the same places given by hand are the same battle, number for number.
    [Fact]
    public void Formations_NoBonus()
    {
        for (int i = 0; i < Armies; i++)
        {
            (LineState s, _) = LineArrayTests.RandomField(i);
            foreach (LineFormationDef f in L.Formations)
            {
                LineState laid = s.Clone();
                LineFormations.Lay(L, f, laid, LineState.Defender);
                LineState hand = s.Clone();
                Array.Copy(laid.Col[LineState.Defender], hand.Col[LineState.Defender], hand.Col[LineState.Defender].Length);
                var a = new MK.Core.Hashing.XxHash64(0);
                var b = new MK.Core.Hashing.XxHash64(0);
                laid.AppendTo(a);
                hand.AppendTo(b);
                Assert.Equal(b.Finish(), a.Finish());
                Assert.Equal(LineOdds.Chance(L, hand).Value, LineOdds.Chance(L, laid).Value);
            }
        }
    }

    [Fact]
    public void Formation_HoldHeight_UsesPlaceTile()
    {
        LineFormationDef f = Of("hold_height");
        byte hill = (byte)L.Ground.TileIndex("hill");
        (LineState s, _) = LineArrayTests.RandomField(1);
        for (int c = 0; c < LineRules.MaxColumns; c++)
        {
            Array.Clear(s.Tiles);
            s.Tiles[c] = hill;
            int[] share = LineFormations.Shares(L, f, s);
            Assert.Equal(f.Strong, share[c]);
            Assert.Equal(f.Strong, share.Max());
            Assert.Equal(100, share.Sum());
            Assert.Equal(LineFormationRefusal.None, LineFormations.Fits(L, f, s, LineState.Defender));
            Assert.Equal(LineFormationRefusal.NotDefender, LineFormations.Fits(L, f, s, LineState.Attacker));
        }

        // Of equal «Место» — Середина, then Левое.
        Array.Fill(s.Tiles, hill);
        Assert.Equal(f.Strong, LineFormations.Shares(L, f, s)[1]);
        Array.Clear(s.Tiles);
        Assert.Equal(LineFormationRefusal.NoPlaceTile, LineFormations.Fits(L, f, s, LineState.Defender));
    }

    [Fact]
    public void Formation_NamesHaveSources()
    {
        Assert.Equal(new[] { "even", "two_hosts", "boar", "hold_height" }, L.Formations.Select(f => f.Id));
        string sources = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "..", "content", "sources.yaml"));
        foreach (LineFormationDef f in L.Formations)
        {
            Assert.False(string.IsNullOrWhiteSpace(f.NameRu));
            Assert.Contains("id: " + f.WordsSource + "\n", sources.Replace("\r", string.Empty, StringComparison.Ordinal));
            Assert.False(string.IsNullOrWhiteSpace(f.WordsLocus));
            Assert.Equal("game", f.Layout); // the places on the columns are ours, whatever the words come from
            Assert.True(f.WordsVerify, "the place in the source has not been checked: the mark stays");
            Assert.EndsWith(" [проверить]. Строй — условность игры", f.SourceRu);
        }

        Assert.Equal("Слова — Ассер [проверить]. Строй — условность игры", Of("even").SourceRu);
        Assert.Equal("Короли и ярлы", Of("two_hosts").NameFor("norse"));
        Assert.Equal("Два полка", Of("two_hosts").NameFor("anglo_saxon"));
    }

    /// <summary>
    /// Row 11 of 23 §6.6 on the scenes marked in <c>battle_lab.yaml</c>. The pair «scene, строй» is the mean of the two sides that
    /// take it in turn. One side alone is held by the fence <c>side_better</c> only: in defence any other line than the commander's
    /// gains, for the attacker has already answered the commander (§4.1 п. 3). Against «Как советует воевода», who sees the enemy as
    /// the player does, no строй of either side is better by more than <c>better</c>. Fewer battles than in the lab (20 000), so
    /// the noise of a difference is added.
    /// </summary>
    [Fact]
    public void Formations_WithinCorridor()
    {
        const int battles = 6000;
        const double noise = 1.0;
        WarRules war = BalanceLoader.LoadDirectory(TestPaths.BalanceDir).War!;
        LineRules rules = war.Line!;
        List<LineLabScene> scenes = BalanceLoader.LoadBattleLab(TestPaths.BalanceDir, rules, war.Catalog).Where(s => s.Formations).ToList();
        Assert.Equal(new[] { "height_defence", "mirror_commander", "s867", "s867_wessex_attacks" }, scenes.Select(s => s.Id).OrderBy(i => i, StringComparer.Ordinal));
        var wrong = new List<string>();
        foreach (LineLabScene s in scenes)
        {
            LineState placed = LineLab.Place(rules, s);
            double[] advice = { LineLab.WonFrom(rules, s, LineLab.Advised(rules, s, 0), 0, battles, 42), LineLab.WonFrom(rules, s, LineLab.Advised(rules, s, 1), 1, battles, 42) };
            foreach (LineFormationDef f in rules.Formations)
            {
                double sum = 0;
                int sides = 0;
                double floor = s.Corridor.Floor(rules, f) / 10.0;
                for (int side = 0; side < 2; side++)
                {
                    if (LineFormations.Fits(rules, f, placed, side) != LineFormationRefusal.None)
                    {
                        continue;
                    }

                    int won = LineLab.WonBy(rules, s, f, side, battles, 42);
                    double gap = 100.0 * (won - LineLab.WonBy(rules, s, null, side, battles, 42)) / battles;
                    if (100.0 * (won - advice[side]) / battles > (s.Corridor.Better / 10.0) + noise)
                    {
                        wrong.Add($"{s.Id} side {side} {f.Id} against the advice: {100.0 * (won - advice[side]) / battles:0.0}");
                    }

                    sum += gap;
                    sides++;
                    if (gap < floor - noise || gap > (s.Corridor.SideBetter / 10.0) + noise)
                    {
                        wrong.Add($"{s.Id} side {side} {f.Id}: {gap:0.0}");
                    }
                }

                if (sides > 0 && (sum / sides < floor - noise || sum / sides > (s.Corridor.Better / 10.0) + noise))
                {
                    wrong.Add($"{s.Id} {f.Id}: {sum / sides:0.0}");
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }
}
