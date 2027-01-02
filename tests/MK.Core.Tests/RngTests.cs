namespace MK.Core.Tests;

public class RngTests
{
    private const int Samples = 1_000_000;

    /// <summary>Upper 1 % critical value of chi-square (Wilson–Hilferty approximation, test-only doubles).</summary>
    private static double ChiSquareCritical99(int degreesOfFreedom)
    {
        const double z = 2.326347874; // standard normal 0.99 quantile
        double k = degreesOfFreedom;
        double t = 1 - (2 / (9 * k)) + (z * Math.Sqrt(2 / (9 * k)));
        return k * t * t * t;
    }

    private static double ChiSquare(long[] counts, long total)
    {
        double expected = (double)total / counts.Length;
        double sum = 0;
        foreach (long c in counts)
        {
            double d = c - expected;
            sum += d * d / expected;
        }

        return sum;
    }

    [Fact]
    public void Value_IsPureFunctionOfSeedStreamCounter()
    {
        var a = new Rng(42, 7);
        for (ulong i = 0; i < 1000; i++)
        {
            ulong v = a.NextU64();
            Assert.Equal(Rng.At(42, 7, i), v);
            Assert.Equal(v, new Rng(42, 7, i).NextU64());
        }

        Assert.Equal(1000UL, a.Counter);
    }

    [Fact]
    public void GoldenValues_ArePinned()
    {
        // Regression pin for cross-platform determinism (SIM-03/SIM-12): must never change silently.
        Assert.Equal(Golden0, Rng.At(42, 0, 0));
        Assert.Equal(Golden1, Rng.At(42, 0, 1));
        Assert.Equal(Golden2, Rng.At(42, 1, 0));
        Assert.Equal(Golden3, Rng.At(0, 0, 0));
        Assert.Equal(GoldenFor, Rng.For(867, 1, 2, 3, 4).NextU64());
    }

    // Pinned values; independently re-derived with a Python model of the algorithm.
    private const ulong Golden0 = 0x8F307183E31EC5A7UL;
    private const ulong Golden1 = 0x94D50C73D8270B0AUL;
    private const ulong Golden2 = 0x72274C4E3508AA41UL;
    private const ulong Golden3 = 0xFC0415BD76A1FB9CUL;
    private const ulong GoldenFor = 0x5A37CF2A573FEBC0UL;

    [Fact]
    public void DifferentStreamsAndSeeds_DifferAndAreUncorrelated()
    {
        var s0 = new Rng(1, 0);
        var s1 = new Rng(1, 1);
        var t0 = new Rng(2, 0);
        long equalBits01 = 0, equalBitsSeeds = 0;
        const int n = 100_000;
        for (int i = 0; i < n; i++)
        {
            ulong a = s0.NextU64(), b = s1.NextU64(), c = t0.NextU64();
            equalBits01 += 64 - System.Numerics.BitOperations.PopCount(a ^ b);
            equalBitsSeeds += 64 - System.Numerics.BitOperations.PopCount(a ^ c);
        }

        // Expect 50 % equal bits; sigma of the fraction is 0.5 / sqrt(64 n) ~ 0.0002.
        Assert.InRange(equalBits01 / (64.0 * n), 0.497, 0.503);
        Assert.InRange(equalBitsSeeds / (64.0 * n), 0.497, 0.503);
    }

    [Fact]
    public void Combine_IsOrderSensitive()
    {
        Assert.NotEqual(Rng.Combine(Rng.Combine(1, 2), 3), Rng.Combine(Rng.Combine(1, 3), 2));
        Assert.NotEqual(Rng.For(5, 1, 2, 3).NextU64(), Rng.For(5, 1, 3, 2).NextU64());
        Assert.Equal(Rng.For(5, 1, 2, 3).NextU64(), Rng.For(5, 1, 2, 3).NextU64());
    }

    [Fact]
    public void NextInt_ChiSquare_100Buckets_OneMillionSamples()
    {
        var rng = new Rng(867, 1066);
        var counts = new long[100];
        for (int i = 0; i < Samples; i++)
        {
            counts[rng.NextInt(100)]++;
        }

        double chi = ChiSquare(counts, Samples);
        Assert.True(chi < ChiSquareCritical99(99), $"chi-square {chi} >= critical {ChiSquareCritical99(99)}");
    }

    [Fact]
    public void NextU64_ByteChiSquare_AllEightBytePositions()
    {
        var rng = new Rng(2026, 3);
        var counts = new long[8][];
        for (int b = 0; b < 8; b++)
        {
            counts[b] = new long[256];
        }

        const int n = Samples / 4;
        for (int i = 0; i < n; i++)
        {
            ulong v = rng.NextU64();
            for (int b = 0; b < 8; b++)
            {
                counts[b][(v >> (8 * b)) & 0xFF]++;
            }
        }

        for (int b = 0; b < 8; b++)
        {
            double chi = ChiSquare(counts[b], n);
            Assert.True(chi < ChiSquareCritical99(255), $"byte {b}: chi-square {chi}");
        }
    }

    [Fact]
    public void SerialPairs_ChiSquare()
    {
        var rng = new Rng(9, 9);
        var counts = new long[256];
        int prev = rng.NextInt(16);
        for (int i = 0; i < Samples / 2; i++)
        {
            int cur = rng.NextInt(16);
            counts[(prev * 16) + cur]++;
            prev = cur;
        }

        double chi = ChiSquare(counts, Samples / 2);
        Assert.True(chi < ChiSquareCritical99(255), $"chi-square {chi}");
    }

    [Fact]
    public void AdjacentCounters_AcrossManyStreams_AreUniform()
    {
        // Counter-based use: value #0 of 10^6 different streams (e.g. one per character per day).
        var counts = new long[64];
        for (ulong s = 0; s < (ulong)Samples / 4; s++)
        {
            counts[Rng.At(123, s, 0) >> 58]++;
        }

        Assert.True(ChiSquare(counts, Samples / 4) < ChiSquareCritical99(63));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(1000)]
    [InlineData(int.MaxValue)]
    public void NextInt_StaysInRange(int max)
    {
        var rng = new Rng(5, (ulong)max);
        for (int i = 0; i < 10_000; i++)
        {
            int v = rng.NextInt(max);
            Assert.InRange(v, 0, max - 1);
        }
    }

    [Theory]
    [InlineData(-10, 10)]
    [InlineData(int.MinValue, int.MaxValue)]
    [InlineData(int.MinValue, int.MinValue + 1)]
    [InlineData(5, 6)]
    public void NextIntMinMax_StaysInRange(int min, int max)
    {
        var rng = new Rng(6, 6);
        for (int i = 0; i < 10_000; i++)
        {
            int v = rng.NextInt(min, max);
            Assert.True(v >= min && v < max);
        }
    }

    [Fact]
    public void NextInt_InvalidArguments_Throw()
    {
        var rng = new Rng(1, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(-5));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(3, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextFx(Fx.One, Fx.Zero));
    }

    [Fact]
    public void NextFx01_IsInUnitInterval_AndUniform()
    {
        var rng = new Rng(77, 1);
        var counts = new long[50];
        const int n = 200_000;
        for (int i = 0; i < n; i++)
        {
            Fx v = rng.NextFx01();
            Assert.True(v >= Fx.Zero && v < Fx.One);
            counts[(v * 50).FloorToInt()]++;
        }

        Assert.True(ChiSquare(counts, n) < ChiSquareCritical99(49));
    }

    [Fact]
    public void NextFx_IsInRange()
    {
        var rng = new Rng(78, 1);
        Fx min = Fx.Parse("-2.5"), max = Fx.Parse("7.25");
        for (int i = 0; i < 10_000; i++)
        {
            Fx v = rng.NextFx(min, max);
            Assert.True(v >= min && v < max);
        }
    }

    [Fact]
    public void Chance_EdgeProbabilities_AndConsumption()
    {
        var rng = new Rng(3, 3);
        for (int i = 0; i < 10_000; i++)
        {
            Assert.False(rng.Chance(Fx.Zero));
            Assert.False(rng.Chance(Fx.FromInt(-1)));
            Assert.True(rng.Chance(Fx.One));
            Assert.True(rng.Chance(Fx.FromInt(5)));
        }

        Assert.Equal(40_000UL, rng.Counter); // exactly one draw per call
    }

    [Theory]
    [InlineData("0.3")]
    [InlineData("0.01")]
    [InlineData("0.5")]
    [InlineData("0.999")]
    public void Chance_Frequency_MatchesProbability(string p)
    {
        Fx prob = Fx.Parse(p);
        var rng = new Rng(4, 4);
        const int n = 200_000;
        int hits = 0;
        for (int i = 0; i < n; i++)
        {
            if (rng.Chance(prob))
            {
                hits++;
            }
        }

        double pd = double.Parse(p, System.Globalization.CultureInfo.InvariantCulture);
        double sigma = Math.Sqrt(n * pd * (1 - pd));
        Assert.InRange(hits, (n * pd) - (5 * sigma), (n * pd) + (5 * sigma));
    }

    [Fact]
    public void ChancePercent_Works()
    {
        var rng = new Rng(8, 8);
        Assert.False(rng.ChancePercent(0));
        Assert.True(rng.ChancePercent(100));
    }

    [Fact]
    public void Struct_CopySemantics_AreExplicit()
    {
        var a = new Rng(1, 2);
        Rng b = a;
        ulong first = a.NextU64();
        Assert.Equal(first, b.NextU64()); // the copy has its own cursor
        Advance(ref a);
        Assert.Equal(2UL + 1UL, a.Counter);
    }

    private static void Advance(ref Rng rng)
    {
        rng.NextU64();
        rng.NextU64();
    }
}
