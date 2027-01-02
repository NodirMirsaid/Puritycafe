using MK.Core;

namespace MK.Core.Tests;

/// <summary>
/// R-08: integer conversions of <see cref="Fx"/> near the ends of the range. In checked builds
/// (DEBUG / MK_CHECKED) a result outside <see cref="int"/> throws; otherwise it wraps deterministically.
/// </summary>
public class FxIntConversionTests
{
    /// <summary>2^31 - 1/2: the smallest value whose nearest integer is 2^31.</summary>
    private static readonly Fx RoundOverflowEdge = Fx.FromRaw(long.MaxValue - (long)(uint.MaxValue / 2));

    [Fact]
    public void Conversions_AtRangeEnds_InsideInt()
    {
        Assert.Equal(int.MaxValue, Fx.MaxValue.FloorToInt());
        Assert.Equal(int.MaxValue, Fx.MaxValue.TruncateToInt());
        Assert.Equal(int.MinValue, Fx.MinValue.FloorToInt());
        Assert.Equal(int.MinValue, Fx.MinValue.CeilToInt());
        Assert.Equal(int.MinValue, Fx.MinValue.TruncateToInt());
        Assert.Equal(int.MinValue, Fx.MinValue.RoundToInt());
        Assert.Equal(int.MaxValue, Fx.FromInt(int.MaxValue).CeilToInt());
        Assert.Equal(int.MaxValue, Fx.FromInt(int.MaxValue).RoundToInt());
        Assert.Equal(int.MinValue, (Fx.MinValue + Fx.Half).RoundToInt());
        Assert.Equal(int.MinValue + 1, (Fx.MinValue + Fx.Half).CeilToInt());
    }

    [Fact]
    public void RoundToInt_JustBelowTheEdge_DoesNotOverflow()
    {
        Fx below = Fx.FromRaw(RoundOverflowEdge.Raw - 1);
        Assert.Equal(int.MaxValue, below.RoundToInt());
    }

    [Fact]
    public void Conversions_OrdinaryValues()
    {
        Fx x = Fx.FromRatio(-5, 2);
        Assert.Equal(-3, x.FloorToInt());
        Assert.Equal(-2, x.CeilToInt());
        Assert.Equal(-2, x.TruncateToInt());
        Assert.Equal(-3, x.RoundToInt());
        Fx y = Fx.FromRatio(7, 4);
        Assert.Equal(1, y.FloorToInt());
        Assert.Equal(2, y.CeilToInt());
        Assert.Equal(1, y.TruncateToInt());
        Assert.Equal(2, y.RoundToInt());
    }

#if DEBUG || MK_CHECKED
    [Fact]
    public void Overflow_ThrowsInCheckedBuilds()
    {
        Assert.Throws<OverflowException>(() => Fx.MaxValue.CeilToInt());
        Assert.Throws<OverflowException>(() => Fx.MaxValue.RoundToInt());
        Assert.Throws<OverflowException>(() => RoundOverflowEdge.RoundToInt());
        Assert.Throws<OverflowException>(() => (Fx.FromInt(int.MaxValue) + Fx.Epsilon).CeilToInt());
    }
#else
    [Fact]
    public void Overflow_WrapsDeterministicallyInUncheckedBuilds()
    {
        Assert.Equal(int.MinValue, Fx.MaxValue.CeilToInt());
        Assert.Equal(int.MinValue, Fx.MaxValue.RoundToInt());
        Assert.Equal(int.MinValue, RoundOverflowEdge.RoundToInt());
    }
#endif
}
