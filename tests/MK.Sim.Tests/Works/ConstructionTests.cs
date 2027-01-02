using System.Linq;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.Works;

namespace MK.Sim.Tests.Works;

/// <summary>Construction of 16 §1 (play/sim-build): deposit and payments, refusals, burh, founding, innovations, council, commands.</summary>
public class ConstructionTests
{
    private static BalanceTables B => TestPaths.Balance;

    internal sealed class Wessex
    {
        public required LoadedWorld Loaded { get; init; }

        public required Simulation Sim { get; init; }

        public World W => Sim.World;

        public required CharacterId King { get; init; }

        public required CountyId Winchester { get; init; }

        public HoldingId Holding(string siteId)
        {
            int site = 0;
            for (int i = 0; i < W.Sites.Sites.Count; i++)
            {
                if (W.Sites.Sites[i].Id == siteId)
                {
                    site = i + 1;
                }
            }

            foreach (HoldingId h in W.Holdings)
            {
                if (W.Holdings.Get(h).Site == site)
                {
                    return h;
                }
            }

            return HoldingId.None;
        }

        public int Site(string siteId) => W.Sites.Sites.ToList().FindIndex(s => s.Id == siteId) + 1;
    }

    /// <summary>Bi-867 with Æthelred of Wessex as the player.</summary>
    internal static Wessex Load(ulong seed = 42, bool player = true)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        CharacterId king = lw.Character("ch.aethelred_i");
        if (player)
        {
            lw.World.Characters.Get(king).Flags |= CharacterFlags.Player;
        }

        var sim = new Simulation(lw.World, B);
        return new Wessex { Loaded = lw, Sim = sim, King = king, Winchester = lw.County("cty.winchester") };
    }

    private static System.Collections.Generic.List<HoldingId> All(World w)
    {
        var list = new System.Collections.Generic.List<HoldingId>();
        foreach (HoldingId h in w.Holdings)
        {
            list.Add(h);
        }

        return list;
    }

    /// <summary>The player's projects (AI vassals and other realms build in the same list).</summary>
    private static System.Collections.Generic.List<BuildProject> Mine(Wessex x)
        => x.W.Works.Projects.Where(p => p.StartedBy == x.King || p.StartedBy.IsNone).ToList();

    private static int Line(string id) => B.BuildingIndex(id);

    private static void Run(Simulation sim, Command c)
    {
        sim.Submit(c);
        sim.Tick();
    }

    [Fact]
    public void Loader_BuildsTheSiteCatalogue_AndTheStartHoldings()
    {
        Wessex x = Load();
        HoldingId town = x.Holding("hld.winchester_town");
        Assert.False(town.IsNone);
        ref HoldingRow h = ref x.W.Holdings.Get(town);
        Assert.Equal(HoldingKind.Town, h.Kind);
        Assert.Equal(2400, h.BurhHides);
        SiteDef site = x.W.Sites.Get(h.Site)!;
        Assert.True(site.Has(SiteTags.RomanTown) && site.Has(SiteTags.BurhSite) && site.Has(SiteTags.MintSite));
        Assert.True(site.IsCenter);
        Assert.Equal(3, Construction.HoldingsIn(x.W, x.Winchester));

        // Councils are filled on day 0; the player's seats start without tasks (17 §6 action 7).
        Assert.False(x.W.Rulers.Get(x.King).Treasurer.Member.IsNone);
        Assert.Equal(CouncilTask.None, x.W.Rulers.Get(x.King).Treasurer.Task);
    }

    [Fact]
    public void StartConstruction_PaysTheDeposit_ThenMonthly_AndFinishes()
    {
        // AC-16-B-02: the command needs the deposit; the rest is paid month by month; the building appears at the end.
        Wessex x = Load();
        HoldingId town = x.Holding("hld.winchester_town");
        int market = Line("market");
        ref RulerRow r = ref x.W.Rulers.Get(x.King);
        Assert.Equal(BuildRefusal.None, Construction.CheckBuild(x.W, B, x.King, town, market, out BuildQuote q));
        Assert.Equal(Fx.FromInt((q.Price * B.Works.DepositShare).CeilToInt()), q.Deposit);
        Assert.Equal((q.Price - q.Deposit) / q.Months, q.Monthly);

        r.Gold = q.Deposit - Fx.One;
        Run(x.Sim, new StartConstructionCommand(x.King, town, market));
        Assert.Equal("NoGold", x.Sim.Journal.Entries[^1].Reason);
        Assert.Empty(Mine(x));

        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(500);
        Run(x.Sim, new StartConstructionCommand(x.King, town, market));
        Assert.Equal(CommandStatus.Applied, x.Sim.Journal.Entries[^1].Status);
        Assert.Single(Mine(x));
        Assert.Equal(Fx.FromInt(500) - q.Deposit, x.W.Rulers.Get(x.King).Gold);
        Assert.Equal(StallReason.Waiting, Mine(x)[0].Stall);

        x.Sim.AdvanceTo(GameDate.FromYmd(867, 2, 2));
        Assert.Equal(q.Months - 1, Mine(x)[0].MonthsLeft);
        Assert.Equal(StallReason.None, Mine(x)[0].Stall);
        Assert.Equal(q.Deposit + q.Monthly, Mine(x)[0].Paid);

        x.Sim.AdvanceTo(GameDate.FromYmd(868, 1, 2));
        Assert.Empty(Mine(x));
        Assert.Equal(1, Construction.LevelOf(x.W.Holdings.Get(town), market));
    }

    [Fact]
    public void FirstLevel_60Gold_8Months()
    {
        // 24 §4.2: the first level of every line costs 60 and takes 8 months; the Roman wall of a town — three quarters of both.
        Wessex x = Load();
        x.W.Characters.Get(x.King).Stewardship = 0;
        x.W.Rulers.Get(x.King).Treasurer = default;
        HoldingId town = x.Holding("hld.winchester_town");
        BuildQuote farms = Construction.QuoteBuild(x.W, B, x.King, town, Line("market"));
        Assert.Equal((Fx.FromInt(60), Fx.FromInt(15), 8), (farms.Price, farms.Deposit, farms.Months));
        BuildQuote wall = Construction.QuoteBuild(x.W, B, x.King, town, Line("town_walls"));
        Assert.Equal((Fx.FromInt(45), 6), (wall.Price, wall.Months));
        Assert.Equal(new[] { 160, 280, 450 }, new[] { 2, 3, 4 }.Select(l => EconomyMath.ConstructionCost(B, l, Fx.One, 0, 0, 0).RoundToInt()));
        Assert.Equal(new[] { 18, 24, 36 }, new[] { 2, 3, 4 }.Select(l => EconomyMath.ConstructionMonths(B.Economy, l)));
    }

    [Fact]
    public void Project_StallsForLackOfGold_WithoutDebt()
    {
        // AC-16-B-02: a share the treasury cannot pay waits; it does not create debt.
        Wessex x = Load();
        HoldingId town = x.Holding("hld.winchester_town");
        TestProjects.Add(x.W, town, HoldingRow.PackBuilding(Line("market"), 1), 5, Fx.FromInt(100000));
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(10);
        x.Sim.AdvanceTo(GameDate.FromYmd(867, 2, 2));
        Assert.Equal(StallReason.Gold, Mine(x)[0].Stall);
        Assert.Equal(5, Mine(x)[0].MonthsLeft);
        Assert.True(x.W.Rulers.Get(x.King).Gold > Fx.Zero);
    }

    [Fact]
    public void QueueOfThree_AndCancelRefundsHalf()
    {
        Wessex x = Load();
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(5000);
        int farms = Line("farms");
        HoldingId[] targets = All(x.W).Where(h => Construction.CheckBuild(x.W, B, x.King, h, farms, out _) == BuildRefusal.None).Take(4).ToArray();
        Assert.Equal(4, targets.Length);
        for (int i = 0; i < 3; i++)
        {
            Run(x.Sim, new StartConstructionCommand(x.King, targets[i], farms));
            Assert.Equal(CommandStatus.Applied, x.Sim.Journal.Entries[^1].Status);
        }

        Run(x.Sim, new StartConstructionCommand(x.King, targets[3], farms));
        Assert.Equal("QueueFull", x.Sim.Journal.Entries[^1].Reason);

        Fx paid = Mine(x)[0].Paid;
        Fx before = x.W.Rulers.Get(x.King).Gold;
        Run(x.Sim, new CancelConstructionCommand(x.King, targets[0], farms));
        Assert.Equal(CommandStatus.Applied, x.Sim.Journal.Entries[^1].Status);
        Assert.Equal(2, Mine(x).Count);
        Assert.Equal(before + Fx.FromInt((paid * Fx.Half).FloorToInt()), x.W.Rulers.Get(x.King).Gold);
        Run(x.Sim, new CancelConstructionCommand(x.King, targets[0], farms));
        Assert.Equal("NoSuchConstruction", x.Sim.Journal.Entries[^1].Reason);
    }

    [Fact]
    public void Level2_NeedsItsInnovation_WithTheInnovationIdInTheReason()
    {
        // AC-16-B-03: «Двор гезитов» (barracks 2) needs «Служба тэнов», at 40 % in 867.
        Wessex x = Load();
        int barracks = Line("barracks");
        HoldingId castle = All(x.W).First(h => x.W.Holdings.Get(h).Kind == HoldingKind.Castle && EconomyMath.IsDomainHolding(x.W, x.King, h));
        ref HoldingRow h = ref x.W.Holdings.Get(castle);
        h.SetBuilding(Construction.UsedSlots(h), HoldingRow.PackBuilding(barracks, 1));
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(5000);
        Assert.Equal(BuildRefusal.NeedInnovation, Construction.CheckBuild(x.W, B, x.King, castle, barracks, out _));
        Run(x.Sim, new StartConstructionCommand(x.King, castle, barracks));
        Assert.Equal("NeedInnovation:inn.thegn_service", x.Sim.Journal.Entries[^1].Reason);

        int t = x.W.Works.TrackedIndex(x.W.Characters.Get(x.King).Culture);
        Assert.True(t >= 0);
        x.W.Works.Progress(t, B.Works.Innovations.IndexOf("inn.thegn_service")) = Fx.Hundred;
        Assert.Equal(BuildRefusal.None, Construction.CheckBuild(x.W, B, x.King, castle, barracks, out _));
    }

    [Fact]
    public void Burh_OnlyOnAListedPlaceOrTheCountyCentre()
    {
        // AC-16-B-04.
        Wessex x = Load();
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(5000);
        int walls = Line("town_walls");
        HoldingId winchester = x.Holding("hld.winchester_town");
        ref HoldingRow w = ref x.W.Holdings.Get(winchester);
        w.SetBuilding(Construction.UsedSlots(w), HoldingRow.PackBuilding(walls, 1));
        Assert.Equal(BuildRefusal.None, Construction.CheckBuild(x.W, B, x.King, winchester, walls, out _));

        // A town that is neither in the Burghal Hidage nor the county centre.
        HoldingId other = All(x.W).FirstOrDefault(h =>
        {
            HoldingRow r = x.W.Holdings.Get(h);
            return r.Kind == HoldingKind.Town && r.Site > 0 && Construction.BurhHidesOf(x.W, B, r) == 0 && EconomyMath.IsDomainHolding(x.W, x.King, h);
        });
        Assert.False(other.IsNone);
        ref HoldingRow o = ref x.W.Holdings.Get(other);
        o.SetBuilding(Construction.UsedSlots(o), HoldingRow.PackBuilding(walls, 1));
        Assert.Equal(BuildRefusal.NeedPlace, Construction.CheckBuild(x.W, B, x.King, other, walls, out _));
    }

    [Fact]
    public void WinchesterBurh_FullCompleteness_U2_Garrison600_Siege57Days()
    {
        // AC-16-B-05 (16 §1.4.1.1, §2.3.2): 2 400 hides → 600 men, U = 2; 2 000 Danes, Меч 10, no engines → ≈ 57 days (±3).
        Wessex x = Load();
        HoldingId winchester = x.Holding("hld.winchester_town");
        ref HoldingRow w = ref x.W.Holdings.Get(winchester);
        Fx old = Fortifications.HoldingU(x.W, B, w);
        Assert.Equal(B.Works.RomanTownU, old);
        int oldDays = Fortifications.SiegeDays(B, old, 2000, false, 10, false).RoundToInt();
        Assert.InRange(oldDays, 13, 15);

        w.SetBuilding(Construction.UsedSlots(w), HoldingRow.PackBuilding(Line("town_walls"), 2));
        Assert.True(Construction.HasBurh(x.W, B, w));
        Assert.Equal(Fx.One, Fortifications.Completeness(x.W, B, w));
        Assert.Equal(Fx.FromInt(2), Fortifications.HoldingU(x.W, B, w));
        Assert.Equal(600, Fortifications.HoldingGarrison(x.W, B, w));
        int days = Fortifications.SiegeDays(B, Fortifications.HoldingU(x.W, B, w), 2000, false, 10, false).RoundToInt();
        Assert.InRange(days, 54, 60);

        // The slider: half the hides → completeness 0,5, U 1,5, 300 men; the war systems see ⌊U⌋ and the garrison.
        Run(x.Sim, new SetBurhHidesCommand(x.King, winchester, 1200));
        Assert.Equal(Fx.Parse("1.5"), Fortifications.HoldingU(x.W, B, x.W.Holdings.Get(winchester)));
        Assert.Equal(300, Fortifications.HoldingGarrison(x.W, B, x.W.Holdings.Get(winchester)));
        Assert.Equal(1, x.W.Counties.Get(x.Winchester).FortLevel);
        Run(x.Sim, new SetBurhHidesCommand(x.King, winchester, 2401));
        Assert.Equal("OutOfRange", x.Sim.Journal.Entries[^1].Reason);

        // The burh keeps half its garrison out of the field levy.
        Fx raw = MK.Sim.War.WarMath.CountyLevyRaw(x.W, B, B.War!, x.Winchester);
        Fx field = MK.Sim.War.WarMath.CountyLevy(x.W, B, B.War!, x.Winchester);
        Assert.Equal(Fx.Max(Fx.Zero, raw - Fx.FromInt(150)), field);
    }

    [Fact]
    public void FoundHolding_OnAFreeAttestedSite()
    {
        Wessex x = Load();
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(5000);
        SiteDef? free = x.W.Sites.Sites.FirstOrDefault(s => !s.Start && !s.GreatWork && Construction.CountyHolder(x.W, s.County) == x.King
            && x.W.Counties.Get(s.County).Tenure == CountyTenure.Direct);
        Assert.NotNull(free);
        int site = x.W.Sites.Sites.ToList().IndexOf(free!) + 1;
        x.W.Counties.Get(free!.County).Development = 40;

        string kind = free.Kind.ToString().ToLowerInvariant();
        Run(x.Sim, new FoundHoldingCommand(x.King, free.County, "plc.nowhere", free.Kind));
        Assert.Equal("PlaceNotAttested", x.Sim.Journal.Entries[^1].Reason);
        Run(x.Sim, new FoundHoldingCommand(x.King, free.County, free.Place, free.Kind));
        Assert.True(CommandStatus.Applied == x.Sim.Journal.Entries[^1].Status, x.Sim.Journal.Entries[^1].Reason);
        Assert.Contains("type=" + kind, x.Sim.Journal.Entries[^1].Command.Encode());
        int before = Construction.HoldingsIn(x.W, free.County);

        // Fast-forward: one month left.
        int i = x.W.Works.Projects.FindIndex(q => q.StartedBy == x.King);
        BuildProject p = x.W.Works.Projects[i];
        p.MonthsLeft = 1;
        x.W.Works.Projects[i] = p;
        x.Sim.AdvanceTo(GameDate.FromYmd(867, 2, 2));
        Assert.Empty(Mine(x));
        Assert.Equal(before + 1, Construction.HoldingsIn(x.W, free.County));
        Assert.True(Construction.SiteTaken(x.W, free.County, site));
    }

    [Fact]
    public void Innovation_ThegnService_IsDiscoveredAroundItsExpectedYear_AndEra2OpensAll()
    {
        // 16 §1.5: start 40 %, expected 874; М ≈ 0,9 × (1 + 0,02 × (Обжитость − 10)).
        Wessex x = Load(42, player: false);
        int t = x.W.Works.TrackedIndex(x.W.Characters.Get(x.King).Culture);
        int inn = B.Works.Innovations.IndexOf("inn.thegn_service");
        x.Sim.AdvanceTo(GameDate.FromYmd(880, 1, 1));
        Assert.Equal(Fx.Hundred, x.W.Works.Progress(t, inn));
        int year = x.W.Works.DiscoveredOn(t, inn).Year;
        Assert.InRange(year, 872, 878);
        Assert.False(Construction.Knows(x.W, B, x.King, B.Works.Innovations.IndexOf("inn.tower_church")));
        Assert.Equal(2, B.Works.EraAt(900).Era);
    }

    [Fact]
    public void Treasurer_DevelopsHamtunshire_Across20In3To6Years()
    {
        // AC-16-B-09: the Treasurer (stewardship 10) on «Обустраивать графство» lifts the county over 20 within 3–6 years.
        Wessex x = Load();
        ref RulerRow r = ref x.W.Rulers.Get(x.King);
        CharacterId member = r.Treasurer.Member;
        Assert.False(member.IsNone);
        x.W.Characters.Get(member).Stewardship = 10;
        // The stand of 16 §1.11 («Пример видимости»): Обжитость 14. The bi-867 start has 8 there, which takes ≈ 7 years (open issue).
        const int Start = 14;
        const int Goal = 20;
        x.W.Counties.Get(x.Winchester).Development = Start;
        Run(x.Sim, new SetCouncilTaskCommand(x.King, CouncilSeatKind.Treasurer, CouncilTask.Develop, x.Winchester));
        Assert.Equal(CommandStatus.Applied, x.Sim.Journal.Entries[^1].Status);
        Assert.True(Council.TaskActiveOn(x.W, B, x.King, CouncilSeatKind.Treasurer, CouncilTask.Develop, x.Winchester));

        // The pace is the Treasurer's; a war that comes to Winchester burns the county back, and whether it comes in this
        // world is the dice of the battles (with the battle of the line, 22 пакет 2, the Great Army besieges Winchester of a
        // king who gives no orders in 870–871 here: 18 → 17 → 16). So the years are counted to the first year the county was
        // burnt, and the pace of those years is asked the same thing: the six points in 3–6 years.
        int crossed = 0;
        int last = Start;
        int quietYears = 0;
        for (int year = 868; year <= 875 && crossed == 0; year++)
        {
            x.Sim.AdvanceTo(GameDate.FromYmd(year, 1, 2));
            int dev = x.W.Counties.Get(x.Winchester).Development;
            if (dev < last)
            {
                break;
            }

            last = dev;
            quietYears = year - 867;
            if (dev >= Goal)
            {
                crossed = quietYears;
            }
        }

        if (crossed > 0)
        {
            Assert.InRange(crossed, 3, 6);
            return;
        }

        Assert.True(quietYears >= 3 && last > Start, "Winchester was burnt after " + quietYears + " quiet years at " + last);
        Assert.InRange((double)(Goal - Start) * quietYears / (last - Start), 3.0, 6.0);
    }

    [Fact]
    public void Council_AppointAndTask_Refusals()
    {
        Wessex x = Load();
        Run(x.Sim, new AppointCouncilCommand(x.King, CouncilSeatKind.Marshal, x.King));
        Assert.Equal("NotEligible", x.Sim.Journal.Entries[^1].Reason);
        Run(x.Sim, new SetCouncilTaskCommand(x.King, CouncilSeatKind.Marshal, CouncilTask.Develop, x.Winchester));
        Assert.Equal("BadTarget", x.Sim.Journal.Entries[^1].Reason);
        Run(x.Sim, new SetCouncilTaskCommand(x.King, CouncilSeatKind.Marshal, CouncilTask.Defend, x.Winchester));
        Assert.Equal(CommandStatus.Applied, x.Sim.Journal.Entries[^1].Status);
        CharacterId marshal = x.W.Rulers.Get(x.King).Marshal.Member;
        Run(x.Sim, new AppointCouncilCommand(x.King, CouncilSeatKind.Marshal, CharacterId.None));
        Assert.True(x.W.Rulers.Get(x.King).Marshal.Member.IsNone);
        Run(x.Sim, new AppointCouncilCommand(x.King, CouncilSeatKind.Marshal, marshal));
        Assert.Equal(marshal, x.W.Rulers.Get(x.King).Marshal.Member);
    }

    [Fact]
    public void PlanAndAutomation_StartProjectsByThemselves()
    {
        Wessex x = Load();
        x.W.Rulers.Get(x.King).Gold = Fx.FromInt(5000);
        HoldingId town = x.Holding("hld.winchester_town");
        Run(x.Sim, new PlanConstructionCommand(x.King, town, Line("market"), false));
        Assert.Single(x.W.Works.Plans);
        x.Sim.AdvanceTo(GameDate.FromYmd(867, 2, 2));
        Assert.Empty(x.W.Works.Plans);
        Assert.Contains(Mine(x), p => p.Holding == town && p.Line == Line("market"));

        Run(x.Sim, new SetBuildAutomationCommand(x.King, CountyId.None, true));
        Assert.True(x.W.Rulers.Get(x.King).AutoBuild);
        int before = Mine(x).Count;
        x.Sim.AdvanceTo(GameDate.FromYmd(867, 3, 2));
        Assert.Equal(before + 1, Mine(x).Count);
    }

    [Fact]
    public void Commands_RoundTripThroughTheJournal_AndReplayTheHash()
    {
        // AC-16-B-06 (player side): the journal of construction and council commands replays to the same hash.
        Wessex a = Load(7);
        a.W.Rulers.Get(a.King).Gold = Fx.FromInt(3000);
        HoldingId town = a.Holding("hld.winchester_town");
        var cmds = new Command[]
        {
            new StartConstructionCommand(a.King, town, Line("market")),
            new PlanConstructionCommand(a.King, town, Line("church"), false),
            new SetBuildAutomationCommand(a.King, a.Winchester, true),
            new SetCouncilTaskCommand(a.King, CouncilSeatKind.Treasurer, CouncilTask.Develop, a.Winchester),
            new AppointCouncilCommand(a.King, CouncilSeatKind.Chaplain, CharacterId.None),
            new SetBurhHidesCommand(a.King, town, 100),
            new CancelConstructionCommand(a.King, town, Line("market")),
            new FoundHoldingCommand(a.King, a.Winchester, "plc.nowhere", HoldingKind.Town),
        };
        foreach (Command c in cmds)
        {
            Command back = Command.Decode(c.Encode());
            Assert.Equal(c.Encode(), back.Encode());
            a.Sim.Submit(c);
        }

        GameDate end = GameDate.FromYmd(869, 1, 1);
        a.Sim.AdvanceTo(end);
        string journal = a.Sim.Journal.ToText();

        Wessex b = Load(7);
        b.W.Rulers.Get(b.King).Gold = Fx.FromInt(3000);
        foreach (Command c in CommandJournal.Parse(journal))
        {
            b.Sim.Schedule(c);
        }

        b.Sim.AdvanceTo(end);
        Assert.Equal(a.W.ComputeHash(), b.W.ComputeHash());
        Assert.Equal(journal, b.Sim.Journal.ToText());
    }
}
