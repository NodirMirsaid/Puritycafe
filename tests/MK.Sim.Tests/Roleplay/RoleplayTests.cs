using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.Roleplay;

/// <summary>
/// The role-play layer on bi-867 (18 §14.8): price = forecast, memory budget and decay, inheritance, the director without
/// repeats, actor binding, commands 49–57 and their rejection codes, hash independence of insertion order, one opinion.
/// </summary>
public class RoleplayTests
{
    private static (LoadedWorld Lw, Simulation Sim) NewSim(ulong seed = 42, bool player = true)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        if (player)
        {
            PlayerControl.SetPlayer(lw.World, lw.Character("ch.aethelred_i"));
        }

        return (lw, sim);
    }

    private static void Days(Simulation sim, int n)
    {
        for (int i = 0; i < n; i++)
        {
            sim.Tick();
        }
    }

    [Fact]
    public void LoadsPersonalitiesAndHashesTheLayer()
    {
        var (lw, _) = NewSim();
        World w = lw.World;
        Assert.True(w.RoleplayEnabled);
        Assert.Equal(17, World.HashLayoutVersion); // v17: «день зова» of an army and the camp days of the Great Army (23, пакет И2), the role-play layer itself is unchanged
        CharacterId king = lw.Character("ch.aethelred_i");
        PersonalityRow? p = w.Roleplay.PersonalityOf(king);
        Assert.NotNull(p);
        Assert.Equal(3, p!.Count);
        Assert.Equal(RpDetail.Full, p.Detail);
        Assert.True(Rp.HasTrait(w, king, "tr.devout"));
        Assert.Equal(TraitCatalog.PersonalityCount, w.RpContent.Traits.Personality.Count);

        // The layer is in the hash: a memory changes it.
        ulong before = w.ComputeHash();
        CharacterId alfred = lw.Character("ch.alfred");
        Assert.NotNull(Rp.AddMemory(w, alfred, king, MemoryKinds.K("praised")));
        Assert.NotEqual(before, w.ComputeHash());
    }

    [Fact]
    public void HashDoesNotDependOnInsertionOrder()
    {
        var (a, _) = NewSim();
        var (b, _) = NewSim();
        CharacterId king = a.Character("ch.aethelred_i");
        CharacterId alfred = a.Character("ch.alfred");
        CharacterId sister = a.Character("ch.aethelswith");
        Rp.AddMemory(a.World, alfred, king, MemoryKinds.K("praised"));
        Rp.AddMemory(a.World, sister, king, MemoryKinds.K("gift"));
        Rp.AddBond(a.World, alfred, sister, Rp.Friend, 30, Rp.ArcIndex("sworn"), 1);
        Rp.AddMemory(b.World, sister, king, MemoryKinds.K("gift"));
        Rp.AddBond(b.World, sister, alfred, Rp.Friend, 30, Rp.ArcIndex("sworn"), 1);
        Rp.AddMemory(b.World, alfred, king, MemoryKinds.K("praised"));
        Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
    }

    [Fact]
    public void MemoryBudgetsHold()
    {
        var (lw, _) = NewSim();
        World w = lw.World;
        CharacterId king = lw.Character("ch.aethelred_i");
        CharacterId alfred = lw.Character("ch.alfred");
        for (int i = 0; i < 40; i++)
        {
            Rp.AddMemory(w, alfred, king, MemoryKinds.K(i % 2 == 0 ? "praised" : "rebuked"));
        }

        int pair = w.Roleplay.Memories.Count(m => m.Holder == alfred && m.Subject == king);
        Assert.Equal(Rp.PairBudget, pair);
        foreach (CharacterId other in w.Characters)
        {
            if (other != alfred && Rp.Living(w, other))
            {
                Rp.AddMemory(w, alfred, other, MemoryKinds.K("praised"));
            }
        }

        Assert.True(w.Roleplay.Memories.Count(m => m.Holder == alfred) <= Rp.HolderBudget);

        // Sorted by (holder, subject) so lookups and the hash do not depend on insertion order.
        for (int i = 1; i < w.Roleplay.Memories.Count; i++)
        {
            MemoryRow x = w.Roleplay.Memories[i - 1], y = w.Roleplay.Memories[i];
            Assert.True(x.Holder.CompareTo(y.Holder) < 0 || (x.Holder == y.Holder && x.Subject.CompareTo(y.Subject) <= 0));
        }
    }

    [Fact]
    public void ShortMemoriesFadeAndEternalOnesStay()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId king = lw.Character("ch.aethelred_i");
        CharacterId alfred = lw.Character("ch.alfred");
        MemoryRow shortM = Rp.AddMemory(w, alfred, king, MemoryKinds.K("praised"), 2, MemoryClass.Short)!;
        MemoryRow eternal = Rp.AddMemory(w, alfred, king, MemoryKinds.K("praised"), -3, MemoryClass.Eternal)!;
        int s0 = Rp.MemoryValue(w, shortM, w.Date);
        int e0 = Rp.MemoryValue(w, eternal, w.Date);
        GameDate later = w.Date.AddYears(4);
        Assert.True(Math.Abs(Rp.MemoryValue(w, shortM, later)) < Math.Abs(s0));
        Assert.Equal(e0, Rp.MemoryValue(w, eternal, later));
        _ = sim;
    }

    [Fact]
    public void ActionPriceEqualsForecast()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId king = lw.Character("ch.aethelred_i");
        Days(sim, 40);
        int checkedCount = 0;
        string[] actions = { "rebuke", "praise", "gift", "oath", "task", "banish", "wergild", "ask_help" };
        foreach (string a in actions)
        {
            InteractionDef d = Interactions.Find(a)!;
            foreach (CharacterId t in RpCircle.Of(w, king).All())
            {
                int arg = a == "gift" ? 25 : 0;
                if (Interactions.Check(w, king, d, t, arg) != null)
                {
                    continue;
                }

                InteractionForecast f = Interactions.Forecast(w, king, d, t, arg, CharacterId.None);
                InnerRow inner = w.Roleplay.EnsureInner(king);
                int s0 = inner.Stress, i0 = inner.Integrity;
                Interactions.Apply(w, king, d, t, arg, CharacterId.None);
                Assert.Equal(f.Cost.Stress, inner.Stress - s0);
                Assert.Equal(Math.Clamp(i0 + f.Cost.Integrity, 0, 100), (int)inner.Integrity);
                checkedCount++;
                break;
            }
        }

        Assert.True(checkedCount >= 3);
    }

    [Fact]
    public void OptionPriceEqualsForecast()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId king = lw.Character("ch.aethelred_i");
        Days(sim, 10);
        int checkedCount = 0;
        foreach (EventDef d in w.EventCatalog.Defs)
        {
            if (d.DefKind != EventDefKind.Court || d.Breaking || checkedCount >= 12)
            {
                continue;
            }

            if (!RpEvents.Bind(w, d, king, RpCircle.Of(w, king), out CharacterId[] actors))
            {
                continue;
            }

            for (int o = 0; o < d.Options.Count; o++)
            {
                EventOptionDef opt = d.Options[o];
                if (!ActCost.IsOpen(w, king, opt) || opt.Effects.Any(e => e.Kind == "discord" || e.Kind == "integrity" || e.Kind == "trait_xp" || e.Kind == "add_trait" || e.Kind == "remove_trait"))
                {
                    continue;
                }

                int id = EventEngine.Fire(w, d, king, w.Date, default, actors);
                CostResult forecast = ActCost.ForOption(w, king, d, o);
                InnerRow inner = w.Roleplay.EnsureInner(king);
                int s0 = inner.Stress;
                EventEngine.Resolve(w, TestPaths.Balance, w.Events.IndexOf(id), o, false);
                Assert.Equal(forecast.Stress, inner.Stress - s0);
                checkedCount++;
                break;
            }
        }

        Assert.True(checkedCount >= 5, "checked " + checkedCount);
    }

    [Fact]
    public void OneOpinionForWarAndRoleplay()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        Days(sim, 400);
        var ext = WarExt.Of(w, TestPaths.Balance, TestPaths.Balance.War!);
        var people = new List<CharacterId>();
        foreach (CharacterId c in w.Characters)
        {
            if (Rp.Living(w, c) && people.Count < 120)
            {
                people.Add(c);
            }
        }

        int n = 0;
        foreach (CharacterId a in people)
        {
            foreach (CharacterId b in people)
            {
                if (a == b)
                {
                    continue;
                }

                var reasons = new List<OpinionReason>();
                int total = RoleplayOpinion.Explain(w, a, b, reasons);
                Assert.Equal(total, ext.Opinion(w, a, b));
                Assert.Equal(total, MarriageRules.Opinion(w, TestPaths.Balance, a, b));
                n++;
            }
        }

        Assert.True(n > 10000);
    }

    [Fact]
    public void BindingNeverGivesOnePersonTwoRoles()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        int seenBindings = 0;
        for (int day = 0; day < 365 * 6; day++)
        {
            sim.Tick();
            foreach (BindingRow b in w.Roleplay.Bindings)
            {
                seenBindings++;
                var seen = new HashSet<CharacterId>();
                foreach (CharacterId c in b.Actors)
                {
                    if (!c.IsNone)
                    {
                        Assert.True(seen.Add(c), "one person in two roles of instance " + b.Instance);
                    }
                }
            }
        }

        Assert.True(seenBindings > 0);
    }

    [Fact]
    public void DirectorNeverRepeatsInAReign()
    {
        for (ulong seed = 42; seed < 47; seed++)
        {
            var (lw, sim) = NewSim(seed);
            Days(sim, 365 * 30);
            RpMetrics m = lw.World.RpLog.Metrics;
            Assert.Equal(0, m.Repeats);
            Assert.Equal(m.CourtByReign.Count, m.CourtByReign.Distinct().Count());
            Assert.True(m.CourtFired >= 15, "seed " + seed + ": " + m.CourtFired + " court events in 30 years");
        }
    }

    [Fact]
    public void SuccessionStartsANewPersonWithInheritedMemories()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        CharacterId king = lw.Character("ch.aethelred_i");
        CharacterId alfred = lw.Character("ch.alfred");
        Days(sim, 60);
        Assert.Equal(1, w.Roleplay.Reign.Number);
        Rp.AddMemory(w, alfred, king, MemoryKinds.K("praised"));
        LifeRules.Kill(w, king, w.Date, LifeEventKind.Death, null);
        Days(sim, 2);
        CharacterId heir = PlayerControl.Current(w);
        Assert.NotEqual(king, heir);
        Assert.Equal(2, w.Roleplay.Reign.Number);
        Assert.Equal(king, w.Roleplay.Reign.Predecessor);
        Assert.False(w.Roleplay.Reign.VowChosen);
        InnerRow? inner = w.Roleplay.InnerOf(heir);
        Assert.True(inner == null || inner.Integrity >= 40);
        Assert.Contains(VowSystem.Offer(w, heir), o => o.Vow != null);
        Assert.DoesNotContain(w.Roleplay.Schemes, s => s.Target == king || s.Owner == king);
    }

    [Fact]
    public void CommandsAndRejectionCodes()
    {
        var (lw, sim) = NewSim();
        World w = lw.World;
        BalanceTables b = TestPaths.Balance;
        CharacterId king = lw.Character("ch.aethelred_i");
        CharacterId alfred = lw.Character("ch.alfred");
        Days(sim, 3);

        Assert.StartsWith("rp.no_vow", new AbandonVowCommand(king).Validate(w, b));
        Assert.StartsWith("rp.vow_not_offered", new ChooseVowCommand(king, "vow.no_such").Validate(w, b));
        var offer = VowSystem.Offer(w, king);
        var choose = new ChooseVowCommand(king, "vow." + offer[0].Vow.Id);
        Assert.Null(choose.Validate(w, b));
        choose.Apply(w, b);
        Assert.StartsWith("rp.vow_active", new ChooseVowCommand(king, "vow." + offer[0].Vow.Id).Validate(w, b));
        Assert.Null(new AbandonVowCommand(king).Validate(w, b));

        Assert.StartsWith("rp.unknown_kind", new InteractCommand(king, "nope", alfred, 0, CharacterId.None).Validate(w, b));
        Assert.StartsWith("rp.locked", new InteractCommand(king, "appoint", alfred, 0, CharacterId.None).Validate(w, b));
        Assert.StartsWith("rp.target_invalid", new InteractCommand(king, "confess", alfred, 0, CharacterId.None).Validate(w, b));
        Assert.StartsWith("rp.no_hook", new InteractCommand(king, "praise", alfred, 0, alfred).Validate(w, b));
        var praise = new InteractCommand(king, "praise", alfred, 0, CharacterId.None);
        Assert.Null(praise.Validate(w, b));
        praise.Apply(w, b);
        Assert.StartsWith("rp.cooldown", praise.Validate(w, b));
        w.Rulers.Get(king).Gold = Fx.Zero;
        Assert.StartsWith("rp.no_gold", new InteractCommand(king, "gift", alfred, 100, CharacterId.None).Validate(w, b));

        Assert.StartsWith("rp.unknown_kind", new StartSchemeCommand(king, "sch.nope", alfred, CharacterId.None).Validate(w, b));
        Assert.StartsWith("rp.locked", new StartSchemeCommand(king, "sch.eliminate", alfred, CharacterId.None).Validate(w, b));
        Assert.StartsWith("rp.not_owner", new SchemeDecisionCommand(king, 999, 1).Validate(w, b));
        Assert.StartsWith("rp.not_known", new SecretDecisionCommand(king, 999, 1).Validate(w, b));
        Assert.StartsWith("rp.age", new SetGuardianCommand(king, alfred, king).Validate(w, b));
        Assert.StartsWith("rp.not_child_of_house", new SetEducationFocusCommand(king, CharacterId.None, "book").Validate(w, b));
        Assert.StartsWith("rp.no_hook", new UseHookCommand(king, alfred, "oath", 0).Validate(w, b));
        Assert.StartsWith("rp.purpose_forbidden", new UseHookCommand(king, alfred, "fly", 0).Validate(w, b));

        // Journal round trip of every role-play command.
        Command[] all =
        {
            new ChooseVowCommand(king, "vow.pilgrim"), new AbandonVowCommand(king), new InteractCommand(king, "gift", alfred, 25, CharacterId.None),
            new StartSchemeCommand(king, "sch.sway", alfred, CharacterId.None), new SchemeDecisionCommand(king, 3, 2), new SecretDecisionCommand(king, 4, 3),
            new SetGuardianCommand(king, alfred, king), new SetEducationFocusCommand(king, alfred, "sword"), new UseHookCommand(king, alfred, "marry", alfred.Packed),
        };
        foreach (Command c in all)
        {
            c.ExecuteOn = GameDate.FromYmd(867, 2, 1);
            Assert.Equal(c.Encode(), Command.Decode(c.Encode()).Encode());
            Assert.Equal(0UL, ActTags.Of(c, w));
        }

        // A switched-off layer refuses.
        w.RoleplayEnabled = false;
        Assert.StartsWith("rp.off", praise.Validate(w, b));
        w.RoleplayEnabled = true;
    }

    [Fact]
    public void JournalReplayWithRoleplayCommandsMatches()
    {
        var (lw1, sim1) = NewSim(7);
        CharacterId king = lw1.Character("ch.aethelred_i");
        CharacterId alfred = lw1.Character("ch.alfred");
        var offer = VowSystem.Offer(lw1.World, king);
        sim1.Submit(new ChooseVowCommand(king, "vow." + offer[0].Vow.Id));
        Days(sim1, 30);
        sim1.Submit(new InteractCommand(king, "praise", alfred, 0, CharacterId.None));
        sim1.Submit(new InteractCommand(king, "feast", king, 0, CharacterId.None));
        Days(sim1, 400);
        GameDate end = sim1.World.Date;
        string journal = sim1.Journal.ToText();

        var (_, sim2) = NewSim(7);
        foreach (Command c in CommandJournal.Parse(journal))
        {
            sim2.Schedule(c);
        }

        sim2.AdvanceTo(end);
        Assert.Equal(sim1.World.ComputeHash(), sim2.World.ComputeHash());
        Assert.Equal(sim1.YearHashes, sim2.YearHashes);
    }

    [Fact]
    public void RoleplayOffKeepsTheLayerOutOfTheHash()
    {
        LoadedWorld on = WorldLoaderTests.LoadBi867(42);
        Assert.True(on.World.RoleplayEnabled);
        MK.Content.Loading.LoadResult load = MK.Content.Loading.ContentLoader.Load(TestPaths.ContentDir, "bi-867");
        LoadedWorld off = WorldLoader.Build(load, TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = 42, Roleplay = false });
        Assert.False(off.World.RoleplayEnabled);
        Assert.NotEqual(on.World.ComputeHash(), off.World.ComputeHash());
    }
}
