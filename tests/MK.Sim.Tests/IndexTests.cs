using MK.Core;
using MK.Core.Entities;
using MK.Sim.Indexes;
using MK.Sim.State;
using MK.Sim.Synthetic;

namespace MK.Sim.Tests;

/// <summary>SIM-04 (sprint 2): children / vassal / held-title indexes and their invariants.</summary>
public class IndexTests
{
    [Fact]
    public void Mutators_MaintainIndexes()
    {
        var w = new World(1, GameDate.FromYmd(867, 1, 1));
        CharacterId king = w.CreateCharacter(new CharacterRow());
        CharacterId queen = w.CreateCharacter(new CharacterRow { Flags = CharacterFlags.Female });
        CharacterId son = w.CreateCharacter(new CharacterRow { Father = king, Mother = queen, Court = king });
        CharacterId count = w.CreateCharacter(new CharacterRow { Liege = king });
        TitleId kingdom = w.CreateTitle(new TitleRow { Tier = TitleTier.Kingdom, Holder = king });
        TitleId county = w.CreateTitle(new TitleRow { Tier = TitleTier.County, Holder = king, DejureParent = kingdom });

        Assert.Equal(new[] { son }, w.Indexes.ChildrenOf(w, king).ToArray());
        Assert.Equal(new[] { son }, w.Indexes.ChildrenOf(w, queen).ToArray());
        Assert.Equal(new[] { count }, w.Indexes.VassalsOf(w, king).ToArray());
        Assert.Equal(new[] { kingdom, county }, w.Indexes.TitlesOf(w, king).ToArray());
        Assert.Equal(TitleTier.Kingdom, w.TopTier(king));

        w.SetTitleHolder(county, count);
        w.SetLiege(son, king);
        Assert.Equal(new[] { kingdom }, w.Indexes.TitlesOf(w, king).ToArray());
        Assert.Equal(new[] { county }, w.Indexes.TitlesOf(w, count).ToArray());
        Assert.Equal(new[] { son, count }, w.Indexes.VassalsOf(w, king).ToArray()); // sorted by id
        Assert.Empty(WorldInvariants.Check(w));

        w.SetParents(son, CharacterId.None, queen);
        Assert.True(w.Indexes.ChildrenOf(w, king).IsEmpty);
        Assert.Empty(WorldInvariants.Check(w));
    }

    [Fact]
    public void Lists_AreSortedWhateverTheInsertionOrder()
    {
        var w = new World(1, GameDate.FromYmd(867, 1, 1));
        CharacterId liege = w.CreateCharacter(new CharacterRow());
        var vassals = Enumerable.Range(0, 20).Select(_ => w.CreateCharacter(new CharacterRow())).ToList();
        foreach (CharacterId v in vassals.AsEnumerable().Reverse())
        {
            w.SetLiege(v, liege);
        }

        Assert.Equal(vassals, w.Indexes.VassalsOf(w, liege).ToArray());
        Assert.Equal(20, w.Indexes.Vassals.TotalCount);
    }

    [Fact]
    public void DeleteCharacter_ClearsItsListsAndEntries()
    {
        var w = new World(1, GameDate.FromYmd(867, 1, 1));
        CharacterId liege = w.CreateCharacter(new CharacterRow());
        CharacterId v = w.CreateCharacter(new CharacterRow { Liege = liege });
        w.EnsureRuler(v).Gold = Fx.FromInt(10);
        w.DeleteCharacter(v);
        Assert.True(w.Indexes.VassalsOf(w, liege).IsEmpty);
        Assert.Equal(0, w.Rulers.Count);
        Assert.Empty(WorldInvariants.Check(w));

        // The reused slot does not inherit anything.
        CharacterId reused = w.CreateCharacter(new CharacterRow());
        Assert.Equal(v.Index, reused.Index);
        Assert.True(w.Indexes.VassalsOf(w, reused).IsEmpty);
        Assert.False(w.Rulers.Contains(reused));
    }

    [Fact]
    public void DirectRowEdit_IsReportedAsStaleIndex()
    {
        var (w, h) = WorldFixture.Build();
        Assert.Empty(WorldInvariants.Check(w));
        w.Characters.Get(h.Brother).Liege = h.Vassal; // bypasses World.SetLiege
        var v = WorldInvariants.Check(w);
        Assert.Contains(v, x => x.Code == InvariantCodes.Index && x.Message.Contains("vassal"));
        w.RebuildIndexes();
        Assert.Empty(WorldInvariants.Check(w));

        w.Titles.Get(h.CountyB).Holder = h.King; // bypasses World.SetTitleHolder
        Assert.Contains(WorldInvariants.Check(w), x => x.Code == InvariantCodes.Index && x.Message.Contains("held-titles"));
    }

    [Fact]
    public void StaleRulerEntry_IsDangling()
    {
        var (w, h) = WorldFixture.Build();
        w.EnsureRuler(h.Vassal);
        w.Titles.Get(h.CountyB).Holder = h.King;
        w.Characters.Delete(h.Vassal); // bypasses World.DeleteCharacter: ruler entry stays behind
        w.RebuildIndexes();
        Assert.Contains(WorldInvariants.Check(w), x => x.Code == InvariantCodes.Dangling && x.Entity.StartsWith("Ruler#", StringComparison.Ordinal));
    }

    [Fact]
    public void SyntheticWorld_IndexesMatchRebuild()
    {
        World w = SyntheticWorldBuilder.Build(42, TestPaths.Balance).World;
        var fresh = new WorldIndexes();
        fresh.Rebuild(w);
        Assert.True(w.Indexes.Children.SameAs(fresh.Children, out _));
        Assert.True(w.Indexes.Vassals.TotalCount > 0);
        Assert.True(w.Indexes.Children.TotalCount > 0);
        Assert.Equal(w.Titles.Count, w.Indexes.HeldTitles.TotalCount);
        Assert.Empty(WorldInvariants.Check(w));
    }

    [Fact]
    public void IndexReads_DoNotAllocate()
    {
        World w = SyntheticWorldBuilder.Build(42, TestPaths.Balance).World;
        long Sum()
        {
            long s = 0;
            foreach (CharacterId id in w.Characters)
            {
                foreach (CharacterId c in w.Indexes.ChildrenOf(w, id))
                {
                    s += c.Index;
                }

                s += w.Indexes.VassalsOf(w, id).Length;
            }

            return s;
        }

        long warm = Sum();
        long before = GC.GetAllocatedBytesForCurrentThread();
        long again = Sum();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(warm, again);
    }
}
