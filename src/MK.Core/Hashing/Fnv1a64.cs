using System;
using System.Text;

namespace MK.Core.Hashing
{
    /// <summary>
    /// 64-bit FNV-1a hash. Used for stable content identifiers (<c>trait.brave</c> → 64-bit id,
    /// 07 §4.4: <c>string.GetHashCode()</c> is randomised per process and forbidden in the core).
    /// Strings are hashed as their UTF-8 bytes.
    /// </summary>
    public static class Fnv1a64
    {
        /// <summary>FNV-1a 64-bit offset basis.</summary>
        public const ulong OffsetBasis = 0xCBF2_9CE4_8422_2325UL;

        /// <summary>FNV-1a 64-bit prime.</summary>
        public const ulong Prime = 0x0000_0100_0000_01B3UL;

        /// <summary>Hash of a byte sequence.</summary>
        public static ulong Hash(ReadOnlySpan<byte> data) => Append(OffsetBasis, data);

        /// <summary>Hash of the UTF-8 encoding of <paramref name="text"/>.</summary>
        public static ulong Hash(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            return Hash(Encoding.UTF8.GetBytes(text));
        }

        /// <summary>Continues a hash with more bytes (incremental use).</summary>
        public static ulong Append(ulong state, ReadOnlySpan<byte> data)
        {
            ulong h = state;
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h = unchecked(h * Prime);
            }

            return h;
        }
    }
}
