using MK.Content.Loading;
using MK.Sim.Balance;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>22 §8.1, §17 package 1: the battles of the sandbox — the tale of Winchester and «Проба боя».</summary>
public class LineSandboxTests
{
    private static readonly Lazy<List<LineTale>> Tales = new(() => BalanceLoader.LoadTales(Path.Combine(TestPaths.ContentDir, "bi-867"), LineKit.Rules, LineKit.War.Catalog));

    private static LineTale Tale(string id) => Tales.Value.Single(t => t.Id == id);

    private static LoadedWorld Day0()
    {
        LoadResult load = ContentLoader.Load(TestPaths.ContentDir, "bi-867");
        return WorldLoader.Build(load, TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = 867 });
    }

    private static LineSandbox Play(string id, ulong seed)
    {
        var b = new LineSandbox(LineKit.Rules, Tale(id), seed);
        if (b.Phase == LineSandboxPhase.Deploy)
        {
            Assert.True(b.Deploy(b.CommanderLine, out _));
        }

        while (b.Phase == LineSandboxPhase.Order)
        {
            Assert.Equal(LineRefusal.None, b.Give(b.Advice()));
        }

        return b;
    }

    private static string Protocol(LineSandbox b)
        => string.Join(";", b.Records.SelectMany(r => r.Rolls).Select(r => $"{r.Col}:{r.Need}:{r.First}/{r.Second}:{r.Winner}:{r.Loss}")) + "=" + b.State.Winner;

    [Fact]
    public void Tales_AreDrafts_WithSources()
    {
        Assert.Equal(new[] { "winchester_860", "trial" }, Tales.Value.Select(t => t.Id));
        string sources = File.ReadAllText(Path.Combine(TestPaths.ContentDir, "sources.yaml"));
        foreach (LineTale t in Tales.Value)
        {
            Assert.Equal("ai_draft", t.ReviewState);
            Assert.NotEmpty(t.Sources);
            Assert.All(t.Sources, k => Assert.Contains(k, sources, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Tale_Winchester_SameSeedSameDice()
    {
        Assert.Equal(Protocol(Play("winchester_860", 867)), Protocol(Play("winchester_860", 867)));
        Assert.Equal(Protocol(Play("trial", 867)), Protocol(Play("trial", 867)));
        Assert.True(Enumerable.Range(0, 20).Select(i => Protocol(Play("winchester_860", (ulong)i))).Distinct().Count() > 10);
    }

    /// <summary>22 §8.1: «Надо 11+» with the Фирд Хэмпшира alone, «Надо 8+» when the Фирд Беркшира enters in the second round.</summary>
    [Fact]
    public void Tale_Winchester_NeedsElevenThenEight()
    {
        LineRules rules = LineKit.Rules;
        LineState s = LineSandbox.Start(rules, Tale("winchester_860"));
        Assert.Equal(1, s.Columns);
        Assert.Equal(11, LineBuild.Explain(rules, s, 0, LineOrder.None, LineOrder.None).NeedDefender);
        s.Round = 1;
        var needs = new int[1];
        LineBuild.NeedsIf(rules, s, LineState.Defender, LineOrder.Enter(1, 0), needs);
        Assert.Equal(8, LineBuild.NeedOfDefender(needs[0]));
    }

    /// <summary>The first step opens the Запас only — to both sides (22 §8.2).</summary>
    [Fact]
    public void Tale_Winchester_OpensOnlyTheReserve()
    {
        var b = new LineSandbox(LineKit.Rules, Tale("winchester_860"), 1);
        Assert.Equal(LineSandboxPhase.Order, b.Phase);
        Assert.Equal(LineRefusal.NotInRelease, b.Check(LineOrder.Brace(0)));
        Assert.Equal(LineRefusal.NotInRelease, b.Check(LineOrder.Retreat));
        Assert.Equal(LineRefusal.None, b.Check(LineOrder.Enter(1, 0)));
        Assert.All(b.State.Hand[0].Concat(b.State.Hand[1]), h => Assert.Equal(-1, h));
    }

    /// <summary>The armies of «Проба боя» are those of the world on day 0: Wessex by the plan of the levy, the host by <c>attacks.yaml</c>.</summary>
    [Fact]
    public void Trial_HasTheMenOfTheWorld()
    {
        LineTale t = Tale("trial");
        int Men(int side, params string[] kinds) => t.Sides[side].Side.Cards.Where(c => kinds.Contains(c.KindId)).Sum(c => c.Men);
        LineCard[] host = t.Sides[LineState.Attacker].Side.Cards;
        Assert.Equal(LineKit.War.Attacks.HostCards.Sum(c => c.Men * c.Count), host.Sum(c => c.Men));

        LoadedWorld lw = Day0();
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(lw.World, TestPaths.Balance, LineKit.War, lw.Character("ch.aethelred_i"), plan);
        Assert.Equal(plan.Sum(r => r.Fyrd), Men(LineState.Defender, "u.fyrd"));
        Assert.Equal(plan.Sum(r => r.Thegns), Men(LineState.Defender, "u.thegns"));
        Assert.Equal(plan.Sum(r => r.Town), Men(LineState.Defender, "u.town"));
        Assert.Equal(plan.Sum(r => r.Church), Men(LineState.Defender, "u.church"));
    }

    /// <summary>A battle of the sandbox has no world; a world that stands beside it stays as it was.</summary>
    [Fact]
    public void Sandbox_DoesNotTouchWorld()
    {
        LoadedWorld lw = Day0();
        ulong before = lw.World.ComputeHash();
        Play("winchester_860", lw.World.Seed);
        Play("trial", lw.World.Seed);
        Assert.Equal(before, lw.World.ComputeHash());
    }

    [Fact]
    public void Trial_TakesTheLineOfThePlayer_AndRefusesABadOne()
    {
        var b = new LineSandbox(LineKit.Rules, Tale("trial"), 3);
        Assert.Equal(LineSandboxPhase.Deploy, b.Phase);
        var all = new byte[b.CommanderLine.Count];
        Assert.False(b.Deploy(all, out LineDeployRefusal why));
        Assert.Equal(LineDeployRefusal.EmptyColumn, why);
        byte[] line = b.CommanderLine.ToArray();
        int held = Array.IndexOf(line, LineState.ReserveCol);
        line[held] = 1;
        Assert.True(b.Deploy(line, out _));
        Assert.Equal(line, b.State.Col[b.Player]);
        Assert.Equal(0, b.State.ReserveCount(b.Player));
        Assert.False(b.Deploy(line, out _));
    }

    /// <summary>
    /// 22 §8.1 step 1: whoever brings the Фирд Беркшира into the battle, in whatever round, wins at least 85 of 100; without
    /// it — less often. The Дух of the raiders is the tale's own (22 §4.9, the exception) and its lines add up.
    /// </summary>
    [Fact]
    public void Tale_Winchester_IsWonWithTheReserve()
    {
        const int Battles = 4000;
        LineTale t = Tale("winchester_860");
        int Won(int enterAt)
        {
            int won = 0;
            for (ulong i = 0; i < Battles; i++)
            {
                var b = new LineSandbox(LineKit.Rules, t, i);
                while (b.Phase == LineSandboxPhase.Order)
                {
                    Assert.Equal(LineRefusal.None, b.Give(b.State.Round == enterAt ? LineOrder.Enter(1, 0) : LineOrder.None));
                }

                Assert.InRange(b.Records.Count, 1, LineRules.RoundCount);
                won += b.State.Winner == b.Player ? 1 : 0;
            }

            return won * 1000 / Battles;
        }

        int without = Won(-1);
        for (int round = 0; round < LineRules.RoundCount; round++)
        {
            int with = Won(round);
            Assert.True(with >= 850, "round " + round + ": " + with);
            Assert.True(with > without + 30, "round " + round + ": " + with + ", without the Запас " + without);
        }

        LineTaleSide host = t.Sides[LineState.Attacker];
        Assert.NotEmpty(host.MoraleOwnRu);
        Assert.Equal(host.Morale, LineKit.Rules.MoraleBase + host.MoraleParts.Sum(p => p.Value));
        Assert.Empty(t.Sides[LineState.Defender].MoraleOwnRu);
        Assert.All(Tale("trial").Sides, s => Assert.Empty(s.MoraleOwnRu));
    }

    /// <summary>22 §4.10 п. 3–4 without a world: both shares by the formula of 19 §5.8, the men by the weights of the cards.</summary>
    [Fact]
    public void Losses_FollowTheFormula_AndTheWeights()
    {
        static double Share(LineLosses l, int side) => l.Share[side].Raw / (double)MK.Core.Fx.OneRaw;
        AttackRules shares = LineKit.War.Attacks;
        int early = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            LineSandbox b = Play("trial", seed);
            LineLosses l = LineLosses.Count(LineKit.Rules, shares, b.State, b.Records);
            int winner = b.State.Winner;
            bool broken = b.State.Round < LineRules.RoundCount;
            early += broken ? 1 : 0;
            double expected = 0.20 + (0.02 * Math.Clamp(b.State.Morale[winner], 0, 10)) + (broken ? 0.05 : 0);
            Assert.Equal(expected, Share(l, 1 - winner), 6);
            Assert.InRange(Share(l, winner), 0.0599999, 0.2000001);
            for (int side = 0; side < 2; side++)
            {
                LineCard[] cards = b.State.Sides[side].Cards;
                Assert.Equal((l.Share[side] * cards.Sum(c => c.Men)).RoundToInt(), l.Men[side].Sum());
                for (int i = 0; i < cards.Length; i++)
                {
                    Assert.InRange(l.Men[side][i], 0, cards[i].Men);
                }
            }
        }

        Assert.True(early > 0);

        // «Отступить»: ten more of a hundred, whatever else.
        var r = new LineSandbox(LineKit.Rules, Tale("trial"), 5);
        Assert.True(r.Deploy(r.CommanderLine, out _));
        Assert.Equal(LineRefusal.None, r.Give(LineOrder.None));
        Assert.Equal(LineRefusal.None, r.Give(LineOrder.Retreat));
        LineLosses fled = LineLosses.Count(LineKit.Rules, shares, r.State, r.Records);
        Assert.Equal(0.30 + (0.02 * Math.Clamp(r.State.Morale[r.State.Winner], 0, 10)), Share(fled, r.Player), 6);
    }

    /// <summary>«Как играть» takes its numbers from the rules: a digit written by hand and an unknown name are refused.</summary>
    [Fact]
    public void Help_TakesItsNumbersFromTheRules()
    {
        LineRules rules = LineKit.Rules;
        Assert.Contains(rules.Help, h => h.Step == 0);
        Assert.All(rules.Help, h => Assert.DoesNotContain("{", h.TitleRu + h.TextRu, StringComparison.Ordinal));
        Assert.Contains(rules.NeedBase + "+", rules.Help.Single(h => h.Id == "need").TextRu, StringComparison.Ordinal);
        Assert.Contains("−" + -rules.Shaken, rules.Help.Single(h => h.Id == "shaken").TextRu, StringComparison.Ordinal);
    }
}
