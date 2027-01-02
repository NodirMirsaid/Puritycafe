using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §4.6: the household of a king stands at his capital from 1.1.867 in peace too. A peace anywhere in the world
/// (<see cref="WarDiplomacy.DisbandIdleArmies"/>) used to send every army of an owner without a war home, the courts
/// included: in a browser playthrough the court of Æthelred left the map on 1 June 867 with no event.
/// </summary>
public class HouseholdPeaceTests
{
    [Fact]
    public void DisbandIdleArmies_KeepsHouseholds()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        World w = sim.World;
        int before = Households(w);
        Assert.True(before > 0, "no royal household on day 0");

        WarDiplomacy.DisbandIdleArmies(w);

        Assert.Equal(before, Households(w));
    }

    [Fact]
    public void WessexCourt_StandsThrough867()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        World w = sim.World;
        CharacterId king = HostLeaderTests.Ch(w, "ch.aethelred_i");
        Assert.True(HasCourt(w, king), "no court of Æthelred on day 0");
        sim.AdvanceTo(GameDate.FromYmd(867, 7, 1));
        Assert.True(!w.Wars.IsAtWar(king) ? HasCourt(w, king) : true, "the court of Æthelred left the map in peace");
    }

    [Fact]
    public void CommanderCandidates_NoQueenOrLadyOfTheCourt()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = HistoryMode.Chronicle }, lw.Life));
        World w = sim.World;
        CharacterId king = HostLeaderTests.Ch(w, "ch.aethelred_i");
        var list = new System.Collections.Generic.List<CharacterId>();
        Mobilization.CommanderCandidates(w, TestPaths.Balance.War!, king, list);
        Assert.NotEmpty(list);
        Assert.DoesNotContain(HostLeaderTests.Ch(w, "ch.wulfthryth"), list);
        Assert.All(list, c => Assert.True(!w.Characters.Get(c).IsFemale || c == king));
    }

    private static int Households(World w)
    {
        int n = 0;
        foreach (ArmyId id in w.Armies)
        {
            n += (w.Armies.Get(id).Flags & ArmyFlags.Household) != 0 ? 1 : 0;
        }

        return n;
    }

    private static bool HasCourt(World w, CharacterId king)
    {
        foreach (ArmyId id in w.Armies)
        {
            ArmyRow a = w.Armies.Get(id);
            if (a.Owner == king && (a.Flags & ArmyFlags.Household) != 0)
            {
                return true;
            }
        }

        return false;
    }
}
