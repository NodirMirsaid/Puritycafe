using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Works;

namespace MK.Sim.Tests;

/// <summary>Builds construction projects directly in the world (tests of the payment pulse).</summary>
internal static class TestProjects
{
    /// <summary>Adds a project already under way (started the day before the world's date).</summary>
    public static void Add(World w, HoldingId holding, ushort building, int monthsLeft, Fx monthly)
    {
        w.Works.Projects.Add(new BuildProject
        {
            Id = w.Works.NextProjectId++,
            Kind = ProjectKind.Build,
            Holding = holding,
            County = w.Holdings.Get(holding).County,
            Line = (byte)(building >> 8),
            Level = (byte)(building & 0xFF),
            Price = monthly * monthsLeft,
            Monthly = monthly,
            MonthsLeft = (byte)monthsLeft,
            MonthsTotal = (byte)monthsLeft,
            StartedOn = w.Date.AddDays(-1),
        });
    }
}
