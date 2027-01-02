using System.Collections.Generic;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Deeds;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using Xunit;

namespace MK.Sim.Tests.Deeds;

/// <summary>
/// 21 «Завязка»: «Главы» and «Дела» — the conditions read from the world, the claim command and its checks, the switch of
/// chapters by the last claim and by the date, the pool that opens again, the death of the king and determinism.
/// </summary>
public class DeedTests
{
    private static BalanceTables B => TestPaths.Balance;

    private static (LoadedWorld Lw, Simulation Sim, World W, CharacterId King) New(ulong seed = 42, IReadOnlyList<ChapterRecord>? chapters = null, bool enable = true)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, B, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        CharacterId king = lw.Character("ch.aethelred_i");
        PlayerControl.SetPlayer(lw.World, king);

        // The game itself starts with a council that has no tasks (the player gives them); the bare loader lets the council
        // of every ruler work as the AI would. Start as the game does.
        ref RulerRow ruler = ref lw.World.EnsureRuler(king);
        for (int i = 0; i < RulerRow.CouncilSeats; i++)
        {
            CouncilSeat seat = ruler.GetSeat((CouncilSeatKind)i);
            seat.Task = CouncilTask.None;
            seat.Target = CountyId.None;
            ruler.SetSeat((CouncilSeatKind)i, seat);
        }

        if (chapters != null)
        {
            lw.World.DeedCatalog = DeedCatalog.Compile(chapters);
        }

        if (enable)
        {
            DeedSystem.Enable(lw.World);
        }

        return (lw, sim, sim.World, king);
    }

    private static DeedRecord Deed(string id, string condition, int need, bool relative = false, bool capstone = false, int prestige = 7, int piety = 0, int gold = 0, int param = 0)
        => new DeedRecord
        {
            Id = id,
            Area = "land",
            Capstone = capstone,
            TitleRu = id,
            WhyRu = "w",
            HowRu = "h",
            ProgressRu = "{have}/{need}",
            Condition = condition,
            Need = need,
            Param = param,
            Relative = relative,
            Nav = new DeedNav { Sheet = "realm" },
            Prestige = prestige,
            Piety = piety,
            Gold = gold,
        };

    private static ChapterRecord Chapter(string id, int order, GameDate from, GameDate until, params DeedRecord[] deeds)
        => new ChapterRecord { Id = id, Kind = ChapterKind.Chapter, Order = order, Numeral = "I", TitleRu = id, From = from, Until = until, Deeds = deeds };

    private static ChapterRecord Pool(params DeedRecord[] deeds)
        => new ChapterRecord { Id = "chp.pool", Kind = ChapterKind.Evergreen, Order = 1, TitleRu = "pool", Deeds = deeds };

    private static GameDate D(int y, int m, int d) => GameDate.FromYmd(y, m, d);

    private static DeedRow Row(World w, string deed) => w.Deeds.Row(w.DeedCatalog.Find(deed)!.Index);

    private static Fx Prestige(World w, CharacterId c) => w.Rulers.Get(c).Prestige;

    // ---------------------------------------------------------------- the pack

    [Fact]
    public void Bi867_Compiles_FiveChaptersAndThePool()
    {
        var (_, _, w, _) = New();
        DeedCatalog cat = w.DeedCatalog;
        Assert.Equal(5, cat.Chapters.Count);
        Assert.Equal("chp.storm_from_north", cat.Chapters[0].Id);
        Assert.Equal(D(867, 1, 1), cat.Chapters[0].From);
        Assert.True(cat.EvergreenFirst < cat.Deeds.Count);
        int capstones = 0;
        foreach (DeedDef d in cat.Deeds)
        {
            Assert.NotEqual(DeedCondition.None, d.Condition);
            Assert.Same(d, cat.Find(d.Id));
            Assert.Equal(d.Index >= cat.EvergreenFirst, d.Evergreen);
            Assert.True(d.Prestige + d.Piety + d.Gold > 0);
            capstones += d.Capstone ? 1 : 0;
        }

        Assert.Equal(5, capstones);
        for (int i = 1; i < cat.Chapters.Count; i++)
        {
            Assert.Equal(cat.Chapters[i - 1].Until.AddDays(1), cat.Chapters[i].From);
        }

        Assert.NotEqual(0UL, cat.Checksum);
    }

    [Fact]
    public void Enable_OpensTheFirstChapter_AndNothingStartsDone()
    {
        var (_, _, w, _) = New();
        Assert.True(w.Deeds.Enabled);
        Assert.Equal(0, w.Deeds.Chapter);
        Assert.Equal(w.Date, w.Deeds.ChapterOpened);
        Assert.Equal(w.DeedCatalog.Deeds.Count, w.Deeds.Count);
        foreach (DeedDef d in w.DeedCatalog.Deeds)
        {
            Assert.Equal(DeedFlags.None, w.Deeds.Row(d.Index).Flags);
            if (d.Chapter == 0 || d.Evergreen)
            {
                Assert.False(DeedSystem.Progress(w, d).Met && d.Condition != DeedCondition.KeepRealm, d.Id + " is done before the player did anything");
            }
        }

        DeedNote note = Assert.Single(w.Deeds.Log);
        Assert.Equal(DeedNoteKind.ChapterOpened, note.Kind);
    }

    [Fact]
    public void WithoutAPlayer_OrWithoutEnable_TheDeedsStayOff_AndTheHashIsTheOldOne()
    {
        LoadedWorld a = WorldLoaderTests.LoadBi867(7);
        ulong before = a.World.ComputeHash();
        DeedSystem.Enable(a.World); // nobody plays: nothing to switch on
        Assert.False(a.World.Deeds.Enabled);
        Assert.Equal(before, a.World.ComputeHash());

        var (_, simOff, off, _) = New(7, enable: false);
        var (_, simOn, on, _) = New(7);
        Assert.NotEqual(off.ComputeHash(), on.ComputeHash()); // the state of the deeds is hashed (tag 17)
        simOff.AdvanceDays(40);
        simOn.AdvanceDays(40);
        Assert.False(off.Deeds.Enabled);
        Assert.Empty(off.Deeds.Log);

        // the deeds only watch: without a claim the world itself runs the same day for day
        Assert.Equal(off.Rulers.Get(PlayerControl.Current(off)).Gold, on.Rulers.Get(PlayerControl.Current(on)).Gold);
        Assert.Equal(off.Characters.Count, on.Characters.Count);
    }

    // ---------------------------------------------------------------- conditions

    [Fact]
    public void CouncilTasks_ThreeCouncillorsAtWork_DoTheDeed()
    {
        var (lw, sim, w, king) = New();
        DeedDef deed = w.DeedCatalog.Find("deed.council_at_work")!;
        CountyId capital = lw.County("cty.winchester");
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Treasurer, CouncilTask.Develop, capital));
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Marshal, CouncilTask.Defend, capital));
        sim.Tick();
        Assert.Equal(2, DeedSystem.Progress(w, deed).Have);
        Assert.False(Row(w, deed.Id).IsDone);
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Chaplain, CouncilTask.Church, capital));
        sim.Tick();
        Assert.True(Row(w, deed.Id).IsDone);
        Assert.Equal(w.Date.Days, Row(w, deed.Id).DoneOn);
        Assert.Contains(w.Deeds.Log, n => n.Kind == DeedNoteKind.DeedDone && n.Index == deed.Index);

        // a deed done stays done: taking the task back does not undo it
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Chaplain, CouncilTask.None, CountyId.None));
        sim.AdvanceDays(3);
        Assert.True(Row(w, deed.Id).IsDone);
        Assert.Equal(deed.Need, DeedSystem.Progress(w, deed).Have);
    }

    [Fact]
    public void TreatyWithBurgred_DoesTheAllianceDeeds_KinshipAloneDoesNot()
    {
        var (lw, sim, w, king) = New();
        DeedDef pact = w.DeedCatalog.Find("deed.pact_with_neighbour")!;
        Assert.Equal(0, DeedSystem.Progress(w, pact).Have); // Burgred is an ally by marriage only
        sim.Submit(new ProposeAllianceCommand(king, lw.Character("ch.burgred")));
        sim.AdvanceDays(3);
        Assert.True(Row(w, pact.Id).IsDone);
    }

    [Fact]
    public void Conditions_ReadTheWorld()
    {
        var (lw, _, w, king) = New(chapters: new[]
        {
            Chapter("chp.a", 1, D(867, 1, 1), D(899, 12, 31),
                Deed("deed.gold", "gold", 100), Deed("deed.prestige", "prestige", 50), Deed("deed.piety", "piety", 30), Deed("deed.realm", "realm_counties", 11),
                Deed("deed.dev", "capital_development", 9), Deed("deed.kids", "children", 1), Deed("deed.wife", "ruler_married", 1), Deed("deed.heir", "heir_married", 1)),
        });
        DeedCatalog cat = w.DeedCatalog;
        ref RulerRow r = ref w.EnsureRuler(king);
        r.Gold = Fx.FromInt(123);
        r.Prestige = Fx.FromInt(49);
        r.Piety = Fx.FromInt(30);
        Assert.Equal(123, DeedSystem.Raw(w, king, cat.Find("deed.gold")!));
        Assert.Equal(49, DeedSystem.Raw(w, king, cat.Find("deed.prestige")!));
        Assert.Equal(30, DeedSystem.Raw(w, king, cat.Find("deed.piety")!));
        Assert.Equal(PlayerControl.RealmCounties(w, king), DeedSystem.Raw(w, king, cat.Find("deed.realm")!));
        Assert.Equal(w.Counties.Get(lw.County("cty.winchester")).Development, DeedSystem.Raw(w, king, cat.Find("deed.dev")!));
        Assert.Equal(0, DeedSystem.Raw(w, king, cat.Find("deed.heir")!)); // Alfred is not married on 1 January 867
        Assert.InRange(DeedSystem.Raw(w, king, cat.Find("deed.wife")!), 0, 1);
        Assert.True(DeedSystem.Raw(w, king, cat.Find("deed.kids")!) >= 0);
        Assert.Equal(0, DeedSystem.Raw(w, CharacterId.None, cat.Find("deed.gold")!));
    }

    [Fact]
    public void RelativeDeed_CountsFromItsOpening_AndFromTheLowestPointSince()
    {
        var (_, sim, w, king) = New(chapters: new[] { Pool(Deed("deed.save", "gold", 50, relative: true)) });
        DeedDef d = w.DeedCatalog.Find("deed.save")!;
        int start = w.Rulers.Get(king).Gold.FloorToInt();
        Assert.Equal(start, Row(w, d.Id).Base);
        Assert.Equal(0, DeedSystem.Progress(w, d).Have);
        w.EnsureRuler(king).Gold = Fx.FromInt(start - 40); // spent
        sim.Tick();
        Assert.True(Row(w, d.Id).Base <= start - 30);
        Assert.False(Row(w, d.Id).IsDone);
        w.EnsureRuler(king).Gold += Fx.FromInt(60);
        sim.Tick();
        Assert.True(Row(w, d.Id).IsDone);
    }

    // ---------------------------------------------------------------- the claim

    [Fact]
    public void Claim_OnlyByThePlayer_OnlyWhenDone_OnlyOnce()
    {
        var (lw, sim, w, king) = New(chapters: new[]
        {
            Chapter("chp.a", 1, D(867, 1, 1), D(899, 12, 31), Deed("deed.easy", "gold", 1, prestige: 7, piety: 3, gold: 11), Deed("deed.hard", "gold", 100000)),
        });
        Assert.Equal("deed is not done", new ClaimDeedCommand(king, "deed.easy").Validate(w, B)); // not checked yet: the day has not run
        sim.Tick();
        Assert.True(Row(w, "deed.easy").IsDone);
        Assert.Equal("deed is not done", new ClaimDeedCommand(king, "deed.hard").Validate(w, B));
        Assert.Equal("unknown deed", new ClaimDeedCommand(king, "deed.nothing").Validate(w, B));
        Assert.Equal("unknown deed", new ClaimDeedCommand(king, string.Empty).Validate(w, B));
        Assert.Equal("only the player claims a deed", new ClaimDeedCommand(lw.Character("ch.burgred"), "deed.easy").Validate(w, B));
        Assert.Null(new ClaimDeedCommand(king, "deed.easy").Validate(w, B));

        RulerRow before = w.Rulers.Get(king);
        sim.Submit(new ClaimDeedCommand(king, "deed.easy"));
        sim.Submit(new ClaimDeedCommand(king, "deed.easy")); // a double tap: the second one is refused
        sim.Submit(new ClaimDeedCommand(king, "deed.hard"));
        int journal = sim.Journal.Entries.Count;
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[journal].Status);
        Assert.Equal(CommandStatus.Rejected, sim.Journal.Entries[journal + 1].Status);
        Assert.Equal("deed is already claimed", sim.Journal.Entries[journal + 1].Reason);
        Assert.Equal(CommandStatus.Rejected, sim.Journal.Entries[journal + 2].Status);
        Assert.True(Row(w, "deed.easy").IsClaimed);
        Assert.False(Row(w, "deed.hard").IsDone);

        // exactly the reward, once: nothing else moves prestige and piety on this day but the daily pulse, so compare with a twin
        var (_, twinSim, twin, twinKing) = New(chapters: new[]
        {
            Chapter("chp.a", 1, D(867, 1, 1), D(899, 12, 31), Deed("deed.easy", "gold", 1, prestige: 7, piety: 3, gold: 11), Deed("deed.hard", "gold", 100000)),
        });
        twinSim.AdvanceDays(2);
        Assert.Equal(twin.Rulers.Get(twinKing).Prestige + Fx.FromInt(7), w.Rulers.Get(king).Prestige);
        Assert.Equal(twin.Rulers.Get(twinKing).Piety + Fx.FromInt(3), w.Rulers.Get(king).Piety);
        Assert.Equal(twin.Rulers.Get(twinKing).Gold + Fx.FromInt(11), w.Rulers.Get(king).Gold);
        Assert.True(w.Rulers.Get(king).Prestige > before.Prestige);
    }

    [Fact]
    public void Claim_IsRefused_WhenTheDeedsAreOff()
    {
        var (_, _, w, king) = New(enable: false);
        Assert.Equal("deeds are off", new ClaimDeedCommand(king, "deed.council_at_work").Validate(w, B));
    }

    [Fact]
    public void ClaimCommand_SurvivesTheJournalText()
    {
        var (_, sim, _, king) = New();
        var cmd = new ClaimDeedCommand(king, "deed.council_at_work");
        sim.Submit(cmd);
        var back = Assert.IsType<ClaimDeedCommand>(Command.Decode(cmd.Encode()));
        Assert.Equal(cmd.Deed, back.Deed);
        Assert.Equal(cmd.Author, back.Author);
        Assert.Equal(CommandType.ClaimDeed, back.Type);
        Assert.Equal(cmd.Encode(), back.Encode());
    }

    [Fact]
    public void PoolDeed_OpensAgainAfterTheClaim_CountedFromThePresent()
    {
        var (_, sim, w, king) = New(chapters: new[] { Pool(Deed("deed.save", "gold", 5, relative: true, prestige: 4)) });
        DeedDef d = w.DeedCatalog.Find("deed.save")!;
        Assert.True(d.Evergreen);
        Assert.Equal(0, w.Deeds.Chapter); // no chapters: the game is «after the last chapter» from the start
        w.EnsureRuler(king).Gold += Fx.FromInt(10);
        sim.Tick();
        Assert.True(Row(w, d.Id).IsDone);
        sim.Submit(new ClaimDeedCommand(king, d.Id));
        sim.Tick();
        DeedRow row = Row(w, d.Id);
        Assert.Equal(1, row.Round);
        Assert.False(row.IsClaimed);
        Assert.False(row.IsDone && DeedSystem.Progress(w, d).Have < d.Need);
        Assert.Contains(w.Deeds.Log, n => n.Kind == DeedNoteKind.DeedClaimed && n.Index == d.Index && n.Arg == 0);

        w.EnsureRuler(king).Gold += Fx.FromInt(10);
        sim.Tick();
        Assert.True(Row(w, d.Id).IsDone); // and again
        sim.Submit(new ClaimDeedCommand(king, d.Id));
        sim.Tick();
        Assert.Equal(2, Row(w, d.Id).Round);
    }

    // ---------------------------------------------------------------- chapters

    private static ChapterRecord[] TwoShortChapters() => new[]
    {
        Chapter("chp.a", 1, D(867, 1, 1), D(867, 1, 10), Deed("deed.a_easy", "gold", 1), Deed("deed.a_hard", "gold", 100000), Deed("deed.a_keep", "keep_realm", 0, capstone: true)),
        Chapter("chp.b", 2, D(867, 1, 11), D(867, 1, 20), Deed("deed.b_easy", "gold", 1), Deed("deed.b_hard", "gold", 100000)),
        Pool(Deed("deed.pool", "gold", 100000, relative: true)),
    };

    [Fact]
    public void Chapter_EndsWhenItsTimePasses_UndoneDeedsAreMissed_WithoutPunishment()
    {
        var (_, sim, w, king) = New(chapters: TwoShortChapters());
        sim.AdvanceTo(D(867, 1, 9));
        Assert.Equal(0, w.Deeds.Chapter);
        Assert.False(Row(w, "deed.a_keep").IsDone); // «keep the realm» is judged on the last day
        sim.AdvanceTo(D(867, 1, 10));
        Assert.True(Row(w, "deed.a_keep").IsDone);
        Assert.Equal(0, w.Deeds.Chapter);
        Fx prestige = Prestige(w, king);
        sim.AdvanceTo(D(867, 1, 11));
        Assert.Equal(1, w.Deeds.Chapter);
        Assert.Equal(D(867, 1, 11), w.Deeds.ChapterOpened);
        Assert.True(Row(w, "deed.a_hard").IsMissed);
        Assert.False(Row(w, "deed.a_easy").IsMissed);
        Assert.Contains(w.Deeds.Log, n => n.Kind == DeedNoteKind.ChapterEnded && n.Index == 0 && n.Arg == 0);
        Assert.Contains(w.Deeds.Log, n => n.Kind == DeedNoteKind.ChapterOpened && n.Index == 1);
        Assert.True(Prestige(w, king) >= prestige - Fx.One); // nothing is taken for a missed deed (the daily pulse aside)

        // a missed deed cannot be claimed; a deed done in the chapter that is over still can
        Assert.Equal("deed is not done", new ClaimDeedCommand(king, "deed.a_hard").Validate(w, B));
        Assert.Null(new ClaimDeedCommand(king, "deed.a_easy").Validate(w, B));
        sim.Submit(new ClaimDeedCommand(king, "deed.a_easy"));
        sim.Tick();
        Assert.True(Row(w, "deed.a_easy").IsClaimed);

        // a missed deed is never done later, whatever the treasury
        w.EnsureRuler(king).Gold = Fx.FromInt(200000);
        sim.Tick();
        Assert.False(Row(w, "deed.a_hard").IsDone);
        Assert.True(Row(w, "deed.b_hard").IsDone);

        sim.AdvanceTo(D(867, 1, 25));
        Assert.Equal(2, w.Deeds.Chapter); // after the last chapter
        Assert.Equal(w.DeedCatalog.Chapters.Count, w.Deeds.Chapter);
        sim.AdvanceDays(5);
        Assert.Equal(2, w.Deeds.Chapter);
        Assert.True(Row(w, "deed.pool").IsDone); // the pool goes on after the last chapter
    }

    [Fact]
    public void Chapter_EndsEarly_WhenTheLastRewardIsClaimed()
    {
        var (_, sim, w, king) = New(chapters: new[]
        {
            Chapter("chp.a", 1, D(867, 1, 1), D(868, 12, 31), Deed("deed.a1", "gold", 1), Deed("deed.a2", "gold", 2, capstone: true)),
            Chapter("chp.b", 2, D(869, 1, 1), D(870, 12, 31), Deed("deed.b1", "gold", 100000, relative: true)),
        });
        sim.Tick();
        sim.Submit(new ClaimDeedCommand(king, "deed.a1"));
        sim.Tick();
        Assert.Equal(0, w.Deeds.Chapter); // one reward still waits
        sim.Submit(new ClaimDeedCommand(king, "deed.a2"));
        sim.Tick();
        Assert.Equal(1, w.Deeds.Chapter);
        Assert.Equal(w.Date, w.Deeds.ChapterOpened);
        Assert.Contains(w.Deeds.Log, n => n.Kind == DeedNoteKind.ChapterEnded && n.Index == 0 && n.Arg == 1);
        Assert.Equal(w.Rulers.Get(king).Gold.FloorToInt(), Row(w, "deed.b1").Base); // the new chapter counts from its own opening
    }

    // ---------------------------------------------------------------- the king dies

    [Fact]
    public void WhenTheKingDies_TheDeedsPassToTheHeir()
    {
        var (_, sim, w, king) = New(chapters: new[]
        {
            Chapter("chp.a", 1, D(867, 1, 1), D(899, 12, 31), Deed("deed.one", "gold", 1), Deed("deed.two", "gold", 2), Deed("deed.far", "gold", 100000)),
            Pool(Deed("deed.pool", "gold", 100000, relative: true)),
        });
        sim.Tick();
        sim.Submit(new ClaimDeedCommand(king, "deed.one"));
        sim.Tick();
        Assert.True(Row(w, "deed.one").IsClaimed);
        Assert.True(Row(w, "deed.two").IsDone);

        LifeRules.Kill(w, king, w.Date, LifeEventKind.Death, null);
        sim.AdvanceDays(3);
        CharacterId heir = PlayerControl.Current(w);
        Assert.False(heir.IsNone);
        Assert.NotEqual(king, heir);

        Assert.Equal(0, w.Deeds.Chapter);
        Assert.True(Row(w, "deed.one").IsClaimed); // claimed once for the line, not once per king
        Assert.Equal("deed is already claimed", new ClaimDeedCommand(heir, "deed.one").Validate(w, B));
        Assert.Equal("only the player claims a deed", new ClaimDeedCommand(king, "deed.two").Validate(w, B));
        Fx before = Prestige(w, heir);
        sim.Submit(new ClaimDeedCommand(heir, "deed.two")); // done under the old king, claimed by the new one
        sim.Tick();
        Assert.True(Row(w, "deed.two").IsClaimed);
        Assert.True(Prestige(w, heir) > before);
        Assert.False(Row(w, "deed.far").IsDone);
    }

    // ---------------------------------------------------------------- determinism

    private static ulong Play(ulong seed, bool claim)
    {
        var (lw, sim, w, king) = New(seed);
        CountyId capital = lw.County("cty.winchester");
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Treasurer, CouncilTask.Develop, capital));
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Marshal, CouncilTask.Defend, capital));
        sim.Submit(new SetCouncilTaskCommand(king, CouncilSeatKind.Chaplain, CouncilTask.Church, capital));
        sim.Submit(new ProposeAllianceCommand(king, lw.Character("ch.burgred")));
        sim.AdvanceDays(10);
        if (claim)
        {
            sim.Submit(new ClaimDeedCommand(king, "deed.council_at_work"));
            sim.Submit(new ClaimDeedCommand(king, "deed.pact_with_neighbour"));
        }

        sim.AdvanceDays(80);
        Assert.Equal(claim, Row(w, "deed.council_at_work").IsClaimed);
        return w.ComputeHash();
    }

    [Fact]
    public void SameSeedAndCommands_GiveTheSameHash_AndAClaimIsPartOfIt()
    {
        ulong a = Play(11, claim: true);
        Assert.Equal(a, Play(11, claim: true));
        Assert.NotEqual(a, Play(11, claim: false));
        Assert.NotEqual(a, Play(12, claim: true));
    }

    [Fact]
    public void DeedState_IsHashed_FieldByField()
    {
        var (_, _, w, _) = New();
        ulong h = w.ComputeHash();
        ref DeedRow row = ref w.Deeds.Row(0);
        row.Flags |= DeedFlags.Done;
        ulong done = w.ComputeHash();
        Assert.NotEqual(h, done);
        row.DoneOn = 5;
        ulong on = w.ComputeHash();
        Assert.NotEqual(done, on);
        row.Base = 3;
        ulong bas = w.ComputeHash();
        Assert.NotEqual(on, bas);
        row.Round = 1;
        Assert.NotEqual(bas, w.ComputeHash());
    }
}
