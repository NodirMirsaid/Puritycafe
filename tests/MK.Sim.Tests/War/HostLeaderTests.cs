using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §4.6, §14 «HostLeaderTests»: the Great Army stands at York on day 0 in every mode, its leaders follow the schedule
/// of balance/attacks.yaml (ASC 867–875), Ivar leaves the map in 870-04, and the leaders' <c>Location</c> walks with the host.
/// </summary>
public class HostLeaderTests
{
    private static Simulation Sim(ulong seed, HistoryMode mode, out World w)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = mode }, lw.Life));
        w = sim.World;
        return sim;
    }

    internal static CharacterId Ch(World w, string id)
    {
        ulong key = Fnv1a64.Hash(id);
        foreach (CharacterId c in w.Characters)
        {
            if (w.Characters.Get(c).ContentKey == key)
            {
                return c;
            }
        }

        return CharacterId.None;
    }

    private static bool OnAnyArmy(World w, CharacterId c)
    {
        foreach (ArmyId id in w.Armies)
        {
            if (w.Armies.Get(id).Carries(c))
            {
                return true;
            }
        }

        return false;
    }

    private static string Others(World w, CharacterId c, ArmyId host)
    {
        string r = "";
        foreach (ArmyId id in w.Armies)
        {
            if (id != host && w.Armies.Get(id).Carries(c))
            {
                r += id + "@" + w.Armies.Get(id).Location + " cmd " + (w.Armies.Get(id).Commander == c) + ";";
            }
        }

        return r;
    }

    [Theory]
    [InlineData(HistoryMode.Free)]
    [InlineData(HistoryMode.Chronicle)]
    public void Day0_HostAtYork_LeadersStandWithIt(HistoryMode mode)
    {
        Simulation sim = Sim(867, mode, out World w);
        HostRow h = w.Wars.Ext.Attack.Host;
        Assert.True(sim.Warfare!.Ext(w).HostActive(w));
        Assert.True(h.Formed);
        Assert.Equal(1, h.Step); // the first step (867-01-01) is applied on day 0
        ArmyRow a = w.Armies.Get(h.Army);
        CountyId york = Rivers.Resolve(w, "cty.york");
        Assert.Equal(york, a.Location);
        Assert.Equal(Ch(w, "ch.imar"), a.Commander);
        foreach (string id in new[] { "ch.imar", "ch.halfdan", "ch.ubba" })
        {
            Assert.Equal(york, w.Characters.Get(Ch(w, id)).Location);
        }
    }

    [Theory]
    [InlineData(867UL)]
    [InlineData(868UL)]
    [InlineData(869UL)]
    public void Schedule_IvarLeaves_In870_04_AndHalfdanLeads(ulong seed)
    {
        Simulation sim = Sim(seed, HistoryMode.Chronicle, out World w);
        CharacterId imar = Ch(w, "ch.imar");
        CharacterId halfdan = Ch(w, "ch.halfdan");
        sim.AdvanceTo(GameDate.FromYmd(870, 3, 30));
        Assert.True(w.Wars.Ext.Attack.Host.Step <= 1, "the 870-04 step is applied early");
        WarRules rules = sim.Balance.War!;
        var ivarsMen = new List<int>();
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            if (u.Leader == imar && rules.Catalog.Kind(u.Kind)?.Id == "u.retinue")
            {
                ivarsMen.Add(u.Id);
            }
        }

        sim.AdvanceTo(GameDate.FromYmd(870, 4, 3));
        HostRow h = w.Wars.Ext.Attack.Host;
        Assert.True(h.Step >= 2, "the 870-04 step is not applied");

        // Ivar is gone (ASC 870–871 no longer name him in the south; Dublin, AU 871): off every army and off the map.
        Assert.False(OnAnyArmy(w, imar), "Ivar on an army: " + Others(w, imar, h.Army) + " host " + h.Army + " formed " + h.Formed + " prisoner " + w.Wars.PrisonerIndex(imar));
        Assert.True(w.Characters.Get(imar).Location.IsNone);
        if (h.Formed)
        {
            ArmyRow a = w.Armies.Get(h.Army);
            Assert.NotEqual(imar, a.Owner);
            Assert.NotEqual(imar, a.Commander);
            if (WarQueries.IsLiving(w, halfdan) && WarQueries.IsFitForWar(w, halfdan, 16) && w.Wars.PrisonerIndex(halfdan) < 0)
            {
                Assert.Equal(halfdan, a.Owner);
            }
        }

        // H11, H12: his own following leaves with him — no «ближняя дружина» without a leader stays in the host to fight at
        // Reading and Ashdown in his stead — and the step's news (src.au, Dumbarton 870) is in the war log.
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            Assert.DoesNotContain(u.Id, ivarsMen);
        }

        Assert.Contains(w.Wars.Log.Events, e => e.Kind == WarEventKind.HostLeaderLeft && e.A == imar);
        Assert.Contains("Дун-Бретан", rules.Attacks.HostLeaders[1].NoteRu + rules.Attacks.HostLeaders[0].NoteRu + (rules.Attacks.HostLeaders.Count > 2 ? rules.Attacks.HostLeaders[2].NoteRu : string.Empty));

        // Ivar never stands with the host after he left (never at Ashdown, 871).
        for (GameDate d = GameDate.FromYmd(870, 4, 4); d <= GameDate.FromYmd(871, 2, 1); d = d.AddDays(1))
        {
            sim.AdvanceTo(d);
            Assert.False(OnAnyArmy(w, imar), "Ivar on an army on " + d + ": " + Others(w, imar, ArmyId.None) + " host " + w.Wars.Ext.Attack.Host.Army + " loc " + w.Characters.Get(imar).Location);
        }
    }

    [Fact]
    public void Schedule_BagsecgJoins_In870_10_AndGuthrumLeads_In875()
    {
        Simulation sim = Sim(868, HistoryMode.Chronicle, out World w);
        sim.AdvanceTo(GameDate.FromYmd(870, 10, 3));
        Assert.True(w.Wars.Ext.Attack.Host.Step >= 3);
        HostRow h = w.Wars.Ext.Attack.Host;
        CharacterId bagsecg = Ch(w, "ch.bagsecg");
        if (h.Formed && WarQueries.IsLiving(w, bagsecg))
        {
            CharacterId co = sim.Warfare!.Ext(w).HostCoLeader(w, h.Army);
            Assert.True(co == bagsecg || w.Armies.Get(h.Army).Owner == bagsecg);
        }

        sim.AdvanceTo(GameDate.FromYmd(875, 1, 3));
        Assert.Equal(5, w.Wars.Ext.Attack.Host.Step);
        Assert.False(OnAnyArmy(w, Ch(w, "ch.halfdan")));
    }

    [Fact]
    public void Leaders_Location_WalksWithTheHost()
    {
        Simulation sim = Sim(867, HistoryMode.Chronicle, out World w);
        int moved = 0;
        CountyId last = CountyId.None;
        for (int d = 0; d < 540; d++)
        {
            sim.AdvanceDays(1);
            HostRow h = w.Wars.Ext.Attack.Host;
            if (!h.Formed || !w.Armies.Contains(h.Army))
            {
                continue;
            }

            ArmyRow a = w.Armies.Get(h.Army);
            moved += !last.IsNone && last != a.Location ? 1 : 0;
            last = a.Location;
            for (int i = -1; i < 3; i++)
            {
                CharacterId c = i < 0 ? a.Commander : a.GetNoble(i);
                if (c.IsNone || !WarQueries.IsLiving(w, c) || w.Wars.PrisonerIndex(c) >= 0)
                {
                    continue;
                }

                Assert.True(a.Location == w.Characters.Get(c).Location, $"{w.Date} slot {i} {c} state {a.State} army {a.Location} man {w.Characters.Get(c).Location} carries {a.Carries(c)} others {Others(w, c, h.Army)}");
            }
        }

        Assert.True(moved > 0, "the host never moved in a year and a half");
    }
}
