using MK.Core;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>
/// The pace of «Вести» (docs/dev/event-pace.md, «частоту событий сократи»): system and court «Вести» share one gap, none
/// opens right after a historical one or while another waits, personal episodes keep their distance inside their windows and
/// historical nodes keep their dates.
/// </summary>
public class EventPaceTests
{
    private static (LoadedWorld Lw, Simulation Sim) NewSim(ulong seed)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        PlayerControl.SetPlayer(lw.World, lw.Character("ch.aethelred_i"));
        return (lw, sim);
    }

    private static List<(EventDef Def, GameDate Fired)> Fired(World w)
    {
        var all = new List<(EventDef, GameDate)>();
        foreach (EventRecordRow r in w.Events.History)
        {
            all.Add((w.EventCatalog.Find(r.Def)!, r.Fired));
        }

        foreach (EventInstance a in w.Events.Active)
        {
            all.Add((w.EventCatalog.Find(a.Def)!, a.Fired));
        }

        all.Sort((a, b) => a.Item2.Days.CompareTo(b.Item2.Days));
        return all;
    }

    [Theory]
    [InlineData(42UL)]
    [InlineData(43UL)]
    [InlineData(44UL)]
    public void TenYears_KeepThePace(ulong seed)
    {
        var (lw, sim) = NewSim(seed);
        sim.AdvanceTo(GameDate.FromYmd(877, 1, 1));
        World w = lw.World;
        List<(EventDef Def, GameDate Fired)> all = Fired(w);
        Assert.NotEmpty(all);

        GameDate lastPlain = default;
        GameDate lastHistorical = default;
        foreach ((EventDef d, GameDate at) in all)
        {
            if (!d.Historical)
            {
                if (lastPlain.Days > 0)
                {
                    Assert.True(at - lastPlain >= EventEngine.NonHistoricalGapDays, d.Id + " " + at + ": " + (at - lastPlain) + " days after the last plain «Весть»");
                }

                if (lastHistorical.Days > 0)
                {
                    Assert.True(at - lastHistorical >= EventEngine.QuietAfterHistoricalDays, d.Id + " " + at + " right after a historical «Весть»");
                }

                lastPlain = at;
            }
            else
            {
                // A historical «Весть» never leaves the window its content gives.
                Assert.True(d.From == null || at >= d.From.Value, d.Id + " before its window");
                Assert.True(d.Until == null || at <= d.Until.Value, d.Id + " after its window");
                lastHistorical = at;
            }
        }

        // Fewer than one non-historical «Весть» in four months on average (the old rules gave about one in four).
        int plain = all.Count(x => !x.Def.Historical);
        Assert.InRange(plain, 1, 10 * 12 / 4);
    }

    /// <summary>The spacing may move an episode inside its window, never past the death of the king it is about (23 April 871).</summary>
    [Theory]
    [InlineData(867UL)]
    [InlineData(869UL)]
    [InlineData(870UL)]
    public void LastWordOfTheKing_ComesBeforeHisDeath(ulong seed)
    {
        var (lw, sim) = NewSim(seed);
        sim.AdvanceTo(GameDate.FromYmd(871, 4, 22));
        Assert.Contains(Fired(lw.World), x => x.Def.Id == "ev.p_aethelred_last_871");
    }

    /// <summary>A window shorter than <see cref="EventEngine.ShortWindowDays"/> (the winter of Athelney) does not wait for the spacing.</summary>
    [Fact]
    public void ShortWindow_IsNotSpaced()
    {
        var (lw, sim) = NewSim(42);
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 3)); // ev.h_eoforwic_867 has just fired
        var king = lw.Character("ch.aethelred_i");
        EventDef athelney = lw.World.EventCatalog.Defs.Single(d => d.Id == "ev.p_athelney_winter_878");
        EventDef raven = lw.World.EventCatalog.Defs.Single(d => d.Id == "ev.p_raven_banner_878");
        Assert.True(EventEngine.HistoricalMayOpen(lw.World, athelney, king, GameDate.FromYmd(867, 4, 3)));
        Assert.False(EventEngine.HistoricalMayOpen(lw.World, raven, king, GameDate.FromYmd(867, 4, 3)));
    }

    [Fact]
    public void Eoforwic_StillComesInApril867()
    {
        var (lw, sim) = NewSim(42);
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 2));
        Assert.Contains(lw.World.Events.Active, e => lw.World.EventCatalog.Find(e.Def)!.Id == "ev.h_eoforwic_867");
    }
}
