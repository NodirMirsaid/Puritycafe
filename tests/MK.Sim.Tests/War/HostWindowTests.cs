using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §4.6, §13 П8, §14 «HostWindowTests»: in «Летопись» the Great Army does not make war on Wessex before 870-10 (ASC 870:
/// the host rides to Reading late in 870) in at least 95 % of 600 seeds (about 100 s; <c>MK_HOST_SEEDS</c> sets another
/// count). The share itself stands near the bar — 27 of 600 by the old battle, 9 of the first 200 — so 200 seeds could not
/// tell 4,5 % from 5,5 %: with the battle of the line (22, пакет 2) the first 200 gave 11, the 600 stay within the bar. The
/// count is printed. War here is the host side's deed: a declaration on Wessex, the choice of Wessex as prey, a siege, raid or pillage
/// of a county of Wessex, or a battle with the men of Wessex on their own land. A fight with Mercia on Wessex soil (a
/// retreat) or with Wessex come to help Mercia (Nottingham, ASC 868) is history, not a breach.
/// </summary>
public class HostWindowTests
{
    private const int Seeds = 600;

    private static readonly string[] HostMen = { "ch.imar", "ch.halfdan", "ch.ubba", "ch.bagsecg", "ch.guthrum", "ch.oscetel", "ch.anwend" };

    /// <summary>True when the run of <paramref name="seed"/> saw the host make war on Wessex before 870-10-01.</summary>
    internal static bool EarlyWarOnWessex(ulong seed, out string why)
    {
        why = string.Empty;
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        World w = sim.World;
        CharacterId wessex = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));
        var host = new List<CharacterId>();
        foreach (string id in HostMen)
        {
            CharacterId c = HostLeaderTests.Ch(w, id);
            if (!c.IsNone)
            {
                host.Add(c);
            }
        }

        GameDate until = GameDate.FromYmd(870, 10, 1);
        sim.AdvanceTo(until);
        foreach (WarEvent e in w.Wars.Log.Events)
        {
            if (e.Date >= until)
            {
                continue;
            }

            bool hostSide = host.Contains(e.A) || (e.Kind == WarEventKind.HostTarget && !e.A.IsNone);
            bool countyOfWessex = w.Counties.Contains(e.County) && !WarQueries.CountyHolder(w, e.County).IsNone
                && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, e.County)) == wessex;
            bool onWessex = e.Kind switch
            {
                WarEventKind.Declared or WarEventKind.HostTarget => e.B == wessex,
                // A fight with Mercia on Wessex soil, or with Wessex come to help Mercia (Nottingham, ASC 868), is no war on Wessex.
                WarEventKind.Battle => countyOfWessex && w.Characters.Contains(e.B) && WarQueries.TopLiege(w, e.B) == wessex,
                WarEventKind.SiegeStarted or WarEventKind.RaidStarted or WarEventKind.RaidPillaged => countyOfWessex || e.B == wessex,
                _ => false,
            };
            bool war = onWessex;
            if (war && hostSide && onWessex)
            {
                why = $"{seed}: {e.Date} {e.Kind} A {e.A} B {e.B} county {e.County}";
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void Chronicle_NoWarOnWessex_Before870_10_In95PercentOfSeeds()
    {
        int seeds = Seeds;
        if (int.TryParse(Environment.GetEnvironmentVariable("MK_HOST_SEEDS"), out int n) && n > 0)
        {
            seeds = n;
        }

        int early = 0;
        string all = "";
        for (int i = 0; i < seeds; i++)
        {
            if (EarlyWarOnWessex(1000UL + (ulong)i, out string why))
            {
                early++;
                all += why + "\n";
            }
        }

        Console.WriteLine("host-window: " + early + " of " + seeds + " seeds saw the host make war on Wessex before 870-10");
        Assert.True(early * 100 <= seeds * 5, $"{early} of {seeds} seeds saw the host make war on Wessex before 870-10\n" + all);
    }
}
