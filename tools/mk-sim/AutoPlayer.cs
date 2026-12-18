using System.Globalization;
using MK.Sim;

namespace MK.Tools.Sim;

/// <summary>
/// A deterministic bot for the player's choices in long runs (--autoplay): it acts only through the command bus, so its
/// runs replay from the journal like a human session.
/// </summary>
internal sealed class AutoPlayer
{
    private readonly Simulation _sim;

    public AutoPlayer(Simulation sim)
    {
        _sim = sim;
    }

    public void BeforeTick()
    {
    }

    public void AfterTick()
    {
    }

    public string Summary() => "commands " + _sim.Journal.Entries.Count.ToString(CultureInfo.InvariantCulture);
}
