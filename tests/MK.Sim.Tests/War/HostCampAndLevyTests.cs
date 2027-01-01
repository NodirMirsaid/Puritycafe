using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;
using Env = MK.Sim.Tests.War.MusterOnePointTests.Env;

namespace MK.Sim.Tests.War;

/// <summary>
/// 23 §2.8, §6.3, §9 «И2»: the levy of the land answers a raid in time — the card of the county itself stands first, the
/// army acts with it, the rest follow as a «Подмога» and go home with it; the Great Army waits in its camp before it
/// marches, rests after a rout, comes back at a share, and its summer reinforcement comes once. Its first appearance
/// (1.1.867, York, 2 940 men) and the camps of its road are not changed.
/// </summary>
public class HostCampAndLevyTests
{
    private static AttackRules Atk => TestPaths.Balance.War!.Attacks;

    // ── The levy of the land ─────────────────────────────────────────────────────────────────────────────────────────────

    private static Env Raided(out ArmyId band, string county = "cty.reading", ulong seed = 867, bool player = true)
    {
        Env e = MusterOnePointTests.World867(atWar: false, seed: seed, player: player);
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        ext.StartRaid(e.W, e.Mercia, e.County(county));
        Assert.Single(e.W.Wars.Ext.Raids);
        RaidRow raid = e.W.Wars.Ext.Raids[0];
        if (player)
        {
            // The news has come: the player answers it himself. The computer answers on the day its scouts see the band.
            raid.Stage = AlertStage.Spotted;
            e.W.Wars.Ext.Raids[0] = raid;
        }

        band = raid.Army;
        return e;
    }

    private static List<ArmyUnitRow> Cards(World w, ArmyId army)
    {
        var idx = new List<int>();
        ArmyUnits.Of(w, army, idx);
        return idx.Select(i => w.Wars.Units[i]).ToList();
    }

    [Fact]
    public void LocalLevy_HomeCardFirst()
    {
        Env e = Raided(out ArmyId band);
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        CountyId reading = e.County("cty.reading");
        Assert.Equal(2, Atk.LocalLevyHomeDays);
        Assert.True(Atk.LocalLevyHomeDays < Atk.LocalLevyDaysMin);

        // The forecast of the window is the rule itself.
        LocalLevyQuote quote = Assert.NotNull(ext.LevyQuote(e.W, e.King, band));
        Assert.Equal(reading, quote.County);
        Assert.Equal(Atk.LocalLevyHomeDays, quote.FirstDays);
        Assert.Equal(e.W.Armies.Get(band).Men, quote.RaidMen);

        var cmd = new RaiseLocalLevyCommand(e.King, reading);
        Assert.Null(cmd.Validate(e.W, e.Bal));
        cmd.Apply(e.W, e.Bal);
        ArmyId levy = Assert.Single(e.W.Wars.Ext.Attack.LocalLevies).Army;
        Assert.Equal(reading, e.W.Armies.Get(levy).Location);
        List<ArmyUnitRow> cards = Cards(e.W, levy);
        Assert.True(cards.Count >= 2, "cards: " + cards.Count);
        Assert.Equal(quote.Men, cards.Sum(u => u.Men));

        // The card of the county itself stands in local_levy.home_days; the neighbours come later, by the road.
        CountyId shire = Shires.SourceOf(e.W, e.King, reading);
        GameDate first = cards.Min(u => u.ReadyOn);
        Assert.Equal(e.W.Date.AddDays(Atk.LocalLevyHomeDays), first);
        Assert.All(cards.Where(u => u.ReadyOn == first), u => Assert.Equal(shire, u.Origin));
        Assert.All(cards.Where(u => u.Origin != shire), u => Assert.True(u.ReadyOn.Days - e.W.Date.Days >= Atk.LocalLevyDaysMin, "a neighbour in " + (u.ReadyOn.Days - e.W.Date.Days) + " days"));
        Assert.Contains(cards, u => u.Origin != shire);
        Assert.Equal(0, e.W.Armies.Get(levy).Men);

        e.Sim.AdvanceDays(Atk.LocalLevyHomeDays);
        Assert.True(e.W.Armies.Contains(levy));
        Assert.True(e.W.Armies.Get(levy).Men > 0, "the home card did not stand in " + Atk.LocalLevyHomeDays + " days");
    }

    [Fact]
    public void LocalLevy_ReliefGoesHome()
    {
        Env e = Raided(out _);
        CountyId reading = e.County("cty.reading");
        new RaiseLocalLevyCommand(e.King, reading).Apply(e.W, e.Bal);
        AttackState s = e.W.Wars.Ext.Attack;
        ArmyId levy = s.LocalLevies[0].Army;
        GameDate until = s.LocalLevies[0].Until;
        int called = Cards(e.W, levy).Sum(u => u.Men);

        // With the home card come, the cards still on the road follow as a «Подмога» with a row of its own.
        for (int day = 0; day < Atk.LocalLevyHomeDays + 2 && s.LocalLevies.Count < 2; day++)
        {
            e.Sim.AdvanceDays(1);
        }

        Assert.Equal(2, s.LocalLevies.Count);
        LocalLevyRow reliefRow = s.LocalLevies.Single(r => r.Army != levy);
        ArmyId relief = reliefRow.Army;
        Assert.Equal(reading, reliefRow.County);
        Assert.Equal(until, reliefRow.Until);
        Assert.Equal(e.King, reliefRow.Owner);
        ArmyRow r = e.W.Armies.Get(relief);
        Assert.True((r.Flags & ArmyFlags.Relief) != 0);
        Assert.Equal(levy, r.OrderArmy);
        Assert.True(s.IsLocalLevy(relief) && e.W.Wars.Ext.IsAutonomous(relief));
        Assert.Equal(0, ArmyUnits.PendingMen(e.W, levy, -1));
        Assert.True(ArmyUnits.PendingMen(e.W, relief, -1) > 0);
        Assert.Equal(called, e.W.Armies.Get(levy).Men + ArmyUnits.PendingMen(e.W, levy, -1) + e.W.Armies.Get(relief).Men + ArmyUnits.PendingMen(e.W, relief, -1));

        // The threat passes or the term ends: both go home, nobody is left standing as an army without a home.
        for (int day = 0; day < 200 && s.LocalLevies.Count > 0; day++)
        {
            e.Sim.AdvanceDays(1);
        }

        Assert.Empty(s.LocalLevies);
        Assert.False(e.W.Armies.Contains(levy) && e.W.Armies.Get(levy).Owner == e.King && e.W.Armies.Get(levy).LevyMen > 0);
        Assert.DoesNotContain(e.Armies(e.King), id => (e.W.Armies.Get(id).Flags & ArmyFlags.Relief) != 0);
        Assert.DoesNotContain(e.Armies(e.King), id => Shires.IsBannerArmy(e.W, id));
        foreach (ArmyUnitRow u in e.W.Wars.Units)
        {
            Assert.False(u.Pool == UnitClass.Levy && e.W.Armies.Contains(u.Army) && e.W.Armies.Get(u.Army).Owner == e.King, "a levy card of the king is still in the field");
        }
    }

    [Fact]
    public void Ai_LocalLevy_ActsWithHomeCard()
    {
        // The king is the computer's here: it answers the raid by command 37 and its levy acts as soon as the home card
        // stands, while the neighbours are still on the road.
        Env e = Raided(out ArmyId band, player: false);
        AttackState s = e.W.Wars.Ext.Attack;

        // A band the levy of the land can meet: the computer answers when it has local_levy.ai_min_ratio men to its one.
        // It is weaker than the card of the county alone, so that card goes for it at once.
        Battles.TakeLosses(e.W, e.Rules, band, Fx.FromRatio(95, 100), false);
        Assert.InRange(e.W.Armies.Get(band).Men, 40, 120);
        bool raised = false;
        bool acted = false;
        int actedDay = -1;
        int raisedDay = 0;
        string trace = "";
        for (int day = 1; day <= 90 && !acted; day++)
        {
            e.Sim.AdvanceDays(1);
            foreach (LocalLevyRow row in s.LocalLevies)
            {
                if (row.Owner != e.King || !e.W.Armies.Contains(row.Army))
                {
                    continue;
                }

                raisedDay = raised ? raisedDay : day;
                raised = true;
                ArmyRow a = e.W.Armies.Get(row.Army);
                trace += " d" + day + ":" + a.Men + "/" + ArmyUnits.PendingMen(e.W, row.Army, -1) + "/" + a.State + "/" + a.Order + "/" + a.Flags + "/busy" + (a.BusyUntil.Days - e.W.Date.Days);
                bool onRoad = s.LocalLevies.Any(o => o.Owner == e.King && e.W.Armies.Contains(o.Army) && ArmyUnits.PendingMen(e.W, o.Army, -1) > 0);
                if (a.Men > 0 && a.State != ArmyState.Mustering && onRoad && (a.Order != ArmyOrder.None || a.State == ArmyState.Fighting || !a.NextCounty.IsNone))
                {
                    acted = true;
                    actedDay = day;
                }
            }
        }

        Assert.True(raised, "the computer did not raise the levy of the land");
        Assert.True(acted, "the levy waited for its last card");
        Assert.True(actedDay - raisedDay <= Atk.LocalLevyHomeDays + 1, "raised on day " + raisedDay + ", acted on day " + actedDay + trace);
        GC.KeepAlive(band);
    }

    [Fact]
    public void LocalLevy_ReadyBeforeRaidHarm()
    {
        // 64 seeds: a band of Mercia goes for a county of Wessex; the player answers by command 37 on the day the news
        // comes. In at least 80 % of the answers men of the levy stand in the county before the first harm.
        int raisedAll = 0;
        int ready = 0;
        int harmed = 0;
        for (ulong seed = 42; seed < 42 + 64; seed++)
        {
            Env e = MusterOnePointTests.World867(atWar: false, seed: seed);
            WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
            var domain = new List<CountyId>();
            Mobilization.DomainCounties(e.W, e.King, domain);
            CountyId target = domain[(int)(seed % (ulong)domain.Count)];
            ext.StartRaid(e.W, e.Mercia, target);
            if (e.W.Wars.Ext.Raids.Count == 0)
            {
                continue;
            }

            ArmyId band = e.W.Wars.Ext.Raids[0].Army;
            ArmyId levy = ArmyId.None;
            bool stood = false;
            bool harm = false;
            for (int day = 0; day < 120 && !harm; day++)
            {
                int i = e.W.Wars.Ext.RaidIndex(band);
                if (i < 0)
                {
                    break;
                }

                RaidRow r = e.W.Wars.Ext.Raids[i];
                if (levy.IsNone && r.Stage >= AlertStage.Rumor)
                {
                    var cmd = new RaiseLocalLevyCommand(e.King, r.Target);
                    if (cmd.Validate(e.W, e.Bal) == null)
                    {
                        cmd.Apply(e.W, e.Bal);
                        levy = e.W.Wars.Ext.Attack.LocalLevies[^1].Army;
                    }
                }

                int events = e.W.Wars.Log.Events.Count;
                e.Sim.AdvanceDays(1);
                for (int k = events; k < e.W.Wars.Log.Events.Count; k++)
                {
                    WarEvent ev = e.W.Wars.Log.Events[k];
                    harm |= ev.Kind == WarEventKind.RaidPillaged && ev.B == e.King;
                }

                // Men of the levy stood before the harm of this day: they were counted in on an earlier one, or the levy
                // already fought the band off.
                if (!harm && !levy.IsNone && e.W.Armies.Contains(levy) && e.W.Armies.Get(levy).Men > 0)
                {
                    stood = true;
                }
            }

            if (levy.IsNone)
            {
                continue;
            }

            raisedAll++;
            if (harm)
            {
                harmed++;
                ready += stood ? 1 : 0;
            }
            else
            {
                ready++; // no harm came at all: the levy was in time
            }
        }

        Console.WriteLine("local-levy: raised in " + raisedAll + " of 64 seeds, stood before the first harm in " + ready + ", harm came in " + harmed);
        Assert.True(raisedAll >= 48, "the levy was raised in " + raisedAll + " of 64 seeds only");
        Assert.True(ready * 100 >= raisedAll * 80, ready + " of " + raisedAll + " levies stood before the first harm (harm came in " + harmed + ")");
    }

    [Fact]
    public void Corridor_WarPlayer()
    {
        // 23 §6.6: rows 1–10, 15 and 19–23 have a corridor in balance/corridors.yaml → war_player, written from the
        // measurement of `mk-sim forces` on 64 seeds; the measurement lies in it. A corridor that is not the
        // specification's is marked as proposed (the reason stands beside it in the file).
        BalanceCorridors c = BalanceCorridors.LoadDirectory(TestPaths.BalanceDir);
        Assert.NotEmpty(c.WarPlayer);
        foreach (int row in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 15, 19, 20, 21, 22, 23 })
        {
            Assert.Contains(c.WarPlayer, r => r.Row == row);
        }

        foreach (WarPlayerCorridor r in c.WarPlayer)
        {
            Assert.True(r.Range.Compare(r.Measured) == 0, "row " + r.Row + " " + r.Key + ": measured " + r.Measured.ToString(2) + " is outside " + r.Range);
            Assert.Same(r, c.WarPlayerRow(r.Key));
        }

        // The goals of the package, by the measurement: the player who calls is not weaker than the enemy in the first
        // battle, his levy of the land is in time, his called army is not late, and the lazy one does not lose every war.
        Assert.True(c.WarPlayerRow("first_battle_power_all")!.Measured >= Fx.One);
        Assert.True(c.WarPlayerRow("levy_ready_before_harm_all_pct")!.Measured >= Fx.FromInt(80));
        Assert.True(c.WarPlayerRow("no_army_at_first_harm_all_pct")!.Measured <= Fx.FromInt(10));
        Assert.True(c.WarPlayerRow("wars_lost_lazy")!.Measured < Fx.One);
        Assert.True(c.WarPlayerRow("wars_lost_lazy")!.Measured * 2 >= c.WarPlayerRow("wars_lost_all")!.Measured * 3);
        Assert.True(c.WarPlayerRow("wars_lost_none")!.Measured > c.WarPlayerRow("wars_lost_all")!.Measured);
        Assert.True(c.WarPlayerRow("hunger_at_muster_all")!.Measured * 20 <= Fx.One); // one game in twenty at most: a Подмога does not renew the own food

        // The loader is strict about the rows.
        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, BalanceCorridors.FileName));
        Assert.ThrowsAny<Exception>(() => BalanceCorridors.Parse(yaml.Replace("key: wars_lost_lazy, min:", "key: wars_lost_lazy, mim: 1, min:", StringComparison.Ordinal), "corridors.yaml"));
        Assert.ThrowsAny<Exception>(() => BalanceCorridors.Parse(yaml.Replace("key: wars_lost_lazy", "key: wars_lost_all", StringComparison.Ordinal), "corridors.yaml"));
    }

    // ── The Great Army ───────────────────────────────────────────────────────────────────────────────────────────────────

    private static int FullMen() => Atk.HostCards.Sum(c => c.Men * Math.Max(1, c.Count));

    // A world without a player, advanced to the day the Great Army has declared its first campaign.
    private static Env Campaign(out WarEvent declared, ulong seed = 867)
    {
        Env e = MusterOnePointTests.World867(atWar: false, seed: seed, player: false);
        declared = default;
        for (int day = 0; day < 500; day++)
        {
            int events = e.W.Wars.Log.Events.Count;
            e.Sim.AdvanceDays(1);
            for (int k = events; k < e.W.Wars.Log.Events.Count; k++)
            {
                if (e.W.Wars.Log.Events[k].Kind == WarEventKind.HostTarget)
                {
                    declared = e.W.Wars.Log.Events[k];
                    return e;
                }
            }
        }

        Assert.Fail("the Great Army declared no campaign in 500 days");
        return e;
    }

    [Fact]
    public void GreatHost_FirstFormation_Unchanged()
    {
        foreach (HistoryMode mode in new[] { HistoryMode.Free, HistoryMode.Chronicle })
        {
            Env e = MusterOnePointTests.World867(atWar: false, player: false, mode: mode);
            HostRow h = e.W.Wars.Ext.Attack.Host;
            Assert.Equal(GameDate.FromYmd(867, 1, 1), e.W.Date);
            Assert.True(h.Formed);
            ArmyRow a = e.W.Armies.Get(h.Army);
            Assert.Equal(e.County("cty.york"), a.Location);
            Assert.Equal(2940, a.Men);
            Assert.Equal(2940, FullMen());
            Assert.Equal(HostLeaderTests.Ch(e.W, "ch.imar"), h.Leader);
            Assert.Equal(0, h.MarchOn.Days);
            Assert.Equal(0, h.ReturnsOn.Days);
            Assert.Equal(0, h.CardStep);
            List<ArmyUnitRow> cards = Cards(e.W, h.Army);
            Assert.Equal(11, cards.Count);
            Assert.Equal(new[] { 120, 120, 300, 300, 300, 300, 300, 300, 300, 300, 300 }, cards.Select(u => u.Men).OrderBy(m => m).ToArray());
            Assert.All(cards, u => Assert.True(u.Arrived));
        }
    }

    [Fact]
    public void GreatHost_Nodes_StillVisited()
    {
        // The camps of the road are the chronicle's, as they were.
        var expected = new (int From, int Until, string County)[]
        {
            (867, 867, "cty.york"), (868, 868, "cty.nottingham"), (869, 870, "cty.thetford"), (870, 871, "cty.reading"), (871, 872, "cty.london"),
            (872, 873, "cty.lincoln"), (873, 874, "cty.tamworth"), (876, 876, "cty.dorchester"), (877, 877, "cty.exeter"), (878, 878, "cty.wilton"),
            (879, 879, "cty.worcester"), (880, 880, "cty.thetford"),
        };
        Assert.Equal(expected.Length, Atk.Nodes.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], (Atk.Nodes[i].From, Atk.Nodes[i].Until, Atk.Nodes[i].County));
        }

        // And the host still walks it: in «Летопись» it stands at York in 867 in every seed, and in the camps of
        // 868–871 (Nottingham, Thetford, Reading) in their years in most seeds — the wait in the camp and the rest after a
        // rout do not keep it at home.
        const int Seeds = 6;
        int york = 0;
        int later = 0;
        for (ulong seed = 42; seed < 42 + Seeds; seed++)
        {
            Env e = MusterOnePointTests.World867(atWar: false, seed: seed, player: false, mode: HistoryMode.Chronicle);
            var seen = new bool[4];
            GameDate until = GameDate.FromYmd(872, 1, 1);
            while (e.W.Date < until)
            {
                HostRow h = e.W.Wars.Ext.Attack.Host;
                if (h.Formed && e.W.Armies.Contains(h.Army))
                {
                    CountyId at = e.W.Armies.Get(h.Army).Location;
                    for (int n = 0; n < 4; n++)
                    {
                        seen[n] |= e.W.Date.Year >= expected[n].From && e.W.Date.Year <= expected[n].Until && at == e.County(expected[n].County);
                    }
                }

                e.Sim.AdvanceDays(1);
            }

            york += seen[0] ? 1 : 0;
            later += (seen[1] ? 1 : 0) + (seen[2] ? 1 : 0) + (seen[3] ? 1 : 0);
        }

        Console.WriteLine("host-nodes: York in " + york + " of " + Seeds + " seeds; later camps " + later + " of " + (3 * Seeds));
        Assert.Equal(Seeds, york);
        Assert.True(later * 2 >= 3 * Seeds, "the camps of 868–871 were stood in " + later + " times of " + (3 * Seeds));
    }

    [Fact]
    public void Host_WaitsBeforeMarch()
    {
        Env e = Campaign(out WarEvent declared);
        HostRow h = e.W.Wars.Ext.Attack.Host;
        Assert.Equal(20, Atk.HostMarchAfterDays);
        Assert.Equal(declared.Date.AddDays(Atk.HostMarchAfterDays), h.MarchOn);
        Assert.False(h.War.IsNone);
        ArmyId army = h.Army;
        CountyId camp = e.W.Armies.Get(army).Location;
        int men = e.W.Armies.Get(army).Men;
        int waited = 0;
        while (e.W.Date < h.MarchOn.AddDays(-1))
        {
            ArmyRow a = e.W.Armies.Get(army);
            if (a.State == ArmyState.Fighting || a.State == ArmyState.Retreating)
            {
                break; // attacked in its camp: it defends itself as any army
            }

            Assert.Equal(camp, a.Location);
            Assert.True(a.NextCounty.IsNone, "the host left its camp on " + e.W.Date);
            Assert.Equal(ArmyOrder.None, a.Order);
            waited++;
            e.Sim.AdvanceDays(1);
            Assert.True(e.W.Armies.Contains(army));
        }

        Assert.True(waited >= Atk.HostMarchAfterDays - 2, "the host waited " + waited + " days");

        // No foragers went out of the camp meanwhile.
        foreach (WarEvent ev in e.W.Wars.Log.Events)
        {
            Assert.False(ev.Kind == WarEventKind.RaidStarted && ev.A == h.Leader && ev.Date >= declared.Date && ev.Date < h.MarchOn, "foragers left the camp on " + ev.Date);
        }

        Assert.True(e.W.Armies.Get(army).Men >= men, "the host lost men standing in its camp");
    }

    [Fact]
    public void Host_MarchesOnMarchOnDay()
    {
        Env e = Campaign(out WarEvent declared);
        GameDate marchOn = e.W.Wars.Ext.Attack.Host.MarchOn;
        ArmyId army = e.W.Wars.Ext.Attack.Host.Army;
        Assert.NotEqual(1, marchOn.Day); // not the day of the monthly step: the order is given by the daily check
        e.Sim.AdvanceTo(marchOn.AddDays(-1));
        ArmyRow before = e.W.Armies.Get(army);
        Assert.Equal(ArmyOrder.None, before.Order);
        Assert.True(before.NextCounty.IsNone);
        Assert.True(GreatHostCampaigning(e), "the war of the host ended before its march");

        e.Sim.AdvanceDays(1);
        Assert.Equal(marchOn, e.W.Date);
        ArmyRow after = e.W.Armies.Get(army);
        Assert.True(after.Order != ArmyOrder.None || !after.NextCounty.IsNone || after.State == ArmyState.Sieging, "the host gave no order on " + marchOn + " (declared " + declared.Date + ")");
    }

    private static bool GreatHostCampaigning(Env e)
    {
        HostRow h = e.W.Wars.Ext.Attack.Host;
        return h.Formed && !h.War.IsNone && e.W.Wars.Wars.Contains(h.War);
    }

    [Fact]
    public void Host_CanBeAttackedInCamp()
    {
        Env e = Campaign(out WarEvent declared);
        HostRow h = e.W.Wars.Ext.Attack.Host;
        ArmyId army = h.Army;
        CountyId camp = e.W.Armies.Get(army).Location;
        int men = e.W.Armies.Get(army).Men;
        Assert.True(e.W.Date < h.MarchOn);

        // The prey comes to the camp with three men to one: the battle is joined there, before the day of the march.
        var row = new ArmyRow { Owner = h.Target, Location = camp, Supply = Fx16.One, LevyMen = men * 3, ArrivedOn = e.W.Date, ReadyOn = e.W.Date, BusyUntil = e.W.Date, WaypointIndex = 4 };
        row.RecountMen();
        ArmyId foe = e.W.Armies.Create(row);
        ArmyUnits.Reconcile(e.W, e.Rules, foe);
        ArmyAi.Order(ref e.W.Armies.Get(foe), ArmyOrder.Attack, camp, army);
        bool battle = false;
        for (int day = 0; day < Atk.HostMarchAfterDays - 2 && !battle && e.W.Date < h.MarchOn; day++)
        {
            int events = e.W.Wars.Log.Events.Count;
            e.Sim.AdvanceDays(1);
            for (int k = events; k < e.W.Wars.Log.Events.Count; k++)
            {
                WarEvent ev = e.W.Wars.Log.Events[k];
                battle |= ev.Kind == WarEventKind.Battle && ev.County == camp && ev.Date < h.MarchOn;
            }

            battle |= e.W.Armies.Contains(army) && e.W.Armies.Get(army).State == ArmyState.Fighting;
            battle |= !e.W.Armies.Contains(army) || e.W.Armies.Get(army).Men < men;
        }

        Assert.True(battle, "the host in its camp could not be attacked before " + h.MarchOn + " (declared " + declared.Date + ")");
    }

    // The army of the host is cut down to the last man, as a battle lost outright leaves it.
    private static GameDate Rout(Env e)
    {
        HostRow h = e.W.Wars.Ext.Attack.Host;
        Assert.True(h.Formed && e.W.Armies.Contains(h.Army));
        Battles.TakeLosses(e.W, e.Rules, h.Army, Fx.One, false);
        if (e.W.Armies.Contains(h.Army))
        {
            Mobilization.Disband(e.W, h.Army);
        }

        // The loss is seen by the daily step of the next day.
        e.Sim.AdvanceDays(1);
        return e.W.Date;
    }

    [Fact]
    public void Host_RestsAfterRout()
    {
        Env e = MusterOnePointTests.World867(atWar: false, player: false);
        Assert.Equal(90, Atk.HostRestDays);
        GameDate lost = Rout(e);
        HostRow h = e.W.Wars.Ext.Attack.Host;
        Assert.False(h.Formed);
        Assert.Equal(lost.AddDays(Atk.HostRestDays), h.ReturnsOn);
        Assert.Equal(0, h.MarchOn.Days);

        // It is not on the map until its day — the monthly steps in between do not bring it back.
        while (e.W.Date < h.ReturnsOn.AddDays(-1))
        {
            e.Sim.AdvanceDays(1);
            HostRow now = e.W.Wars.Ext.Attack.Host;
            Assert.False(now.Formed, "the host is back on " + e.W.Date + ", before " + h.ReturnsOn);
            Assert.True(now.Army.IsNone || !e.W.Armies.Contains(now.Army));
            Assert.Equal(-1, Mobilization.ThreatDays(e.W, e.Rules, e.Mercia));
        }

        // On its day it is back, by the daily check — not at the next monthly step.
        Assert.NotEqual(1, h.ReturnsOn.Day);
        e.Sim.AdvanceDays(1);
        Assert.Equal(h.ReturnsOn, e.W.Date);
        HostRow back = e.W.Wars.Ext.Attack.Host;
        Assert.True(back.Formed && e.W.Armies.Contains(back.Army));
        Assert.Equal(0, back.ReturnsOn.Days);
    }

    [Fact]
    public void Host_ReturnsAtShare()
    {
        Env e = MusterOnePointTests.World867(atWar: false, player: false);
        Assert.Equal(Fx.FromRatio(80, 100), Atk.HostReturnShare);
        Rout(e);
        GameDate returns = e.W.Wars.Ext.Attack.Host.ReturnsOn;
        e.Sim.AdvanceTo(returns);
        HostRow back = e.W.Wars.Ext.Attack.Host;
        Assert.True(back.Formed);

        // Every card of the composition comes with the share of its men: 2 352 of 2 940.
        int expected = Atk.HostCards.Sum(c => Math.Max(1, c.Count) * (Atk.HostReturnShare * c.Men).FloorToInt());
        Assert.Equal(2352, expected);
        Assert.Equal(expected, e.W.Armies.Get(back.Army).Men);
        List<ArmyUnitRow> cards = Cards(e.W, back.Army);
        Assert.Equal(11, cards.Count);
        Assert.Equal(new[] { 96, 96, 240, 240, 240, 240, 240, 240, 240, 240, 240 }, cards.Select(u => u.Men).OrderBy(m => m).ToArray());

        // The rule reads great_host.return_share and rest_days.
        BalanceTables other = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        other.War!.Attacks.HostReturnShare = Fx.FromRatio(50, 100);
        other.War!.Attacks.HostRestDays = 40;
        Env o = MusterOnePointTests.World867(atWar: false, balance: other, player: false);
        GameDate lost = Rout(o);
        Assert.Equal(lost.AddDays(40), o.W.Wars.Ext.Attack.Host.ReturnsOn);
        o.Sim.AdvanceTo(lost.AddDays(40));
        Assert.True(o.W.Wars.Ext.Attack.Host.Formed);
        Assert.Equal(1470, o.W.Armies.Get(o.W.Wars.Ext.Attack.Host.Army).Men);
    }

    [Fact]
    public void Host_RestSurvivesLeaderDeath()
    {
        Env e = MusterOnePointTests.World867(atWar: false, player: false);
        Rout(e);
        HostRow h = e.W.Wars.Ext.Attack.Host;
        CharacterId ivar = h.Leader;
        GameDate returns = h.ReturnsOn;
        e.Sim.AdvanceDays(10);
        LifeRules.Kill(e.W, ivar, e.W.Date, LifeEventKind.Death, null);

        // The next leader takes the host with its rest: it is not formed anew on the next monthly step.
        bool changed = false;
        while (e.W.Date < returns)
        {
            e.Sim.AdvanceDays(1);
            HostRow now = e.W.Wars.Ext.Attack.Host;
            changed |= !now.Leader.IsNone && now.Leader != ivar;
            if (e.W.Date < returns)
            {
                Assert.False(now.Formed, "the host of the new leader is on the map on " + e.W.Date + ", before " + returns);
                Assert.True(now.ReturnsOn == returns || now.Leader.IsNone, "the day of return was lost with the leader: " + now.ReturnsOn);
            }
        }

        Assert.True(changed, "no leader took the host");

        // After its day it comes back — under the new leader, and at the share.
        e.Sim.AdvanceDays(32);
        HostRow back = e.W.Wars.Ext.Attack.Host;
        Assert.True(back.Formed && e.W.Armies.Contains(back.Army));
        Assert.NotEqual(ivar, back.Leader);
        Assert.True(e.W.Armies.Get(back.Army).Men <= (Atk.HostReturnShare * FullMen()).FloorToInt() * 110 / 100, "men: " + e.W.Armies.Get(back.Army).Men);
    }

    [Fact]
    public void Host_LeftWithoutLeader_RestsLikeARout()
    {
        // 23 §6.3 п. 2 и 4: the leader is taken and nobody is free to take the host whole for a month — what is left of it
        // scatters. That is a loss like a rout: the next leader does not get the whole host at the next monthly step.
        Env e = MusterOnePointTests.World867(atWar: false, player: false);
        WarExt ext = e.Sim.Warfare!.Ext(e.W);
        ArmyId army = e.W.Wars.Ext.Attack.Host.Army;
        Battles.TakeLosses(e.W, e.Rules, army, Fx.FromRatio(70, 100), false);
        int left = e.W.Armies.Get(army).Men;
        Assert.InRange(left, 1, 999);

        var taken = new List<CharacterId>();
        for (int guard = 0; guard < 30 && !ext.FindHostLeader(e.W).IsNone; guard++)
        {
            CharacterId l = ext.FindHostLeader(e.W);
            Battles.Capture(e.W, e.Rules, WarId.None, l, e.Mercia);
            taken.Add(l);
        }

        Assert.True(ext.FindHostLeader(e.W).IsNone, "a leader of the host is still free");
        Assert.NotEmpty(taken);

        // The monthly step finds the host without a leader: the rest of it goes home, and the day of return is set.
        GameDate scattered = default;
        for (int day = 0; day < 35 && scattered.Days == 0; day++)
        {
            e.Sim.AdvanceDays(1);
            HostRow now = e.W.Wars.Ext.Attack.Host;
            if (!now.Formed)
            {
                scattered = e.W.Date;
                Assert.False(e.W.Armies.Contains(army));
                Assert.Equal(scattered.AddDays(Atk.HostRestDays), now.ReturnsOn);
            }
            else
            {
                Assert.True(e.W.Armies.Get(now.Army).Men <= left, "the host grew without a leader");
            }
        }

        Assert.True(scattered.Days > 0, "the host without a leader stood for 35 days");
        GameDate returns = scattered.AddDays(Atk.HostRestDays);

        // The leaders are free again the next day: the host is theirs, but not before its day and not whole.
        foreach (CharacterId l in taken)
        {
            int i = e.W.Wars.PrisonerIndex(l);
            if (i >= 0)
            {
                e.W.Wars.Prisoners.RemoveAt(i);
            }

            e.W.Characters.Get(l).Flags &= ~CharacterFlags.Prisoner;
        }

        while (e.W.Date < returns.AddDays(-1))
        {
            e.Sim.AdvanceDays(1);
            HostRow now = e.W.Wars.Ext.Attack.Host;
            Assert.False(now.Formed, "the host is back on " + e.W.Date + ", before " + returns + " (left without a leader on " + scattered + ")");
            Assert.True(now.ReturnsOn == returns || now.Leader.IsNone, "the day of return was lost: " + now.ReturnsOn);
        }

        e.Sim.AdvanceDays(32);
        HostRow back = e.W.Wars.Ext.Attack.Host;
        Assert.True(back.Formed && e.W.Armies.Contains(back.Army), "the host did not come back after its rest");
        int share = Atk.HostCards.Sum(c => Math.Max(1, c.Count) * (Atk.HostReturnShare * c.Men).FloorToInt());
        Assert.True(e.W.Armies.Get(back.Army).Men <= share * 110 / 100, "men: " + e.W.Armies.Get(back.Army).Men + ", the share is " + share);
    }

    // The cards of the summer army of 871 (the step of 871-04-15): five ship crews of 300.
    private static int SummerMen()
    {
        HostLeaderStep step = Atk.HostLeaders.Single(s => s.Cards.Count > 0);
        Assert.Equal(GameDate.FromYmd(871, 4, 15), step.From);
        return step.Cards.Sum(c => c.Men * Math.Max(1, c.Count));
    }

    [Fact]
    public void Host_SummerArmyOnce()
    {
        Assert.True(Atk.HostCardsOnce);
        Assert.Equal(1500, SummerMen());
        int Replay(BalanceTables bal, out int first, out int cardStep)
        {
            Env e = MusterOnePointTests.World867(atWar: false, balance: bal, player: false, mode: HistoryMode.Chronicle);
            WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
            AttackState s = e.W.Wars.Ext.Attack;

            // The day of the summer army: the steps of the schedule up to it are applied, its cards come.
            e.W.Date = GameDate.FromYmd(871, 4, 15);
            int before = e.W.Armies.Get(s.Host.Army).Men;
            ext.HostSchedule(e.W);
            first = e.W.Armies.Get(s.Host.Army).Men;
            int steps = s.Host.Step;
            cardStep = s.Host.CardStep;
            Assert.True(first > before - 240 + SummerMen() - 1, "the summer army did not come: " + before + " → " + first);

            // The schedule is replayed from its start, as it is when the host is formed anew or changes hands.
            s.Host.Step = 0;
            ext.HostSchedule(e.W);
            Assert.Equal(steps, s.Host.Step);
            return e.W.Armies.Get(s.Host.Army).Men;
        }

        int again = Replay(TestPaths.Balance, out int once, out int step);
        Assert.Equal(once, again);
        Assert.Equal(Atk.HostLeaders.FindIndex(s => s.Cards.Count > 0) + 1, step);

        // Without the rule the same replay brings the summer army a second time.
        BalanceTables old = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        old.War!.Attacks.HostCardsOnce = false;
        int twice = Replay(old, out int oldOnce, out _);
        Assert.Equal(once, oldOnce);
        Assert.Equal(oldOnce + SummerMen(), twice);
    }

    [Fact]
    public void Host_SummerArmyOnce_AfterLeaderChange()
    {
        Env e = MusterOnePointTests.World867(atWar: false, player: false, mode: HistoryMode.Chronicle);
        WarExt ext = WarExt.Of(e.W, e.Bal, e.Rules);
        AttackState s = e.W.Wars.Ext.Attack;
        e.W.Date = GameDate.FromYmd(871, 4, 15);
        ext.HostSchedule(e.W);
        int cardStep = s.Host.CardStep;
        Assert.True(cardStep > 0);
        CharacterId halfdan = s.Host.Leader;
        Assert.Equal(HostLeaderTests.Ch(e.W, "ch.halfdan"), halfdan);

        // The host is routed and its leader dies: the next leader forms it anew after the rest — without the summer army.
        Rout(e);
        GameDate returns = s.Host.ReturnsOn;
        LifeRules.Kill(e.W, halfdan, e.W.Date, LifeEventKind.Death, null);
        e.Sim.AdvanceTo(returns.AddDays(32));
        HostRow back = s.Host;
        Assert.True(back.Formed && e.W.Armies.Contains(back.Army), "the host did not come back");
        Assert.NotEqual(halfdan, back.Leader);
        Assert.Equal(cardStep, back.CardStep);
        Assert.True(back.Step >= cardStep, "the schedule was not replayed: step " + back.Step);
        int men = e.W.Armies.Get(back.Army).Men;
        Assert.True(men <= FullMen(), "the summer army came a second time: " + men + " men");
        Assert.True(Cards(e.W, back.Army).Count <= 11, "cards: " + Cards(e.W, back.Army).Count);
    }
}
