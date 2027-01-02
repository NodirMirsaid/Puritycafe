using System.Linq;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Tests.Line;
using MK.Sim.Tests.War;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Tests.Works;

/// <summary>«Стройка каждый месяц» (24 §4, 22 §3 and §6, package 4): малые работы, the field of a county, the promise and the computer.</summary>
public class FieldWorksTests
{
    private static BalanceTables B => TestPaths.Balance;

    private static LineRules L => LineKit.Rules;

    private static int W(string id) => LineKit.Work(id);

    private static string Apply(Simulation sim, Command c)
    {
        sim.Submit(c);
        sim.Tick();
        JournalEntry e = sim.Journal.Entries[^1];
        return e.Status == CommandStatus.Applied ? "ok" : e.Reason!;
    }

    private static List<CountyId> Counties(World w)
    {
        var list = new List<CountyId>();
        foreach (CountyId c in w.Counties)
        {
            list.Add(c);
        }

        return list;
    }

    private static string[] Works(World w, CountyId county, in FieldPlan plan = default)
    {
        var tiles = new byte[3];
        var works = new byte[3];
        FieldWorks.Field(w, L, county, plan, tiles, works);
        return works.Select(i => i == LineField.NoWork ? "-" : L.Ground.Works[i].Id).ToArray();
    }

    private static void SetLevel(World w, CountyId county, string line, int level)
    {
        ref HoldingRow h = ref w.Holdings.Get(w.Counties.Get(county).GetHolding(0));
        int index = B.BuildingIndex(line);
        int slot = Construction.SlotOf(h, index);
        slot = slot < 0 ? Construction.UsedSlots(h) : slot;
        h.SetBuilding(slot, HoldingRow.PackBuilding(index, level));
    }

    private static void Finished(World w, CountyId county, int slot, string work, int col)
        => w.Counties.Get(county).SetFieldWork(slot, new FieldWorkRow { Work = (byte)(W(work) + 1), Col = (byte)col, MonthsTotal = 3, Paid = 20, StartedOn = w.Date });

    private static LineSetup Meet(WarWorld x, WarId war, CountyId at, CharacterId attacker, CharacterId defender)
    {
        var att = new BattleSide();
        var def = new BattleSide();
        foreach (ArmyId a in x.W.Armies)
        {
            CharacterId o = x.W.Armies.Get(a).Owner;
            if (o == attacker || o == defender)
            {
                Battles.AddArmy(x.W, o == attacker ? att : def, a);
            }
        }

        return LineWorld.Build(x.W, WarWorld.Rules, war, at, att, def, DiceKey.Sandbox(1, 1), -1, false);
    }

    [Fact]
    public void SmallWorks_HaveOwnSlots()
    {
        ConstructionTests.Wessex x = ConstructionTests.Load();
        World w = x.W;
        w.Rulers.Get(x.King).Gold = Fx.FromInt(5000);

        // Three buildings fill the queue of the realm; the малые работы have two places of their own.
        int farms = B.BuildingIndex("farms");
        int ordered = 0;
        foreach (HoldingId h in w.Holdings)
        {
            if (ordered < 3 && Construction.CheckBuild(w, B, x.King, h, farms, out _) == BuildRefusal.None)
            {
                Construction.Start(w, B, x.King, h, farms, Construction.QuoteBuild(w, B, x.King, h, farms));
                ordered++;
            }
        }

        Assert.Equal(3, ordered);
        CountyId[] free = Counties(w).Where(c => FieldWorks.Options(w, B, x.King, c).Any(o => o.Refusal == FieldWorkRefusal.None)).ToArray();
        Assert.True(free.Length >= 3, free.Length + " counties");
        FieldWorkOption At(CountyId c) => FieldWorks.Options(w, B, x.King, c).First(o => o.Refusal == FieldWorkRefusal.None);
        FieldWorkOption third = At(free[2]);
        for (int i = 0; i < 2; i++)
        {
            FieldWorkOption o = At(free[i]);
            LineWorkDef d = L.Ground.Works[o.Work];
            Assert.Equal((d.Cost, d.Months), (o.Cost, o.Months)); // 867: the price index is 1
            Fx before = w.Rulers.Get(x.King).Gold;
            Assert.Equal("ok", Apply(x.Sim, new FieldWorkCommand(x.King, free[i], d.Id, o.Col)));
            Assert.Equal(before - Fx.FromInt(o.Cost), w.Rulers.Get(x.King).Gold); // all at once
        }

        Assert.Equal(2, FieldWorks.UnderWay(w, x.King));
        Assert.Equal("FieldWorkInCounty", new FieldWorkCommand(x.King, free[0], "ditch", 1).Validate(w, B));
        Assert.Equal("SmallWorksFull", new FieldWorkCommand(x.King, free[2], L.Ground.Works[third.Work].Id, third.Col).Validate(w, B));

        // Half comes back, and the place is free again.
        Fx gold = w.Rulers.Get(x.King).Gold;
        int paid = w.Counties.Get(free[0]).FieldWork0.Paid;
        Assert.Equal("ok", Apply(x.Sim, new FieldWorkCommand(x.King, free[0])));
        Assert.Equal(gold + Fx.FromInt(paid / 2), w.Rulers.Get(x.King).Gold);
        Assert.Equal("NoFieldWork", new FieldWorkCommand(x.King, free[0]).Validate(w, B));
        Assert.Null(new FieldWorkCommand(x.King, free[2], L.Ground.Works[third.Work].Id, third.Col).Validate(w, B));
    }

    [Fact]
    public void FieldWork_IsReadyOnThePromisedDay_AndRefusesInWords()
    {
        ConstructionTests.Wessex x = ConstructionTests.Load();
        World w = x.W;
        w.Rulers.Get(x.King).Gold = Fx.FromInt(500);

        // 22 §3.3: Winchester is marsh — field — hill.
        Assert.Equal(new[] { "-", "-", "-" }, Works(w, x.Winchester));
        Assert.Equal("WrongTile", new FieldWorkCommand(x.King, x.Winchester, "ditch", 0).Validate(w, B));
        Assert.Equal("WrongTile", new FieldWorkCommand(x.King, x.Winchester, "abatis", 1).Validate(w, B));
        Assert.Equal("BadFieldWork", new FieldWorkCommand(x.King, x.Winchester, "rampart", 1).Validate(w, B));
        Assert.Equal("BadFieldWork", new FieldWorkCommand(x.King, x.Winchester, "moat", 1).Validate(w, B));
        Assert.Equal("BadFieldWork", new FieldWorkCommand(x.King, x.Winchester, "ditch", 3).Validate(w, B));
        Assert.Equal("NotOwner", new FieldWorkCommand(x.King, x.Loaded.County("cty.london"), "ditch", 1).Validate(w, B));

        FieldQuote q = FieldWorks.Quote(w, B, x.King, x.Winchester, W("ditch"), 1);
        Assert.Equal((FieldWorkRefusal.None, 20, 3), (q.Refusal, q.Cost, q.Months));
        Assert.Equal("ok", Apply(x.Sim, new FieldWorkCommand(x.King, x.Winchester, "ditch", 1)));
        while (w.Date < q.ReadyOn)
        {
            Assert.Equal(new[] { "-", "-", "-" }, Works(w, x.Winchester));
            Assert.True(w.Counties.Get(x.Winchester).FieldWork0.Stall is StallReason.None or StallReason.Waiting);
            x.Sim.Tick();
        }

        x.Sim.Tick();
        Assert.Equal(new[] { "-", "ditch", "-" }, Works(w, x.Winchester));
        Assert.Contains(w.Works.FieldLog, e => e.Kind == FieldWorkEventKind.Done && e.County == x.Winchester && e.Date == q.ReadyOn);
        Assert.Equal("TileTaken", new FieldWorkCommand(x.King, x.Winchester, "ditch", 1).Validate(w, B));
        foreach (FieldWorkRefusal r in Enum.GetValues<FieldWorkRefusal>())
        {
            Assert.Equal(r == FieldWorkRefusal.None, FieldWorks.RefusalRu(r).Length == 0);
            Assert.Equal(r == FieldWorkRefusal.None, FieldWorks.Code(r) is null);
        }
    }

    /// <summary>
    /// «В графстве враг» is the rule of every building (16 §1.6.3): the county is besieged or held. A hostile host that only passes
    /// does not stop the works; where there are no walls it holds the county within days, and then they stop.
    /// </summary>
    [Fact]
    public void FieldWork_APassingHostDoesNotStopTheWorks()
    {
        var x = WarWorld.Build();
        x.DeclareDeJure();
        x.Army(x.B, x.A1, 1000);
        Assert.False(Construction.EnemyIn(x.W, x.A, x.A1));
        Assert.Equal(FieldWorkRefusal.None, FieldWorks.CheckOrder(x.W, B, x.A, x.A1, W("ditch"), 1, out _));
        x.W.Wars.County(x.A1.Index).Occupier = x.B;
        Assert.Equal(FieldWorkRefusal.EnemyInCounty, FieldWorks.CheckOrder(x.W, B, x.A, x.A1, W("ditch"), 1, out _));
    }

    [Fact]
    public void FieldWork_StandsWhileAnEnemyOrARaidIsInTheCounty()
    {
        var x = WarWorld.Build();
        World w = x.W;
        FieldWorks.Order(w, B, x.A, x.A1, W("ditch"), 1);
        int left = w.Counties.Get(x.A1).FieldWork0.MonthsLeft;
        ref CountyWarRow cw = ref w.Wars.County(x.A1.Index);
        GameDate next = w.Date.AddMonths(1);

        cw.Besieger = x.B;
        Assert.True(Construction.EnemyIn(w, x.A, x.A1));
        Assert.Equal(FieldWorkRefusal.EnemyInCounty, FieldWorks.CheckOrder(w, B, x.A, x.A1, W("ditch"), 1, out _));
        FieldWorks.RunMonthly(w, B, next);
        Assert.Equal((left, StallReason.Siege), (w.Counties.Get(x.A1).FieldWork0.MonthsLeft, w.Counties.Get(x.A1).FieldWork0.Stall));

        w.Wars.County(x.A1.Index).Besieger = CharacterId.None;
        FieldWorks.RunMonthly(w, B, next);
        Assert.Equal((left - 1, StallReason.None), (w.Counties.Get(x.A1).FieldWork0.MonthsLeft, w.Counties.Get(x.A1).FieldWork0.Stall));
    }

    [Fact]
    public void Works_RazedByOccupier()
    {
        var x = WarWorld.Build();
        World w = x.W;
        x.DeclareDeJure();
        Finished(w, x.A1, 0, "ditch", 1);
        w.Counties.Get(x.A1).FieldWork1 = new FieldWorkRow { Work = (byte)(W("ditch") + 1), Col = 0, MonthsLeft = 2, MonthsTotal = 3, Paid = 20, StartedOn = w.Date };
        SetLevel(w, x.A1, "walls", 1);
        ref CountyWarRow cw = ref w.Wars.County(x.A1.Index);
        cw.Occupier = x.B;
        GameDate start = w.Date;
        for (int day = 0; day < L.Ground.OccupierDays; day++)
        {
            FieldWorks.RunDaily(w, L.Ground);
            Assert.False(w.Counties.Get(x.A1).FieldWork0.IsEmpty, "day " + day);
            Assert.Equal(x.A, FieldWorks.OwnerOf(w, L.Ground, x.A1));
            w.Date = w.Date.AddDays(1);
        }

        FieldWorks.RunDaily(w, L.Ground);
        Assert.Equal(30, w.Date - start);
        Assert.True(w.Counties.Get(x.A1).FieldWork0.IsEmpty && w.Counties.Get(x.A1).FieldWork1.IsEmpty);
        Assert.Equal(2, w.Works.FieldLog.Count(e => e.Kind == FieldWorkEventKind.Razed && e.Who == x.B));
        Assert.Equal(new[] { "-", "rampart", "-" }, Works(w, x.A1)); // the walls stand, and help him who holds them
        Assert.Equal(x.B, FieldWorks.OwnerOf(w, L.Ground, x.A1));

        // Freed for a day, the count starts anew.
        w.Wars.County(x.A1.Index).Occupier = CharacterId.None;
        FieldWorks.RunDaily(w, L.Ground);
        Assert.Equal(default, w.Counties.Get(x.A1).EnemyHoldsSince);
        Assert.Equal(x.A, FieldWorks.OwnerOf(w, L.Ground, x.A1));
    }

    [Fact]
    public void Works_OnlyHelpHolder()
    {
        var x = WarWorld.Build();
        World w = x.W;
        WarId war = x.DeclareDeJure();
        x.Army(x.A, x.A1, 1000);
        x.Army(x.B, x.A1, 1000);
        Finished(w, x.A1, 0, "ditch", 1);

        LineSetup home = Meet(x, war, x.A1, x.B, x.A);
        Assert.Contains((byte)W("ditch"), home.State.Works);
        Assert.True((home.State.Field & LineFieldFlags.WorksHelp) != 0);
        Assert.True((home.State.Field & LineFieldFlags.AttackerOwnsField) == 0);

        // The invader who stands in the county has no help of the ditch of its holder; the holder knows his own field.
        LineSetup turned = Meet(x, war, x.A1, x.A, x.B);
        Assert.True((turned.State.Field & LineFieldFlags.WorksHelp) == 0);
        Assert.True((turned.State.Field & LineFieldFlags.AttackerOwnsField) != 0);

        // Held for thirty days, the walls are the invader's.
        w.Wars.County(x.A1.Index).Occupier = x.B;
        w.Counties.Get(x.A1).EnemyHoldsSince = w.Date;
        w.Date = w.Date.AddDays(29);
        Assert.True((Meet(x, war, x.A1, x.A, x.B).State.Field & LineFieldFlags.WorksHelp) == 0);
        w.Date = w.Date.AddDays(1);
        Assert.True((Meet(x, war, x.A1, x.A, x.B).State.Field & LineFieldFlags.WorksHelp) != 0);
        Assert.True((Meet(x, war, x.A1, x.B, x.A).State.Field & LineFieldFlags.WorksHelp) == 0);
    }

    [Fact]
    public void Works_OnlyHelpHolder_AndHisAlly()
    {
        var x = WarWorld.Build();
        World w = x.W;
        x.Army(x.B, x.A1, 1000);
        CharacterId third = w.CreateCharacter(new CharacterRow { Birth = GameDate.FromYmd(830, 1, 1), Health = Fx16.FromInt(7), Flags = CharacterFlags.Ruler });
        x.Army(third, x.A1, 1000);
        Finished(w, x.A1, 0, "ditch", 1);
        Assert.True((Meet(x, WarId.None, x.A1, x.B, third).State.Field & LineFieldFlags.WorksHelp) == 0);

        // A man of the realm of the holder is no stranger.
        w.Characters.Get(third).Liege = x.A;
        w.RebuildIndexes();
        Assert.True((Meet(x, WarId.None, x.A1, x.B, third).State.Field & LineFieldFlags.WorksHelp) != 0);
    }

    [Fact]
    public void Works_MaxTwo()
    {
        LineGround g = L.Ground;
        byte[] tiles = { LineKit.Tile("field"), LineKit.Tile("field"), LineKit.Tile("ford") };
        var works = new byte[3];
        for (uint given = 0; given < 1u << g.Works.Count; given++)
        {
            for (int c0 = -1; c0 < 3; c0++)
            {
                for (int c1 = -1; c1 < 3; c1++)
                {
                    LineFieldSources s = LineFieldSources.None;
                    s.Given = given;
                    (s.Work0, s.Col0) = (c0 < 0 ? -1 : W("ditch"), c0);
                    (s.Work1, s.Col1) = (c1 < 0 ? -1 : W("ditch"), c1);
                    LineField.Compose(g, tiles, s, works);
                    Assert.True(works.Count(i => i != LineField.NoWork) <= g.WorksPerField, "given " + given);
                }
            }
        }

        ConstructionTests.Wessex x = ConstructionTests.Load();
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(500);
        Finished(x.W, x.Winchester, 0, "ditch", 1);
        Finished(x.W, x.Winchester, 1, "stakes", 0);
        Assert.Equal(new[] { "stakes", "ditch", "-" }, Works(x.W, x.Winchester));
        Assert.All(FieldWorks.Options(x.W, B, x.King, x.Winchester), o => Assert.NotEqual(FieldWorkRefusal.None, o.Refusal));
        var three = WarWorld.Build();
        Finished(three.W, three.A1, 0, "ditch", 1);
        Finished(three.W, three.A1, 1, "ditch", 0);
        Assert.Equal(FieldWorkRefusal.FieldFull, FieldWorks.CheckOrder(three.W, B, three.A, three.A1, W("ditch"), 2, out _));
    }

    [Fact]
    public void Buildings_ChangeTheGround()
    {
        var x = WarWorld.Build();
        World w = x.W;
        SetLevel(w, x.A1, "walls", 1);
        Assert.Equal(new[] { "-", "rampart", "-" }, Works(w, x.A1));
        SetLevel(w, x.A1, "walls", 2);
        Assert.Equal(2, Works(w, x.A1).Count(i => i == "burh"));
        Assert.Equal("burh", Works(w, x.A1)[1]);

        // A ditch dug in the centre before the wall: the wall takes the weaker free wing, nothing is lost.
        SetLevel(w, x.A2, "walls", 1);
        Finished(w, x.A2, 0, "ditch", 1);
        string[] both = Works(w, x.A2);
        Assert.Equal(("ditch", 1), (both[1], both.Count(i => i == "rampart")));

        // The Roman wall of a town: Старая of itself, Залатанная by the first level of its line (22 §3.2).
        ConstructionTests.Wessex b = ConstructionTests.Load();
        CountyId london = b.Loaded.County("cty.london");
        Assert.Equal(new[] { "-", "-", "-" }, Works(b.W, b.Winchester)); // the record of the county does not name it
        Assert.Equal(new[] { "-", "old_wall", "-" }, Works(b.W, london));

        ref HoldingRow town = ref b.W.Holdings.Get(b.Holding("hld.winchester_town"));
        town.SetBuilding(Construction.UsedSlots(town), HoldingRow.PackBuilding(B.BuildingIndex("town_walls"), 1));
        Assert.Equal(new[] { "-", "patched_wall", "-" }, Works(b.W, b.Winchester));

        // A county without a record gets the old wall when a Roman town stands in it.
        Assert.Equal(new[] { "-", "-", "-" }, Works(w, x.B1));
        w.Sites = b.W.Sites;
        w.Holdings.Get(w.Counties.Get(x.B1).GetHolding(0)).Site = town.Site;
        Assert.Equal(new[] { "-", "old_wall", "-" }, Works(w, x.B1));

        // Roads of the second level: a bridge on the ford.
        foreach (CountyId c in b.W.Counties)
        {
            var tiles = new byte[3];
            LineWorld.FieldOf(b.W, L, c, null, tiles);
            if (!tiles.Contains(LineKit.Tile("ford")) || Works(b.W, c).Any(i => i != "-"))
            {
                continue;
            }

            SetLevel(b.W, c, "roads", 1);
            Assert.DoesNotContain("bridge", Works(b.W, c));
            SetLevel(b.W, c, "roads", 2);
            Assert.Equal("bridge", Works(b.W, c)[System.Array.IndexOf(tiles, LineKit.Tile("ford"))]);
            return;
        }

        Assert.Fail("no free ford");
    }

    [Fact]
    public void Camp_IsWalledAfterTenDays_AndHelpsOnlyTheHost()
    {
        var x = WarWorld.Build();
        World w = x.W;
        x.Army(x.A, x.A1, 1000);
        ArmyId host = x.Army(x.B, x.A1, 1000);
        Finished(w, x.A1, 0, "ditch", 1);
        w.Wars.Ext.Attack.Host = new HostRow { Formed = true, Leader = x.B, Army = host, Camp = x.A1 };
        w.Date = w.Date.AddDays(9);
        LineSetup early = Meet(x, WarId.None, x.A1, x.A, x.B);
        Assert.DoesNotContain((byte)W("camp"), early.State.Works);
        Assert.True((early.State.Field & LineFieldFlags.WorksHelp) == 0); // the ditch is not the host's

        w.Date = w.Date.AddDays(1);
        LineSetup walled = Meet(x, WarId.None, x.A1, x.A, x.B);
        Assert.Contains((byte)W("camp"), walled.State.Works);
        Assert.DoesNotContain((byte)W("ditch"), walled.State.Works);
        Assert.True((walled.State.Field & LineFieldFlags.WorksHelp) != 0);

        // The host attacks: it is not behind its wall, and the ditch helps the holder.
        LineSetup sortie = Meet(x, WarId.None, x.A1, x.B, x.A);
        Assert.DoesNotContain((byte)W("camp"), sortie.State.Works);
        Assert.True((sortie.State.Field & LineFieldFlags.WorksHelp) != 0);
    }

    [Fact]
    public void Field_IsStable()
    {
        // Ten years with battles: a field changes only when a building or a малая работа does.
        ConstructionTests.Wessex x = ConstructionTests.Load(player: false);
        World w = x.W;
        int n = Counties(w).Count;
        var seen = new string[n];
        var tilesSeen = new string[n];
        int battles = w.Wars.Log.Battles.Count;
        int changes = 0;
        for (int month = 0; month < 120; month++)
        {
            int i = 0;
            foreach (CountyId c in w.Counties)
            {
                var tiles = new byte[3];
                var works = new byte[3];
                FieldWorks.Field(w, L, c, default, tiles, works);
                LineFieldSources s = FieldWorks.Sources(w, L.Ground, c, default);
                string key = string.Join(",", s.Given, s.Work0, s.Col0, s.Work1, s.Col1) + "|" + string.Join(",", works);
                string nature = string.Join(",", tiles);
                Assert.True(tilesSeen[i] is null || tilesSeen[i] == nature, "the ground of a county moved");
                if (seen[i] != null && seen[i] != key)
                {
                    changes++;
                    Assert.NotEqual(seen[i].Split('|')[0], key.Split('|')[0]);
                }

                seen[i] = key;
                tilesSeen[i] = nature;
                i++;
            }

            x.Sim.AdvanceDays(30);
        }

        Assert.True(w.Wars.Log.Battles.Count > battles, "no battles");
        Assert.True(changes > 0, "nothing was built");
    }

    [Fact]
    public void Field_DerivedIsPure()
    {
        ConstructionTests.Wessex x = ConstructionTests.Load();
        World w = x.W;
        ulong before = w.ComputeHash();
        foreach (CountyId c in w.Counties)
        {
            string[] a = Works(w, c);
            FieldWorks.Quote(w, B, x.King, c, W("ditch"), 1);
            FieldWorks.HomeChance(w, B, c, default);
            Assert.Equal(a, Works(w, c));
        }

        Assert.Equal(before, w.ComputeHash());
        ConstructionTests.Wessex y = ConstructionTests.Load(seed: 4242);
        foreach (CountyId c in w.Counties)
        {
            Assert.Equal(Works(w, c), Works(y.W, c)); // no seed in it
        }
    }

    [Fact]
    public void Field_OfAStartedBattle_DoesNotChange()
    {
        var x = WarWorld.Build();
        WarId war = x.DeclareDeJure();
        x.Army(x.A, x.A1, 1000);
        x.Army(x.B, x.A1, 1000);
        LineSetup s = Meet(x, war, x.A1, x.B, x.A);
        Finished(x.W, x.A1, 0, "ditch", 1);
        SetLevel(x.W, x.A1, "walls", 2);
        Assert.All(s.State.Works, i => Assert.Equal(LineField.NoWork, i));
        Assert.Contains((byte)W("burh"), Meet(x, war, x.A1, x.B, x.A).State.Works);
    }

    [Theory]
    [InlineData("ditch", 1)]
    [InlineData("stakes", 0)]
    public void Quote_EqualsResult(string work, int col)
    {
        ConstructionTests.Wessex x = ConstructionTests.Load();
        World w = x.W;
        w.Rulers.Get(x.King).Gold = Fx.FromInt(500);
        FieldQuote q = FieldWorks.Quote(w, B, x.King, x.Winchester, W(work), col);
        Assert.NotEqual(HomeEnemyWhy.None, q.Now.Why);
        Assert.True(q.Changes && q.Then.Chance > q.Now.Chance, q.Now.Of100 + " → " + q.Then.Of100);
        Assert.Equal(q.Now.Enemy, q.Then.Enemy);
        Assert.Equal(q.Now.Chance, FieldWorks.HomeChance(w, B, x.Winchester, default).Chance);

        // The work finished in the same world moves the chance exactly as promised.
        Finished(w, x.Winchester, 0, work, col);
        Assert.Equal(q.Then.Chance, FieldWorks.HomeChance(w, B, x.Winchester, default).Chance);
        Assert.Equal(q.After.Select(i => i == LineField.NoWork ? "-" : L.Ground.Works[i].Id), Works(w, x.Winchester));
    }

    [Fact]
    public void Quote_EqualsResult_ForABuilding()
    {
        ConstructionTests.Wessex x = ConstructionTests.Load();
        World w = x.W;
        int walls = B.BuildingIndex("walls");
        int farms = B.BuildingIndex("farms");
        HoldingId castle = HoldingId.None;
        CountyId county = CountyId.None;
        foreach (HoldingId h in w.Holdings)
        {
            if (w.Holdings.Get(h).Kind == HoldingKind.Castle && Construction.CountyHolder(w, w.Holdings.Get(h).County) == x.King
                && Construction.LevelOf(w.Holdings.Get(h), walls) == 0 && Works(w, w.Holdings.Get(h).County).All(i => i == "-"))
            {
                castle = h;
                county = w.Holdings.Get(h).County;
            }
        }

        Assert.False(castle.IsNone);
        Assert.Null(FieldWorks.QuoteBuilding(w, B, castle, farms)); // a farm does not change the ground
        FieldQuote q = FieldWorks.QuoteBuilding(w, B, castle, walls)!;
        Assert.True(q.Then.Chance > q.Now.Chance, q.Now.Of100 + " → " + q.Then.Of100);
        ref HoldingRow row = ref w.Holdings.Get(castle);
        row.SetBuilding(Construction.UsedSlots(row), HoldingRow.PackBuilding(walls, 1));
        Assert.Equal(q.Then.Chance, FieldWorks.HomeChance(w, B, county, default).Chance);
        Assert.Contains("rampart", Works(w, county));
    }

    /// <summary>
    /// A better cell never lowers «шанс дома» (22 §6.3): every малая работа and every wall of the four counties of Wessex, as the world
    /// stands and after two years — the two lines on the table are the same before and after.
    /// </summary>
    [Fact]
    public void Quote_BetterCell_NeverLowersTheChance()
    {
        foreach (int years in new[] { 0, 2 })
        {
            ConstructionTests.Wessex x = ConstructionTests.Load();
            World w = x.W;
            x.Sim.AdvanceTo(w.Date.AddMonths(12 * years));
            w.Rulers.Get(x.King).Gold = Fx.FromInt(500);
            int seen = 0;
            foreach (CountyId c in w.Counties)
            {
                if (Construction.CountyHolder(w, c) != x.King)
                {
                    continue;
                }

                foreach (FieldWorkOption o in FieldWorks.Options(w, B, x.King, c))
                {
                    Rises(FieldWorks.Quote(w, B, x.King, c, o.Work, o.Col));
                }

                for (int k = 0; k < CountyRow.HoldingSlots; k++)
                {
                    HoldingId h = w.Counties.Get(c).GetHolding(k);
                    for (int line = 0; w.Holdings.Contains(h) && line < B.Buildings.Count; line++)
                    {
                        FieldQuote? q = Construction.CheckTarget(w, B, x.King, h, line) == BuildRefusal.None ? FieldWorks.QuoteBuilding(w, B, h, line) : null;
                        if (q != null)
                        {
                            Rises(q);
                        }
                    }
                }
            }

            Assert.True(seen >= 12, seen.ToString(System.Globalization.CultureInfo.InvariantCulture));

            void Rises(FieldQuote q)
            {
                seen++;
                Assert.True(q.Then.Chance >= q.Now.Chance, years + ": " + q.Now.Chance + " → " + q.Then.Chance);
            }
        }
    }

    [Fact]
    public void Rampart_Worth_6_10()
    {
        // 22 §9.3 row 15, the laboratory: the Great Army of the model comes upon Wessex at home, both commanders play.
        double worth = Won("home") - Won("rampart");
        Assert.InRange(worth, 6.0, 10.0);
    }

    [Fact]
    public void Burh_Worth_Le16()
    {
        double burh = Won("home") - Won("burh");
        Assert.InRange(burh, Won("home") - Won("rampart"), 16.0);
    }

    // The chance of the attacker in percent, with the hands of the model (22 §9.2), for which the goals of 22 §9.3 are set: with the
    // hands of the deck the rampart is worth a point or two more (11). The laboratory changes the rules while it counts: tables of its own.
    private static double Won(string scene)
    {
        WarRules war = BalanceLoader.LoadDirectory(TestPaths.BalanceDir).War!;
        return LineLab.PerMille(war.Line!, BalanceLoader.LoadBattleLab(TestPaths.BalanceDir, war.Line!, war.Catalog).Single(s => s.Id == scene), 12000, 867, LineLabHand.Model) / 10.0;
    }

    [Fact]
    [Trait("Category", "slow")]
    public void Ai_BuildsFieldWorks()
    {
        ConstructionTests.Wessex x = ConstructionTests.Load(player: false);
        World w = x.W;
        for (int month = 0; month < 240; month++)
        {
            x.Sim.AdvanceDays(30);
            foreach (CharacterId r in Counties(w).Select(c => Construction.CountyHolder(w, c)).Distinct())
            {
                Assert.True(FieldWorks.UnderWay(w, r) <= B.Works.SmallWorksQueue);
            }
        }

        int ordered = w.Works.FieldLog.Count(e => e.Kind == FieldWorkEventKind.Ordered);
        int done = w.Works.FieldLog.Count(e => e.Kind == FieldWorkEventKind.Done);
        int rulers = w.Works.FieldLog.Where(e => e.Kind == FieldWorkEventKind.Ordered).Select(e => e.Who).Distinct().Count();
        Assert.True(ordered >= 20 && done >= 10 && rulers >= 5, ordered + " ordered, " + done + " done, " + rulers + " rulers");
        Assert.All(w.Works.FieldLog.Where(e => e.Kind == FieldWorkEventKind.Ordered), e => Assert.True(e.Gold > 0 && e.Date.Year >= 867));
    }

    [Fact]
    public void FieldWorkCommand_RoundTrip()
    {
        ConstructionTests.Wessex x = ConstructionTests.Load();
        foreach (FieldWorkCommand c in new[] { new FieldWorkCommand(x.King, x.Winchester, "ditch", 1), new FieldWorkCommand(x.King, x.Winchester) })
        {
            var back = Assert.IsType<FieldWorkCommand>(Command.Decode(c.Encode()));
            Assert.Equal((67, c.Author, c.County, c.Work, c.Col, c.Cancel), ((int)back.Type, back.Author, back.County, back.Work, back.Col, back.Cancel));
            Assert.Equal(c.Encode(), back.Encode());
        }
    }
}
