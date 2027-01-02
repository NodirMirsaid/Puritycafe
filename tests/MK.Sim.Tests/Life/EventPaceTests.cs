using MK.Core;
using MK.Sim.Balance;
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
    private static PaceRules Pace => TestPaths.Balance.Pace;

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
                    Assert.True(at - lastPlain >= Pace.NonHistoricalGapDays, d.Id + " " + at + ": " + (at - lastPlain) + " days after the last plain «Весть»");
                }

                if (lastHistorical.Days > 0)
                {
                    Assert.True(at - lastHistorical >= Pace.QuietAfterHistoricalDays, d.Id + " " + at + " right after a historical «Весть»");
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

        // 24 §2.6: about one non-historical «Весть» a year (it was 15–17 in these ten years before the quiet year).
        // The world of the малые работы (24 §4) goes another way: seed 44 has twelve where it had nine or ten; the gaps above hold.
        int plain = all.Count(x => !x.Def.Historical);
        Assert.InRange(plain, 7, 12);
    }

    /// <summary>24 §2.3: the first year of the game has no «Весть» of the court and no system one; the historical ones come in their time.</summary>
    [Theory]
    [InlineData(42UL)]
    [InlineData(43UL)]
    [InlineData(44UL)]
    [InlineData(867UL)]
    [InlineData(868UL)]
    public void QuietStart_NoPlainVesti(ulong seed)
    {
        var (lw, sim) = NewSim(seed);
        Assert.Equal(365, Pace.QuietStartDays);
        GameDate start = lw.World.Date;
        sim.AdvanceTo(GameDate.FromYmd(869, 1, 1));
        List<(EventDef Def, GameDate Fired)> all = Fired(lw.World);
        Assert.DoesNotContain(all, x => !x.Def.Historical && x.Fired - start < Pace.QuietStartDays);
        Assert.Contains(all, x => x.Def.Historical && x.Fired - start < Pace.QuietStartDays);
        Assert.InRange(all.Count(x => !x.Def.Historical), 1, 2); // and the second year is not silent
    }

    /// <summary>24 §2.3: «Второй после короля» comes in the autumn of 867 or later, inside its window.</summary>
    [Theory]
    [InlineData(42UL)]
    [InlineData(43UL)]
    [InlineData(44UL)]
    [InlineData(867UL)]
    [InlineData(868UL)]
    public void Secundarius_NotBeforeOctober(ulong seed)
    {
        var (lw, sim) = NewSim(seed);
        sim.AdvanceTo(GameDate.FromYmd(868, 7, 1));
        GameDate at = Assert.Single(Fired(lw.World), x => x.Def.Id == "ev.p_secundarius_867").Fired;
        Assert.True(at >= GameDate.FromYmd(867, 10, 1) && at <= GameDate.FromYmd(868, 6, 30), at.ToString());
    }

    /// <summary>
    /// 24 §2.6: the pace has no number in the code. The rules written here by hand and the ones of the file give the same world to
    /// the last bit, and another number gives another.
    /// </summary>
    [Fact]
    public void Pace_LoadedFromYaml_SameHash()
    {
        PaceRules Hand() => new()
        {
            QuietStartDays = 365,
            SystemGapMonths = 18,
            NonHistoricalGapDays = 240,
            QuietAfterHistoricalDays = 90,
            HistoricalSpacingDays = 90,
            ShortWindowDays = 150,
            CourtGapEarly = new CourtGap(240, 400),
            CourtGapPeace = new CourtGap(270, 450),
            CourtGapWar = new CourtGap(365, 600),
            CourtEarlyDays = 730,
            CourtGateMinPct = 25,
            CourtRepeatYears = 12,
            CourtMainActorDays = 182,
        };
        ulong file = Hash(null);
        Assert.Equal(file, Hash(Hand()));
        PaceRules dense = Hand(); // the gaps of before, with the quiet start and without it
        dense.NonHistoricalGapDays = 150;
        dense.CourtGapEarly = new CourtGap(150, 270);
        ulong quiet = Hash(dense);
        Assert.NotEqual(file, quiet);
        dense.QuietStartDays = 0;
        Assert.NotEqual(quiet, Hash(dense));
    }

    private static ulong Hash(PaceRules? pace)
    {
        BalanceTables b = BalanceLoader.LoadDirectory(TestPaths.BalanceDir);
        b.Pace = pace ?? b.Pace;
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, b, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        PlayerControl.SetPlayer(lw.World, lw.Character("ch.aethelred_i"));
        sim.AdvanceTo(GameDate.FromYmd(872, 1, 1));
        return lw.World.ComputeHash();
    }

    /// <summary>The file is strict: no key may be missing, unknown or out of its range.</summary>
    [Theory]
    [InlineData("quiet_start_days: 365", "quiet_start_days: -1")]
    [InlineData("quiet_start_days: 365", "quiet_days: 365")]
    [InlineData("  system_gap_months: 18", "  system_gap_months: 18\n  other: 1")]
    [InlineData("gap: {min: 270, target: 450}", "gap: {min: 270, target: 269}")]
    [InlineData("  merge_days: 10", "  merge: 10")]
    [InlineData("mk.balance.pace/1", "mk.balance.pace/2")]
    public void PaceFile_IsStrict(string was, string now)
    {
        string text = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, BalanceLoader.PaceFile)).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(240, BalanceLoader.ParsePace(text, BalanceLoader.PaceFile).NonHistoricalGapDays);
        Assert.Contains(was, text);
        Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParsePace(text.Replace(was, now, StringComparison.Ordinal), BalanceLoader.PaceFile));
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

    /// <summary>A window shorter than <see cref="MK.Sim.Balance.PaceRules.ShortWindowDays"/> (the winter of Athelney) does not wait for the spacing.</summary>
    [Fact]
    public void ShortWindow_IsNotSpaced()
    {
        var (lw, sim) = NewSim(42);
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 3)); // ev.h_eoforwic_867 has just fired
        var king = lw.Character("ch.aethelred_i");
        EventDef athelney = lw.World.EventCatalog.Defs.Single(d => d.Id == "ev.p_athelney_winter_878");
        EventDef raven = lw.World.EventCatalog.Defs.Single(d => d.Id == "ev.p_raven_banner_878");
        Assert.True(EventEngine.HistoricalMayOpen(lw.World, Pace, athelney, king, GameDate.FromYmd(867, 4, 3)));
        Assert.False(EventEngine.HistoricalMayOpen(lw.World, Pace, raven, king, GameDate.FromYmd(867, 4, 3)));
    }

    [Fact]
    public void Eoforwic_StillComesInApril867()
    {
        var (lw, sim) = NewSim(42);
        sim.AdvanceTo(GameDate.FromYmd(867, 4, 2));
        Assert.Contains(lw.World.Events.Active, e => lw.World.EventCatalog.Find(e.Def)!.Id == "ev.h_eoforwic_867");
    }
}
