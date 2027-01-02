using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Synthetic;

namespace MK.Sim.Tests;

/// <summary>SIM-06: command bus, validation, journal and replay.</summary>
public class CommandTests
{
    private static (Simulation Sim, SyntheticWorld S) NewSim(ulong seed = 42)
    {
        SyntheticWorld s = SyntheticWorldBuilder.Build(seed, TestPaths.Balance);
        return (new Simulation(s.World, TestPaths.Balance), s);
    }

    [Fact]
    public void Submit_ExecutesNextDay_InOrder()
    {
        var (sim, s) = NewSim();
        CharacterId king = s.Kings[0];
        var cmd = new SetTaxLevelCommand(king, VassalContract.Treasury);
        sim.Submit(cmd);
        Assert.Equal(sim.World.Date.AddDays(1), cmd.ExecuteOn);
        Assert.Equal(VassalContract.Balance, sim.World.Rulers.Get(king).TaxLevel);
        sim.Tick();
        Assert.Equal(VassalContract.Treasury, sim.World.Rulers.Get(king).TaxLevel);
        Assert.Equal(Fx.FromInt(100), sim.World.Rulers.Get(king).Prestige); // 300 − 200
        var e = Assert.Single(sim.Journal.Entries);
        Assert.Equal(CommandStatus.Applied, e.Status);
        Assert.Equal(0, sim.PendingCommands);
    }

    [Fact]
    public void SetTaxLevel_Validation()
    {
        var (sim, s) = NewSim();
        CharacterId king = s.Kings[0];
        sim.Submit(new SetTaxLevelCommand(king, VassalContract.Balance)); // unchanged
        sim.Submit(new SetTaxLevelCommand(s.Courtiers[0], VassalContract.Treasury)); // landless
        sim.Submit(new SetTaxLevelCommand(king, VassalContract.Treasury));
        sim.Submit(new SetTaxLevelCommand(king, VassalContract.Banners)); // cooldown (same day, later seq)
        sim.Tick();
        var statuses = sim.Journal.Entries.Select(e => e.Status).ToList();
        Assert.Equal(4, statuses.Count);
        Assert.Equal(1, statuses.Count(x => x == CommandStatus.Applied));
        Assert.Equal(VassalContract.Treasury, sim.World.Rulers.Get(king).TaxLevel);

        // After 5 years the contract may change again (prestige has accumulated by then).
        sim.AdvanceTo(sim.World.Date.AddYears(5));
        sim.Submit(new SetTaxLevelCommand(king, VassalContract.Banners));
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[^1].Status);
        Assert.Equal(VassalContract.Banners, sim.World.Rulers.Get(king).TaxLevel);
    }

    [Fact]
    public void SetTaxLevel_ChangesVassalShare()
    {
        var (sim, s) = NewSim();
        CharacterId king = s.Kings[0];
        sim.AdvanceTo(GameDate.FromYmd(867, 2, 1));
        Fx before = sim.World.Rulers.Get(king).LastVassalIncome;
        sim.Submit(new SetTaxLevelCommand(king, VassalContract.Treasury));
        sim.AdvanceTo(GameDate.FromYmd(867, 3, 1));
        Fx after = sim.World.Rulers.Get(king).LastVassalIncome;
        Assert.True(after > before, $"{after} > {before}");
    }

    [Fact]
    public void GrantTitle_MakesRecipientAVassalRuler()
    {
        var (sim, s) = NewSim();
        CharacterId duke = s.Dukes[0];
        TitleId county = s.DukeCounties[0][1];
        CharacterId child = sim.World.Indexes.ChildrenOf(sim.World, duke)[0];
        sim.Submit(new GrantTitleCommand(duke, county, child));
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[^1].Status);
        World w = sim.World;
        Assert.Equal(child, w.Titles.Get(county).Holder);
        Assert.Equal(duke, w.Characters.Get(child).Liege);
        Assert.Equal(county, w.Characters.Get(child).PrimaryTitle);
        Assert.True(w.Rulers.Contains(child));
        Assert.Contains(child, w.Indexes.VassalsOf(w, duke).ToArray());
        Assert.Contains(county, w.Indexes.TitlesOf(w, child).ToArray());
        Assert.Empty(WorldInvariants.Check(w));

        // The new count pays the duke from the next pulse on.
        sim.AdvanceTo(GameDate.FromYmd(867, 2, 1));
        Assert.True(w.Rulers.Get(child).LastPaidToLiege > Fx.Zero);
    }

    [Fact]
    public void GrantTitle_Validation()
    {
        var (sim, s) = NewSim();
        World w = sim.World;
        CharacterId duke = s.Dukes[0];
        CharacterId otherDuke = s.Dukes[1];
        TitleId duchy = w.Characters.Get(duke).PrimaryTitle;
        TitleId county = s.DukeCounties[0][0];
        CharacterId child = w.Indexes.ChildrenOf(w, duke)[0];
        CharacterId stranger = w.Indexes.ChildrenOf(w, otherDuke)[0];
        sim.Submit(new GrantTitleCommand(duke, duchy, child)); // primary title
        sim.Submit(new GrantTitleCommand(otherDuke, county, child)); // not the holder
        sim.Submit(new GrantTitleCommand(duke, county, stranger)); // another lord's courtier
        sim.Submit(new GrantTitleCommand(duke, county, duke)); // self
        sim.Submit(new GrantTitleCommand(duke, county, s.Kings[0])); // outranks
        sim.Tick();
        Assert.All(sim.Journal.Entries, e => Assert.Equal(CommandStatus.Rejected, e.Status));
        Assert.All(sim.Journal.Entries, e => Assert.False(string.IsNullOrEmpty(e.Reason)));
        Assert.Equal(duke, w.Titles.Get(county).Holder);
    }

    [Fact]
    public void Commands_AreOrderedByDateAuthorSeq()
    {
        var a = new SetTaxLevelCommand(CharacterId.FromPacked((1UL << 32) | 5), VassalContract.Treasury) { ExecuteOn = GameDate.FromYmd(867, 1, 2), Seq = 9 };
        var b = new SetTaxLevelCommand(CharacterId.FromPacked((1UL << 32) | 3), VassalContract.Treasury) { ExecuteOn = GameDate.FromYmd(867, 1, 2), Seq = 10 };
        var c = new SetTaxLevelCommand(CharacterId.FromPacked((1UL << 32) | 3), VassalContract.Treasury) { ExecuteOn = GameDate.FromYmd(867, 1, 2), Seq = 4 };
        var d = new SetTaxLevelCommand(CharacterId.FromPacked((1UL << 32) | 1), VassalContract.Treasury) { ExecuteOn = GameDate.FromYmd(867, 1, 3), Seq = 1 };
        var list = new List<Command> { d, a, b, c };
        list.Sort(Command.CompareOrder);
        Assert.Equal(new Command[] { c, b, a, d }, list);
    }

    [Fact]
    public void Encode_Decode_RoundTrip()
    {
        var g = new GrantTitleCommand(CharacterId.FromPacked((2UL << 32) | 17), TitleId.FromPacked((1UL << 32) | 4), CharacterId.FromPacked((1UL << 32) | 40)) { ExecuteOn = GameDate.FromYmd(1066, 9, 2), Seq = 12 };
        string line = g.Encode();
        Assert.Equal("1066-09-02 12 8589934609 GrantTitle title=4294967300 recipient=4294967336", line);
        var back = Assert.IsType<GrantTitleCommand>(Command.Decode(line));
        Assert.Equal(g.Author, back.Author);
        Assert.Equal(g.Title, back.Title);
        Assert.Equal(g.Recipient, back.Recipient);
        Assert.Equal(g.ExecuteOn, back.ExecuteOn);
        Assert.Equal(g.Seq, back.Seq);

        var t = new SetTaxLevelCommand(CharacterId.FromPacked((1UL << 32) | 2), VassalContract.Banners) { ExecuteOn = GameDate.FromYmd(867, 1, 2), Seq = 0 };
        Assert.Equal(t.Encode(), Command.Decode(t.Encode()).Encode());
        Assert.Throws<FormatException>(() => Command.Decode("0867-01-02 0 1 Teleport x=1"));
    }

    [Fact]
    public void JournalReplay_ReproducesTheWorldHash()
    {
        // Run 1: scripted commands submitted during the run (some rejected).
        var (sim1, s1) = NewSim(7);
        GameDate end = GameDate.FromYmd(872, 1, 1);
        GoldenScenario.RunScripted(sim1, s1, end);
        Assert.Contains(sim1.Journal.Entries, e => e.Status == CommandStatus.Rejected);
        Assert.Contains(sim1.Journal.Entries, e => e.Status == CommandStatus.Applied);
        string journal = sim1.Journal.ToText();

        // Run 2: fresh world from the same seed, commands only from the journal text.
        var (sim2, _) = NewSim(7);
        foreach (Command c in CommandJournal.Parse(journal))
        {
            sim2.Schedule(c);
        }

        sim2.AdvanceTo(end);
        Assert.Equal(sim1.World.ComputeHash(), sim2.World.ComputeHash());
        Assert.Equal(sim1.YearHashes, sim2.YearHashes);
        Assert.Equal(journal, sim2.Journal.ToText());
        Assert.Equal(
            sim1.Journal.Entries.Select(e => e.Status),
            sim2.Journal.Entries.Select(e => e.Status));

        // Without the journal the world diverges.
        var (sim3, _) = NewSim(7);
        sim3.AdvanceTo(end);
        Assert.NotEqual(sim1.World.ComputeHash(), sim3.World.ComputeHash());
    }

    [Fact]
    public void Schedule_RejectsPastDates()
    {
        var (sim, s) = NewSim();
        var c = new SetTaxLevelCommand(s.Kings[0], VassalContract.Treasury) { ExecuteOn = sim.World.Date, Seq = 0 };
        Assert.Throws<ArgumentException>(() => sim.Schedule(c));
    }

    [Fact]
    public void Schedule_RejectsDuplicateOrderKey()
    {
        // Two commands with the same (date, author, seq) would be ordered by the unstable sort (review A-REV).
        var (sim, s) = NewSim();
        GameDate day = sim.World.Date.AddDays(3);
        sim.Schedule(new SetTaxLevelCommand(s.Kings[0], VassalContract.Treasury) { ExecuteOn = day, Seq = 7 });
        Assert.Throws<ArgumentException>(() => sim.Schedule(new SetTaxLevelCommand(s.Kings[0], VassalContract.Banners) { ExecuteOn = day, Seq = 7 }));
        sim.Schedule(new SetTaxLevelCommand(s.Kings[1], VassalContract.Banners) { ExecuteOn = day, Seq = 7 }); // another author: distinct key
        Assert.Equal(2, sim.PendingCommands);
    }

    [Fact]
    public void GrantTitle_RejectsLandedIndependentRuler()
    {
        // A landed ruler with no liege and no court is not "unattached": granting him a county must not vassalize
        // him with all his titles (review A-REV).
        var (sim, s) = NewSim();
        World w = sim.World;
        CharacterId duke = s.Dukes[0];
        TitleId county = s.DukeCounties[0][1];
        CharacterId foreignCount = s.Counts[^1];
        Assert.NotEqual(duke, w.Characters.Get(foreignCount).Liege);
        w.SetLiege(foreignCount, CharacterId.None);
        w.Characters.Get(foreignCount).Court = CharacterId.None;
        sim.Submit(new GrantTitleCommand(duke, county, foreignCount));
        sim.Tick();
        Assert.Equal(CommandStatus.Rejected, sim.Journal.Entries[^1].Status);
        Assert.Equal(duke, w.Titles.Get(county).Holder);
        Assert.True(w.Characters.Get(foreignCount).Liege.IsNone);
    }

    [Fact]
    public void GrantTitle_RejectsLiegeCycle()
    {
        var (sim, s) = NewSim();
        World w = sim.World;
        CharacterId duke = s.Dukes[0];
        TitleId county = s.DukeCounties[0][1];
        CharacterId count = s.Counts[0];
        w.SetLiege(duke, count); // odd but representable: a lower-ranked liege
        w.Characters.Get(count).Court = duke;
        sim.Submit(new GrantTitleCommand(duke, county, count));
        sim.Tick();
        JournalEntry e = sim.Journal.Entries[^1];
        Assert.Equal(CommandStatus.Rejected, e.Status);
        Assert.Contains("cycle", e.Reason);
        Assert.Equal(duke, w.Titles.Get(county).Holder);
    }
}
