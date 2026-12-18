using MK.Core;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.War;
namespace MK.Sim.Tests.War;
public class TmpDiag
{
    [Fact]
    public void Dump()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        var w = sim.World;
        sim.AdvanceTo(GameDate.FromYmd(872, 1, 1));
        var sb = new System.Text.StringBuilder();
        foreach (WarEvent e in w.Wars.Log.Events)
        {
            if (e.Date.Year < 868) continue;
            if (e.Kind.ToString().StartsWith("Raid") || e.Kind.ToString().StartsWith("Host") || e.Kind.ToString().StartsWith("Siege"))
                sb.AppendLine(e.Date + " " + e.Kind + " " + (w.Counties.Contains(e.County) ? w.Counties.Get(e.County).ContentKey.ToString("X") : "-") + " a=" + e.A.Packed + " b=" + e.B.Packed);
        }
        System.IO.File.WriteAllText("/tmp/claude-0/s/824993430776/scratchpad/pfdiag.txt", sb.ToString()); System.IO.File.WriteAllLines("/tmp/claude-0/s/824993430776/scratchpad/pfdbg.txt", WarExt.Dbg);
    }
}
