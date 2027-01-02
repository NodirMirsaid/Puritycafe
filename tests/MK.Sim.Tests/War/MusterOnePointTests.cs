using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 23 §2.1, §2.5, §2.7, §2.9, §9 «И2»: one muster point, «Ближних» by days, the cause to call («Повод»), the army's own
/// food, and the computer calling by the same command 21 as the player. The world is bi-867; the king of Wessex is the
/// player and, where a test says so, at war with Mercia.
/// </summary>
public class MusterOnePointTests
{
    private static BalanceTables B => TestPaths.Balance;

    internal sealed class Env
    {
        internal Simulation Sim = null!;
        internal World W = null!;
        internal LoadedWorld Lw = null!;
        internal BalanceTables Bal = null!;
        internal CharacterId King;
        internal CharacterId Mercia;
        internal WarId War;

        internal WarRules Rules => Bal.War!;

        internal CountyId County(string id) => Rivers.Resolve(W, id);

        internal CountyId Capital => WarQueries.Capital(W, King);

        internal List<ArmyId> Armies(CharacterId owner, Func<ArmyRow, bool>? filter = null)
        {
            var list = new List<ArmyId>();
            foreach (ArmyId id in W.Armies)
            {
                ArmyRow a = W.Armies.Get(id);
                if (a.Owner == owner && (filter == null || filter(a)))
                {
                    list.Add(id);
                }
            }

            return list;
        }

        internal List<ArmyId> Banners(CharacterId owner) => Armies(owner).Where(id => Shires.IsBannerArmy(W, id)).ToList();

        internal List<CountyId> Direct()
        {
            var list = new List<CountyId>();
            Mobilization.DomainCounties(W, King, list);
            list.RemoveAll(c => W.Counties.Get(c).Tenure != CountyTenure.Direct);
            return list;
        }

        internal ArmyId Enemy(CountyId at, int men = 600)
        {
            var row = new ArmyRow { Owner = Mercia, Location = at, Supply = Fx16.One, LevyMen = men, ArrivedOn = W.Date, ReadyOn = W.Date, BusyUntil = W.Date, WaypointIndex = 4 };
            row.RecountMen();
            ArmyId id = W.Armies.Create(row);
            ArmyUnits.Reconcile(W, Rules, id);
            return id;
        }

        internal void DeclareOnMercia()
        {
            CountyId tamworth = County("cty.tamworth");
            War = WarDiplomacy.Declare(W, Bal, Rules, King, CasusBelli.Claim, W.Counties.Get(tamworth).Title, Mercia);
        }
    }

    internal static Env World867(bool atWar = true, BalanceTables? balance = null, ulong seed = 867, bool player = true, HistoryMode mode = HistoryMode.Free)
    {
        BalanceTables bal = balance ?? B;
        LoadedWorld lw = balance == null ? WorldLoaderTests.LoadBi867(seed) : WorldLoaderTests.LoadBi867(seed, bal);
        var sim = new Simulation(lw.World, bal, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = mode }, lw.Life));
        var e = new Env { Sim = sim, W = sim.World, Lw = lw, Bal = bal, King = lw.Character("ch.aethelred_i") };
        e.Mercia = WarQueries.TopLiege(e.W, WarQueries.CountyHolder(e.W, e.County("cty.tamworth")));
        if (player)
        {
            e.W.Characters.Get(e.King).Flags |= CharacterFlags.Player;
        }

        WarExt.Of(e.W, bal, bal.War!);
        if (atWar)
        {
            e.DeclareOnMercia();
        }

        return e;
    }

    // Men of the levy cards of a ruler by shire, come and on the road.
    private static SortedDictionary<ulong, int> CardsByShire(Env e)
    {
        var by = new SortedDictionary<ulong, int>();
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            if (u.Pool == UnitClass.Levy && e.W.Armies.Contains(u.Army) && e.W.Armies.Get(u.Army).Owner == e.King)
            {
                by[u.Origin.Packed] = (by.TryGetValue(u.Origin.Packed, out int m) ? m : 0) + u.Men;
            }
        }

        return by;
    }

    [Fact]
    public void Muster_OnePoint_NoThreeCamps()
    {
        Env e = World867();
        Assert.Equal(1, e.Rules.MusterPoints);
        CountyId capital = e.Capital;
        Assert.Equal(capital, Mobilization.MusterPoint(e.W, e.Rules, e.King));
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(e.W, e.Bal, e.Rules, e.King, plan);
        Assert.True(plan.Count >= 6, "shires in the plan: " + plan.Count);
        Assert.All(plan, r => Assert.Equal(capital, r.Point));

        var cmd = new RaiseArmyCommand(e.King);
        Assert.Null(cmd.Validate(e.W, e.Bal));
        cmd.Apply(e.W, e.Bal);
        Assert.NotEmpty(e.Banners(e.King));
        Assert.All(e.Armies(e.King), id => Assert.Equal(capital, e.W.Armies.Get(id).Location));

        // Every man of the plan is on a card that comes to the one point.
        Assert.Equal(plan.Sum(r => r.Fyrd + r.Thegns + r.Town + r.Church), CardsByShire(e).Sum(kv => kv.Value));
    }

    [Fact]
    public void Muster_PointChosen_AllCardsGoThere()
    {
        Env e = World867();
        CountyId point = e.Direct().First(c => c != e.Capital);
        var cmd = new RaiseArmyCommand(e.King, RaiseArmyCommand.All, point);
        Assert.Null(cmd.Validate(e.W, e.Bal));
        var plan = new List<MusterPlanRow>();
        Mobilization.PlanCall(e.W, e.Bal, e.Rules, e.King, Mobilization.WhoAll, point, plan);
        Assert.NotEmpty(plan);
        Assert.All(plan, r => Assert.Equal(point, r.Point));

        var back = Assert.IsType<RaiseArmyCommand>(Command.Decode(cmd.Encode()));
        Assert.Equal(point, back.Point);
        back.Apply(e.W, e.Bal);
        List<ArmyId> banners = e.Banners(e.King);
        Assert.NotEmpty(banners);
        Assert.All(banners, id => Assert.Equal(point, e.W.Armies.Get(id).Location));
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            if (u.Pool == UnitClass.Levy && e.W.Armies.Contains(u.Army) && e.W.Armies.Get(u.Army).Owner == e.King)
            {
                Assert.Equal(point, e.W.Armies.Get(u.Army).Location);
            }
        }

        // The shire of the point itself is the nearest now: its card comes first.
        CountyId shire = Shires.SourceOf(e.W, e.King, point);
        int own = plan.Where(r => r.Origin == shire && r.Vassal.IsNone).Select(r => r.Days).DefaultIfEmpty(int.MaxValue).Min();
        Assert.Equal(plan.Min(r => r.Days), own);
    }

    [Fact]
    public void Muster_PointWithEnemy_Refused()
    {
        Env e = World867();
        CountyId point = e.Direct().First(c => c != e.Capital);
        Assert.Null(Mobilization.CheckPoint(e.W, e.King, point));
        Assert.Equal("the muster point is not your county", new RaiseArmyCommand(e.King, RaiseArmyCommand.All, e.County("cty.tamworth")).Validate(e.W, e.Bal));

        e.Enemy(point);
        Assert.True(Mobilization.EnemyAt(e.W, e.King, point));
        Assert.Equal("enemy at the muster point", new RaiseArmyCommand(e.King, RaiseArmyCommand.All, point).Validate(e.W, e.Bal));
        Assert.Equal("enemy at the muster point", new RaiseArmyCommand(e.King, RaiseArmyCommand.Near, point).Validate(e.W, e.Bal));

        // Through the bus the refusal is the same, and nobody is called.
        e.Sim.Submit(new RaiseArmyCommand(e.King, RaiseArmyCommand.All, point));
        e.Sim.Tick();
        Assert.Equal(CommandStatus.Rejected, e.Sim.Journal.Entries[^1].Status);
        Assert.Equal("enemy at the muster point", e.Sim.Journal.Entries[^1].Reason);
        Assert.Empty(e.Banners(e.King));

        // The point of the rule is still free, and the call without a point passes.
        Assert.Null(new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
    }

    [Fact]
    public void Muster_CapitalBesieged_OffersNearestFree()
    {
        Env e = World867();
        CountyId capital = e.Capital;
        e.Enemy(capital);
        Assert.Equal("enemy at the muster point", Mobilization.CheckPoint(e.W, e.King, capital));
        CountyId point = Mobilization.MusterPoint(e.W, e.Rules, e.King);
        Assert.NotEqual(capital, point);
        Assert.Contains(point, e.Direct());
        Assert.False(Mobilization.EnemyAt(e.W, e.King, point));

        // The nearest free county of the domain by travel days from the capital, ties by the lower number.
        var pf = new Pathfinder();
        pf.Run(e.W.Adjacency!, e.Rules.Travel, capital);
        foreach (CountyId c in e.Direct())
        {
            if (c == capital || c == point || Mobilization.EnemyAt(e.W, e.King, c) || !pf.Reachable(c))
            {
                continue;
            }

            Assert.True(pf.Distance(point) < pf.Distance(c) || (pf.Distance(point) == pf.Distance(c) && point.Index < c.Index), "a nearer free county: " + c.Index);
        }

        // The call without a point goes there; the call to the capital by name is refused.
        Assert.Equal("enemy at the muster point", new RaiseArmyCommand(e.King, RaiseArmyCommand.All, capital).Validate(e.W, e.Bal));
        var cmd = new RaiseArmyCommand(e.King);
        Assert.Null(cmd.Validate(e.W, e.Bal));
        cmd.Apply(e.W, e.Bal);
        List<ArmyId> banners = e.Banners(e.King);
        Assert.NotEmpty(banners);
        Assert.All(banners, id => Assert.Equal(point, e.W.Armies.Get(id).Location));
    }

    [Fact]
    public void Muster_NearIsByDays()
    {
        Env e = World867();
        int nearDays = e.Rules.Catalog.NearDays;
        Assert.True(nearDays > 0);
        var all = new List<MusterPlanRow>();
        var near = new List<MusterPlanRow>();
        Mobilization.PlanCall(e.W, e.Bal, e.Rules, e.King, Mobilization.WhoAll, CountyId.None, all);
        Mobilization.PlanCall(e.W, e.Bal, e.Rules, e.King, Mobilization.WhoNear, CountyId.None, near);
        Assert.NotEmpty(near);
        Assert.True(near.Count < all.Count, "near " + near.Count + " of " + all.Count);
        Assert.All(near, r => Assert.True(r.Days <= nearDays, "a shire " + r.Days + " days away is called as near"));
        foreach (MusterPlanRow r in all)
        {
            bool called = near.Any(n => n.Origin == r.Origin && n.Vassal == r.Vassal && n.Fyrd == r.Fyrd && n.Thegns == r.Thegns && n.Days == r.Days);
            if (r.Fyrd + r.Thegns + r.Town + r.Church > 0)
            {
                Assert.Equal(r.Days <= nearDays, called);
            }
        }

        // The rule reads muster.near_days: with a longer reach more shires are near.
        BalanceTables wide = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        wide.War!.Catalog.NearDays = e.Rules.Catalog.ReadyDaysMax;
        Env w = World867(balance: wide);
        var wideNear = new List<MusterPlanRow>();
        Mobilization.PlanCall(w.W, w.Bal, w.Rules, w.King, Mobilization.WhoNear, CountyId.None, wideNear);
        Assert.True(wideNear.Count > near.Count);

        // The call itself brings only the cards of the plan.
        var cmd = new RaiseArmyCommand(e.King, RaiseArmyCommand.Near);
        Assert.Null(cmd.Validate(e.W, e.Bal));
        cmd.Apply(e.W, e.Bal);
        Assert.Equal(near.Sum(r => r.Fyrd + r.Thegns + r.Town + r.Church), CardsByShire(e).Sum(kv => kv.Value));
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            if (u.Pool == UnitClass.Levy && e.W.Armies.Contains(u.Army) && e.W.Armies.Get(u.Army).Owner == e.King)
            {
                Assert.True(u.ReadyOn.Days - e.W.Date.Days <= nearDays, "a card comes in " + (u.ReadyOn.Days - e.W.Date.Days) + " days");
            }
        }
    }

    [Fact]
    public void Muster_NearThenAll_EqualsAll()
    {
        Env two = World867();
        new RaiseArmyCommand(two.King, RaiseArmyCommand.Near).Apply(two.W, two.Bal);
        SortedDictionary<ulong, int> nearOnly = CardsByShire(two);
        var then = new RaiseArmyCommand(two.King, RaiseArmyCommand.All);
        Assert.Null(then.Validate(two.W, two.Bal));
        then.Apply(two.W, two.Bal);

        Env one = World867();
        new RaiseArmyCommand(one.King, RaiseArmyCommand.All).Apply(one.W, one.Bal);

        SortedDictionary<ulong, int> a = CardsByShire(two);
        SortedDictionary<ulong, int> b = CardsByShire(one);
        Assert.True(nearOnly.Count < b.Count);
        Assert.Equal(b.Keys, a.Keys);
        foreach (KeyValuePair<ulong, int> kv in b)
        {
            Assert.Equal(kv.Value, a[kv.Key]);
        }

        Assert.Equal(one.W.Rulers.Get(one.King).RaisedLevy, two.W.Rulers.Get(two.King).RaisedLevy);

        // No card is larger than the levy of its shire, and nobody is left to call.
        var sources = new List<ShireSource>();
        Shires.Sources(two.W, two.Bal, two.Rules, two.King, sources);
        foreach (ArmyUnitRow u in two.W.Wars.Units)
        {
            if (u.Pool != UnitClass.Levy || !two.W.Armies.Contains(u.Army) || two.W.Armies.Get(u.Army).Owner != two.King)
            {
                continue;
            }

            int shire = sources.Where(s => s.Shire == u.Origin).Sum(s => s.Scaled.FloorToInt());
            Assert.True(u.Men <= shire, "a card of " + u.Men + " men from a shire of " + shire);
        }

        Assert.Equal("no men to raise", new RaiseArmyCommand(two.King, RaiseArmyCommand.All).Validate(two.W, two.Bal));

        // The second call came as one «Подмога» to the same point.
        Assert.Single(two.Armies(two.King).Select(id => two.W.Armies.Get(id).Location).Distinct());
    }

    [Fact]
    public void Muster_NearShare_InCorridor()
    {
        // 23 §2.7: on 1.3.867 «Ближних» brings 45–60 % of what «Всех» brings.
        Env e = World867(atWar: false);
        e.Sim.AdvanceTo(GameDate.FromYmd(867, 3, 1));
        e.DeclareOnMercia();
        var all = new List<MusterPlanRow>();
        var near = new List<MusterPlanRow>();
        Mobilization.PlanCall(e.W, e.Bal, e.Rules, e.King, Mobilization.WhoAll, CountyId.None, all);
        Mobilization.PlanCall(e.W, e.Bal, e.Rules, e.King, Mobilization.WhoNear, CountyId.None, near);
        int allMen = all.Sum(r => r.Men);
        int nearMen = near.Sum(r => r.Men);
        Assert.True(allMen > 0);
        Assert.True(nearMen * 100 >= allMen * 45 && nearMen * 100 <= allMen * 60, "near " + nearMen + " of " + allMen + " = " + (nearMen * 100 / allMen) + " %");
    }

    private static bool Hungry(Env e, CountyId point)
    {
        foreach (ArmyId id in e.Armies(e.King))
        {
            ArmyRow a = e.W.Armies.Get(id);
            if (a.Location == point && a.Men > 0 && a.Supply < Fx16.One)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void Muster_OnePoint_Winter_NoSupplyRed()
    {
        // 1.1.867, winter: the whole levy of Wessex at one point, and for the days of its own food nobody there is short
        // of supply — the county limit is not applied to the men just called (23 §2.5).
        Env e = World867();
        Assert.True(e.W.Date.Month <= 2);
        CountyId point = e.Capital;
        new RaiseArmyCommand(e.King).Apply(e.W, e.Bal);
        int food = e.Rules.Catalog.OwnFoodDays;
        Assert.True(food >= 28);
        for (int day = 1; day < food; day++)
        {
            e.Sim.AdvanceDays(1);
            Assert.False(Hungry(e, point), "day " + day + ": an army at the muster point is short of supply");
            foreach (ArmyId id in e.Armies(e.King, a => a.Location == point && a.NextCounty.IsNone && a.MusteredOn.Days > 0))
            {
                Assert.True(Mobilization.OwnFoodDaysLeft(e.W, e.Rules, id) > 0);
            }
        }

        // The men counted: the point holds more than its winter limit, so without the rule the same days are hungry.
        BalanceTables bare = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        bare.War!.Catalog.OwnFoodDays = 0;
        Env n = World867(balance: bare);
        new RaiseArmyCommand(n.King).Apply(n.W, n.Bal);
        bool hungry = false;
        for (int day = 1; day < food + 31 && !hungry; day++)
        {
            n.Sim.AdvanceDays(1);
            hungry = Hungry(n, n.Capital);
        }

        Assert.True(hungry, "without the rule the winter muster is not short of supply either: the test proves nothing");
    }

    [Fact]
    public void Muster_OwnFood_EndsAfterDays()
    {
        Env e = World867();
        new RaiseArmyCommand(e.King).Apply(e.W, e.Bal);
        int food = e.Rules.Catalog.OwnFoodDays;
        List<ArmyId> called = e.Armies(e.King, a => a.MusteredOn.Days > 0);
        Assert.NotEmpty(called);
        ArmyId army = called[0];
        Assert.Equal(e.W.Date, e.W.Armies.Get(army).MusteredOn);
        Assert.Equal(food, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));
        GameDate day0 = e.W.Date;
        e.W.Date = day0.AddDays(food - 1);
        Assert.Equal(1, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));
        e.W.Date = day0.AddDays(food);
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));
        e.W.Date = day0.AddDays(food + 40);
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));

        // On the march the food is the land's: the count stops, and in another county it does not come back.
        e.W.Date = day0.AddDays(5);
        Assert.Equal(food - 5, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));
        CountyId stands = e.W.Armies.Get(army).Location;
        CountyId next = e.Direct().First(c => c != stands);
        ref ArmyRow a = ref e.W.Armies.Get(army);
        a.NextCounty = next;
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));
        a.NextCounty = CountyId.None;

        // Abroad the men eat what the land gives.
        CountyId home = a.Location;
        a.Location = e.County("cty.tamworth");
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));
        a.Location = home;
        Assert.Equal(food - 5, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, army));

        // An army that was not called has none.
        ArmyId other = e.Enemy(home);
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, other));
    }

    [Fact]
    public void Muster_OwnFood_NotRenewedByRelief()
    {
        // 23 §2.5: thirty days of own food run from the call of the men themselves. The court takes the day of its first
        // levy; a Подмога called later joins the army and does not feed the whole of it anew.
        Env e = World867();
        GameDate day0 = e.W.Date;
        int food = e.Rules.Catalog.OwnFoodDays;
        new RaiseArmyCommand(e.King, RaiseArmyCommand.Near).Apply(e.W, e.Bal);
        ArmyId court = e.Armies(e.King, a => (a.Flags & ArmyFlags.Household) != 0).Single();
        Assert.Equal(0, e.W.Armies.Get(court).MusteredOn.Days);
        ArmyId first = e.Armies(e.King, a => a.MusteredOn.Days > 0).First();
        Mobilization.MergeInto(e.W, e.Rules, court, first);
        Assert.Equal(day0, e.W.Armies.Get(court).MusteredOn);
        Assert.Equal(food, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, court));

        // Twenty-five days on the rest of the shires are called: the Подмога has its own day, the army keeps its own.
        e.W.Date = day0.AddDays(25);
        Assert.Null(new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
        new RaiseArmyCommand(e.King).Apply(e.W, e.Bal);
        ArmyId relief = e.Armies(e.King, a => a.MusteredOn == e.W.Date).First();
        Assert.NotEqual(court, relief);
        Assert.Equal(food, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, relief));
        Mobilization.MergeInto(e.W, e.Rules, court, relief);
        Assert.Equal(day0, e.W.Armies.Get(court).MusteredOn);
        Assert.Equal(food - 25, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, court));
        e.W.Date = day0.AddDays(food);
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, court));

        // An army of the banners that has eaten its own food gets none from a card called after.
        new RaiseArmyCommand(e.King).Apply(e.W, e.Bal);
        foreach (ArmyId late in e.Armies(e.King, a => a.MusteredOn == e.W.Date))
        {
            Mobilization.MergeInto(e.W, e.Rules, court, late);
        }

        ref ArmyRow main = ref e.W.Armies.Get(court);
        main.MusteredOn = default; // it went off and came back: the food of the call is eaten
        Assert.Equal(0, Mobilization.OwnFoodDaysLeft(e.W, e.Rules, court));
    }

    [Fact]
    public void Muster_Cause_Threat()
    {
        // Peace, and the Great Army winters at York — more than muster.threat.reach_days from Wessex: no cause.
        Env e = World867(atWar: false);
        e.Sim.Tick();
        HostRow host = e.W.Wars.Ext.Attack.Host;
        Assert.True(host.Formed);
        Assert.False(e.W.Wars.IsAtWar(e.King));
        Assert.Equal(MusterCause.None, Mobilization.Cause(e.W, e.Rules, e.King));
        Assert.Equal(-1, Mobilization.ThreatDays(e.W, e.Rules, e.King));
        Assert.Equal("not at war", new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));

        // It comes to London: the cause is there without a war, and the banners may be called.
        ref ArmyRow h = ref e.W.Armies.Get(host.Army);
        CountyId york = h.Location;
        h.Location = e.County("cty.london");
        int days = Mobilization.ThreatDays(e.W, e.Rules, e.King);
        Assert.InRange(days, 1, e.Rules.Catalog.ThreatReachDays);
        Assert.Equal(MusterCause.Threat, Mobilization.Cause(e.W, e.Rules, e.King));
        Assert.Equal(MusterCause.Threat, Mobilization.Cause(e.W, e.King));
        MusterStatus status = Mobilization.Status(e.W, e.Bal, e.Rules, e.King);
        Assert.True(status.Cause);
        Assert.Equal(MusterCause.Threat, status.CauseKind);
        Assert.Null(new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));

        // A handful of its men is no cause.
        int men = h.Men;
        h.Men = e.Rules.Catalog.ThreatMinMen - 1;
        Assert.Equal(MusterCause.None, Mobilization.Cause(e.W, e.Rules, e.King));
        h.Men = men;

        // The host's own leader has no such cause against himself.
        Assert.Equal(-1, Mobilization.ThreatDays(e.W, e.Rules, host.Leader));

        var cmd = new RaiseArmyCommand(e.King);
        cmd.Apply(e.W, e.Bal);
        Assert.NotEmpty(e.Banners(e.King));
        Assert.False(e.W.Wars.IsAtWar(e.King));

        // The host goes back north: the cause is gone, the army stays.
        e.W.Armies.Get(host.Army).Location = york;
        Assert.Equal(MusterCause.None, Mobilization.Cause(e.W, e.Rules, e.King));
        Assert.NotEmpty(e.Banners(e.King));
    }

    [Fact]
    public void Muster_NoCause_Refused()
    {
        Env e = World867(atWar: false);
        Assert.Equal(MusterCause.None, Mobilization.Cause(e.W, e.Rules, e.King));
        Assert.Equal("not at war", new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
        Assert.Equal("not at war", new RaiseArmyCommand(e.King, RaiseArmyCommand.Near).Validate(e.W, e.Bal));
        Assert.Equal("not at war", new RaiseArmyCommand(e.King, RaiseArmyCommand.All, e.Capital).Validate(e.W, e.Bal));
        e.Sim.Submit(new RaiseArmyCommand(e.King));
        e.Sim.Tick();
        Assert.Equal(CommandStatus.Rejected, e.Sim.Journal.Entries[^1].Status);
        Assert.Equal("not at war", e.Sim.Journal.Entries[^1].Reason);
        Assert.Empty(e.Banners(e.King));
        Assert.Equal(0, e.W.Rulers.Get(e.King).RaisedLevy);

        // A raid alone is no cause for the banners: it is met by the levy of the land (command 37).
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        ext.StartRaid(e.W, e.Mercia, e.County("cty.reading"));
        Assert.NotEmpty(e.W.Wars.Ext.Raids);
        Assert.Equal("not at war", new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
    }

    [Fact]
    public void Advice_PeaceLevyInField_SaysSendHome()
    {
        // 23 §2.1 «Повод пропал»: the army of the player stays after the peace and its pay goes on — the advice says so,
        // leads to the army, and goes when the men are sent home.
        AdviceCatalog catalog = AdviceCatalog.Load(TestPaths.BalanceDir);
        Env e = World867();
        new RaiseArmyCommand(e.King).Apply(e.W, e.Bal);
        var state = new ViewState { Paused = false };
        Assert.DoesNotContain(Advice.For(e.W, e.Bal, e.King, state, catalog), a => a.Id == "A-18");
        var wars = new List<WarId>();
        foreach (WarId id in e.W.Wars.Wars)
        {
            wars.Add(id);
        }

        foreach (WarId id in wars)
        {
            WarRow w = e.W.Wars.Wars.Get(id);
            if (w.Attacker == e.King || w.Defender == e.King)
            {
                WarDiplomacy.MakePeace(e.W, e.Bal, e.Rules, id, WarOutcome.White);
            }
        }

        Assert.False(e.W.Wars.IsAtWar(e.King));
        Assert.Equal(MusterCause.None, Mobilization.Cause(e.W, e.Rules, e.King));
        List<ArmyId> banners = e.Banners(e.King);
        Assert.NotEmpty(banners);
        int levy = banners.Sum(id => e.W.Armies.Get(id).LevyMen + ArmyUnits.PendingMen(e.W, id, UnitClass.Levy));
        Assert.True(levy > 0);
        List<AdviceView> shown = Advice.For(e.W, e.Bal, e.King, state, catalog);
        AdviceView home = Assert.Single(shown, a => a.Id == "A-18");
        Assert.Equal("Мир. В поле " + levy + " ополченцев — распустите, чтобы не платить", home.TextRu);
        Assert.Equal((int)AdviceClass.Orange, home.Priority);
        Assert.Equal("army", home.TargetKind);
        Assert.DoesNotContain(shown, a => a.Id == "A-07" || a.Id == "A-17");

        foreach (ArmyId id in banners)
        {
            Mobilization.Disband(e.W, id);
        }

        Assert.DoesNotContain(Advice.For(e.W, e.Bal, e.King, state, catalog), a => a.Id == "A-18");
    }

    [Fact]
    public void Muster_CauseGone_ArmyStays()
    {
        Env e = World867();
        new RaiseArmyCommand(e.King).Apply(e.W, e.Bal);
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        Assert.NotEmpty(e.Banners(e.King));
        var wars = new List<WarId>();
        foreach (WarId id in e.W.Wars.Wars)
        {
            wars.Add(id);
        }

        foreach (WarId id in wars)
        {
            WarRow w = e.W.Wars.Wars.Get(id);
            if (w.Attacker == e.King || w.Defender == e.King)
            {
                WarDiplomacy.MakePeace(e.W, e.Bal, e.Rules, id, WarOutcome.White);
            }
        }

        Assert.False(e.W.Wars.IsAtWar(e.King));

        // Two months of peace with their monthly steps: the army of the player is not sent home for him.
        int men = e.Banners(e.King).Sum(id => e.W.Armies.Get(id).Men);
        Assert.True(men > 0);
        for (int day = 0; day < 62 && !e.W.Wars.IsAtWar(e.King); day++)
        {
            e.Sim.AdvanceDays(1);
            Assert.NotEmpty(e.Banners(e.King));
        }

        // The men are still in the field, and there is nobody new to call without a cause.
        Assert.True(e.W.Rulers.Get(e.King).RaisedLevy > 0);
        if (!e.W.Wars.IsAtWar(e.King) && Mobilization.Cause(e.W, e.Rules, e.King) == MusterCause.None)
        {
            Assert.Equal("not at war", new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
        }

        // He sends it home himself (command 25).
        foreach (ArmyId id in e.Banners(e.King))
        {
            var disband = new DisbandArmyCommand(e.King, id);
            Assert.Null(disband.Validate(e.W, e.Bal));
            disband.Apply(e.W, e.Bal);
        }

        Assert.Empty(e.Banners(e.King));
    }

    [Fact]
    public void Ai_MustersByCommand()
    {
        // No rule of the simulation raises men past the commands: the computer's call is command 21, its answer to a raid
        // command 37 — the same checks as the player's.
        string src = Path.Combine(TestPaths.RepoRoot, "src", "MK.Sim");
        var offenders = new List<string>();
        foreach (string file in Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, file).Replace('\\', '/');
            if (rel.StartsWith("Commands/", StringComparison.Ordinal) || rel.StartsWith("obj/", StringComparison.Ordinal) || rel.StartsWith("bin/", StringComparison.Ordinal))
            {
                continue;
            }

            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimStart();
                if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("///", StringComparison.Ordinal))
                {
                    continue;
                }

                bool raise = line.Contains("Mobilization.Raise(", StringComparison.Ordinal) || (rel == "War/Mobilization.cs" && line.Contains("=> Raise(", StringComparison.Ordinal));
                bool levy = line.Contains(".RaiseLocalLevy(", StringComparison.Ordinal);
                bool declaration = line.Contains("public static int Raise(", StringComparison.Ordinal) || line.Contains("public void RaiseLocalLevy(", StringComparison.Ordinal);
                if ((raise || levy) && !declaration && !(rel == "War/Mobilization.cs" && line.Contains("public static int Raise(", StringComparison.Ordinal)))
                {
                    offenders.Add(rel + ":" + (i + 1) + ": " + line);
                }
            }
        }

        Assert.True(offenders.Count == 0, string.Join("\n", offenders));

        // And the computer does call: Mercia, attacked, raises its banners within a few days, as a command would.
        Env e = World867();
        Assert.Empty(e.Banners(e.Mercia));
        Assert.Null(new RaiseArmyCommand(e.Mercia).Validate(e.W, e.Bal));
        for (int day = 0; day < 14 && e.Banners(e.Mercia).Count == 0; day++)
        {
            e.Sim.AdvanceDays(1);
        }

        Assert.NotEmpty(e.Banners(e.Mercia));
        Assert.Equal("no men to raise", new RaiseArmyCommand(e.Mercia).Validate(e.W, e.Bal));
    }

    [Fact]
    public void Ai_RefusedSameAsPlayer()
    {
        // Peace: the same refusal for the computer's ruler and for the player, and the computer calls nobody.
        Env e = World867(atWar: false);
        string? player = new RaiseArmyCommand(e.King).Validate(e.W, e.Bal);
        Assert.Equal("not at war", player);
        int asked = 0;
        var quiet = new List<CharacterId>();
        foreach (CharacterId c in e.W.Rulers)
        {
            if (c == e.King || !WarQueries.IsLiving(e.W, c) || WarQueries.TopLiege(e.W, c) != c || Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, c) <= 0)
            {
                continue;
            }

            // The cause is one rule for all: a neighbour of York has the Great Army for a cause, a ruler far from it has none.
            MusterCause cause = Mobilization.Cause(e.W, e.Rules, c);
            string? computer = new RaiseArmyCommand(c).Validate(e.W, e.Bal);
            Assert.Equal(cause == MusterCause.None ? player : null, computer);
            Assert.Equal(computer, Mobilization.CheckRaise(e.W, e.Bal, e.Rules, c));
            asked++;
            if (cause == MusterCause.None)
            {
                quiet.Add(c);
            }
        }

        Assert.True(asked >= 5 && quiet.Count >= 3, asked + " rulers asked, " + quiet.Count + " without a cause");
        Assert.Equal(MusterCause.Threat, Mobilization.Cause(e.W, e.Rules, e.Mercia));
        for (int day = 0; day < 20; day++)
        {
            e.Sim.AdvanceDays(1);
            foreach (CharacterId c in quiet)
            {
                if (WarQueries.IsLiving(e.W, c) && Mobilization.Cause(e.W, e.Rules, c) == MusterCause.None)
                {
                    Assert.Empty(e.Banners(c));
                    Assert.Equal(0, e.W.Rulers.Get(c).RaisedLevy);
                }
            }
        }

        // The point with an enemy in it is refused to both alike.
        Env w = World867();
        CountyId tamworth = w.County("cty.tamworth");
        Assert.Equal("the muster point is not your county", new RaiseArmyCommand(w.Mercia, RaiseArmyCommand.All, w.Capital).Validate(w.W, w.Bal));
        Assert.Equal("the muster point is not your county", new RaiseArmyCommand(w.King, RaiseArmyCommand.All, tamworth).Validate(w.W, w.Bal));
        Assert.Equal("unknown muster", new RaiseArmyCommand(w.Mercia, "half").Validate(w.W, w.Bal));
        Assert.Equal("unknown muster", new RaiseArmyCommand(w.King, "half").Validate(w.W, w.Bal));
    }

    [Fact]
    public void Muster_OnePointForAi()
    {
        Env e = World867();
        CountyId point = Mobilization.MusterPoint(e.W, e.Rules, e.Mercia);
        Assert.False(point.IsNone);
        for (int day = 0; day < 14 && e.Banners(e.Mercia).Count == 0; day++)
        {
            e.Sim.AdvanceDays(1);
        }

        List<ArmyId> banners = e.Banners(e.Mercia);
        Assert.NotEmpty(banners);
        Assert.All(banners, id => Assert.Equal(point, e.W.Armies.Get(id).Location));

        // Every other ruler at war in the world gathers at one place too.
        e.Sim.AdvanceDays(5);
        var owners = new Dictionary<ulong, HashSet<ulong>>();
        foreach (ArmyId id in e.W.Armies)
        {
            ArmyRow a = e.W.Armies.Get(id);
            if (a.State == ArmyState.Mustering && a.NextCounty.IsNone && Shires.IsBannerArmy(e.W, id) && !e.W.Wars.Ext.IsAutonomous(id))
            {
                if (!owners.TryGetValue(a.Owner.Packed, out HashSet<ulong>? at))
                {
                    owners[a.Owner.Packed] = at = new HashSet<ulong>();
                }

                at.Add(a.Location.Packed);
            }
        }

        Assert.NotEmpty(owners);
        Assert.All(owners, kv => Assert.True(kv.Value.Count == 1, "a ruler musters at " + kv.Value.Count + " places"));
    }
}
