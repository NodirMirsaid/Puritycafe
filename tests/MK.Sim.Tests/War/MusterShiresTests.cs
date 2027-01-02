using System.Linq;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 23 §2.4, §9 «И1а»: the account of men by shires, the repeat call that comes as a «Подмога», the cards that never fold
/// across shires, commands 20, 21 and 37, the advice A-07 and the raid forecast. Wessex of 867 against Mercia; the king is
/// the player, so the computer does not move his armies.
/// </summary>
public class MusterShiresTests
{
    private static BalanceTables B => TestPaths.Balance;

    private static WarRules R => B.War!;

    private sealed class Env
    {
        internal Simulation Sim = null!;
        internal World W = null!;
        internal LoadedWorld Lw = null!;
        internal BalanceTables Bal = null!;
        internal CharacterId King;
        internal CharacterId Mercia;

        internal WarRules Rules => Bal.War!;

        internal CountyId County(string id) => Rivers.Resolve(W, id);

        internal List<ArmyId> Armies(Func<ArmyRow, bool>? filter = null)
        {
            var list = new List<ArmyId>();
            foreach (ArmyId id in W.Armies)
            {
                ArmyRow a = W.Armies.Get(id);
                if (a.Owner == King && (filter == null || filter(a)))
                {
                    list.Add(id);
                }
            }

            return list;
        }

        internal int Raise() => Mobilization.Raise(W, Bal, Rules, King);
    }

    private static Env World867(bool atWar = true, BalanceTables? balance = null)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        BalanceTables bal = balance ?? B;
        var sim = new Simulation(lw.World, bal, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        var e = new Env { Sim = sim, W = sim.World, Lw = lw, Bal = bal, King = lw.Character("ch.aethelred_i") };
        CountyId tamworth = Rivers.Resolve(e.W, "cty.tamworth");
        e.Mercia = WarQueries.TopLiege(e.W, WarQueries.CountyHolder(e.W, tamworth));
        e.W.Characters.Get(e.King).Flags |= CharacterFlags.Player;
        WarExt.Of(e.W, bal, bal.War!);
        if (atWar)
        {
            WarDiplomacy.Declare(e.W, bal, bal.War!, e.King, CasusBelli.Claim, e.W.Counties.Get(tamworth).Title, e.Mercia);
        }

        return e;
    }

    // Men of the levy cards of the king by source, come and on the road.
    private static Dictionary<ulong, int> CardsByShire(Env e)
    {
        var by = new Dictionary<ulong, int>();
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            if (u.Pool != UnitClass.Levy || !e.W.Armies.Contains(u.Army) || e.W.Armies.Get(u.Army).Owner != e.King)
            {
                continue;
            }

            ulong key = Shires.SourceOf(e.W, e.King, u.Origin).Packed;
            by[key] = by.TryGetValue(key, out int n) ? n + u.Men : u.Men;
        }

        return by;
    }

    private static void AssertShireOutEqualsCards(Env e, string when)
    {
        Dictionary<ulong, int> cards = CardsByShire(e);
        int sum = 0;
        int rows = 0;
        foreach (ShireOutRow r in e.W.Wars.ShireOut)
        {
            if (r.Owner != e.King)
            {
                continue;
            }

            rows++;
            sum += r.Men;
            Assert.True(r.Men > 0, when + ": a row with no men is kept");
            Assert.True(cards.TryGetValue(r.County.Packed, out int men) && men == r.Men, when + ": shire " + r.County.Index + " has " + r.Men + " in the count, cards say " + men);
        }

        Assert.Equal(cards.Count(kv => kv.Value > 0), rows);
        Assert.Equal(sum, e.W.Rulers.Get(e.King).RaisedLevy);
    }

    // No shire has more men in the field than its levy.
    private static void AssertNoShireAboveItsLevy(Env e, string when)
    {
        var sources = new List<ShireSource>();
        Shires.Sources(e.W, e.Bal, e.Rules, e.King, sources);
        var levy = new Dictionary<ulong, int>();
        foreach (ShireSource s in sources)
        {
            levy[s.Shire.Packed] = (levy.TryGetValue(s.Shire.Packed, out int n) ? n : 0) + s.Levy.FloorToInt();
        }

        foreach (KeyValuePair<ulong, int> kv in CardsByShire(e))
        {
            Assert.True(levy.TryGetValue(kv.Key, out int full) && kv.Value <= full, when + ": shire " + kv.Key + " has " + kv.Value + " men in the field of " + full);
        }
    }

    // The army of the banners of the king: the largest of his armies with called levy in it, come or on the road. On the
    // first days of a first call it is the «Подмога» that follows the court (23 §10.1), later the army they make together.
    private static ArmyId Banners(Env e)
        => e.Armies().Where(id => Shires.IsBannerArmy(e.W, id)).OrderByDescending(id => e.W.Armies.Get(id).Men + ArmyUnits.PendingMen(e.W, id, -1)).ThenBy(id => id.Index).FirstOrDefault();

    // Sends the men of some shires home: an army that is not the main one is disbanded, or half the levy cards of the only one.
    private static void SendSomeHome(Env e)
    {
        ArmyId main = Banners(e);
        foreach (ArmyId id in e.Armies())
        {
            if (id != main && Shires.IsBannerArmy(e.W, id))
            {
                Mobilization.Disband(e.W, id);
                return;
            }
        }

        var idx = new List<int>();
        ArmyUnits.Of(e.W, main, idx);
        var ids = new List<int>();
        foreach (int i in idx)
        {
            ArmyUnitRow u = e.W.Wars.Units[i];
            if (u.Pool == UnitClass.Levy && ids.Count < Math.Max(1, idx.Count / 2))
            {
                ids.Add(u.Id);
            }
        }

        ArmyId part = ArmyUnits.Split(e.W, e.Rules, main, ids, CharacterId.None, ArmyFlags.None);
        Mobilization.Disband(e.W, part);
        Mobilization.SyncRaisedLevy(e.W, e.King);
    }

    [Fact]
    public void Muster_RepeatAllowedWithArmyInField()
    {
        Env e = World867();
        e.Sim.Submit(new RaiseArmyCommand(e.King));
        e.Sim.Tick();
        Assert.Equal(CommandStatus.Applied, e.Sim.Journal.Entries[^1].Status);
        Assert.True(Shires.HasBannerArmy(e.W, e.King));

        // Everybody is out: the refusal names the men, not the army in the field.
        Assert.Equal("no men to raise", new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));

        SendSomeHome(e);
        Assert.True(Shires.HasBannerArmy(e.W, e.King), "an army of the banners still stands");
        int armies = e.Armies().Count;
        e.Sim.Submit(new RaiseArmyCommand(e.King, RaiseArmyCommand.All));
        e.Sim.Tick();
        Assert.Equal(CommandStatus.Applied, e.Sim.Journal.Entries[^1].Status);
        Assert.Equal(armies + 1, e.Armies().Count);

        // In peace there is no cause.
        Env peace = World867(atWar: false);
        Assert.Equal("not at war", new RaiseArmyCommand(peace.King).Validate(peace.W, peace.Bal));
    }

    // The shires together have at home no more than the realm has alive and not in the field (23 §2.4 п. 1).
    private static void AssertHomeWithinTheLiving(Env e, string when)
    {
        RulerRow r = e.W.Rulers.Get(e.King);
        int alive = Mobilization.RealmLevyMen(e.W, e.Bal, e.Rules, e.King) - r.LevyLost - r.LevyScattered;
        int home = Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King);
        Assert.True(home <= Math.Max(0, alive - r.RaisedLevy), when + ": " + home + " at home, " + r.RaisedLevy + " in the field, " + alive + " alive");
        Assert.True(Mobilization.CallableLevy(e.W, e.Bal, e.Rules, e.King) <= home, when + ": more answer the call than are at home");
    }

    [Fact]
    public void Muster_AfterLosses_NeverMoreInFieldThanAlive()
    {
        Env e = World867();
        // 23 §2.5: one muster point; the cards above the limit of one army stand there too, as a «Подмога».
        Assert.InRange(e.Raise(), 1, 2);
        Assert.Single(e.Armies().Select(id => e.W.Armies.Get(id).Location).Distinct());
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);

        // The main army is cut down to a man; the shires of the other armies stand whole in the field. With one muster
        // point there is one army, so a part of its shires is led away first.
        ArmyId main = Shires.MainArmy(e.W, e.King);
        if (e.Armies().Count(id => Shires.IsBannerArmy(e.W, id)) < 2)
        {
            var cards = new List<int>();
            ArmyUnits.Of(e.W, main, cards);
            var away = cards.Where(i => e.W.Wars.Units[i].Pool == UnitClass.Levy).Take(3).Select(i => e.W.Wars.Units[i].Id).ToList();
            ArmyUnits.Split(e.W, e.Rules, main, away, CharacterId.None, ArmyFlags.None);
        }

        Battles.TakeLosses(e.W, e.Rules, main, Fx.One, false);
        Mobilization.SyncRaisedLevy(e.W, e.King);
        Mobilization.Disband(e.W, main);
        RulerRow r = e.W.Rulers.Get(e.King);
        Assert.True(r.LevyLost > 0 && r.RaisedLevy > 0);
        AssertHomeWithinTheLiving(e, "the main army is lost");

        // Every call that is allowed leaves no more men in the field than are alive: the fallen do not come twice.
        for (int round = 0; round < 6; round++)
        {
            if (Mobilization.CheckRaise(e.W, e.Bal, e.Rules, e.King) == null)
            {
                int before = e.W.Rulers.Get(e.King).RaisedLevy;
                int answer = Mobilization.CallableLevy(e.W, e.Bal, e.Rules, e.King);
                e.Raise();
                Assert.Equal(before + answer, e.W.Rulers.Get(e.King).RaisedLevy);
            }

            r = e.W.Rulers.Get(e.King);
            int alive = Mobilization.RealmLevyMen(e.W, e.Bal, e.Rules, e.King) - r.LevyLost - r.LevyScattered;
            Assert.True(r.RaisedLevy <= alive, "round " + round + ": " + r.RaisedLevy + " in the field of " + alive + " alive");
            AssertHomeWithinTheLiving(e, "round " + round);
            AssertNoShireAboveItsLevy(e, "round " + round);
            AssertShireOutEqualsCards(e, "round " + round);
            e.Sim.AdvanceDays(31);
        }
    }

    [Fact]
    public void Muster_NobodyAtHome_IsRefused()
    {
        // The court stands on the map and the whole levy is lost: there is nobody to call, and the call says so.
        Env e = World867();
        Assert.Single(e.Armies(a => (a.Flags & ArmyFlags.Household) != 0));
        Assert.False(Shires.HasBannerArmy(e.W, e.King));
        e.W.Rulers.Get(e.King).LevyLost = Mobilization.RealmLevyMen(e.W, e.Bal, e.Rules, e.King);
        Assert.Equal(0, Mobilization.FreeMenAtArms(e.W, e.Rules, e.King));
        Assert.Equal("no men to raise", Mobilization.CheckRaise(e.W, e.Bal, e.Rules, e.King));
        Assert.Equal("no men to raise", new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
        MusterStatus status = Mobilization.Status(e.W, e.Bal, e.Rules, e.King);
        Assert.False(status.CanMuster);
        Assert.False(status.Show);

        // The same on the day the war is declared with «созвать всех»: the war stands, the chronicle tells of the refusal.
        Env peace = World867(atWar: false);
        peace.W.Rulers.Get(peace.King).LevyLost = Mobilization.RealmLevyMen(peace.W, peace.Bal, peace.Rules, peace.King);
        int armies = peace.Armies().Count;
        TitleId gwent = peace.W.Counties.Get(peace.County("cty.gwent")).Title;
        peace.Sim.Submit(new DeclareWarCommand(peace.King, CasusBelli.Subjugation, gwent, RaiseArmyCommand.All));
        peace.Sim.Tick();
        Assert.Equal(CommandStatus.Applied, peace.Sim.Journal.Entries[^1].Status);
        Assert.True(peace.W.Wars.IsAtWar(peace.King));
        Assert.Contains(peace.W.Wars.Log.Events, ev => ev.Kind == WarEventKind.MusterRefused && ev.A == peace.King);
        Assert.Equal(armies, peace.Armies().Count);

        // A call that is allowed always forms an army.
        Env ok = World867();
        Assert.Null(Mobilization.CheckRaise(ok.W, ok.Bal, ok.Rules, ok.King));
        Assert.True(ok.Raise() > 0);
    }

    [Fact]
    public void Muster_Repeat_NoCardBelowMinimum()
    {
        // Calls month after month with losses in between: a remainder of a shire smaller than one card stays at home.
        Env e = World867();
        e.Raise();
        int min = e.Rules.Catalog.MinCardMen;
        var known = new HashSet<int>();
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            known.Add(u.Id);
        }

        int repeats = 0;
        for (int month = 0; month < 12; month++)
        {
            e.Sim.AdvanceDays(30);
            ArmyId main = Shires.MainArmy(e.W, e.King);
            if (e.W.Armies.Contains(main) && e.W.Armies.Get(main).Men > 0)
            {
                Battles.TakeLosses(e.W, e.Rules, main, Fx.FromRatio(1, 5), false);
                Mobilization.SyncRaisedLevy(e.W, e.King);
            }

            var sources = new List<ShireSource>();
            Shires.Sources(e.W, e.Bal, e.Rules, e.King, sources);
            foreach (ShireSource src in sources)
            {
                Assert.True(src.Call == 0 || src.Call >= min || src.Call == src.Scaled.FloorToInt(), "month " + month + ": a shire answers with " + src.Call);
            }

            if (Mobilization.CheckRaise(e.W, e.Bal, e.Rules, e.King) != null)
            {
                continue;
            }

            // An army lost in the field to the last man leaves nothing to repeat to: the next call is a first one again.
            if (Shires.HasBannerArmy(e.W, e.King))
            {
                Assert.Equal(1, e.Raise());
            }
            else
            {
                Assert.True(e.Raise() >= 1);
            }

            repeats++;
            foreach (ArmyUnitRow u in e.W.Wars.Units)
            {
                if (known.Add(u.Id) && u.Pool == UnitClass.Levy && e.W.Armies.Contains(u.Army) && e.W.Armies.Get(u.Army).Owner == e.King)
                {
                    int shire = 0;
                    foreach (ArmyUnitRow v in e.W.Wars.Units)
                    {
                        shire += v.Army == u.Army && v.Pool == UnitClass.Levy && !v.Arrived && v.Origin == u.Origin && v.ReadyOn == u.ReadyOn ? v.Men : 0;
                    }

                    Assert.True(shire >= min, "month " + month + ": a shire came with " + shire + " men");
                }
            }

            AssertShireOutEqualsCards(e, "month " + month);
            AssertHomeWithinTheLiving(e, "month " + month);
        }

        Assert.True(repeats >= 2, "repeat calls: " + repeats);
    }

    [Fact]
    public void Muster_Repeat_OnlyRemainder()
    {
        Env e = World867();
        e.Raise();
        int full = Mobilization.RealmLevyMen(e.W, e.Bal, e.Rules, e.King);
        Assert.Equal(0, Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King));
        AssertNoShireAboveItsLevy(e, "first call");

        // The cards come; then losses, and a part goes home.
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        ArmyId main = Shires.MainArmy(e.W, e.King);
        Battles.TakeLosses(e.W, e.Rules, main, Fx.FromRatio(1, 4), false);
        Mobilization.SyncRaisedLevy(e.W, e.King);
        SendSomeHome(e);
        Dictionary<ulong, int> before = CardsByShire(e);
        int home = Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King);
        Assert.True(home >= e.Rules.Catalog.MinCardMen, "men at home: " + home);

        // Those who answer are the men at home, less the remainders of shires smaller than one card: they wait.
        int answer = Mobilization.CallableLevy(e.W, e.Bal, e.Rules, e.King);
        Assert.True(answer <= home && answer >= e.Rules.Catalog.MinCardMen, answer + " of " + home + " answer");
        Assert.Equal(1, e.Raise());
        Dictionary<ulong, int> after = CardsByShire(e);
        int came = after.Sum(kv => kv.Value) - before.Sum(kv => kv.Value);
        Assert.Equal(answer, came);
        Assert.Equal(0, Mobilization.CallableLevy(e.W, e.Bal, e.Rules, e.King));
        Assert.Equal(home - answer, Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King));
        AssertNoShireAboveItsLevy(e, "repeat call");
        AssertShireOutEqualsCards(e, "repeat call");
        Assert.True(e.W.Rulers.Get(e.King).RaisedLevy <= full);
    }

    [Fact]
    public void AvailableLevy_UnderAnotherContract_IsWhatTheBooksShowAfter()
    {
        Env e = World867(atWar: false);
        int now = Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King);
        VassalContract was = e.W.Rulers.Get(e.King).TaxLevel;
        Assert.Equal(now, Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King, was));
        foreach (VassalContract level in new[] { VassalContract.Treasury, VassalContract.Balance, VassalContract.Banners })
        {
            int forecast = Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King, level);
            Assert.Equal(was, e.W.Rulers.Get(e.King).TaxLevel);
            e.W.Rulers.Get(e.King).TaxLevel = level;
            Assert.Equal(forecast, Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King));
            e.W.Rulers.Get(e.King).TaxLevel = was;
        }

        Assert.True(Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King, VassalContract.Banners) > Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King, VassalContract.Treasury));
    }

    [Fact]
    public void Muster_LocalLevyThenAll_ShireNotCalledTwice()
    {
        Env e = World867();
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        CountyId winchester = e.County("cty.winchester");

        // A raid on Winchester is seen: the levy of the land rises there and in the shires around it.
        ext.StartRaid(e.W, e.Mercia, winchester);
        RaidRow raid = e.W.Wars.Ext.Raids[0];
        raid.Stage = AlertStage.Spotted;
        e.W.Wars.Ext.Raids[0] = raid;
        int expected = ext.LocalLevyMen(e.W, e.King, winchester, out _);
        Assert.Null(ext.CheckLocalLevy(e.W, e.King, winchester));
        ArmyId levy = ext.RaiseLocalLevy(e.W, e.King, winchester);
        Assert.Equal(expected, ArmyUnits.PendingMen(e.W, levy, UnitClass.Levy) + e.W.Armies.Get(levy).LevyMen);
        Dictionary<ulong, int> local = CardsByShire(e);
        Assert.True(local.TryGetValue(winchester.Packed, out int ofWinchester) && ofWinchester > 0);
        AssertNoShireAboveItsLevy(e, "local levy");

        // The banners draw on the same men: Winchester sends only those who stayed.
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(e.W, e.Bal, e.Rules, e.King, plan);
        Assert.DoesNotContain(plan, r => r.Origin == winchester && r.Men > 0);
        e.Raise();
        Dictionary<ulong, int> all = CardsByShire(e);
        Assert.Equal(ofWinchester, all[winchester.Packed]);
        AssertNoShireAboveItsLevy(e, "local levy, then the banners");
        AssertShireOutEqualsCards(e, "local levy, then the banners");
        Assert.Equal(0, Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King));
    }

    [Fact]
    public void LocalLevy_DoesNotBlockBanners()
    {
        Env e = World867();
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        CountyId reading = e.County("cty.reading");
        ext.StartRaid(e.W, e.Mercia, reading);
        RaidRow raid = e.W.Wars.Ext.Raids[0];
        raid.Stage = AlertStage.Spotted;
        e.W.Wars.Ext.Raids[0] = raid;
        var local = new RaiseLocalLevyCommand(e.King, reading);
        Assert.Null(local.Validate(e.W, e.Bal));
        local.Apply(e.W, e.Bal);
        ArmyId levy = e.W.Wars.Ext.Attack.LocalLevies[0].Army;
        Assert.False(Shires.IsBannerArmy(e.W, levy));

        // The levy of the land is in the field, and the banners may still be called — as a first call, with the court.
        var call = new RaiseArmyCommand(e.King);
        Assert.Null(call.Validate(e.W, e.Bal));
        call.Apply(e.W, e.Bal);
        // 23 §10.1: the called levy follows the court, which is free at once; the levy of the land is not their main army.
        ArmyId court = Assert.Single(e.Armies(a => (a.Flags & ArmyFlags.Household) != 0));
        List<ArmyId> banners = e.Armies().Where(id => Shires.IsBannerArmy(e.W, id)).ToList();
        Assert.NotEmpty(banners);
        Assert.All(banners, id => Assert.Equal(court, e.W.Armies.Get(id).OrderArmy));
        Assert.All(banners, id => Assert.True((e.W.Armies.Get(id).Flags & ArmyFlags.Relief) != 0 && id != levy));
        Assert.True(e.W.Armies.Contains(levy));

        // Everybody is out now: fewer men than make a card are nobody to raise for the levy of the land either.
        Assert.True(Shires.Home(e.W, e.Bal, e.Rules, e.King, e.County("cty.winchester")) < e.Rules.Catalog.MinCardMen);
        Assert.Equal("no men to raise", ext.CheckLocalLevy(e.W, e.King, e.County("cty.winchester")));
    }

    [Fact]
    public void Muster_CardNeverAboveShireLevy()
    {
        Env e = World867();
        e.Raise();
        var sources = new List<ShireSource>();
        for (int round = 0; round < 3; round++)
        {
            Shires.Sources(e.W, e.Bal, e.Rules, e.King, sources);
            foreach (ArmyUnitRow u in e.W.Wars.Units)
            {
                if (u.Pool != UnitClass.Levy || !e.W.Armies.Contains(u.Army) || e.W.Armies.Get(u.Army).Owner != e.King)
                {
                    continue;
                }

                CountyId shire = Shires.SourceOf(e.W, e.King, u.Origin);
                int levy = sources.Where(s => s.Shire == shire).Sum(s => s.Levy.FloorToInt());
                Assert.True(u.Men <= levy, "round " + round + ": a card of " + u.Men + " men from a shire of " + levy);
            }

            AssertNoShireAboveItsLevy(e, "round " + round);
            e.Sim.AdvanceDays(20);
            SendSomeHome(e);
            if (Mobilization.CheckRaise(e.W, e.Bal, e.Rules, e.King) == null)
            {
                e.Raise();
            }
        }
    }

    [Fact]
    public void ShireOut_EqualsCards()
    {
        Env e = World867();
        uint state = 20230867;
        int Next(int n)
        {
            state = (state * 1664525u) + 1013904223u;
            return (int)((state >> 8) % (uint)n);
        }

        AssertShireOutEqualsCards(e, "day 0");
        int musters = 0;
        int merges = 0;
        int splits = 0;
        int battles = 0;
        int disbands = 0;
        for (int step = 0; step < 200; step++)
        {
            List<ArmyId> own = e.Armies().Where(id => !e.W.Wars.Ext.IsAutonomous(id) && !e.W.Wars.Ext.IsSpecialArmy(id)).ToList();
            string what;
            switch (Next(6))
            {
                case 0:
                    what = "muster";
                    if (Mobilization.CheckRaise(e.W, e.Bal, e.Rules, e.King) == null)
                    {
                        e.Raise();
                        musters++;
                    }

                    break;
                case 1:
                    what = "merge";
                    if (own.Count >= 2)
                    {
                        ArmyId keep = own[Next(own.Count)];
                        ArmyId other = own[Next(own.Count)];
                        if (keep != other)
                        {
                            Mobilization.MergeInto(e.W, e.Rules, keep, other);
                            merges++;
                        }
                    }

                    break;
                case 2:
                    what = "split";
                    if (own.Count > 0)
                    {
                        ArmyId army = own[Next(own.Count)];
                        var idx = new List<int>();
                        ArmyUnits.Of(e.W, army, idx);
                        if (idx.Count >= 2)
                        {
                            ArmyUnits.Split(e.W, e.Rules, army, new[] { e.W.Wars.Units[idx[Next(idx.Count)]].Id }, CharacterId.None, ArmyFlags.None);
                            Mobilization.SyncRaisedLevy(e.W, e.King);
                            splits++;
                        }
                    }

                    break;
                case 3:
                    what = "battle";
                    if (own.Count > 0)
                    {
                        ArmyId army = own[Next(own.Count)];
                        if (e.W.Armies.Get(army).Men > 0)
                        {
                            Battles.TakeLosses(e.W, e.Rules, army, Fx.FromRatio(1 + Next(4), 10), Next(2) == 0);
                            Mobilization.SyncRaisedLevy(e.W, e.King);
                            battles++;
                        }
                    }

                    break;
                case 4:
                    what = "disband";
                    if (own.Count > 1)
                    {
                        Mobilization.Disband(e.W, own[Next(own.Count)]);
                        disbands++;
                    }

                    break;
                default:
                    what = "days";
                    e.Sim.AdvanceDays(1 + Next(9));
                    break;
            }

            AssertShireOutEqualsCards(e, "step " + step + " (" + what + ")");
            AssertHomeWithinTheLiving(e, "step " + step + " (" + what + ")");
        }

        Assert.True(musters > 2 && merges > 2 && splits > 2 && battles > 2 && disbands > 2, $"{musters} {merges} {splits} {battles} {disbands}");
    }

    [Fact]
    public void Muster_Full_KeepsShires()
    {
        Env e = World867();
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(e.W, e.Bal, e.Rules, e.King, plan);
        Assert.True(plan.Count >= 5);
        e.Raise();
        var byOrigin = new Dictionary<ulong, int>();
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            if (u.Pool != UnitClass.Levy || !e.W.Armies.Contains(u.Army) || e.W.Armies.Get(u.Army).Owner != e.King)
            {
                continue;
            }

            byOrigin[u.Origin.Packed] = (byOrigin.TryGetValue(u.Origin.Packed, out int n) ? n : 0) + u.Men;
        }

        // Every shire of the plan stands in the cards with all its men, and no card has lost its shire.
        foreach (IGrouping<ulong, MusterPlanRow> g in plan.GroupBy(r => r.Origin.Packed))
        {
            Assert.True(byOrigin.TryGetValue(g.Key, out int men), "the shire " + g.Key + " has no card");
            Assert.Equal(g.Sum(r => r.Men), men);
        }

        Assert.Equal(plan.Select(r => r.Origin.Packed).Distinct().Count(), byOrigin.Count);
        if (!plan.Any(r => r.Origin.IsNone))
        {
            Assert.DoesNotContain(CountyId.None.Packed, byOrigin.Keys);
        }
    }

    [Fact]
    public void Muster_Full_AtMostMaxCards()
    {
        Env e = World867();
        e.Raise();
        foreach (ArmyId id in e.Armies())
        {
            Assert.True(ArmyUnits.Count(e.W, id) <= e.Rules.Catalog.MaxCards, "cards: " + ArmyUnits.Count(e.W, id));
        }

        // With room for four cards only the shires still do not fold into each other: the latest come as a «Подмога».
        BalanceTables tight = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        tight.War!.Catalog.MaxCards = 4;
        tight.War!.MusterPoints = 1;
        Env t = World867(balance: tight);
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(t.W, t.Bal, t.Rules, t.King, plan);
        int formed = t.Raise();
        Assert.Equal(2, formed);
        List<ArmyId> armies = t.Armies();

        // 23 §10.1: the court stands free; the called army leaves room for its card and follows it, and so does the rest.
        ArmyId court = armies.Single(id => (t.W.Armies.Get(id).Flags & ArmyFlags.Household) != 0);
        ArmyId main = armies.Where(id => Shires.IsBannerArmy(t.W, id)).OrderBy(id => ArmyUnits.LastReady(t.W, id).Days).First();
        ArmyId relief = armies.Single(id => Shires.IsBannerArmy(t.W, id) && id != main);
        Assert.Equal(4, ArmyUnits.Count(t.W, main) + ArmyUnits.Count(t.W, court));
        Assert.True(ArmyUnits.FitsMerged(t.W, t.Rules, court, main));
        Assert.Equal(ArmyOrder.Follow, t.W.Armies.Get(relief).Order);
        Assert.Equal(court, t.W.Armies.Get(relief).OrderArmy);
        Assert.Equal(court, t.W.Armies.Get(main).OrderArmy);
        Assert.Equal(ArmyState.Mustering, t.W.Armies.Get(relief).State);
        Assert.False(ArmyUnits.FitsMerged(t.W, t.Rules, main, relief));

        // Nobody was lost on the way, and every card still has one shire.
        Assert.Equal(plan.Sum(r => r.Men), CardsByShire(t).Sum(kv => kv.Value));
        var idx = new List<int>();
        ArmyUnits.Of(t.W, relief, idx);
        DateOnlyLatest(t, main, idx);
    }

    // The cards of the «Подмога» are those that come last.
    private static void DateOnlyLatest(Env t, ArmyId main, List<int> reliefCards)
    {
        int earliest = reliefCards.Min(i => t.W.Wars.Units[i].ReadyOn.Days);
        var idx = new List<int>();
        ArmyUnits.Of(t.W, main, idx);
        foreach (int i in idx)
        {
            ArmyUnitRow u = t.W.Wars.Units[i];
            if (u.Pool == UnitClass.Levy && !u.Arrived)
            {
                Assert.True(u.ReadyOn.Days <= earliest, "a card that comes later stayed in the main army");
            }
        }
    }

    [Fact]
    public void Muster_Repeat_FormsOneRelief()
    {
        Env e = World867();
        Assert.True(e.Raise() >= 1);
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        Assert.DoesNotContain(e.Armies(), id => (e.W.Armies.Get(id).Flags & ArmyFlags.Relief) != 0); // the court and the called levy are one army by now
        SendSomeHome(e);
        ArmyId main = Shires.MainArmy(e.W, e.King);
        List<ArmyId> before = e.Armies();
        MusterStatus status = Mobilization.Status(e.W, e.Bal, e.Rules, e.King);
        Assert.True(status.Repeat && status.CanMuster && status.Main == main);

        Assert.Equal(1, e.Raise());
        List<ArmyId> fresh = e.Armies().Except(before).ToList();
        ArmyId relief = Assert.Single(fresh);
        ArmyRow r = e.W.Armies.Get(relief);
        Assert.True((r.Flags & ArmyFlags.Relief) != 0);
        Assert.Equal(ArmyState.Mustering, r.State);
        Assert.Equal(ArmyOrder.Follow, r.Order);
        Assert.Equal(main, r.OrderArmy);
        Assert.Equal(status.Home, ArmyUnits.PendingMen(e.W, relief, UnitClass.Levy));

        // It gathers at one of the muster points of the king's own land.
        Assert.Equal(e.King, WarQueries.CountyHolder(e.W, r.Location));
    }

    [Fact]
    public void Muster_PendingCardsNeverTeleport()
    {
        Env e = World867();
        e.Raise();
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        SendSomeHome(e);
        ArmyId main = Shires.MainArmy(e.W, e.King);

        // The main army stands far from every muster point.
        e.W.Armies.Get(main).Location = e.County("cty.cornwall");
        int men = e.W.Armies.Get(main).Men;
        int cards = ArmyUnits.Count(e.W, main);
        List<ArmyId> before = e.Armies();
        e.Raise();
        ArmyId relief = Assert.Single(e.Armies().Except(before));
        Assert.Equal(0, ArmyUnits.PendingMen(e.W, main, -1));
        Assert.Equal(cards, ArmyUnits.Count(e.W, main));
        bool came = false;
        for (int day = 0; day < e.Rules.Catalog.ReadyDaysMax + 2 && e.W.Armies.Contains(relief) && e.W.Armies.Contains(main); day++)
        {
            e.Sim.AdvanceDays(1);
            if (!e.W.Armies.Contains(relief) || !e.W.Armies.Contains(main))
            {
                break;
            }

            came |= e.W.Armies.Get(relief).Men > 0;
            if (e.W.Armies.Get(main).Location != e.W.Armies.Get(relief).Location)
            {
                // Apart: no card has come into the army that stands elsewhere.
                Assert.True(e.W.Armies.Get(main).Men <= men, "men came into an army far from the muster point");
                Assert.Equal(0, ArmyUnits.PendingMen(e.W, main, -1));
            }
        }

        Assert.True(came, "the cards came to the «Подмога» at its muster point");
    }

    [Fact]
    public void Muster_Repeat_DoesNotLockHousehold()
    {
        Env e = World867();

        // The court stands away from the capital, so the first call does not take it in.
        ArmyId court = Assert.Single(e.Armies(a => (a.Flags & ArmyFlags.Household) != 0));
        e.W.Armies.Get(court).Location = e.County("cty.reading");
        e.Raise();
        Assert.True(e.W.Armies.Contains(court));
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        SendSomeHome(e);
        ArmyRow was = e.W.Armies.Get(court);
        int cards = ArmyUnits.Count(e.W, court);

        Assert.Null(new RaiseArmyCommand(e.King).Validate(e.W, e.Bal));
        e.Raise();
        ArmyRow now = e.W.Armies.Get(court);
        Assert.Equal(was.State, now.State);
        Assert.NotEqual(ArmyState.Mustering, now.State);
        Assert.Equal(was.Order, now.Order);
        Assert.Equal(was.Location, now.Location);
        Assert.Equal(was.Men, now.Men);
        Assert.Equal(was.Flags, now.Flags);
        Assert.Equal(cards, ArmyUnits.Count(e.W, court));
        Assert.Equal(0, ArmyUnits.PendingMen(e.W, court, -1));

        // It is not put «в сбор»: the call is no reason to refuse it an order.
        Assert.NotEqual("the army is still mustering", new MoveArmyCommand(e.King, court, ArmyOrder.Move, e.County("cty.winchester"), ArmyId.None).Validate(e.W, e.Bal));
    }

    [Fact]
    public void Relief_RetargetsWhenMainGone()
    {
        Env e = World867();
        ArmyId court = Assert.Single(e.Armies(a => (a.Flags & ArmyFlags.Household) != 0));
        e.W.Armies.Get(court).Location = e.County("cty.reading");
        e.Raise();
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        SendSomeHome(e);
        ArmyId main = Shires.MainArmy(e.W, e.King);
        List<ArmyId> before = e.Armies();
        e.Raise();
        ArmyId relief = Assert.Single(e.Armies().Except(before));
        Assert.Equal(main, e.W.Armies.Get(relief).OrderArmy);

        // The main army is gone: the «Подмога» follows the new main one.
        Mobilization.Disband(e.W, main);
        e.Sim.AdvanceDays(2);
        Assert.True(e.W.Armies.Contains(relief));
        ArmyId next = Shires.MainArmy(e.W, e.King);
        Assert.False(next.IsNone);
        Assert.NotEqual(main, next);
        ArmyRow r = e.W.Armies.Get(relief);
        Assert.True((r.Flags & ArmyFlags.Relief) != 0);
        Assert.Equal(ArmyOrder.Follow, r.Order);
        Assert.Equal(next, r.OrderArmy);

        // No army of the king is left to follow: it is an ordinary army.
        foreach (ArmyId id in e.Armies())
        {
            if (id != relief)
            {
                Mobilization.Disband(e.W, id);
            }
        }

        e.Sim.AdvanceDays(2);
        Assert.True(e.W.Armies.Contains(relief));
        Assert.Equal(ArmyFlags.None, e.W.Armies.Get(relief).Flags & ArmyFlags.Relief);

        // An order of the ruler takes «идти за войском» off at once.
        Env o = World867();
        o.Raise();
        o.Sim.AdvanceDays(o.Rules.Catalog.ReadyDaysMax + 1);
        SendSomeHome(o);
        before = o.Armies();
        o.Raise();
        ArmyId second = Assert.Single(o.Armies().Except(before));
        var order = new MoveArmyCommand(o.King, second, ArmyOrder.Move, o.County("cty.reading"), ArmyId.None);
        Assert.Null(order.Validate(o.W, o.Bal));
        order.Apply(o.W, o.Bal);
        Assert.Equal(ArmyFlags.None, o.W.Armies.Get(second).Flags & ArmyFlags.Relief);
        Assert.Equal(ArmyOrder.Move, o.W.Armies.Get(second).Order);
    }

    [Fact]
    public void Muster_OldJournal_RaiseArmyReplays()
    {
        Env e = World867();
        string line = e.W.Date + " 1 " + e.King.Packed.ToString(System.Globalization.CultureInfo.InvariantCulture) + " RaiseArmy";
        var old = Assert.IsType<RaiseArmyCommand>(Command.Decode(line));
        Assert.Equal(RaiseArmyCommand.All, old.Who);
        Assert.Equal(line, old.Encode());
        Assert.Null(old.Validate(e.W, e.Bal));
        old.Apply(e.W, e.Bal);
        Assert.True(Shires.HasBannerArmy(e.W, e.King));

        // The same call with the argument named does the same.
        Env n = World867();
        var named = Assert.IsType<RaiseArmyCommand>(Command.Decode(line + " who=all"));
        named.Apply(n.W, n.Bal);
        Assert.Equal(e.W.Rulers.Get(e.King).RaisedLevy, n.W.Rulers.Get(n.King).RaisedLevy);
        Assert.Equal(e.W.Wars.Units.Count, n.W.Wars.Units.Count);
        Assert.Equal("unknown muster", new RaiseArmyCommand(n.King, "half").Validate(n.W, n.Bal));
    }

    [Fact]
    public void DeclareWar_WithMuster_Raises()
    {
        var x = WarWorld.Build();
        var sim = new Simulation(x.W, B);
        x.W.Characters.Get(x.A).Flags |= CharacterFlags.Player;
        sim.Submit(new DeclareWarCommand(x.A, CasusBelli.DeJure, x.TB1, RaiseArmyCommand.All));
        sim.Tick();
        Assert.Equal(CommandStatus.Applied, sim.Journal.Entries[0].Status);
        Assert.Equal(1, x.W.Wars.Wars.Count);
        int mine = 0;
        foreach (ArmyId id in x.W.Armies)
        {
            mine += x.W.Armies.Get(id).Owner == x.A ? 1 : 0;
        }

        Assert.True(mine >= 1);
        Assert.True(x.W.Rulers.Get(x.A).RaisedLevy > 0);

        // Nobody to call: the war stands, the refusal goes to the chronicle.
        var y = WarWorld.Build();
        var sim2 = new Simulation(y.W, B);
        y.W.Characters.Get(y.A).Flags |= CharacterFlags.Player;
        ref RulerRow row = ref y.W.EnsureRuler(y.A);
        row.LevyLost = Mobilization.RealmLevyMen(y.W, B, R, y.A);
        for (int k = 0; k < 6; k++)
        {
            row.SetLost((RegimentKind)k, row.GetRegiments((RegimentKind)k) * R.RegimentSize);
        }

        sim2.Submit(new DeclareWarCommand(y.A, CasusBelli.DeJure, y.TB1, RaiseArmyCommand.All));
        sim2.Tick();
        Assert.Equal(CommandStatus.Applied, sim2.Journal.Entries[0].Status);
        Assert.Equal(1, y.W.Wars.Wars.Count);
        Assert.Contains(y.W.Wars.Log.Events, ev => ev.Kind == WarEventKind.MusterRefused && ev.A == y.A);
        Assert.Equal("no men to raise", new RaiseArmyCommand(y.A).Validate(y.W, B));
        foreach (ArmyId id in y.W.Armies)
        {
            Assert.NotEqual(y.A, y.W.Armies.Get(id).Owner);
        }

        Assert.Equal("unknown muster", new DeclareWarCommand(y.B, CasusBelli.DeJure, y.TB1, "half").Validate(y.W, B));
    }

    [Fact]
    public void MarchShare_FromData()
    {
        // The rule reads units.yaml → muster.march_share: with another number the same army marches on another day.
        Assert.Equal(Fx.FromRatio(30, 100), R.Catalog.MarchShare);
        int Marches(BalanceTables bal)
        {
            Env e = World867(balance: bal);
            e.Raise();
            ArmyId main = Banners(e);
            ref ArmyRow a = ref e.W.Armies.Get(main);
            Assert.Equal(ArmyState.Mustering, a.State);
            ArmyAi.Order(ref a, ArmyOrder.Move, e.County("cty.reading"), ArmyId.None);
            for (int day = 1; day <= bal.War!.Catalog.ReadyDaysMax + 1; day++)
            {
                e.Sim.AdvanceDays(1);
                if (e.W.Armies.Get(main).State != ArmyState.Mustering)
                {
                    return day;
                }
            }

            return int.MaxValue;
        }

        BalanceTables late = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        late.War!.Catalog.MarchShare = Fx.FromRatio(95, 100);
        int byData = Marches(B);
        int byOther = Marches(late);
        Assert.True(byData < byOther, byData + " and " + byOther);

        // The key of the offer is loaded too, and an unknown key is still refused.
        Assert.Equal(Fx.FromRatio(2, 10), R.Catalog.OfferMinHomeShare);
        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "units.yaml"));
        Assert.Contains("offer_min_home_share", yaml);
        Assert.ThrowsAny<Exception>(() => BalanceLoader.ParseUnits(yaml.Replace("offer_min_home_share", "offer_min_home_shares"), "units.yaml"));
    }

    [Fact]
    public void Advice_WarLevyHome_IgnoresHousehold()
    {
        AdviceCatalog catalog = AdviceCatalog.Load(TestPaths.BalanceDir);
        Env peace = World867(atWar: false);
        var state = new ViewState { Paused = false };
        Assert.DoesNotContain(Advice.For(peace.W, peace.Bal, peace.King, state, catalog), a => a.Id == "A-07");

        // War, and the court stands on the map: the levy is at home all the same.
        Env e = World867();
        Assert.Single(e.Armies(a => (a.Flags & ArmyFlags.Household) != 0));
        Assert.False(Shires.HasBannerArmy(e.W, e.King));
        MusterStatus status = Mobilization.Status(e.W, e.Bal, e.Rules, e.King);
        Assert.True(status.Show);
        AdviceView advice = Advice.For(e.W, e.Bal, e.King, state, catalog).Single(a => a.Id == "A-07");
        int court = e.W.Armies.Get(e.Armies(a => (a.Flags & ArmyFlags.Household) != 0)[0]).Men;
        Assert.True(court > 0);
        Assert.Equal("Идёт война. В поле " + court + ", дома " + status.Home + ". Созовите знамёна", advice.TextRu);
        Assert.DoesNotContain("{", advice.TextRu);
    }

    [Fact]
    public void Advice_Threat_DoesNotSayWar()
    {
        // 23 §2.1: the Great Army stands near and there is no war. The sign of the strip is there, but «Идёт война» is
        // not said: the advice is the calm one, with its own words, below the first actions.
        AdviceCatalog catalog = AdviceCatalog.Load(TestPaths.BalanceDir);
        Env e = World867(atWar: false);
        e.Sim.Tick();
        HostRow host = e.W.Wars.Ext.Attack.Host;
        Assert.True(host.Formed);
        e.W.Armies.Get(host.Army).Location = e.County("cty.london");
        Assert.False(e.W.Wars.IsAtWar(e.King));
        MusterStatus status = Mobilization.Status(e.W, e.Bal, e.Rules, e.King);
        Assert.Equal(MusterCause.Threat, status.CauseKind);
        Assert.True(status.Show);

        var state = new ViewState { Paused = false };
        foreach (AdviceEntry entry in catalog.Entries)
        {
            if (entry.Rule != "threat_levy_home" && entry.Rule != "war_levy_home")
            {
                state.DismissUntil(entry.Id, e.W.Date.AddDays(400));
            }
        }

        List<AdviceView> shown = Advice.For(e.W, e.Bal, e.King, state, catalog);
        Assert.DoesNotContain(shown, a => a.Id == "A-07");
        Assert.All(shown, a => Assert.DoesNotContain("Идёт война", a.TextRu));
        AdviceView threat = shown.Single(a => a.Id == "A-17");
        int court = e.Armies(a => (a.Flags & ArmyFlags.Household) != 0).Sum(id => e.W.Armies.Get(id).Men);
        Assert.Equal("Великое войско рядом. В поле " + court + ", дома " + status.Home + ". Можно созвать знамёна", threat.TextRu);
        Assert.Equal(AdviceClass.Orange, catalog.Entries.Single(x => x.Id == "A-17").Class);

        // War: the red advice says «Идёт война», and the calm one is silent.
        Env war = World867();
        List<AdviceView> atWar = Advice.For(war.W, war.Bal, war.King, new ViewState { Paused = false }, catalog);
        Assert.Contains(atWar, a => a.Id == "A-07" && a.TextRu.StartsWith("Идёт война.", System.StringComparison.Ordinal));
        Assert.DoesNotContain(atWar, a => a.Id == "A-17");
    }

    [Fact]
    public void Advice_WarLevyHome_IsFirstOnTheFirstDayOfWar()
    {
        // The strip shows one advice and keeps two behind it: on the first day of a war with the levy at home it is
        // «Созовите знамёна», above every first action, and the court alone is not sent to the enemy meanwhile.
        AdviceCatalog catalog = AdviceCatalog.Load(TestPaths.BalanceDir);
        Env e = World867();
        foreach (bool paused in new[] { true, false })
        {
            var state = new ViewState { Paused = paused };
            List<AdviceView> shown = Advice.For(e.W, e.Bal, e.King, state, catalog);
            Assert.Equal("A-07", shown[0].Id);
            Assert.DoesNotContain(shown, a => a.Id == "A-08");
        }

        // The banners are called: «Войско стоит» may be said again.
        e.Raise();
        e.Sim.AdvanceDays(e.Rules.Catalog.ReadyDaysMax + 1);
        var later = new ViewState { Paused = false };
        for (int i = 1; i <= 9; i++)
        {
            if (i != 8)
            {
                later.DismissUntil("A-0" + i, e.W.Date.AddDays(400));
            }
        }

        later.DismissUntil("A-10", e.W.Date.AddDays(400));
        if (e.Armies(a => a.State == ArmyState.Idle).Count > 0)
        {
            Assert.Contains(Advice.For(e.W, e.Bal, e.King, later, catalog), a => a.Id == "A-08");
        }
    }

    [Fact]
    public void Advice_WarLevyHome_Repeats()
    {
        AdviceCatalog catalog = AdviceCatalog.Load(TestPaths.BalanceDir);
        Env e = World867();
        var state = new ViewState { Paused = false };
        bool Shown() => Advice.For(e.W, e.Bal, e.King, state, catalog).Any(a => a.Id == "A-07");
        Assert.True(Shown());

        // The banners are called: the advice goes, though the command is noted as done.
        e.Raise();
        state.NoteCommand(CommandType.RaiseArmy);
        Assert.False(Shown());

        // Men are at home again while the war goes on: it is back.
        foreach (ArmyId id in e.Armies(a => (a.Flags & ArmyFlags.Household) == 0))
        {
            Mobilization.Disband(e.W, id);
        }

        Assert.True(Mobilization.Status(e.W, e.Bal, e.Rules, e.King).Show);
        Assert.True(Shown());

        // Closed with «×», it comes back in a month, not in two years.
        Assert.Equal(30, catalog.DismissDays("A-07"));
        state.DismissUntil("A-07", e.W.Date.AddDays(catalog.DismissDays("A-07")));
        Assert.False(Shown());
        e.Sim.AdvanceDays(31);
        Assert.True(Shown());

        // Below a fifth of the levy at home there is no offer (units.yaml → muster.offer_min_home_share).
        ref RulerRow row = ref e.W.Rulers.Get(e.King);
        int full = Mobilization.RealmLevyMen(e.W, e.Bal, e.Rules, e.King);
        row.LevyLost = full - ((e.Rules.Catalog.OfferMinHomeShare * full).FloorToInt() / 2);
        Assert.True(Mobilization.AvailableLevy(e.W, e.Bal, e.Rules, e.King) >= e.Rules.Catalog.MinCardMen);
        Assert.False(Mobilization.Status(e.W, e.Bal, e.Rules, e.King).Show);
        Assert.False(Shown());
    }

    [Fact]
    public void RaidForecast_HasFiniteDays()
    {
        Env e = World867();
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        ext.StartRaid(e.W, e.Mercia, e.County("cty.reading"));
        ArmyId band = e.W.Wars.Ext.Raids[0].Army;
        RaidEtaView going = WarForecasts.RaidEta(e.W, e.Bal, e.King, band)!.Value;
        Assert.False(going.NoHarm);
        Assert.InRange(going.RaidArrives, 0, 3650);
        Assert.InRange(going.RaidLeaves, going.RaidArrives, 3650);

        // The band goes home: no term to show, and the view says so in words.
        RaidRow raid = e.W.Wars.Ext.Raids[0];
        raid.Phase = RaidPhase.Home;
        e.W.Wars.Ext.Raids[0] = raid;
        RaidEtaView gone = WarForecasts.RaidEta(e.W, e.Bal, e.King, band)!.Value;
        Assert.True(gone.NoHarm);
        Assert.Equal("ватага ушла", gone.NoHarmRu);
        Assert.Equal("ватага ушла", gone.LabelRu);
        Assert.False(gone.InTime);
        foreach (int days in new[] { gone.RaidArrives, gone.RaidLeaves, gone.LevyDays })
        {
            Assert.InRange(days, 0, 3650);
        }
    }
}
