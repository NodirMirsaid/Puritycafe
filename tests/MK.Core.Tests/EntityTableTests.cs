using MK.Core.Entities;

namespace MK.Core.Tests;

public class EntityTableTests
{
    private struct Row
    {
        public int Value;
    }

    [Fact]
    public void Create_Get_Delete()
    {
        var table = new EntityTable<CharacterId, Row>();
        CharacterId a = table.Create(new Row { Value = 1 });
        CharacterId b = table.Create(new Row { Value = 2 });
        Assert.Equal(2, table.Count);
        Assert.Equal(1, table.Get(a).Value);
        table.Get(b).Value = 20;
        Assert.Equal(20, table.Get(b).Value);
        Assert.True(table.Contains(a));

        table.Delete(a);
        Assert.False(table.Contains(a));
        Assert.Equal(1, table.Count);
        Assert.Throws<StaleEntityIdException>(() => table.Get(a));
        Assert.Throws<StaleEntityIdException>(() => table.Delete(a));
        Assert.False(table.TryDelete(a));
        Assert.False(table.TryGet(a, out _));
        Assert.True(table.TryGet(b, out Row rb));
        Assert.Equal(20, rb.Value);
        Assert.Empty(table.CheckIntegrity());
    }

    [Fact]
    public void DeletedSlot_IsReused_WithNewGeneration_AndOldIdIsStale()
    {
        var table = new EntityTable<TitleId, Row>();
        TitleId old = table.Create(new Row { Value = 1 });
        table.Delete(old);
        TitleId reused = table.Create(new Row { Value = 2 });

        Assert.Equal(old.Index, reused.Index);
        Assert.Equal(old.Generation + 1, reused.Generation);
        Assert.NotEqual(old, reused);
        Assert.False(table.Contains(old));
        Assert.Throws<StaleEntityIdException>(() => table.Get(old));
        Assert.Equal(2, table.Get(reused).Value);
        Assert.Equal(1, table.SlotCount);
    }

    [Fact]
    public void DeletedRow_IsCleared()
    {
        var table = new EntityTable<HouseId, Row>();
        HouseId id = table.Create(new Row { Value = 5 });
        table.Delete(id);
        Assert.Equal(0, table.RowAt(id.Index).Value);
    }

    [Fact]
    public void NoneAndForeignIds_AreNotContained()
    {
        var table = new EntityTable<CountyId, Row>();
        table.Create(default);
        Assert.False(table.Contains(CountyId.None));
        Assert.False(table.Contains(new CountyId(5, 1)));
        Assert.False(table.Contains(new CountyId(0, 2)));
        Assert.True(CountyId.None.IsNone);
        Assert.Equal(default, CountyId.None);
    }

    [Fact]
    public void Enumeration_IsInIndexOrder_AndSkipsDeleted()
    {
        var table = new EntityTable<CharacterId, Row>(2);
        var ids = new List<CharacterId>();
        for (int i = 0; i < 10; i++)
        {
            ids.Add(table.Create(new Row { Value = i }));
        }

        table.Delete(ids[3]);
        table.Delete(ids[7]);
        CharacterId reused = table.Create(new Row { Value = 100 }); // LIFO: slot 7

        var seen = new List<int>();
        foreach (CharacterId id in table)
        {
            seen.Add(id.Index);
            Assert.True(table.Contains(id));
        }

        Assert.Equal(7, reused.Index);
        Assert.Equal(new[] { 0, 1, 2, 4, 5, 6, 7, 8, 9 }, seen);
        Assert.Equal(9, table.Count);
        Assert.Empty(table.CheckIntegrity());
    }

    [Fact]
    public void ExhaustedGeneration_RetiresSlot()
    {
        var table = new EntityTable<ArmyId, Row>();
        ArmyId id = table.Create(default);
        for (int i = 1; i < ushort.MaxValue; i++)
        {
            table.Delete(id);
            id = table.Create(default);
            Assert.Equal(0, id.Index);
        }

        Assert.Equal(ushort.MaxValue, id.Generation);
        table.Delete(id);
        ArmyId next = table.Create(default);
        Assert.Equal(1, next.Index); // slot 0 retired, never wraps to an aliasing generation
        Assert.Equal(1, table.RetiredCount);
        Assert.Empty(table.CheckIntegrity());
    }

    [Fact]
    public void SameSequence_ProducesSameIds()
    {
        static List<ulong> Run()
        {
            var table = new EntityTable<DynastyId, Row>();
            var rng = new Rng(1, 2);
            var live = new List<DynastyId>();
            var log = new List<ulong>();
            for (int i = 0; i < 5000; i++)
            {
                if (live.Count > 0 && rng.NextInt(3) == 0)
                {
                    int k = rng.NextInt(live.Count);
                    table.Delete(live[k]);
                    live.RemoveAt(k);
                }
                else
                {
                    DynastyId id = table.Create(new Row { Value = i });
                    live.Add(id);
                    log.Add(id.Packed);
                }
            }

            Assert.Empty(table.CheckIntegrity());
            return log;
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void IdAt_And_Clear()
    {
        var table = new EntityTable<HoldingId, Row>();
        HoldingId a = table.Create(default);
        HoldingId b = table.Create(default);
        Assert.Equal(b, table.IdAt(1));
        table.Clear();
        Assert.Equal(0, table.Count);
        Assert.False(table.Contains(a));
        Assert.Throws<StaleEntityIdException>(() => table.IdAt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.RowAt(5));
        HoldingId c = table.Create(default);
        Assert.NotEqual(a, c);
        Assert.NotEqual(b, c);
    }

    [Fact]
    public void TypedIds_FormatPackAndCompare()
    {
        var id = new CharacterId(12, 3);
        Assert.Equal("Character#12g3", id.ToString());
        Assert.Equal("Character#none", CharacterId.None.ToString());
        Assert.Equal(id, CharacterId.FromPacked(id.Packed));
        Assert.Equal((3UL << 32) | 12UL, id.Packed);
        Assert.True(new CharacterId(1, 9).CompareTo(new CharacterId(2, 1)) < 0);
        Assert.True(new CharacterId(2, 1).CompareTo(new CharacterId(2, 2)) < 0);
        Assert.Equal(new CharacterId(4, 4).GetHashCode(), new CharacterId(4, 4).GetHashCode());
        Assert.Throws<ArgumentOutOfRangeException>(() => new DynastyId(-1, 1));
        Assert.Equal("Dynasty#0g1", new DynastyId(0, 1).ToString());
        Assert.Equal("House#0g1", new HouseId(0, 1).ToString());
        Assert.Equal("Title#0g1", new TitleId(0, 1).ToString());
        Assert.Equal("County#0g1", new CountyId(0, 1).ToString());
        Assert.Equal("Holding#0g1", new HoldingId(0, 1).ToString());
        Assert.Equal("Army#0g1", new ArmyId(0, 1).ToString());
    }
}
