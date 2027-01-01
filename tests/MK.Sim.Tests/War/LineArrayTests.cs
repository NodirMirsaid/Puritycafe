using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 23 §4.1, §9 «И1б»: the строй of an army — set outside a battle (command 72), standing at the table, mended, joined with the
/// other armies of the side, remembered from the table (command 65), read by the forecast of the player and by nobody else.
/// </summary>
public class LineArrayTests
{
    private static WarRules R => WarWorld.Rules;

    private static LineRules L => WarWorld.Rules.Line!;

    // ------------------------------------------------------------------ the world: A (the player) stands at A2, B comes

    private static (WarWorld X, WarId War, ArmyId Mine, ArmyId Theirs) Field(int men = 2600, int enemy = 2400, string mode = "all", bool attack = false)
    {
        var x = WarWorld.Build();
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        x.W.Wars.Ext.Attack.SetCardMode(x.A, mode);
        WarId war = x.DeclareDeJure();
        ArmyId first = attack ? x.Army(x.B, x.A2, enemy, 200) : x.Army(x.A, x.A2, men, 300, x.A);
        x.W.Date = x.W.Date.AddDays(1);
        ArmyId second = attack ? x.Army(x.A, x.A2, men, 300, x.A) : x.Army(x.B, x.A2, enemy, 200);
        x.Cards(first);
        x.Cards(second);
        return attack ? (x, war, second, first) : (x, war, first, second);
    }

    private static WarExt Ext(WarWorld x) => WarExt.Of(x.W, TestPaths.Balance, R);

    private static PhasedBattleRow Start(WarWorld x, WarId war)
    {
        Ext(x).FightWar(x.W, war, x.A2, new List<CharacterId>());
        return Assert.Single(x.W.Wars.Ext.Attack.Battles);
    }

    private static List<int> Cards(WarWorld x, ArmyId army) => x.W.Wars.Units.Where(u => u.Army == army).Select(u => u.Id).ToList();

    private static byte March(WarWorld x, int id) => x.W.Wars.Units[ArmyUnits.IndexOfId(x.W, id)].March;

    private static void Do(WarWorld x, Command c)
    {
        Assert.Null(c.Validate(x.W, TestPaths.Balance));
        c.ExecuteOn = x.W.Date;
        c.Seq = 1;
        Command.Decode(c.Encode()).Apply(x.W, TestPaths.Balance);
    }

    // A строй nobody would lay by a rule: the weakest card alone on the left, the strongest on the right, the rest in the middle.
    private static (IReadOnlyList<int>[] Cols, int[] Reserve) Odd(WarWorld x, ArmyId army)
    {
        LineSetupSide side = LineWorld.ArmySide(x.W, R, army);
        int[] order = LinePolicy.ByPower(side.Side.Cards);
        Assert.True(order.Length >= 4, "the test needs four cards, has " + order.Length);
        int[] ids = order.Select(i => side.Side.Cards[i].Id).ToArray();
        return (new IReadOnlyList<int>[] { new[] { ids[^1] }, ids[1..^1], new[] { ids[0] } }, Array.Empty<int>());
    }

    private static int[] Column(PhasedBattleRow b, int side, int col)
        => b.Line.Sides[side].Cards.Where((_, i) => b.Line.Col[side][i] == col).Select(c => c.Id).OrderBy(i => i).ToArray();

    private static void AssertStands(in PhasedBattleRow b, IReadOnlyList<int>[] cols)
    {
        for (int c = 0; c < cols.Length; c++)
        {
            Assert.Equal(cols[c].OrderBy(i => i), Column(b, b.Master, c));
        }
    }

    private static void RunOut(WarWorld x)
    {
        var deaths = new List<CharacterId>();
        for (int d = 0; d < 40 && x.W.Wars.Ext.Attack.Battles.Count > 0; d++)
        {
            x.W.Date = x.W.Date.AddDays(1);
            Ext(x).PhasedDaily(x.W, deaths);
        }

        Assert.Empty(x.W.Wars.Ext.Attack.Battles);
    }

    // ------------------------------------------------------------------ command 72

    [Fact]
    public void Array_SavedOutsideBattle_StandsAtDeploy()
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field();
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new SetArrayCommand(x.A, mine, cols, reserve));
        Assert.Equal(ArmyRow.ManualFormation, x.W.Armies.Get(mine).Formation);
        Assert.Equal(0, March(x, cols[0][0]));
        Assert.Equal(2, March(x, cols[2][0]));
        Assert.All(x.W.Wars.Units, u => Assert.Equal(ArmyUnitRow.NoPlace, u.Col)); // the place in a battle is the battle's

        // The sheet of the строй shows what was set, and the table opens with it.
        LineArrayPlan plan = LineFormations.Of(x.W, R, mine);
        Assert.Equal(cols[1].OrderBy(i => i), plan.Cols[1].OrderBy(i => i));
        Assert.Empty(plan.FixedRu);
        PhasedBattleRow b = Start(x, war);
        AssertStands(b, cols);
        Assert.True(b.AwaitsDeploy);

        // In battle the строй is changed at the table.
        Assert.Equal(SetArrayCommand.InBattle, new SetArrayCommand(x.A, mine, "boar").Validate(x.W, TestPaths.Balance));
    }

    [Fact]
    public void Array_OpenFromFirstWar()
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field();
        new SetBattleStepCommand(x.A, 0).Apply(x.W, TestPaths.Balance);
        foreach (LineFormationDef f in L.Formations)
        {
            Do(x, new SetArrayCommand(x.A, mine, f.Id));
            Assert.Equal(f.Index + 1, x.W.Armies.Get(mine).Formation);
        }

        Do(x, new SetArrayCommand(x.A, mine, "boar"));
        PhasedBattleRow b = Start(x, war);
        Assert.Null(new BattleDeployCommand(x.A, b.Id, "two_hosts").Validate(x.W, TestPaths.Balance)); // «Deploy_OpenAtStepZero»
        LineState laid = b.Line.Clone();
        LineFormations.Lay(L, L.Formations[L.FormationIndex("boar")], laid, b.Master);
        Assert.Equal(laid.Col[b.Master], b.Line.Col[b.Master]);
    }

    [Fact]
    public void Array_Refusals()
    {
        (WarWorld x, _, ArmyId mine, ArmyId theirs) = Field();
        (IReadOnlyList<int>[] cols, int[] none) = Odd(x, mine);
        string? Hand(IReadOnlyList<int>[] c, int[] r) => new SetArrayCommand(x.A, mine, c, r).Validate(x.W, TestPaths.Balance);
        int[] all = cols.SelectMany(c => c).ToArray();

        Assert.Equal("army belongs to another ruler", new SetArrayCommand(x.A, theirs, "even").Validate(x.W, TestPaths.Balance));
        Assert.Equal("army does not exist", new SetArrayCommand(x.A, ArmyId.None, "even").Validate(x.W, TestPaths.Balance));
        Assert.Equal("unknown formation", new SetArrayCommand(x.A, mine, "wedge").Validate(x.W, TestPaths.Balance));
        Assert.Equal("a column is empty", Hand(new IReadOnlyList<int>[] { all, none, none }, none));
        Assert.Equal("the card is not of this army", Hand(new IReadOnlyList<int>[] { cols[0], cols[1], Cards(x, theirs) }, none));
        Assert.Equal("a card is placed twice", Hand(new[] { cols[0], cols[1], cols[1] }, none));
        Assert.Equal("no such column", Hand(new[] { cols[0], cols[1], cols[2], none }, none));
        Assert.Equal("the reserve is too strong", Hand(new IReadOnlyList<int>[] { all[1..2], all[..1], all[2..3] }, all[^2..]));

        // «Два полка» need four cards; the army of three has them not.
        ArmyId few = x.Army(x.A, x.A1, 600);
        ArmyUnits.Reconcile(x.W, R, few);
        Assert.True(Cards(x, few).Count < 4);
        Assert.Equal("too few cards for the formation two_hosts", new SetArrayCommand(x.A, few, "two_hosts").Validate(x.W, TestPaths.Balance));
        Assert.Null(new SetArrayCommand(x.A, few, "even").Validate(x.W, TestPaths.Balance));
    }

    [Fact]
    public void Array_SurvivesBattle()
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field(3200, 1000);
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new SetArrayCommand(x.A, mine, cols, reserve));
        Dictionary<int, byte> before = Cards(x, mine).ToDictionary(id => id, id => March(x, id));
        PhasedBattleRow b = Start(x, war);
        Do(x, new BattleDeployCommand(x.A, b.Id, "boar")); // another line in the battle, not remembered
        Assert.NotEqual(before.Values, Cards(x, mine).Select(id => x.W.Wars.Units[ArmyUnits.IndexOfId(x.W, id)].Col));
        RunOut(x);
        Assert.True(x.W.Armies.Contains(mine), "the army of the test fell");
        Assert.Equal(ArmyRow.ManualFormation, x.W.Armies.Get(mine).Formation);
        List<int> left = Cards(x, mine);
        Assert.NotEmpty(left);
        Assert.All(left, id => Assert.Equal(before[id], March(x, id)));
        Assert.All(x.W.Wars.Units, u => Assert.Equal(ArmyUnitRow.NoPlace, u.Col));
    }

    // ------------------------------------------------------------------ mending and joining

    [Fact]
    public void Array_Stale_IsRepaired()
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field();
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new SetArrayCommand(x.A, mine, cols, reserve));

        // The only card of the left wing is gone: the weakest card of the most crowded column takes its place, in words.
        x.W.Wars.Units.RemoveAt(ArmyUnits.IndexOfId(x.W, cols[0][0]));
        LineArrayPlan plan = LineFormations.Of(x.W, R, mine);
        Assert.Equal("Строй поправлен: Левое крыло стояло пустым", plan.FixedRu);
        Assert.Equal(cols[1][^1], Assert.Single(plan.Cols[0]));
        Assert.Equal(cols[2], plan.Cols[2]);

        // A card that has come since has no place: it goes where the row is thinnest, nothing else moves.
        ArmyUnitRow come = x.W.Wars.Units[ArmyUnits.IndexOfId(x.W, cols[1][0])];
        come.Id = 990001;
        come.March = ArmyUnitRow.NoPlace;
        x.W.Wars.Units.Add(come);
        LineArrayPlan more = LineFormations.Of(x.W, R, mine);
        Assert.Contains(990001, more.Cols.SelectMany(c => c));
        Assert.Equal(cols[2].Count + cols[1].Count + 1, more.Cols.Sum(c => c.Count));

        LineSetupSide side = LineWorld.ArmySide(x.W, R, mine);
        x.W.Wars.Units.RemoveAt(ArmyUnits.IndexOfId(x.W, 990001));
        Assert.True(side.Side.Cards.Length > 0);
        PhasedBattleRow b = Start(x, war);
        Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(L, b.Line, b.Master));
    }

    // 23 §4.1 п. 7 over random lines: any saved places, any cards gone and come — the mended line stands, and the same every time.
    [Fact]
    public void Array_Mended_AlwaysStands()
    {
        for (int i = 0; i < 400; i++)
        {
            (LineState s, Rng rng) = RandomField(i);
            for (int side = 0; side < 2; side++)
            {
                var march = new byte[s.Col[side].Length];
                for (int k = 0; k < march.Length; k++)
                {
                    int r = rng.NextInt(6);
                    march[k] = r < 4 ? (byte)r : r == 4 ? LineState.ReserveCol : ArmyUnitRow.NoPlace;
                }

                LineState a = s.Clone();
                LineState b = s.Clone();
                string said = LineFormations.Mend(L, a, side, march);
                Assert.Equal(said, LineFormations.Mend(L, b, side, march));
                Assert.Equal(a.Col[side], b.Col[side]);
                Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(L, a, side));

                // A строй that stands is not touched.
                LineState again = s.Clone();
                Assert.Empty(LineFormations.Mend(L, again, side, a.Col[side]));
                Assert.Equal(a.Col[side], again.Col[side]);
            }
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(255, 0)]
    [InlineData(0, 255)]
    [InlineData(255, 255)]
    [InlineData(2, 3)]
    [InlineData(4, 255)]
    public void Array_TwoArmies_IsValid(int first, int second)
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field();
        ArmyId help = x.Army(x.A, x.A2, 1200, 100);
        ArmyUnits.Reconcile(x.W, R, help);
        ArmyId ally = x.Army(x.Knight, x.A2, 900, 100);
        x.W.Wars.Participants.Add(new WarParticipant(war, x.Knight, WarSide.Attacker));
        ArmyUnits.Reconcile(x.W, R, ally);
        foreach ((ArmyId id, int f) in new[] { (mine, first), (help, second) })
        {
            x.W.Armies.Get(id).Formation = (byte)f;
            List<int> cards = Cards(x, id);
            for (int k = 0; f == ArmyRow.ManualFormation && k < cards.Count; k++)
            {
                ArmyUnitRow u = x.W.Wars.Units[ArmyUnits.IndexOfId(x.W, cards[k])];
                u.March = k < 3 ? LineState.ReserveCol : (byte)0; // too much in the Запас, two columns empty
                x.W.Wars.Units[ArmyUnits.IndexOfId(x.W, cards[k])] = u;
            }
        }

        PhasedBattleRow b = Start(x, war);
        Assert.Equal(3, b.Setup.Of(b.Master).Source.Armies.Count);
        Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(L, b.Line, b.Master));
        LineArray a = LineFormations.Effective(x.W, b.Setup, true);
        Assert.Equal(mine, a.Lead); // the largest army of the player says how the side stands
        Assert.True(a.Others);
        Assert.Equal(first == 255 ? LineArraySource.Manual : LineArraySource.Ready, a.Source);
    }

    [Fact]
    public void Array_Merge_And_Split_KeepIt()
    {
        (WarWorld x, _, ArmyId mine, _) = Field();
        ArmyId help = x.Army(x.A, x.A2, 1200, 100);
        ArmyUnits.Reconcile(x.W, R, help);
        Do(x, new SetArrayCommand(x.A, help, "boar"));
        Do(x, new MergeArmiesCommand(x.A, mine, help));
        Assert.Equal(L.FormationIndex("boar") + 1, x.W.Armies.Get(mine).Formation);

        var before = new HashSet<ArmyId>();
        foreach (ArmyId id in x.W.Armies)
        {
            before.Add(id);
        }

        Do(x, new SplitArmyCommand(x.A, mine, Cards(x, mine).Take(1).ToList()));
        foreach (ArmyId id in x.W.Armies)
        {
            if (!before.Contains(id))
            {
                Assert.Equal(x.W.Armies.Get(mine).Formation, x.W.Armies.Get(id).Formation);
            }
        }
    }

    // ------------------------------------------------------------------ the table (command 65)

    [Fact]
    public void Deploy_PlayerArrayIsDefault()
    {
        // Nothing is set: «Щит к щиту», not the line of the commander; the enemy stands as he answered the commander.
        (WarWorld x, WarId war, ArmyId mine, _) = Field();
        PhasedBattleRow b = Start(x, war);
        LineState commander = LinePolicy.Deploy(L, b.Setup.State);
        LineState even = commander.Clone();
        LineFormations.Lay(L, L.Formations[L.FormationDefault], even, b.Master);
        Assert.Equal("even", L.Formations[L.FormationDefault].Id);
        Assert.Equal(even.Col[b.Master], b.Line.Col[b.Master]);
        Assert.Equal(commander.Col[1 - b.Master], b.Line.Col[1 - b.Master]);
        Assert.Equal(LineOdds.Chance(L, b.Line).Value, b.P0);
        Assert.Equal(0, x.W.Armies.Get(mine).Formation);

        // The same for a battle the player never touched: he fights as he stood.
        byte[] stood = (byte[])b.Line.Col[b.Master].Clone();
        x.W.Date = b.PhaseEnds.AddDays(-1);
        Ext(x).PhasedDaily(x.W, new List<CharacterId>());
        Assert.Equal(stood, x.W.Wars.Ext.Attack.Battles[0].Line.Col[b.Master]);

        // «Как советует воевода» — the advice of the commander, who sees the enemy stand.
        LineState advice = Ext(x).CommanderLine(x.W, b.Id)!;
        new BattleDeployCommand(x.A, b.Id).Apply(x.W, TestPaths.Balance);
        Assert.Equal(advice.Col[b.Master], x.W.Wars.Ext.Attack.Battles[0].Line.Col[b.Master]);
    }

    /// <summary>
    /// 23 §4.1 п. 4: «Как советует воевода» is never below the line that stands — whatever stands; the enemy does not move; the
    /// advice taken is not bettered by asking again. In the attack the commander has already seen the enemy, so his line is the
    /// old one or the one that stands.
    /// </summary>
    [Fact]
    public void Advice_IsNeverBelowWhatStands()
    {
        int changed = 0;
        int kept = 0;
        for (int i = 0; i < 200; i++)
        {
            (LineState s, _) = RandomField(i);
            LineState commanders = LinePolicy.Deploy(L, s);
            for (int side = 0; side < 2; side++)
            {
                foreach (LineFormationDef f in L.Formations)
                {
                    if (LineFormations.Fits(L, f, commanders, side) != LineFormationRefusal.None)
                    {
                        continue;
                    }

                    LineState stands = commanders.Clone();
                    LineFormations.Lay(L, f, stands, side);
                    byte[] before = (byte[])stands.Col[side].Clone();
                    LineState advice = LinePolicy.Advise(L, stands, side);
                    Assert.Equal(before, stands.Col[side]);
                    Assert.Equal(stands.Col[1 - side], advice.Col[1 - side]);
                    Assert.Equal(LineDeployRefusal.None, LineRound.CheckDeploy(L, advice, side));
                    Fx was = LineOdds.Chance(L, stands).Value;
                    Fx now = LineOdds.Chance(L, advice).Value;
                    Assert.True(side == LineState.Attacker ? now >= was : now <= was, "battle " + i + ", side " + side + ", " + f.Id + ": " + was + " → " + now);
                    Assert.Equal(now, LineOdds.Chance(L, LinePolicy.Advise(L, advice, side)).Value);
                    bool same = advice.Col[side].AsSpan().SequenceEqual(before);
                    Assert.True(side == LineState.Defender || same || advice.Col[side].AsSpan().SequenceEqual(commanders.Col[side]));
                    changed += same ? 0 : 1;
                    kept += same ? 1 : 0;
                }
            }
        }

        Assert.True(changed > 200 && kept > 20, "changed " + changed + ", kept " + kept);
    }

    /// <summary>
    /// 23 §4.1 п. 8, «Manual_EqualsAuto_NoArray» on three columns: no строй is set. The line the commander would put without the
    /// table, laid at the table card by card, and every Наказ left to him is the battle without the table — on either side.
    /// </summary>
    [Theory]
    [InlineData(2600, 2400, false)]
    [InlineData(1800, 2400, false)]
    [InlineData(2600, 1500, true)]
    [InlineData(2600, 2400, true)]
    public void Manual_EqualsAuto_NoArray_OnThreeColumns(int men, int enemy, bool attack)
    {
        (WarWorld x, WarId war, _, _) = Field(men, enemy, attack: attack);
        new SetBattleStepCommand(x.A, L.FullStep).Apply(x.W, TestPaths.Balance);
        PhasedBattleRow b = Start(x, war);
        Assert.Equal(3, b.Line.Columns);
        var instant = new LineBattleRecord();
        LineOutcome o = LineAftermath.ResolveInstant(x.W, b.Setup, instant);
        LineState commander = LinePolicy.Deploy(L, b.Setup.State);
        LineCard[] cards = commander.Sides[b.Master].Cards;
        IReadOnlyList<int>[] cols = Enumerable.Range(0, 3).Select(c => (IReadOnlyList<int>)cards.Where((_, i) => commander.Col[b.Master][i] == c).Select(k => k.Id).ToArray()).ToArray();
        Do(x, new BattleDeployCommand(x.A, b.Id, cols, cards.Where((_, i) => commander.Col[b.Master][i] == LineState.ReserveCol).Select(k => k.Id).ToArray()));
        for (int d = 0; d < 40 && x.W.Wars.Ext.Attack.Battles.Count > 0; d++)
        {
            PhasedBattleRow r = x.W.Wars.Ext.Attack.Battles[0];
            if (!r.Line.Decided)
            {
                Do(x, new BattleOrderCommand(x.A, b.Id, r.Line.Round, "auto"));
            }

            x.W.Date = x.W.Date.AddDays(1);
            Ext(x).PhasedDaily(x.W, new List<CharacterId>());
        }

        BattleReport rep = Assert.Single(x.W.Wars.Log.Battles);
        Assert.Equal(o.AttackerWon, rep.AttackerWon);
        Assert.Equal(instant.Rounds.Count, rep.Line!.Rounds.Count);
        Assert.Equal(instant.MoraleEnd, rep.Line.MoraleEnd);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Deploy_Remember_WritesMarch(bool remember)
    {
        (WarWorld x, WarId war, ArmyId mine, ArmyId theirs) = Field();
        PhasedBattleRow b = Start(x, war);
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new BattleDeployCommand(x.A, b.Id, cols, reserve, remember));
        AssertStands(x.W.Wars.Ext.Attack.Battles[0], cols);
        Assert.Equal(remember ? ArmyRow.ManualFormation : 0, x.W.Armies.Get(mine).Formation);
        Assert.Equal(remember ? (byte)0 : ArmyUnitRow.NoPlace, March(x, cols[0][0]));
        Assert.Equal(remember ? (byte)2 : ArmyUnitRow.NoPlace, March(x, cols[2][0]));
        Assert.All(Cards(x, theirs), id => Assert.Equal(ArmyUnitRow.NoPlace, March(x, id)));

        (WarWorld y, WarId war2, ArmyId own, _) = Field();
        PhasedBattleRow c = Start(y, war2);
        Do(y, new BattleDeployCommand(y.A, c.Id, "two_hosts", remember));
        Assert.Equal(remember ? L.FormationIndex("two_hosts") + 1 : 0, y.W.Armies.Get(own).Formation);
        Assert.All(Cards(y, own), id => Assert.Equal(ArmyUnitRow.NoPlace, March(y, id)));
    }

    [Fact]
    public void Deploy_Formation_Refusals()
    {
        (WarWorld x, WarId war, _, _) = Field(attack: true);
        PhasedBattleRow b = Start(x, war);
        Assert.Equal(LineState.Attacker, b.Master);
        Assert.Equal("the formation is for the defence", new BattleDeployCommand(x.A, b.Id, "hold_height").Validate(x.W, TestPaths.Balance));
        Assert.Equal("unknown formation", new BattleDeployCommand(x.A, b.Id, "wedge").Validate(x.W, TestPaths.Balance));
        Assert.Equal("no such battle", new BattleDeployCommand(x.A, b.Id + 1, "even").Validate(x.W, TestPaths.Balance));

        // An army told to «Держать высоту» that has to attack stands by the строй by default, and the screen says why.
        (WarWorld y, WarId war2, ArmyId mine, _) = Field(attack: true);
        Do(y, new SetArrayCommand(y.A, mine, "hold_height"));
        PhasedBattleRow c = Start(y, war2);
        LineArray a = LineFormations.Effective(y.W, c.Setup, true);
        Assert.Equal("even", a.Formation!.Id);
        Assert.Equal("Строй поправлен: «Держать высоту» — строй обороны — стоит «Щит к щиту»", a.FixedRu);
        Assert.Equal(b.Line.Col[b.Master], c.Line.Col[c.Master]);
    }

    // ------------------------------------------------------------------ without the table

    [Fact]
    public void Instant_UsesPlayerArray()
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field(mode: "never");
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new SetArrayCommand(x.A, mine, cols, reserve));
        LineForecast f = Forecast(x, war);
        Assert.Equal(LineArraySource.Manual, f.Array!.Source);
        Ext(x).FightWar(x.W, war, x.A2, new List<CharacterId>());
        BattleReport rep = Assert.Single(x.W.Wars.Log.Battles);
        Assert.Equal(f.Chance, rep.Line!.Chance);

        // Not set and no table: the commander's line, as before (22 §5.3).
        (WarWorld y, WarId war2, _, _) = Field(mode: "never");
        LineForecast g = Forecast(y, war2);
        Assert.Equal(LineArraySource.Commander, g.Array!.Source);
        Ext(y).FightWar(y.W, war2, y.A2, new List<CharacterId>());
        Assert.Equal(g.Chance, Assert.Single(y.W.Wars.Log.Battles).Line!.Chance);
        Assert.NotEqual(f.Chance, g.Chance);
    }

    // 23 §4.1 п. 8: the standing строй taken at the table and every Наказ left to the commander is the battle without the table.
    [Theory]
    [InlineData(2600, 2400)]
    [InlineData(1800, 2400)]
    [InlineData(2600, 1500)]
    public void Manual_EqualsAuto_WithArray(int men, int enemy)
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field(men, enemy);
        new SetBattleStepCommand(x.A, L.FullStep).Apply(x.W, TestPaths.Balance);
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new SetArrayCommand(x.A, mine, cols, reserve));
        PhasedBattleRow b = Start(x, war);

        // The battle without the table on the dice of this one.
        var instant = new LineBattleRecord();
        LineOutcome o = LineAftermath.ResolveInstant(x.W, b.Setup, instant);
        Do(x, new BattleDeployCommand(x.A, b.Id, cols, reserve));
        for (int d = 0; d < 40 && x.W.Wars.Ext.Attack.Battles.Count > 0; d++)
        {
            PhasedBattleRow r = x.W.Wars.Ext.Attack.Battles[0];
            if (!r.Line.Decided)
            {
                Do(x, new BattleOrderCommand(x.A, b.Id, r.Line.Round, "auto"));
            }

            x.W.Date = x.W.Date.AddDays(1);
            Ext(x).PhasedDaily(x.W, new List<CharacterId>());
        }

        BattleReport rep = Assert.Single(x.W.Wars.Log.Battles);
        Assert.Equal(instant.Chance, b.P0);
        Assert.Equal(instant.Chance, rep.Line!.Chance);
        Assert.Equal(o.AttackerWon, rep.AttackerWon);
        Assert.Equal(instant.Rounds.Count, rep.Line.Rounds.Count);
        Assert.Equal(instant.MoraleEnd, rep.Line.MoraleEnd);
    }

    // ------------------------------------------------------------------ the forecasts

    private static LineForecast Forecast(WarWorld x, WarId war)
    {
        var att = new BattleSide();
        var def = new BattleSide();
        Battles.Gather(x.W, R, war, WarSide.Attacker, x.A2, true, att);
        Battles.Gather(x.W, R, war, WarSide.Defender, x.A2, true, def);
        bool swap = Battles.SecondAttacks(x.W, att, def);
        return WarForecasts.Line(x.W, R, war, x.A2, swap ? def : att, swap ? att : def, swap ? WarSide.Attacker : WarSide.Defender, 0, true);
    }

    [Fact]
    public void Forecast_PlayerUsesOwnArray()
    {
        (WarWorld x, _, ArmyId mine, ArmyId theirs) = Field();
        BattleForecastView plain = WarForecasts.Battle(x.W, TestPaths.Balance, mine, theirs)!.Value;
        Assert.Equal(LineArraySource.Ready, plain.Line!.Array!.Source); // the table: «Щит к щиту»
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        Do(x, new SetArrayCommand(x.A, mine, cols, reserve));
        BattleForecastView own = WarForecasts.Battle(x.W, TestPaths.Balance, mine, theirs)!.Value;
        Assert.Equal(LineArraySource.Manual, own.Line!.Array!.Source);
        Assert.NotEqual(plain.Chance, own.Chance);
        Assert.Equal(own.Chance, LineOdds.Chance(L, own.Line.Deployed).Value);
        Assert.Equal(plain.Line.Deployed.Col[1], own.Line.Deployed.Col[1]); // the enemy answers the commander, not the player
    }

    [Fact]
    public void Forecast_AiNeverSeesPlayerArray()
    {
        (WarWorld x, WarId war, ArmyId mine, _) = Field();
        var ai = new ArmyAi(TestPaths.Balance, R);
        Fx asAttacker = ai.Forecast(x.W, war, WarSide.Defender, x.A2, x.A2);
        Fx asDefender = ai.Forecast(x.W, war, WarSide.Attacker, x.A2, x.A2);
        (IReadOnlyList<int>[] cols, int[] reserve) = Odd(x, mine);
        foreach (Command c in new Command[] { new SetArrayCommand(x.A, mine, cols, reserve), new SetArrayCommand(x.A, mine, "boar"), new SetArrayCommand(x.A, mine, "two_hosts") })
        {
            Do(x, c);
            Assert.Equal(asAttacker, ai.Forecast(x.W, war, WarSide.Defender, x.A2, x.A2));
            Assert.Equal(asDefender, ai.Forecast(x.W, war, WarSide.Attacker, x.A2, x.A2));
        }
    }

    // And no decision: two worlds that differ only by the строй of the player run alike until they meet.
    [Fact]
    public void Ai_DecidesAlike_WhateverThePlayerStandsBy()
    {
        List<string> Run(string? formation)
        {
            var x = WarWorld.Build();
            x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
            x.DeclareDeJure();
            ArmyId mine = x.Army(x.A, x.A1, 2600, 300, x.A);
            ArmyId theirs = x.Army(x.B, x.B2, 2400, 200);
            x.Cards(mine);
            x.Cards(theirs);
            if (formation != null)
            {
                Do(x, new SetArrayCommand(x.A, mine, formation));
            }

            var sim = new Simulation(x.W, TestPaths.Balance);
            var seen = new List<string>();
            for (int d = 0; d < 60 && x.W.Wars.Ext.Attack.Battles.Count == 0 && x.W.Wars.Log.Battles.Count == 0; d++)
            {
                sim.Tick();
                foreach (ArmyId id in x.W.Armies)
                {
                    ArmyRow a = x.W.Armies.Get(id);
                    if (a.Owner == x.B)
                    {
                        seen.Add(x.W.Date + " " + a.Order + " " + a.OrderCounty + " " + a.OrderArmy + " " + a.Location);
                    }
                }
            }

            return seen;
        }

        List<string> plain = Run(null);
        Assert.NotEmpty(plain);
        Assert.Equal(plain, Run("boar"));
        Assert.Equal(plain, Run("two_hosts"));
    }

    // ------------------------------------------------------------------ helpers shared with LineFormationTests

    /// <summary>A field with two random armies of 3…11 cards (test data): ground, kinds and numbers by the key of the battle <paramref name="i"/>.</summary>
    internal static (LineState State, Rng Rng) RandomField(int i)
    {
        Rng rng = DiceKey.Sandbox(23, (ulong)i).For(0, 0);
        List<UnitKindDef> kinds = R.Catalog.Kinds.Where(k => k.LineSuit >= 0).ToList();
        var sides = new LineSide[2];
        for (int s = 0; s < 2; s++)
        {
            var cards = new LineCard[3 + rng.NextInt(9)];
            for (int k = 0; k < cards.Length; k++)
            {
                cards[k] = LineBuild.Card(L, kinds[rng.NextInt(kinds.Count)], (100 * (s + 1)) + k, 60 + (20 * rng.NextInt(25)));
            }

            sides[s] = new LineSide { Cards = cards, Martial = 10 };
        }

        var tiles = new byte[LineRules.MaxColumns];
        for (int c = 0; c < tiles.Length; c++)
        {
            tiles[c] = (byte)rng.NextInt(L.Ground.Tiles.Count);
        }

        var works = new[] { LineField.NoWork, LineField.NoWork, LineField.NoWork };
        LineState state = LineState.Create(LineRules.MaxColumns, tiles, works, LineFieldFlags.WorksHelp, sides[0], sides[1],
            new byte[sides[0].Cards.Length], new byte[sides[1].Cards.Length], 9, 9);
        return (LinePolicy.Deploy(L, state), rng);
    }
}
