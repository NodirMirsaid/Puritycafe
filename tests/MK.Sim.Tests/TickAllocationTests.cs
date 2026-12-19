using MK.Sim.Synthetic;

namespace MK.Sim.Tests;

/// <summary>07 §16.5: the steady-state tick does not allocate (no commands, no invariant checks).</summary>
public class TickAllocationTests
{
    [Fact]
    public void SteadyStateTick_DoesNotAllocate()
    {
        var sim = new Simulation(SyntheticWorldBuilder.Build(42, TestPaths.Balance).World, TestPaths.Balance);
        sim.AdvanceDays(400); // warm up: JIT, bucket lists, scratch buffers, a year pulse
        long before = GC.GetAllocatedBytesForCurrentThread();
        sim.AdvanceDays(300); // excludes 1 January (the year hash allocates its hasher)
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }
}
