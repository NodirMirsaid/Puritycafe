using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;

namespace MK.Sim.Tests;

public class TableBehaviourTests
{
    [Fact]
    public void IterationDoesNotAllocate()
    {
        var (w, _) = WorldFixture.Build();
        for (int i = 0; i < 1000; i++)
        {
            w.Characters.Create(new CharacterRow { Martial = (byte)(i % 30) });
        }

        long sum = Sum(w); // warm up (JIT)
        long before = GC.GetAllocatedBytesForCurrentThread();
        sum += Sum(w);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
        Assert.True(sum > 0);
    }

    private static long Sum(World w)
    {
        long s = 0;
        foreach (CharacterId id in w.Characters)
        {
            s += w.Characters.Get(id).Martial;
        }

        return s;
    }

    [Fact]
    public void CountyHoldingSlots_RoundTrip()
    {
        var row = default(CountyRow);
        var ids = new HoldingId[CountyRow.HoldingSlots];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = new HoldingId(i + 10, 1);
            row.SetHolding(i, ids[i]);
        }

        for (int i = 0; i < ids.Length; i++)
        {
            Assert.Equal(ids[i], row.GetHolding(i));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => row.GetHolding(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => row.SetHolding(-1, default));
    }

    [Fact]
    public void CharacterFlagsHelpers()
    {
        var c = new CharacterRow { Flags = CharacterFlags.Female };
        Assert.True(c.IsAlive);
        Assert.True(c.IsFemale);
        c.Flags |= CharacterFlags.Dead;
        Assert.False(c.IsAlive);
    }

    [Fact]
    public void ChurnKeepsWorldConsistent()
    {
        // Deterministic create/delete churn driven by the counter RNG through the World mutators; tables and
        // the children index stay consistent and two identical runs produce identical hashes.
        Assert.Equal(Churn(7), Churn(7));
        Assert.NotEqual(Churn(7), Churn(8));
    }

    private static ulong Churn(ulong seed)
    {
        var w = new World(seed, GameDate.FromYmd(867, 1, 1));
        var live = new List<CharacterId>();
        var rng = new Rng(seed, 1);
        for (int step = 0; step < 5000; step++)
        {
            if (live.Count == 0 || rng.Chance(Fx.FromRatio(3, 5)))
            {
                CharacterId father = live.Count > 0 ? live[rng.NextInt(live.Count)] : CharacterId.None;
                live.Add(w.CreateCharacter(new CharacterRow { Father = father, Birth = w.Date }));
            }
            else
            {
                int k = rng.NextInt(live.Count);
                CharacterId victim = live[k];
                live.RemoveAt(k);
                w.DeleteCharacter(victim);

                // Clear references to the deleted character (what a death/cleanup system will do).
                foreach (CharacterId id in w.Characters)
                {
                    ref CharacterRow r = ref w.Characters.Get(id);
                    if (r.Father == victim)
                    {
                        w.SetParents(id, CharacterId.None, r.Mother);
                    }
                }
            }

            w.Date = w.Date.AddDays(1);
        }

        Assert.Empty(WorldInvariants.Check(w));
        Assert.Equal(live.Count, w.Characters.Count);
        return w.ComputeHash();
    }
}
