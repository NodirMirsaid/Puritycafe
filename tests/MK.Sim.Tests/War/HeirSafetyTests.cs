using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// R5 (19 §5.8, §15.4): with the war on, the heir of Wessex fights in 867–875 but does not fall there in most worlds.
/// Alfred lived to 899 (ASC, A); a fate table that kills the king's brother in one world of six is a history regression.
/// The band: over 24 seeds of the Chronicle, Alfred rolls fate in battle in at least half of them, falls in battle before
/// 876 in at most two (≈ 8 %), and is dead by 876 for any reason in at most five.
/// </summary>
public class HeirSafetyTests
{
    [Fact]
    public void Alfred_FightsButRarelyFalls_867To875_WithTheWarOn()
    {
        int fought = 0, fellInBattle = 0, dead = 0;
        for (ulong seed = 1; seed <= 24; seed++)
        {
            LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
            var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
            World w = sim.World;
            CharacterId alfred = HostLeaderTests.Ch(w, "ch.alfred");
            Assert.False(alfred.IsNone);
            sim.AdvanceTo(GameDate.FromYmd(876, 1, 1));

            bool rolled = false, fell = false;
            foreach (BattleReport r in w.Wars.Log.Battles)
            {
                if (r.Dice == null)
                {
                    continue;
                }

                foreach (DiceFateRecord f in r.Dice.Fates)
                {
                    if (f.Who == alfred)
                    {
                        rolled = true;
                        fell |= f.Fate == DiceFate.Dead;
                    }
                }
            }

            fought += rolled ? 1 : 0;
            fellInBattle += fell ? 1 : 0;
            dead += WarQueries.IsLiving(w, alfred) ? 0 : 1;
        }

        Assert.True(fought >= 12, "Alfred rolled fate in battle in only " + fought + " of 24 seeds");
        Assert.True(fellInBattle <= 2, "Alfred fell in battle before 876 in " + fellInBattle + " of 24 seeds");
        Assert.True(dead <= 5, "Alfred is dead by 876 in " + dead + " of 24 seeds");
    }
}
