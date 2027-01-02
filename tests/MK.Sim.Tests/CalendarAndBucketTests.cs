using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.Synthetic;
using MK.Sim.Time;

namespace MK.Sim.Tests;

/// <summary>SIM-05: Julian calendar, daily tick, bucketed monthly/yearly processing, speed independence.</summary>
public class CalendarAndBucketTests
{
    [Theory]
    [InlineData(867, 1, 1)]
    [InlineData(1066, 9, 1)]
    [InlineData(900, 2, 29)] // Julian: 900 is a leap year (Gregorian: not)
    [InlineData(1100, 2, 29)]
    public void StartDates_RoundTrip(int y, int m, int d)
    {
        GameDate date = GameDate.FromYmd(y, m, d);
        Assert.Equal((y, m, d), (date.Year, date.Month, date.Day));
        Assert.Equal(date, GameDate.Parse(date.ToString()));
    }

    [Fact]
    public void JulianLeapRule_EveryFourthYear()
    {
        Assert.True(GameDate.IsLeapYear(868));
        Assert.True(GameDate.IsLeapYear(900));
        Assert.True(GameDate.IsLeapYear(1300));
        Assert.False(GameDate.IsLeapYear(1066));
        Assert.Equal(366, GameDate.StartOfYear(901) - GameDate.StartOfYear(900));
        Assert.Equal(365, GameDate.StartOfYear(1067) - GameDate.StartOfYear(1066));
        Assert.Equal(GameDate.FromYmd(900, 3, 1), GameDate.FromYmd(900, 2, 28).AddDays(2));
    }

    [Fact]
    public void MonthlyBuckets_EachDueExactlyOncePerMonth()
    {
        // Covers 31-, 30-, 29- (leap February) and 28-day months.
        for (int year = 867; year <= 868; year++)
        {
            for (int month = 1; month <= 12; month++)
            {
                var hits = new int[Buckets.MonthlyBuckets];
                for (int day = 1; day <= GameDate.DaysInMonth(year, month); day++)
                {
                    if (Buckets.MonthlyDue(GameDate.FromYmd(year, month, day), out int first, out int last))
                    {
                        for (int b = first; b <= last; b++)
                        {
                            hits[b]++;
                        }
                    }
                }

                Assert.All(hits, h => Assert.Equal(1, h));
            }
        }
    }

    [Fact]
    public void YearlyBuckets_EachDueExactlyOncePerYear()
    {
        foreach (int year in new[] { 867, 868 })
        {
            var hits = new int[Buckets.YearlyBuckets];
            for (GameDate d = GameDate.StartOfYear(year); d <= GameDate.EndOfYear(year); d = d.AddDays(1))
            {
                if (Buckets.YearlyDue(d, out int b))
                {
                    hits[b]++;
                }
            }

            Assert.All(hits, h => Assert.Equal(1, h));
        }
    }

    [Fact]
    public void BucketsAreSpreadAcrossDays()
    {
        var schedule = new BucketSchedule(Buckets.MonthlyBuckets, Simulation.CharacterBucketSalt);
        schedule.Cover(3000);
        int min = int.MaxValue, max = 0, total = 0;
        for (int b = 0; b < Buckets.MonthlyBuckets; b++)
        {
            int n = schedule.Slots(b).Count;
            total += n;
            min = Math.Min(min, n);
            max = Math.Max(max, n);
            Assert.Equal(schedule.Slots(b).OrderBy(x => x), schedule.Slots(b)); // ascending
        }

        Assert.Equal(3000, total);
        Assert.InRange(min, 60, 100); // expected 100 per bucket; no empty or overloaded day
        Assert.InRange(max, 100, 140);
    }

    [Fact]
    public void CharacterMonthlySystem_SeesEveryLiveCharacterOncePerMonth()
    {
        var sim = new Simulation(SyntheticWorldBuilder.Build(5, TestPaths.Balance).World, TestPaths.Balance);
        var probe = new CountingSystem();
        sim.CharacterMonthly.Add(probe);
        sim.AdvanceTo(GameDate.FromYmd(867, 1, 31)); // ticks Jan 2..31: buckets 1..29 run, bucket 0 is due on Jan 1 (already past)
        sim.AdvanceTo(GameDate.FromYmd(867, 3, 1)); // all of February (28 days) and 1 March
        probe.Counts.Clear();
        sim.AdvanceTo(GameDate.FromYmd(868, 3, 1)); // twelve full months, crossing leap February 868

        int live = 0;
        foreach (CharacterId id in sim.World.Characters)
        {
            live++;
            Assert.Equal(12, probe.Counts.GetValueOrDefault(id));
        }

        Assert.Equal(live, probe.Counts.Count);
    }

    [Fact]
    public void DailyTick_AdvancesDateAndRunsPulsesOnTheFirst()
    {
        var sim = new Simulation(SyntheticWorldBuilder.Build(5, TestPaths.Balance).World, TestPaths.Balance);
        var monthly = new PulseProbe();
        sim.Monthly.Add(monthly);
        sim.Yearly.Add(monthly);
        sim.AdvanceTo(GameDate.FromYmd(869, 1, 1));
        Assert.Equal(GameDate.FromYmd(869, 1, 1), sim.World.Date);
        Assert.Equal(24, monthly.Months.Count);
        Assert.All(monthly.Months, d => Assert.Equal(1, d.Day));
        Assert.Equal(new[] { 868, 869 }, monthly.Years);
        Assert.Equal(new[] { 868, 869 }, sim.YearHashes.Select(kv => kv.Key));
    }

    [Fact]
    public void StepAndBatchTicking_GiveTheSameHash()
    {
        // "Speed 1" (one day per call) vs "speed 5" (batches of 40 days) vs one big batch.
        var a = new Simulation(SyntheticWorldBuilder.Build(9, TestPaths.Balance).World, TestPaths.Balance);
        var b = new Simulation(SyntheticWorldBuilder.Build(9, TestPaths.Balance).World, TestPaths.Balance);
        var c = new Simulation(SyntheticWorldBuilder.Build(9, TestPaths.Balance).World, TestPaths.Balance);
        GameDate end = GameDate.FromYmd(870, 7, 15);
        while (a.World.Date < end)
        {
            a.Tick();
        }

        while (b.World.Date < end)
        {
            b.AdvanceDays(Math.Min(40, end - b.World.Date));
        }

        c.AdvanceTo(end);
        Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
        Assert.Equal(a.World.ComputeHash(), c.World.ComputeHash());
        Assert.Equal(a.YearHashes, c.YearHashes);
    }

    private sealed class CountingSystem : ICharacterMonthlySystem
    {
        public Dictionary<CharacterId, int> Counts { get; } = new();

        public string Name => "counting";

        public void Run(World world, CharacterId character, in TickContext ctx)
            => Counts[character] = Counts.GetValueOrDefault(character) + 1;
    }

    private sealed class PulseProbe : IMonthlySystem, IYearlySystem
    {
        public List<GameDate> Months { get; } = new();

        public List<int> Years { get; } = new();

        public string Name => "probe";

        public void RunMonthly(World world, in TickContext ctx) => Months.Add(ctx.Date);

        public void RunYearly(World world, in TickContext ctx) => Years.Add(ctx.Date.Year);
    }
}
