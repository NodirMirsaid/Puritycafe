using MK.Core;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.War;
using Xunit.Abstractions;

namespace MK.Sim.Tests.Tmp;

public class HostDebugTmp
{
    private readonly ITestOutputHelper _o;
    public HostDebugTmp(ITestOutputHelper o) => _o = o;

    [Fact]
    public void Dump()
    {
        ulong seed = ulong.Parse(Environment.GetEnvironmentVariable("MK_SEED") ?? "867");
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        var w = sim.World;
        _o.WriteLine("chronicle " + w.Wars.ChronicleMode + " host enabled " + TestPaths.Balance.War!.Attacks.HostEnabled);
        var ext = sim.Warfare!.Ext(w);
        _o.WriteLine("leader " + ext.FindHostLeader(w));
        int n = 0;
        GameDate end = GameDate.FromYmd(873, 1, 1);
        while (w.Date < end)
        {
            sim.AdvanceDays(1);
            if (w.Date.Day == 2 && Environment.GetEnvironmentVariable("MK_HOST") == "1")
            {
                var h = w.Wars.Ext.Attack.Host;
                string loc = h.Formed && w.Armies.Contains(h.Army) ? Name(w, w.Armies.Get(h.Army).Location) + " men " + w.Armies.Get(h.Army).Men + " order " + w.Armies.Get(h.Army).Order + " state " + w.Armies.Get(h.Army).State : "-";
                _o.WriteLine($"  HOST {w.Date} leader {Ch(w, h.Leader)} formed {h.Formed} war {h.War} target {Ch(w, h.Target)} {loc} atwar {w.Wars.IsAtWar(h.Leader)}");
            }
            var log = w.Wars.Log.Events;
            for (; n < log.Count; n++)
            {
                var e = log[n];
                string cn = w.Counties.Contains(e.County) ? Name(w, e.County) : "-";
                _o.WriteLine($"{e.Date} {e.Kind} war={e.War} {cn} a={Ch(w,e.A)} b={Ch(w,e.B)} v={e.Value}");
            }
        }
        _o.WriteLine("host " + w.Wars.Ext.Attack.Host.Leader + " formed " + w.Wars.Ext.Attack.Host.Formed);
        var win = MK.Sim.War.Rivers.Resolve(w, "cty.winchester");
        var wessex = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, win));
        int raids = 0, battles = 0, sieges = 0;
        foreach (var e in w.Wars.Log.Events)
        {
            if (e.Date.Year < 870 || e.Date.Year > 871) continue;
            bool wx = (w.Counties.Contains(e.County) && !WarQueries.CountyHolder(w, e.County).IsNone && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, e.County)) == wessex)
                || (w.Characters.Contains(e.A) && WarQueries.TopLiege(w, e.A) == wessex) || (w.Characters.Contains(e.B) && WarQueries.TopLiege(w, e.B) == wessex);
            if (!wx) continue;
            if (e.Kind == WarEventKind.RaidStarted || e.Kind == WarEventKind.RaidPillageBegan || e.Kind == WarEventKind.RaidPillaged) raids++;
            if (e.Kind == WarEventKind.Battle) battles++;
            if (e.Kind == WarEventKind.SiegeStarted) sieges++;
        }
        _o.WriteLine($"WESSEX 870-871 {Ch(w, wessex)} raids {raids} battles {battles} sieges {sieges}");
    }

    private static Dictionary<ulong, string>? _ids;
    private static Dictionary<ulong, string> Ids()
    {
        if (_ids != null) return _ids;
        _ids = new Dictionary<ulong, string>();
        string root = Path.Combine(TestPaths.ContentDir, "bi-867");
        foreach (var f in Directory.EnumerateFiles(root, "*.yaml", SearchOption.AllDirectories))
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"id:\s*((cty|ch)\.[a-z0-9_]+)"))
                _ids[MK.Core.Hashing.Fnv1a64.Hash(m.Groups[1].Value)] = m.Groups[1].Value;
        return _ids;
    }
    private static string Name(World w, MK.Core.Entities.CountyId c) => Ids().TryGetValue(w.Counties.Get(c).ContentKey, out var n) ? n : c.ToString();
    internal static string Ch(World w, MK.Core.Entities.CharacterId c) => w.Characters.Contains(c) && Ids().TryGetValue(w.Characters.Get(c).ContentKey, out var n) ? n : c.ToString();
}
