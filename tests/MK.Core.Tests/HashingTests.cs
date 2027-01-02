using System.Text;
using MK.Core.Hashing;

namespace MK.Core.Tests;

public class HashingTests
{
    [Theory]
    [InlineData("", 0xCBF29CE484222325UL)]
    [InlineData("a", 0xAF63DC4C8601EC8CUL)]
    [InlineData("foobar", 0x85944171F73967E8UL)]
    public void Fnv1a64_KnownVectors(string text, ulong expected)
    {
        Assert.Equal(expected, Fnv1a64.Hash(text));
        Assert.Equal(expected, Fnv1a64.Hash(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void Fnv1a64_Incremental_EqualsOneShot()
    {
        byte[] data = Encoding.UTF8.GetBytes("trait.brave/Æþelræd");
        ulong h = Fnv1a64.Append(Fnv1a64.OffsetBasis, data.AsSpan(0, 5));
        h = Fnv1a64.Append(h, data.AsSpan(5));
        Assert.Equal(Fnv1a64.Hash(data), h);
        Assert.Equal(Fnv1a64.Hash(data), Fnv1a64.Hash("trait.brave/Æþelræd"));
        Assert.Throws<ArgumentNullException>(() => Fnv1a64.Hash((string)null!));
    }

    [Theory]
    [InlineData("", 0UL, 0xEF46DB3751D8E999UL)]
    [InlineData("a", 0UL, 0xD24EC4F1A98C6E5BUL)]
    [InlineData("abc", 0UL, 0x44BC2CF5AD770999UL)]
    [InlineData("message digest", 0UL, 0x066ED728FCEEB3BEUL)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOP", 0UL, 0x284F2BBB2DBC1C10UL)]
    public void XxHash64_KnownVectors(string text, ulong seed, ulong expected)
    {
        Assert.Equal(expected, XxHash64.Hash(text, seed));
    }

    [Fact]
    public void XxHash64_Streaming_EqualsOneShot_ForAllLengthsAndChunkings()
    {
        var rng = new Rng(1, 1);
        for (int len = 0; len < 200; len++)
        {
            byte[] data = new byte[len];
            for (int i = 0; i < len; i++)
            {
                data[i] = (byte)rng.NextInt(256);
            }

            ulong expected = XxHash64.Hash(data, 99);
            for (int chunk = 1; chunk <= 33; chunk += 4)
            {
                var h = new XxHash64(99);
                for (int pos = 0; pos < len; pos += chunk)
                {
                    h.Append(data.AsSpan(pos, Math.Min(chunk, len - pos)));
                }

                Assert.Equal(expected, h.Finish());
                Assert.Equal((ulong)len, h.Length);
            }
        }
    }

    [Fact]
    public void XxHash64_TypedAppends_AreLittleEndian()
    {
        var typed = new XxHash64();
        typed.Append(0x0102030405060708UL);
        typed.Append(-2);
        typed.Append((ushort)0xBEEF);
        typed.Append((byte)7);
        typed.Append(true);
        typed.Append(Fx.One);
        typed.Append(Fx16.One);
        typed.Append(GameDate.FromYmd(867, 1, 1));

        var raw = new List<byte>();
        raw.AddRange(BitConverter.IsLittleEndian ? BitConverter.GetBytes(0x0102030405060708UL) : BitConverter.GetBytes(0x0102030405060708UL).Reverse());
        raw.AddRange(new byte[] { 0xFE, 0xFF, 0xFF, 0xFF });
        raw.AddRange(new byte[] { 0xEF, 0xBE });
        raw.Add(7);
        raw.Add(1);
        raw.AddRange(new byte[] { 0, 0, 0, 0, 1, 0, 0, 0 });
        raw.AddRange(new byte[] { 0, 0, 1, 0 });
        int days = GameDate.FromYmd(867, 1, 1).Days;
        raw.AddRange(new[] { (byte)days, (byte)(days >> 8), (byte)(days >> 16), (byte)(days >> 24) });
        Assert.Equal(XxHash64.Hash(raw.ToArray()), typed.Finish());
    }

    [Fact]
    public void XxHash64_Strings_AreLengthPrefixed()
    {
        var a = new XxHash64();
        a.Append("ab");
        a.Append("c");
        var b = new XxHash64();
        b.Append("a");
        b.Append("bc");
        Assert.NotEqual(a.Finish(), b.Finish());
    }

    [Fact]
    public void XxHash64_Reset_RestartsState()
    {
        var h = new XxHash64(5);
        h.Append(Encoding.UTF8.GetBytes("some long input that spans more than thirty-two bytes"));
        h.Reset();
        h.Append(Encoding.UTF8.GetBytes("abc"));
        Assert.Equal(XxHash64.Hash("abc", 5), h.Finish());
        Assert.Equal(XxHash64.Hash("abc", 5), h.Finish()); // Finish is idempotent
    }
}
