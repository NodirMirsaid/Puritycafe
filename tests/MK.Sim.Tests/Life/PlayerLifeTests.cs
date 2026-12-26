using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Commands;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.Views;

namespace MK.Sim.Tests.Life;

/// <summary>
/// Stream play/sim-life on bi-867: the «Вести» engine (17 §6.2) and command 48, «Сватовство» (command 45) with the
/// matchmaker and the consent forecast, the hand-over of the player flag (17 §7.1), the S16 and S17 view models.
/// </summary>
public class PlayerLifeTests
{
    private static ulong Key(string id) => Fnv1a64.Hash(id);

    private static (LoadedWorld Lw, Simulation Sim) NewSim(bool player = true, bool immortal = true, ulong seed = 42)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var tables = immortal ? LifeWorld.Tables(LifeWorld.Immortal) : TestPaths.Demography;
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(tables, new LifeOptions(), lw.Life)) { CheckInvariantsEveryTick = true };
        if (player)
        {
            PlayerControl.SetPlayer(lw.World, lw.Character("ch.aethelred_i"));
        }

        return (lw, sim);
    }

    private static EventInstance? Open(World w, string id)
    {
        foreach (EventInstance e in w.Events.Active)
        {
            if (e.Def == Key(id))
            {
                return e;
            }
        }

        return null;
    }

    private static EventRecordRow? Closed(World w, string id)
    {
        foreach (EventRecordRow r in w.Events.History)
        {
            if (r.Def == Key(id))
            {
                return r;
            }
        }

        return null;
    }

    // ------------------------------------------------------------------ events

    [Fact]
    public void Catalog_HasTheTwelveEventsOfThePack()
    {
        var (lw, _) = NewSim(player: false);
        EventCatalog c = lw.World.EventCatalog;

        // events.yaml (12) with the role-play layer on: the episode ev.p_ashdown_mass_871 replaces ev.h_ashdown_871 (doc 18 §18.3).
        Assert.True(lw.World.RoleplayEnabled);
        Assert.Equal(11, c.Defs.Count(d => !d.Episode));
        Assert.Equal(3, c.Defs.Count(d => !d.Episode && d.Historical));
        Assert.All(c.Defs.Where(d => !d.Episode), d => Assert.InRange(d.Options.Count, 2, 3));
        Assert.Null(c.Find(Key("ev.h_ashdown_871")));
        Assert.NotNull(c.Find(Key("ev.p_ashdown_mass_871")));
        Assert.NotEmpty(c.Coastal);
    }

    [Fact]
    public void WithoutPlayer_NoEventFires()
    {
        var (lw, sim) = NewSim(player: false);
        sim.AdvanceTo(GameDate.FromYmd(869, 1, 1));
        Assert.Empty(lw.World.Events.Active);
        Assert.Empty(lw.World.Events.History);
    }

    [Fact]
    public void Eoforwic_FiresInApril867_AndTheChosenOptionApplies()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId p = PlayerControl.Current(w);
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 10));
        EventInstance e = Assert.NotNull(Open(w, "ev.h_eoforwic_867"));
        Assert.Equal(p, e.Owner);
        Assert.Equal(867, e.Fired.Year);
        Assert.Equal(4, e.Fired.Month);

        List<EventCard> cards = EventViews.Open(w, p);
        EventCard card = Assert.Single(cards, x => x.EventId == "ev.h_eoforwic_867");
        Assert.Equal("Вести из Эофорвика", card.TitleRu);
        Assert.Equal(3, card.Options.Count);
        Assert.Equal(2, card.DefaultOption);

        sim.Submit(new ChooseEventOptionCommand(p, e.Id, 1));
        sim.AdvanceDays(2);
        Assert.Null(Open(w, "ev.h_eoforwic_867"));
        EventRecordRow r = Assert.NotNull(Closed(w, "ev.h_eoforwic_867"));
        Assert.Equal(1, r.Option);
        Assert.False(r.Expired);
        // The gift needs a living Burgred: the dice of 19 §5.8 may kill a beaten ruler (a loser without guards falls in ≈ 10 %).
        if (LifeRules.IsLiving(w, lw.Character("ch.burgred")))
        {
            Assert.Contains(w.Wars.Ext.Opinions, m => m.From == lw.Character("ch.burgred") && m.To == p && m.Value == 20);
        }
        else
        {
            Assert.DoesNotContain(w.Wars.Ext.Opinions, m => m.From == lw.Character("ch.burgred"));
        }

        // Answered once: the same command again is refused as expired.
        Assert.StartsWith("Expired", new ChooseEventOptionCommand(p, e.Id, 0).Validate(w, TestPaths.Balance));
    }

    [Fact]
    public void ChooseEventOption_RefusesAnotherAuthorAndABadOption()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 10));
        EventInstance e = Assert.NotNull(Open(w, "ev.h_eoforwic_867"));
        CharacterId p = PlayerControl.Current(w);
        Assert.StartsWith("NotOwner", new ChooseEventOptionCommand(lw.Character("ch.alfred"), e.Id, 0).Validate(w, TestPaths.Balance));
        Assert.StartsWith("BadOption", new ChooseEventOptionCommand(p, e.Id, 3).Validate(w, TestPaths.Balance));
        Assert.StartsWith("Expired", new ChooseEventOptionCommand(p, 999, 0).Validate(w, TestPaths.Balance));
        Assert.Null(new ChooseEventOptionCommand(p, e.Id, 0).Validate(w, TestPaths.Balance));
    }

    [Fact]
    public void UnansweredEvent_ExpiresWithTheDefaultOption()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        sim.AdvanceTo(GameDate.FromYmd(867, 7, 1));
        EventRecordRow r = Assert.NotNull(Closed(w, "ev.h_eoforwic_867"));
        Assert.True(r.Expired);
        Assert.Equal(2, r.Option); // «Это беда Нортумбрии»
        Assert.True(r.Resolved > r.Fired);
    }

    // ------------------------------------------------------------------ marriage

    [Fact]
    public void Alfred_And_Ealhswith_CanBeWedByThePlayer_In868()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId p = PlayerControl.Current(w);
        CharacterId alfred = lw.Character("ch.alfred");
        CharacterId ealhswith = lw.Character("ch.ealhswith");

        // 867: she is not of age yet.
        MarriageForecast early = MarriageRules.Forecast(w, TestPaths.Balance, p, alfred, ealhswith);
        Assert.Equal("NotAdult", early.Blocker);
        Assert.StartsWith("NotAdult", new MarryCommand(p, alfred, ealhswith).Validate(w, TestPaths.Balance));

        // The day she comes of age (her birth year is approximate: 852~).
        GameDate adult = w.Characters.Get(ealhswith).Birth.AddYears(MarriageRules.AdultAge);
        Assert.Equal(868, adult.Year);
        sim.AdvanceTo(adult.AddDays(1));

        // The historical wedding of the chronicle is the player's own choice (command 45 or the «Свадьба в Мерсии»
        // event): the scheduled marriage did not happen on its own.
        Assert.False(LifeRules.IsLiving(w, w.Characters.Get(alfred).PrimarySpouse));

        // The matchmaker offers her to Alfred.
        MatchmakerSheet sheet = MatchmakerView.Build(w, TestPaths.Balance, p, alfred);
        Assert.Null(sheet.SubjectBlockerRu);
        Assert.InRange(sheet.Recommended.Count, 1, 3);
        Assert.Contains(sheet.Recommended.Concat(sheet.More), c => c.Id == ealhswith);

        MarriageForecast f = MarriageRules.Forecast(w, TestPaths.Balance, p, alfred, ealhswith);
        Assert.Null(f.Blocker);
        Assert.True(f.Accepts, "consent " + f.Score + " < " + f.Threshold);
        Assert.InRange(f.Terms.Count, 1, 5);

        sim.Submit(new MarryCommand(p, alfred, ealhswith));
        sim.AdvanceDays(2);
        Assert.Equal(ealhswith, w.Characters.Get(alfred).PrimarySpouse);
        Assert.Equal(alfred, w.Characters.Get(ealhswith).PrimarySpouse);
        Assert.Contains(sim.Life!.Log.Events, e => e.Kind == LifeEventKind.ArrangedMarriage && e.Subject == alfred && e.Other == ealhswith);
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[sim.Journal.Entries.Count - 1].Status);
    }

    [Fact]
    public void MercianWedding_Event_WedsAlfredAndEalhswith()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId alfred = lw.Character("ch.alfred");
        CharacterId ealhswith = lw.Character("ch.ealhswith");
        sim.AdvanceTo(GameDate.FromYmd(869, 1, 1));
        EventRecordRow r = Assert.NotNull(Closed(w, "ev.h_mercian_wedding_868"));
        Assert.Equal(868, r.Fired.Year);
        Assert.Equal(0, r.Option); // the default «Пир в Мерсии»
        Assert.Equal(ealhswith, w.Characters.Get(alfred).PrimarySpouse);
        Assert.Contains(sim.Life!.Log.Events, e => e.Kind == LifeEventKind.ArrangedMarriage && e.Subject == alfred);
    }

    [Fact]
    public void Marry_RefusesAMarriedCharacter()
    {
        var (lw, _) = NewSim();
        World w = lw.World;
        CharacterId p = PlayerControl.Current(w);
        // Alfred and his sister Æthelswith, the wife of Burgred: the marriage is checked before the kinship.
        Assert.StartsWith("AlreadyMarried", new MarryCommand(p, lw.Character("ch.alfred"), lw.Character("ch.aethelswith")).Validate(w, TestPaths.Balance));
        Assert.True(LifeRules.AreCloseKin(w, lw.Character("ch.alfred"), lw.Character("ch.aethelswith")));
    }

    [Fact]
    public void LifeCommands_RoundTripThroughTheJournalText()
    {
        var m = new MarryCommand(CharacterId.FromPacked((1UL << 32) | 5), CharacterId.FromPacked((1UL << 32) | 6), CharacterId.FromPacked((2UL << 32) | 7)) { ExecuteOn = GameDate.FromYmd(868, 3, 2), Seq = 4 };
        var back = Assert.IsType<MarryCommand>(Command.Decode(m.Encode()));
        Assert.Equal(m.A, back.A);
        Assert.Equal(m.B, back.B);
        Assert.Equal(m.Encode(), back.Encode());

        var c = new ChooseEventOptionCommand(CharacterId.FromPacked((1UL << 32) | 5), 17, 2) { ExecuteOn = GameDate.FromYmd(868, 3, 2), Seq = 5 };
        var back2 = Assert.IsType<ChooseEventOptionCommand>(Command.Decode(c.Encode()));
        Assert.Equal(17, back2.Instance);
        Assert.Equal(2, back2.Option);
        Assert.Equal(c.Encode(), back2.Encode());
    }

    [Fact]
    public void PlayerSession_ReplaysFromTheJournal()
    {
        GameDate end = GameDate.FromYmd(870, 1, 1);
        var (lw1, sim1) = NewSim(immortal: false, seed: 7);
        CharacterId p = PlayerControl.Current(lw1.World);
        var answered = new HashSet<int>();
        while (sim1.World.Date < end)
        {
            sim1.Tick();
            foreach (EventInstance e in lw1.World.Events.Active)
            {
                if (e.Owner == PlayerControl.Current(lw1.World) && answered.Add(e.Id))
                {
                    sim1.Submit(new ChooseEventOptionCommand(e.Owner, e.Id, 0));
                }
            }

            if (sim1.World.Date == GameDate.FromYmd(868, 9, 1))
            {
                sim1.Submit(new MarryCommand(p, lw1.Character("ch.alfred"), lw1.Character("ch.ealhswith")));
            }
        }

        Assert.NotEmpty(lw1.World.Events.History);
        Assert.Contains(sim1.Journal.Entries, e => e.Command.Type == CommandType.Marry);
        string journal = sim1.Journal.ToText();

        var (lw2, sim2) = NewSim(immortal: false, seed: 7);
        foreach (Command c in CommandJournal.Parse(journal))
        {
            sim2.Schedule(c);
        }

        sim2.AdvanceTo(end);
        Assert.Equal(sim1.World.ComputeHash(), sim2.World.ComputeHash());
        Assert.Equal(sim1.YearHashes, sim2.YearHashes);

        // The events state is in the world hash: a different answer gives a different world.
        Assert.NotEqual(0, lw2.World.Events.NextId);
    }

    // ------------------------------------------------------------------ succession and hand-over

    [Fact]
    public void IfIDie_ShowsAlfred_AsTheHeirOfAethelred_UnderSeniorityInTheHouse()
    {
        var (lw, _) = NewSim();
        World w = lw.World;
        CharacterId p = PlayerControl.Current(w);
        IfIDieSheet s = SuccessionViews.IfIDie(w, TestPaths.Balance, p);
        Assert.Equal(lw.Character("ch.alfred"), s.Heir);
        Assert.False(s.LineEnds);
        Assert.NotEmpty(s.HeirTitles);
        Assert.False(string.IsNullOrEmpty(s.LawRu));
    }

    [Fact]
    public void DeathOfAethelred_HandsTheFlagToAlfred_WithAnAccessionSheet()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId aethelred = PlayerControl.Current(w);
        CharacterId alfred = lw.Character("ch.alfred");
        sim.AdvanceTo(GameDate.FromYmd(871, 4, 23));
        LifeRules.Kill(w, aethelred, w.Date, LifeEventKind.HistoricalDeath, sim.Life!.Log, TestPaths.Balance);

        Assert.Equal(alfred, PlayerControl.Current(w));
        Assert.False(PlayerControl.IsLineEnded(w));
        Assert.Contains(sim.Life.Log.Events, e => e.Kind == LifeEventKind.PlayerHandover && e.Subject == aethelred && e.Other == alfred);
        ReignRow reign = Assert.Single(w.Events.Reigns);
        Assert.Equal(aethelred, reign.Ruler);
        Assert.Equal(alfred, reign.Successor);
        Assert.Equal(GameDate.FromYmd(867, 1, 1), reign.From);
        Assert.True(reign.Counties > 0);

        AccessionSheet a = SuccessionViews.Accession(w, reign);
        Assert.Equal(alfred, a.NewRuler);
        Assert.Equal(4, a.Years);
        Assert.NotEmpty(a.Titles);
        Assert.False(a.LineEnded);
        Assert.NotNull(SuccessionViews.LastAccession(w));

        // With the attacks stream merged (play/integ) Æthelred may lead a war against the Great Army in 871: the war system
        // retires a dead war leader in the day's tick, so the invariants are checked after the next day.
        sim.Tick();
        Assert.Empty(WorldInvariants.Check(w));
    }

    [Fact]
    public void LineEnds_OnlyWhenTheHouseHasNoHeir()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        PlayerControl.SetPlayer(lw.W, lw.King);
        var log = new LifeLog();
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, log, TestPaths.Balance);
        Assert.True(PlayerControl.IsLineEnded(lw.W));
        Assert.Contains(log.Events, e => e.Kind == LifeEventKind.LineEnded);
    }

    // ------------------------------------------------------------------ chronicle and year card (S17)

    [Fact]
    public void Chronicle_WritesYearCards_AndThePlayersEvents()
    {
        var (lw, sim) = NewSim();
        Chronicle ch = Chronicle.Attach(sim, new ViewNamer(lw.World, lw.Name, lw.Name));
        sim.AdvanceTo(GameDate.FromYmd(869, 1, 2));
        Assert.Equal(new[] { 867, 868 }, ch.Years.Select(y => y.Year).ToArray());
        YearSummary y867 = ch.Years[0];
        Assert.Equal(lw.Character("ch.aethelred_i"), y867.Ruler);
        Assert.True(y867.Counties > 0);
        Assert.InRange(y867.Events.Count, 1, 3);
        Assert.Contains(ch.Entries, e => e.Kind == ChronicleKind.Event && e.TextRu.Contains("Вести из Эофорвика", StringComparison.Ordinal));
        Assert.Contains("казна", Chronicle.Format(y867), StringComparison.Ordinal);
    }

    [Fact]
    public void Views_DoNotChangeTheWorldHash()
    {
        var (lw, sim) = NewSim();
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 10));
        World w = lw.World;
        ulong before = w.ComputeHash();
        CharacterId p = PlayerControl.Current(w);
        MatchmakerView.Build(w, TestPaths.Balance, p, lw.Character("ch.alfred"));
        SuccessionViews.IfIDie(w, TestPaths.Balance, p);
        EventViews.Open(w, p);
        MarriageRules.Forecast(w, TestPaths.Balance, p, lw.Character("ch.alfred"), lw.Character("ch.ealhswith"));
        Assert.Equal(before, w.ComputeHash());
    }
}
