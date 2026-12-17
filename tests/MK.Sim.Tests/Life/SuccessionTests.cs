using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>Interim succession (05 §9.1 «Раздел» with male preference) until the full laws of Sp4.</summary>
public class SuccessionTests
{
    private static int CountHeld(World w, CharacterId id) => w.Indexes.TitlesOf(w, id).Length;

    private static void AssertNoDeadHolders(World w)
    {
        foreach (TitleId t in w.Titles)
        {
            CharacterId h = w.Titles.Get(t).Holder;
            Assert.True(h.IsNone || w.Characters.Get(h).IsAlive, "title " + t + " kept a dead holder");
        }

        Assert.Empty(WorldInvariants.Check(w));
    }

    [Fact]
    public void TwoSons_PartitionTheRealm_EldestKeepsPrimaryAndCapital()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId elder = lw.Add("Этельхельм", false, GameDate.FromYmd(860, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId younger = lw.Add("Этельвольд", false, GameDate.FromYmd(862, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(858, 1, 1), lw.HouseA, lw.King, lw.Queen);
        var log = new LifeLog();

        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, log);

        Assert.Equal(elder, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(elder, lw.W.Titles.Get(lw.Counties[0]).Holder);
        Assert.Equal(lw.Kingdom, lw.W.Characters.Get(elder).PrimaryTitle);
        Assert.True(CountHeld(lw.W, younger) > 0, "the younger son receives a share");
        Assert.Equal(0, CountHeld(lw.W, daughter));
        Assert.Equal(elder, lw.W.Characters.Get(younger).Liege);
        Assert.Equal(5, log.Count(LifeEventKind.TitleTransfer));
        Assert.Equal(Fx.FromInt(100), lw.W.Rulers.Get(elder).Gold);
        Assert.False(lw.W.Rulers.Contains(lw.King));
        Assert.Equal(elder, lw.W.Characters.Get(lw.Queen).Court);
        Assert.Equal(elder, lw.W.Characters.Get(daughter).Court);
        Assert.Equal(elder, lw.W.Dynasties.Get(lw.DynA).Head);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void OnlyDaughters_Inherit_WhenThereAreNoSons()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(858, 1, 1), lw.HouseA, lw.King, lw.Queen);
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(daughter, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(5, CountHeld(lw.W, daughter));
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void ClericSon_IsSkipped_BrotherInherits()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId father = lw.Add("Этельвульф", false, GameDate.FromYmd(795, 1, 1), lw.HouseA);
        lw.W.SetParents(lw.King, father, CharacterId.None);
        CharacterId brother = lw.Add("Альфред", false, GameDate.FromYmd(849, 1, 1), lw.HouseA, father);
        CharacterId monk = lw.Add("Этельхельм", false, GameDate.FromYmd(860, 1, 1), lw.HouseA, lw.King, lw.Queen);
        lw.W.Characters.Get(monk).Flags |= CharacterFlags.Clergy;
        LifeRules.Kill(lw.W, father, GameDate.FromYmd(858, 1, 13), LifeEventKind.Death, null);

        Assert.Equal(new[] { brother }, Succession.Heirs(lw.W, lw.King));
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(brother, lw.W.Titles.Get(lw.Kingdom).Holder);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void GrandsonByEldestLine_BeforeSiblings()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId grandson = lw.Add("Этельред", false, GameDate.FromYmd(866, 1, 1), lw.HouseA, son);
        LifeRules.Kill(lw.W, son, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(new[] { grandson }, Succession.Heirs(lw.W, lw.King));
    }

    [Fact]
    public void NoHeirs_EscheatToLiege()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        lw.W.Characters.Get(count).Court = CharacterId.None;
        lw.Grant(lw.Counties[3], count);
        lw.W.SetLiege(count, lw.King);
        lw.W.Characters.Get(count).PrimaryTitle = lw.Counties[3];

        // House B has the queen: she is the nearest dynasty member, so remove her from the dynasty first.
        lw.W.Characters.Get(lw.Queen).House = HouseId.None;
        lw.W.Dynasties.Get(lw.DynB).MemberCountAlive = 1;
        lw.W.Houses.Get(lw.HouseB).Head = count;
        lw.W.Dynasties.Get(lw.DynB).Head = count;

        LifeRules.Kill(lw.W, count, lw.W.Date, LifeEventKind.Death, null);
        Assert.Equal(lw.King, lw.W.Titles.Get(lw.Counties[3]).Holder);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void NoHeirs_NoLiege_TitlesBecomeVacant_VassalsFreed()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        lw.W.Characters.Get(count).Court = CharacterId.None;
        lw.Grant(lw.Counties[3], count);
        lw.W.SetLiege(count, lw.King);
        lw.W.Characters.Get(count).PrimaryTitle = lw.Counties[3];

        // The king is the only member of his dynasty.
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        Assert.True(lw.W.Titles.Get(lw.Kingdom).Holder.IsNone);
        Assert.True(lw.W.Titles.Get(lw.Counties[0]).Holder.IsNone);
        Assert.Equal(count, lw.W.Titles.Get(lw.Counties[3]).Holder);
        Assert.True(lw.W.Characters.Get(count).Liege.IsNone);
        AssertNoDeadHolders(lw.W);
    }

    [Fact]
    public void DyingTwice_InSequence_KeepsInvariants()
    {
        LifeWorld lw = LifeWorld.Build();
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId grandson = lw.Add("Этельред", false, GameDate.FromYmd(866, 1, 1), lw.HouseA, son);
        LifeRules.Kill(lw.W, lw.King, lw.W.Date, LifeEventKind.Death, null);
        LifeRules.Kill(lw.W, son, lw.W.Date.AddDays(1), LifeEventKind.Death, null);
        Assert.Equal(grandson, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(Fx.FromInt(100), lw.W.Rulers.Get(grandson).Gold);
        AssertNoDeadHolders(lw.W);
    }
}
