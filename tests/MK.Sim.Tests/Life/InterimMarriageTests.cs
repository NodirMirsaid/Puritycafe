using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>Interim marriage rule for game-born characters (12 §1.5.5 until the marriage AI of Sp4).</summary>
public class InterimMarriageTests
{
    private static DemographyTables Always() => LifeWorld.Tables(t => { LifeWorld.Immortal(t); t.InterimMarriageChance = Fx.One; });

    [Fact]
    public void UnrelatedAdults_Marry_SiblingsNever_HistoricalNever()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(847, 1, 1), lw.HouseA, lw.King, CharacterId.None, historical: false);
        CharacterId stranger = lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: false);
        CharacterId histWoman = lw.Add("Этельсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: true);
        Simulation sim = lw.Sim(Always(), new LifeOptions { Mode = HistoryMode.Off });
        sim.AdvanceTo(GameDate.FromYmd(868, 1, 2));

        Assert.Equal(stranger, lw.W.Characters.Get(son).PrimarySpouse);
        Assert.Equal(son, lw.W.Characters.Get(stranger).PrimarySpouse);
        Assert.True(lw.W.Characters.Get(daughter).PrimarySpouse.IsNone);
        Assert.True(lw.W.Characters.Get(histWoman).PrimarySpouse.IsNone);
        Assert.Equal(1, sim.Life!.Log.Count(LifeEventKind.Marriage));
        Assert.Empty(WorldInvariants.Check(lw.W));
    }

    [Fact]
    public void Disabled_NoMarriages()
    {
        LifeWorld lw = LifeWorld.Build();
        lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, historical: false);
        lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: false);
        DemographyTables t = Always();
        t.InterimMarriage = false;
        Simulation sim = lw.Sim(t);
        sim.AdvanceTo(GameDate.FromYmd(870, 1, 2));
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.Marriage));
    }

    [Fact]
    public void IncludeHistorical_MarriesFreeHistoricalOnly()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId man = lw.Add("Этельхельм", false, GameDate.FromYmd(848, 1, 1), lw.HouseA, historical: true);
        CharacterId bound = lw.Add("Этельсвит", true, GameDate.FromYmd(847, 1, 1), lw.HouseB, historical: true);
        CharacterId free = lw.Add("Эалсвит", true, GameDate.FromYmd(848, 6, 1), lw.HouseB, historical: true);
        lw.W.Characters.Get(bound).ContentKey = MK.Core.Hashing.Fnv1a64.Hash("test.bound");
        lw.W.Characters.Get(lw.King).ContentKey = MK.Core.Hashing.Fnv1a64.Hash("test.king");
        var content = new LifeContent { StartDate = lw.W.Date };
        content.Marriages.Add(new HistoricalMarriageEntry { Husband = MK.Core.Hashing.Fnv1a64.Hash("test.other"), Wife = MK.Core.Hashing.Fnv1a64.Hash("test.bound"), On = GameDate.FromYmd(880, 1, 1) });

        DemographyTables t = Always();
        t.InterimIncludeHistorical = true;
        Simulation sim = lw.Sim(t, null, content);
        sim.AdvanceTo(GameDate.FromYmd(868, 1, 2));
        Assert.True(lw.W.Characters.Get(bound).PrimarySpouse.IsNone, "bound by a pending historical marriage");
        Assert.Equal(man, lw.W.Characters.Get(free).PrimarySpouse);
    }
}
