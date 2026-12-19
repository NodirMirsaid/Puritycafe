namespace MK.Core.Tests;

public class FxTests
{
    [Fact]
    public void Constants_HaveExpectedRawValues()
    {
        Assert.Equal(0L, Fx.Zero.Raw);
        Assert.Equal(1L << 32, Fx.One.Raw);
        Assert.Equal(-(1L << 32), Fx.MinusOne.Raw);
        Assert.Equal(1L << 31, Fx.Half.Raw);
        Assert.Equal(100L << 32, Fx.Hundred.Raw);
        Assert.Equal(1L, Fx.Epsilon.Raw);
        Assert.Equal(long.MaxValue, Fx.MaxValue.Raw);
        Assert.Equal(long.MinValue, Fx.MinValue.Raw);
        Assert.Equal(default, Fx.Zero);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    [InlineData(867)]
    public void FromInt_IsExact(int value)
    {
        Assert.Equal((long)value << 32, Fx.FromInt(value).Raw);
        Assert.Equal((long)value << 32, ((Fx)value).Raw);
        Assert.Equal(value, Fx.FromInt(value).FloorToInt());
        Assert.Equal(Fx.FromInt(value), Fx.FromInt((long)value));
    }

#if DEBUG
    [Theory]
    [InlineData(2147483648L)]
    [InlineData(-2147483649L)]
    [InlineData(long.MaxValue)]
    public void FromInt_Long_OutOfRange_Throws(long value)
    {
        Assert.Throws<OverflowException>(() => Fx.FromInt(value));
    }

    [Fact]
    public void AddSub_Overflow_ThrowsInCheckedBuilds()
    {
        Assert.Throws<OverflowException>(() => Fx.MaxValue + Fx.Epsilon);
        Assert.Throws<OverflowException>(() => Fx.MinValue - Fx.Epsilon);
        Assert.Throws<OverflowException>(() => -Fx.MinValue);
        Assert.Throws<OverflowException>(() => Fx.Abs(Fx.MinValue));
        Assert.Throws<OverflowException>(() => Fx.MaxValue * 2);
        Assert.Throws<OverflowException>(() => Fx.FromInt(65536) * Fx.FromInt(65536));
        Assert.Throws<OverflowException>(() => Fx.MaxValue / Fx.Half);
        Assert.Throws<OverflowException>(() => Fx.MinValue / Fx.MinusOne);
        Assert.Throws<OverflowException>(() => Fx.Parse("2147483648"));
        Assert.Throws<OverflowException>(() => Fx.Pow(Fx.FromInt(2), 31));
    }
#endif

    [Fact]
    public void DivisionByZero_AlwaysThrows()
    {
        Assert.Throws<DivideByZeroException>(() => Fx.One / Fx.Zero);
        Assert.Throws<DivideByZeroException>(() => Fx.One / 0);
        Assert.Throws<DivideByZeroException>(() => Fx.One % Fx.Zero);
        Assert.Throws<DivideByZeroException>(() => Fx.FromRatio(1, 0));
        Assert.Throws<DivideByZeroException>(() => Fx16.One / Fx16.Zero);
    }

    [Fact]
    public void Comparison_IsTotalAndConsistent()
    {
        Fx a = Fx.Parse("1.25"), b = Fx.Parse("-3.5"), c = Fx.Parse("1.25");
        Assert.True(a > b);
        Assert.True(b < a);
        Assert.True(a >= c && a <= c);
        Assert.True(a == c);
        Assert.False(a != c);
        Assert.Equal(1, a.CompareTo(b));
        Assert.Equal(-1, b.CompareTo(a));
        Assert.Equal(0, a.CompareTo(c));
        Assert.Equal(1, a.CompareTo(null));
        Assert.True(a.Equals((object)c));
        Assert.False(a.Equals((object)1.25m));
        Assert.Equal(a.GetHashCode(), c.GetHashCode());
        Assert.Throws<ArgumentException>(() => a.CompareTo("x"));
    }

    [Fact]
    public void Sorting_UsesRawOrder()
    {
        var values = new[] { "3", "-1", "0.5", "-0.25", "2147483647", "-2147483648", "0" }.Select(Fx.Parse).ToList();
        values.Sort();
        Assert.Equal(new[] { "-2147483648", "-1", "-0.25", "0", "0.5", "3", "2147483647" }, values.Select(v => v.ToString()));
    }

    [Theory]
    [InlineData("1", "2", "1", "2")]
    [InlineData("-1", "2", "-1", "2")]
    [InlineData("5", "5", "5", "5")]
    [InlineData("-0.0001", "-0.0002", "-0.0002", "-0.0001")]
    public void MinMax(string a, string b, string min, string max)
    {
        Assert.Equal(Fx.Parse(min), Fx.Min(Fx.Parse(a), Fx.Parse(b)));
        Assert.Equal(Fx.Parse(max), Fx.Max(Fx.Parse(a), Fx.Parse(b)));
        Assert.Equal(Fx.Parse(min), Fx.Min(Fx.Parse(b), Fx.Parse(a)));
        Assert.Equal(Fx.Parse(max), Fx.Max(Fx.Parse(b), Fx.Parse(a)));
    }

    [Theory]
    [InlineData("5", "0", "10", "5")]
    [InlineData("-5", "0", "10", "0")]
    [InlineData("15", "0", "10", "10")]
    [InlineData("0", "0", "0", "0")]
    [InlineData("300.5", "0", "300", "300")]
    [InlineData("-100.0001", "-100", "100", "-100")]
    public void Clamp(string value, string min, string max, string expected)
    {
        Assert.Equal(Fx.Parse(expected), Fx.Clamp(Fx.Parse(value), Fx.Parse(min), Fx.Parse(max)));
    }

    [Fact]
    public void Clamp_InvalidRange_Throws()
    {
        Assert.Throws<ArgumentException>(() => Fx.Clamp(Fx.One, Fx.FromInt(2), Fx.One));
        Assert.Throws<ArgumentException>(() => Fx16.Clamp(Fx16.One, Fx16.FromInt(2), Fx16.One));
    }

    [Theory]
    [InlineData("3.5", "3.5", 1)]
    [InlineData("-3.5", "3.5", -1)]
    [InlineData("0", "0", 0)]
    [InlineData("-0.00000000023283064365386962890625", "0.00000000023283064365386962890625", -1)]
    public void AbsSign(string value, string abs, int sign)
    {
        Assert.Equal(Fx.Parse(abs), Fx.Abs(Fx.Parse(value)));
        Assert.Equal(sign, Fx.Sign(Fx.Parse(value)));
    }

    [Theory]
    [InlineData("7", "3", "1")]
    [InlineData("-7", "3", "-1")]
    [InlineData("7.5", "2", "1.5")]
    [InlineData("-7.5", "-2", "-1.5")]
    [InlineData("1", "0.3", "0.1")]
    public void Remainder_HasSignOfDividend(string a, string b, string expected)
    {
        Fx r = Fx.Parse(a) % Fx.Parse(b);
        Assert.Equal(Fx.Parse(a).Raw % Fx.Parse(b).Raw, r.Raw);
        Assert.Equal(Fx.Parse(expected).ToString(6), r.ToString(6));
    }

    [Fact]
    public void Remainder_ByMinusEpsilon_DoesNotThrow()
    {
        Assert.Equal(Fx.Zero, Fx.MinValue % Fx.FromRaw(-1));
    }

    [Theory]
    [InlineData("10", 3, "30")]
    [InlineData("-2.5", 4, "-10")]
    [InlineData("0.1", 10, "1.0000000009")]
    public void MulByInt_IsExact(string a, int b, string expected)
    {
        Fx x = Fx.Parse(a);
        Assert.Equal(x.Raw * b, (x * b).Raw);
        Assert.Equal(x.Raw * b, (b * x).Raw);
        Assert.Equal(expected, (x * b).ToString());
    }

    [Theory]
    [InlineData("10", 4, "2.5")]
    [InlineData("1", 3, "0.3333333333")]
    [InlineData("-1", 3, "-0.3333333333")]
    [InlineData("2", -3, "-0.6666666667")]
    public void DivByInt_Rounds(string a, int b, string expected)
    {
        Assert.Equal(expected, (Fx.Parse(a) / b).ToString());
        Assert.Equal((Fx.Parse(a) / Fx.FromInt(b)).Raw, (Fx.Parse(a) / b).Raw);
    }

    [Fact]
    public void DivByInt_TieRoundsAwayFromZero()
    {
        Assert.Equal(2L, (Fx.FromRaw(3) / 2).Raw);
        Assert.Equal(-2L, (Fx.FromRaw(-3) / 2).Raw);
        Assert.Equal(1L, (Fx.FromRaw(5) / 4).Raw);
    }

    [Fact]
    public void Pow_SpecialCases()
    {
        Assert.Equal(Fx.One, Fx.Pow(Fx.Zero, 0));
        Assert.Equal(Fx.FromInt(1024), Fx.Pow(Fx.FromInt(2), 10));
        Assert.Equal(Fx.Parse("0.125"), Fx.Pow(Fx.FromInt(2), -3));
        Assert.Equal(Fx.MinusOne, Fx.Pow(Fx.MinusOne, int.MaxValue));
        Assert.Equal(Fx.One, Fx.Pow(Fx.One, int.MinValue));
        Assert.Equal(Fx16.FromInt(1024), Fx16.Pow(Fx16.FromInt(2), 10));
        Assert.Equal(Fx16.Parse("0.25"), Fx16.Pow(Fx16.FromInt(2), -2));
    }

    [Fact]
    public void FloorFrac_Decompose()
    {
        Fx v = Fx.Parse("-2.75");
        Assert.Equal(Fx.FromInt(-3), v.Floor());
        Assert.Equal(Fx.Parse("0.25"), v.Frac());
        Assert.Equal(v, v.Floor() + v.Frac());
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("+")]
    [InlineData(".")]
    [InlineData("1.2.3")]
    [InlineData("1e5")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1,5")]
    [InlineData("0x10")]
    [InlineData("--1")]
    [InlineData("NaN")]
    public void Parse_RejectsMalformedInput(string text)
    {
        Assert.Throws<FormatException>(() => Fx.Parse(text));
        Assert.False(Fx.TryParse(text, out _));
        Assert.Throws<FormatException>(() => Fx16.Parse(text));
        Assert.False(Fx16.TryParse(text, out _));
    }

    [Fact]
    public void TryParse_Null_And_OutOfRange_ReturnFalse()
    {
        Assert.False(Fx.TryParse(null, out _));
        Assert.False(Fx.TryParse("2147483648", out _));
        Assert.False(Fx.TryParse("-2147483648.0000000002", out _));
        Assert.False(Fx16.TryParse("32768", out _));
        Assert.True(Fx16.TryParse("-32768", out Fx16 min));
        Assert.Equal(Fx16.MinValue, min);
    }

    [Fact]
    public void ToString_IsCultureInvariant()
    {
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ru-RU");
            Assert.Equal("-1234.5", Fx.Parse("-1234.5").ToString());
            Assert.Equal("1234.5", Fx16.Parse("1234.5").ToString());
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Fact]
    public void ToString_DecimalsArgumentValidated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Fx.One.ToString(-1));
        Assert.Equal("0.33", Fx.FromRatio(1, 3).ToString(2));
        Assert.Equal("0.6667", Fx.FromRatio(2, 3).ToString(4));
    }

    [Fact]
    public void Fx16_Basics()
    {
        Assert.Equal(1 << 16, Fx16.One.Raw);
        Assert.Equal(Fx16.FromInt(3), Fx16.FromInt(1) + Fx16.FromInt(2));
        Assert.Equal(Fx16.FromInt(-1), Fx16.FromInt(1) - Fx16.FromInt(2));
        Assert.Equal(Fx16.FromInt(6), Fx16.FromInt(2) * 3);
        Assert.Equal(Fx16.Parse("2.5"), Fx16.FromInt(10) / 4);
        Assert.Equal(Fx16.FromRatio(1, 3), Fx16.One / Fx16.FromInt(3));
        Assert.Equal(Fx16.Parse("0.25"), Fx16.Min(Fx16.Parse("0.25"), Fx16.One));
        Assert.Equal(Fx16.One, Fx16.Max(Fx16.Parse("0.25"), Fx16.One));
        Assert.Equal(Fx16.FromInt(10), Fx16.Clamp(Fx16.FromInt(12), Fx16.Zero, Fx16.FromInt(10)));
        Assert.Equal(Fx16.FromInt(3), Fx16.Abs(Fx16.FromInt(-3)));
        Assert.Equal(-1, Fx16.Sign(Fx16.FromInt(-3)));
        Assert.Equal(-3, Fx16.Parse("-2.5").RoundToInt());
        Assert.Equal(-3, Fx16.Parse("-2.5").FloorToInt());
        Assert.Equal(Fx.Parse("1.5"), (Fx)Fx16.Parse("1.5"));
        Assert.Equal(Fx16.Parse("1.5"), Fx.Parse("1.5").ToFx16());
        Assert.True(Fx16.Parse("1.5") > Fx16.One);
        Assert.Equal(0, Fx16.One.CompareTo(Fx16.FromInt(1)));
        Assert.True(Fx16.One.Equals((object)Fx16.FromInt(1)));
        Assert.Equal("10", Fx16.FromInt(10).ToString(0));
    }

#if DEBUG
    [Fact]
    public void Fx16_Overflow_ThrowsInCheckedBuilds()
    {
        Assert.Throws<OverflowException>(() => Fx16.FromInt(32768));
        Assert.Throws<OverflowException>(() => Fx16.MaxValue + Fx16.Epsilon);
        Assert.Throws<OverflowException>(() => Fx16.FromInt(200) * Fx16.FromInt(200));
        Assert.Throws<OverflowException>(() => -Fx16.MinValue);
        Assert.Throws<OverflowException>(() => Fx.FromInt(40000).ToFx16());
    }
#endif
}
