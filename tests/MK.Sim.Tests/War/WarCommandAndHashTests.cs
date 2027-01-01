using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>War commands (validation, journal codec), hash coverage of the war state, rules loading and a scripted bi-867 war.</summary>
public class WarCommandAndHashTests
{
    private static WarRules R => WarWorld.Rules;

    [Fact]
    public void Commands_ValidateThroughTheBus()
    {
        var x = WarWorld.Build();
        var sim = new Simulation(x.W, TestPaths.Balance);

        // Raising without a war is refused; the declaration and the muster of the same day both pass (in seq order).
        sim.Submit(new RaiseArmyCommand(x.A));
        sim.Tick();
        Assert.Equal(CommandStatus.Rejected, sim.Journal.Entries[0].Status);
        Assert.Equal("not at war", sim.Journal.Entries[0].Reason);

        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        sim.Submit(new DeclareWarCommand(x.A, CasusBelli.DeJure, x.TB1));
        sim.Submit(new RaiseArmyCommand(x.A));
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[1].Status);
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[2].Status);
        Assert.Equal(1, x.W.Wars.Wars.Count);
        Assert.True(x.W.Armies.Count >= 1);

        // 19 §10.6: a mustering army keeps an order (it marches at 30 %). 23 §2.4 п. 3: a second muster is not refused for
        // the army in the field — but here every man is already out.
        // 23 §10.1: the men-at-arms stand free beside the called levy; they go the same way, so the army is whole again.
        ArmyId first = default;
        ArmyId court = default;
        foreach (ArmyId id in x.W.Armies)
        {
            if (x.W.Armies.Get(id).Owner != x.A)
            {
                continue;
            }

            if (x.W.Armies.Get(id).State == ArmyState.Mustering)
            {
                first = id;
            }
            else
            {
                court = id;
            }
        }

        sim.Submit(new MoveArmyCommand(x.A, first, ArmyOrder.Move, x.A2, ArmyId.None));
        sim.Submit(new RaiseArmyCommand(x.A));
        sim.Submit(new MoveArmyCommand(x.A, court, ArmyOrder.Follow, CountyId.None, first));
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[3].Status);
        Assert.Equal("no men to raise", sim.Journal.Entries[4].Reason);

        // After the muster: a siege order on a friendly county is refused, on B1 accepted; another ruler cannot order.
        sim.AdvanceDays(31);
        sim.Submit(new MoveArmyCommand(x.A, first, ArmyOrder.Siege, x.A2, ArmyId.None));
        sim.Submit(new MoveArmyCommand(x.A, first, ArmyOrder.Siege, x.B1, ArmyId.None));
        sim.Submit(new MoveArmyCommand(x.B, first, ArmyOrder.Move, x.B1, ArmyId.None));
        sim.Tick();
        int n = sim.Journal.Entries.Count;
        Assert.Equal("county is not hostile", sim.Journal.Entries[n - 3].Reason);
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[n - 2].Status);
        Assert.Equal("army belongs to another ruler", sim.Journal.Entries[n - 1].Reason);
        Assert.Empty(WorldInvariants.Check(x.W));
    }

    [Fact]
    public void Commands_EncodeDecode_RoundTrip()
    {
        var author = CharacterId.FromPacked((1UL << 32) | 7);
        var army = ArmyId.FromPacked((1UL << 32) | 3);
        var county = CountyId.FromPacked((1UL << 32) | 11);
        var date = GameDate.FromYmd(867, 3, 1);
        var commands = new Command[]
        {
            new DeclareWarCommand(author, CasusBelli.HolyWar, TitleId.FromPacked((1UL << 32) | 5)) { ExecuteOn = date, Seq = 1 },
            new RaiseArmyCommand(author) { ExecuteOn = date, Seq = 2 },
            new MoveArmyCommand(author, army, ArmyOrder.Path, county, ArmyId.None, new[] { county, CountyId.FromPacked((1UL << 32) | 12) }) { ExecuteOn = date, Seq = 3 },
            new SiegeDecisionCommand(author, county, SiegeChoice.Bribe) { ExecuteOn = date, Seq = 4 },
            new OfferPeaceCommand(author, WarId.FromPacked((1UL << 32) | 0), PeaceKind.White) { ExecuteOn = date, Seq = 5 },
            new DisbandArmyCommand(author, army) { ExecuteOn = date, Seq = 6 },

            // 23 §7.2: commands 20 and 21 with their new optional arguments, and command 37.
            new DeclareWarCommand(author, CasusBelli.Claim, TitleId.FromPacked((1UL << 32) | 5), RaiseArmyCommand.All) { ExecuteOn = date, Seq = 7 },
            new RaiseArmyCommand(author, RaiseArmyCommand.All) { ExecuteOn = date, Seq = 8 },
            new RaiseLocalLevyCommand(author, county) { ExecuteOn = date, Seq = 9 },

            // 23 §2.5, §2.7 (пакет И2): «Ближних» and the muster point named.
            new RaiseArmyCommand(author, RaiseArmyCommand.Near) { ExecuteOn = date, Seq = 10 },
            new RaiseArmyCommand(author, RaiseArmyCommand.All, county) { ExecuteOn = date, Seq = 11 },
            new DeclareWarCommand(author, CasusBelli.Claim, TitleId.FromPacked((1UL << 32) | 5), RaiseArmyCommand.Near) { ExecuteOn = date, Seq = 12 },
        };

        foreach (Command c in commands)
        {
            string line = c.Encode();
            Command back = Command.Decode(line);
            Assert.Equal(c.GetType(), back.GetType());
            Assert.Equal(line, back.Encode());
        }

        Assert.StartsWith("0867-03-01 1 4294967303 DeclareWar cb=HolyWar target=4294967301", commands[0].Encode());
        Assert.DoesNotContain("muster", commands[0].Encode());
        Assert.Equal("0867-03-01 2 4294967303 RaiseArmy", commands[1].Encode().TrimEnd());
        Assert.EndsWith(" muster=all", commands[6].Encode());
        Assert.Equal("all", ((DeclareWarCommand)Command.Decode(commands[6].Encode())).Muster);
        Assert.EndsWith(" RaiseArmy who=all", commands[7].Encode());
        Assert.Equal("all", ((RaiseArmyCommand)Command.Decode(commands[7].Encode())).Who);
        Assert.Equal(county, ((RaiseLocalLevyCommand)Command.Decode(commands[8].Encode())).County);
        Assert.EndsWith(" RaiseArmy who=near", commands[9].Encode());
        Assert.True(((RaiseArmyCommand)Command.Decode(commands[9].Encode())).Point.IsNone);
        Assert.EndsWith(" RaiseArmy who=all point=4294967307", commands[10].Encode());
        Assert.Equal(county, ((RaiseArmyCommand)Command.Decode(commands[10].Encode())).Point);
        Assert.Equal("all", ((RaiseArmyCommand)Command.Decode(commands[10].Encode())).Who);
        Assert.Equal("near", ((DeclareWarCommand)Command.Decode(commands[11].Encode())).Muster);
        var move = (MoveArmyCommand)Command.Decode(commands[2].Encode());
        Assert.Equal(county, move.Waypoints[0]);
        Assert.True(move.Waypoints[2].IsNone);
    }

    [Fact]
    public void WarState_EveryFieldIsHashed()
    {
        var mutations = new List<Action<WarWorld, WarId, ArmyId>>
        {
            (x, w, a) => x.W.Armies.Get(a).LevyMen++,
            (x, w, a) => x.W.Armies.Get(a).Spearmen = 1,
            (x, w, a) => x.W.Armies.Get(a).HeavyInfantry = 1,
            (x, w, a) => x.W.Armies.Get(a).Archers = 1,
            (x, w, a) => x.W.Armies.Get(a).LightCavalry = 1,
            (x, w, a) => x.W.Armies.Get(a).HeavyCavalry = 1,
            (x, w, a) => x.W.Armies.Get(a).SiegeEngines = 1,
            (x, w, a) => x.W.Armies.Get(a).Order = ArmyOrder.Defend,
            (x, w, a) => x.W.Armies.Get(a).OrderCounty = x.A2,
            (x, w, a) => x.W.Armies.Get(a).OrderArmy = a,
            (x, w, a) => x.W.Armies.Get(a).Waypoint0 = x.A2,
            (x, w, a) => x.W.Armies.Get(a).Waypoint1 = x.A2,
            (x, w, a) => x.W.Armies.Get(a).Waypoint2 = x.A2,
            (x, w, a) => x.W.Armies.Get(a).Waypoint3 = x.A2,
            (x, w, a) => x.W.Armies.Get(a).WaypointIndex = 1,
            (x, w, a) => x.W.Armies.Get(a).NextCounty = x.A2,
            (x, w, a) => x.W.Armies.Get(a).StepDays = Fx.FromInt(6),
            (x, w, a) => x.W.Armies.Get(a).StepProgress = Fx.One,
            (x, w, a) => x.W.Armies.Get(a).StepRiver = true,
            (x, w, a) => x.W.Armies.Get(a).ArrivedOn = x.W.Date.AddDays(1),
            (x, w, a) => x.W.Armies.Get(a).ReadyOn = x.W.Date.AddDays(1),
            (x, w, a) => x.W.Armies.Get(a).BusyUntil = x.W.Date.AddDays(1),
            (x, w, a) => x.W.Armies.Get(a).ReplanDue = true,
            (x, w, a) => x.W.Rulers.Get(x.A).LevyLost = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).LevyScattered = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).LevyScatteredReturn = x.W.Date.AddDays(1),
            (x, w, a) => x.W.Rulers.Get(x.A).SpearmenLost = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).HeavyInfantryLost = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).ArchersLost = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).LightCavalryLost = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).HeavyCavalryLost = 1,
            (x, w, a) => x.W.Rulers.Get(x.A).SiegeEnginesLost = 1,
            (x, w, a) => x.W.Wars.Wars.Get(w).CasusBelli = CasusBelli.HolyWar,
            (x, w, a) => x.W.Wars.Wars.Get(w).Target = x.DB,
            (x, w, a) => x.W.Wars.Wars.Get(w).Started = x.W.Date.AddDays(1),
            (x, w, a) => x.W.Wars.Wars.Get(w).AttackerStrength++,
            (x, w, a) => x.W.Wars.Wars.Get(w).DefenderStrength++,
            (x, w, a) => x.W.Wars.Wars.Get(w).AttackerBattleScore = Fx.One,
            (x, w, a) => x.W.Wars.Wars.Get(w).DefenderBattleScore = Fx.One,
            (x, w, a) => x.W.Wars.Wars.Get(w).AttackerHold = Fx.One,
            (x, w, a) => x.W.Wars.Wars.Get(w).DefenderHold = Fx.One,
            (x, w, a) => x.W.Wars.Wars.Get(w).PrestigeCost = Fx.One,
            (x, w, a) => x.W.Wars.Wars.Get(w).PietyCost = Fx.One,
            (x, w, a) => x.W.Wars.Participants.Add(new WarParticipant(w, x.Knight, WarSide.Attacker)),
            (x, w, a) => x.W.Wars.Targets.Add(new WarTarget(w, x.B2)),
            (x, w, a) => x.W.Wars.Truces.Add(new Truce(x.A, x.Knight, x.W.Date.AddYears(5))),
            (x, w, a) => x.W.Wars.Prisoners.Add(new PrisonerRecord(x.Knight, x.B, w, Fx.Zero)),
            (x, w, a) => x.W.Wars.County(x.B1.Index).Occupier = x.A,
            (x, w, a) => x.W.Wars.County(x.B1.Index).OccupiedIn = w,
            (x, w, a) => x.W.Wars.County(x.B1.Index).Besieger = x.A,
            (x, w, a) => x.W.Wars.County(x.B1.Index).SiegeWar = w,
            (x, w, a) => x.W.Wars.County(x.B1.Index).SiegeProgress = Fx.Half,
            (x, w, a) => x.W.Wars.County(x.B1.Index).ForkReached = true,
            (x, w, a) => x.W.Wars.County(x.B1.Index).ForkResolved = true,
        };

        (WarWorld X, WarId W, ArmyId A) Fresh()
        {
            var x = WarWorld.Build();
            WarId w = x.DeclareDeJure();
            ArmyId a = x.Army(x.A, x.A1, 300);
            return (x, w, a);
        }

        ulong baseline = Fresh().X.W.ComputeHash();
        var seen = new HashSet<ulong> { baseline };
        for (int i = 0; i < mutations.Count; i++)
        {
            var (x, w, a) = Fresh();
            mutations[i](x, w, a);
            ulong h = x.W.ComputeHash();
            Assert.True(h != baseline, "mutation " + i + " is not hashed");
            Assert.True(seen.Add(h), "mutation " + i + " collided");
        }
    }

    [Fact]
    public void RulesLoader_ReadsWarYaml_AndIsStrict()
    {
        Assert.Equal(Fx.FromRatio(25, 100), R.VassalLevyShare[(int)VassalContract.Balance]);
        Assert.Equal(Fx.FromRatio(40, 100), R.VassalLevyShare[(int)VassalContract.Banners]);
        Assert.Equal(6, R.KnightSlots[(int)TitleTier.County]);
        Assert.Equal(10, R.KnightSlots[(int)TitleTier.Empire]);
        Assert.True(R.IsWinterMonth(12) && R.IsWinterMonth(1) && R.IsWinterMonth(2) && !R.IsWinterMonth(3));
        Assert.Equal(5, R.TruceYears);
        Assert.Equal(10, R.AiReplanDays);

        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "war.yaml"));
        var tables = MK.Sim.Balance.BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        Assert.ThrowsAny<Exception>(() => MK.Sim.Balance.BalanceLoader.ParseWar(yaml.Replace("  muster_points: 1", "  muster_points: 1\n  muster_pointz: 4", StringComparison.Ordinal), "war.yaml", tables));
        Assert.ThrowsAny<Exception>(() => MK.Sim.Balance.BalanceLoader.ParseWar(yaml.Replace("loser_losses_min: 0.25", "loser_losses_min: 1.25", StringComparison.Ordinal), "war.yaml", tables));

        // 22 §16: the counter factors and the defence of the terrain left with the old battle — the file no longer takes them.
        Assert.ThrowsAny<Exception>(() => MK.Sim.Balance.BalanceLoader.ParseWar(yaml.Replace("  river_crossing_penalty:", "  terrain_defense: {hills: 4}\n  river_crossing_penalty:", StringComparison.Ordinal), "war.yaml", tables));
    }

    [Fact]
    public void Bi867_ScriptedHolyWar_Deterministic_WithInvariants()
    {
        (ulong Hash, int Battles, int Events) Run()
        {
            LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
            var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life)) { CheckInvariantsEveryTick = true };
            sim.Submit(new DeclareWarCommand(lw.Character("ch.burgred"), CasusBelli.HolyWar, lw.Title("dch.deira")));
            sim.Submit(new RaiseArmyCommand(lw.Character("ch.burgred")));
            sim.AdvanceDays(365);
            Assert.All(sim.Journal.Entries, e => Assert.Equal(CommandStatus.Applied, e.Status));
            return (lw.World.ComputeHash(), lw.World.Wars.Log.Battles.Count, lw.World.Wars.Log.Events.Count);
        }

        var a = Run();
        var b = Run();
        Assert.Equal(a, b);
        Assert.True(a.Battles > 0);
    }

    [Fact]
    public void Bi867_ScriptedWar_TargetsYork_AndCrossesTheHumber()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        Assert.Null(WarDiplomacy.CheckDeclare(lw.World, R, lw.Character("ch.burgred"), CasusBelli.HolyWar, lw.Title("dch.deira"), out CharacterId defender));
        Assert.Equal(lw.Character("ch.imar"), defender);
        WarId war = WarDiplomacy.Declare(lw.World, TestPaths.Balance, R, lw.Character("ch.burgred"), CasusBelli.HolyWar, lw.Title("dch.deira"), defender);
        Assert.Equal(1, WarDiplomacy.TargetCount(lw.World, war));
        Assert.True(WarDiplomacy.IsTarget(lw.World, war, lw.County("cty.york")));
        Assert.True(lw.World.Adjacency.TryGetLink(lw.County("cty.lincoln"), lw.County("cty.york"), out MK.Sim.Map.CountyLink link));
        Assert.True(link.IsRiverCrossing);

        // Wessex and Mercia: one faith family and no de jure title of one above the other's counties — no Право меча in 867.
        CharacterId wessex = lw.Character("ch.aethelred_i");
        Assert.False(lw.Title("cty.london").IsNone);
        Assert.NotNull(WarDiplomacy.CheckDeclare(lw.World, R, wessex, CasusBelli.DeJure, lw.Title("cty.london"), out _));
    }
}
