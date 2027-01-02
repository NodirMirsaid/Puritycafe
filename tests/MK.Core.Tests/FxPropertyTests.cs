using System.Numerics;

namespace MK.Core.Tests;

/// <summary>
/// Property tests: Fx/Fx16 kernels against a BigInteger reference on 10^6 pseudo-random cases
/// (08 SIM-02 acceptance: no discrepancies). Inputs come from the deterministic Rng, so failures
/// are reproducible.
/// </summary>
public class FxPropertyTests
{
    private const int Cases = 1_000_000;
    private static readonly BigInteger One = BigInteger.One << 32;

    private static BigInteger RoundDiv(BigInteger n, BigInteger d)
    {
        bool negative = (n.Sign < 0) ^ (d.Sign < 0);
        BigInteger q = BigInteger.DivRem(BigInteger.Abs(n), BigInteger.Abs(d), out BigInteger r);
        if (r * 2 >= BigInteger.Abs(d))
        {
            q += 1;
        }

        return negative ? -q : q;
    }

    private static bool FitsLong(BigInteger v) => v >= long.MinValue && v <= long.MaxValue;

    /// <summary>Random raw value whose magnitude has a random bit length, so all scales are covered.</summary>
    private static long RandomRaw(ref Rng rng, int maxBits)
    {
        int bits = rng.NextInt(maxBits + 1);
        if (bits == 64)
        {
            return (long)rng.NextU64();
        }

        ulong mag = bits == 0 ? 0 : rng.NextU64() >> (64 - bits);
        long v = (long)mag;
        return rng.NextInt(2) == 0 ? v : -v;
    }

    [Fact]
    public void Mul_MatchesBigInteger_OneMillionCases()
    {
        var rng = new Rng(20261217, 1);
        int overflowChecked = 0;
        for (int i = 0; i < Cases; i++)
        {
            long a = RandomRaw(ref rng, 63);
            // Keep most products in range (overflow cases are covered separately below).
            int budget = Math.Clamp(94 - BitLength(a), 0, 63);
            long b = RandomRaw(ref rng, budget);
            BigInteger expected = RoundDiv((BigInteger)a * b, One);
            if (FitsLong(expected))
            {
                long actual = Fx.MulRaw(a, b);
                if (actual != (long)expected)
                {
                    Assert.Fail($"case {i}: {a} * {b}: expected {expected}, got {actual}");
                }
            }
            else
            {
                overflowChecked++;
#if DEBUG
                Assert.Throws<OverflowException>(() => Fx.MulRaw(a, b));
#endif
            }
        }

        Assert.True(overflowChecked < Cases / 10);
    }

    [Fact]
    public void Div_MatchesBigInteger_OneMillionCases()
    {
        var rng = new Rng(20261217, 2);
        for (int i = 0; i < Cases; i++)
        {
            long a = RandomRaw(ref rng, 63);
            long b = RandomRaw(ref rng, 63);
            if (b == 0)
            {
                Assert.Throws<DivideByZeroException>(() => Fx.DivRaw(a, b));
                continue;
            }

            // Bound the quotient so that overflow (exception) cases stay rare and fast.
            if (BitLength(a) - BitLength(b) > 29)
            {
                b = b >= 0 ? b | (1L << 40) : b - (1L << 40);
            }

            BigInteger expected = RoundDiv((BigInteger)a << 32, b);
            if (FitsLong(expected))
            {
                long actual = Fx.DivRaw(a, b);
                if (actual != (long)expected)
                {
                    Assert.Fail($"case {i}: {a} / {b}: expected {expected}, got {actual}");
                }
            }
#if DEBUG
            else
            {
                Assert.Throws<OverflowException>(() => Fx.DivRaw(a, b));
            }
#endif
        }
    }

    [Fact]
    public void Mul_OverflowDetection_MatchesBigInteger()
    {
        var rng = new Rng(7, 3);
        for (int i = 0; i < 20_000; i++)
        {
            long a = (long)rng.NextU64();
            long b = RandomRaw(ref rng, 63);
            BigInteger expected = RoundDiv((BigInteger)a * b, One);
            if (FitsLong(expected))
            {
                Assert.Equal((long)expected, Fx.MulRaw(a, b));
            }
#if DEBUG
            else
            {
                Assert.Throws<OverflowException>(() => Fx.MulRaw(a, b));
            }
#endif
        }
    }

    [Fact]
    public void AddSub_MatchesBigInteger()
    {
        var rng = new Rng(11, 4);
        for (int i = 0; i < 200_000; i++)
        {
            long a = RandomRaw(ref rng, 62);
            long b = RandomRaw(ref rng, 62);
            Assert.Equal((BigInteger)a + b, (BigInteger)(Fx.FromRaw(a) + Fx.FromRaw(b)).Raw);
            Assert.Equal((BigInteger)a - b, (BigInteger)(Fx.FromRaw(a) - Fx.FromRaw(b)).Raw);
        }
    }

    [Fact]
    public void ParseToString_RoundTrips()
    {
        var rng = new Rng(13, 5);
        for (int i = 0; i < 100_000; i++)
        {
            long raw = RandomRaw(ref rng, 64);
            Fx v = Fx.FromRaw(raw);
            Assert.Equal(raw, Fx.Parse(v.ToString()).Raw);
        }

        Assert.Equal(long.MaxValue, Fx.Parse(Fx.MaxValue.ToString()).Raw);
        Assert.Equal(long.MinValue, Fx.Parse(Fx.MinValue.ToString()).Raw);
    }

    [Fact]
    public void Fx16_MulDiv_MatchesBigInteger_OneMillionCases()
    {
        var rng = new Rng(17, 6);
        for (int i = 0; i < Cases; i++)
        {
            int a = (int)RandomRaw(ref rng, 31);
            int b = (int)RandomRaw(ref rng, 31);
            BigInteger mul = RoundDiv((BigInteger)a * b, 1 << 16);
            if (mul >= int.MinValue && mul <= int.MaxValue)
            {
                Assert.Equal((int)mul, Fx16.MulRaw(a, b));
            }

            if (b != 0)
            {
                BigInteger div = RoundDiv((BigInteger)a << 16, b);
                if (div >= int.MinValue && div <= int.MaxValue)
                {
                    Assert.Equal((int)div, Fx16.DivRaw(a, b));
                }
            }
        }
    }

    [Fact]
    public void Fx16_ToFxAndBack_IsExact_AndFromFxRounds()
    {
        var rng = new Rng(19, 7);
        for (int i = 0; i < 100_000; i++)
        {
            int raw = (int)rng.NextU32();
            Fx16 v = Fx16.FromRaw(raw);
            Assert.Equal((long)raw << 16, v.ToFx().Raw);
            Assert.Equal(raw, Fx16.FromFx(v.ToFx()).Raw);

            long wide = RandomRaw(ref rng, 46);
            BigInteger expected = RoundDiv(wide, 1 << 16);
            Assert.Equal((int)expected, Fx16.FromFx(Fx.FromRaw(wide)).Raw);
        }
    }

    [Fact]
    public void Algebraic_Properties_Hold()
    {
        var rng = new Rng(23, 8);
        for (int i = 0; i < 100_000; i++)
        {
            Fx a = Fx.FromRaw(RandomRaw(ref rng, 45));
            Fx b = Fx.FromRaw(RandomRaw(ref rng, 45));
            Assert.Equal(a * b, b * a);
            Assert.Equal(-(a * b), (-a) * b);
            Assert.Equal(a, a * Fx.One);
            Assert.Equal(a + b - b, a);
            if (Fx.Abs(b) >= Fx.One)
            {
                Assert.Equal(-(a / b), (-a) / b);
            }

            // Rounding error of one multiplication is at most half an ulp.
            BigInteger exact = (BigInteger)a.Raw * b.Raw;
            BigInteger got = (BigInteger)(a * b).Raw << 32;
            Assert.True(BigInteger.Abs(exact - got) <= One / 2);
        }
    }

    private static int BitLength(long v)
    {
        ulong m = v < 0 ? (ulong)(-(v + 1)) + 1 : (ulong)v;
        int bits = 0;
        while (m != 0)
        {
            bits++;
            m >>= 1;
        }

        return bits;
    }
}
