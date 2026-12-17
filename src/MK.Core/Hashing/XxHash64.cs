using System;
using System.Buffers.Binary;
using System.Text;

namespace MK.Core.Hashing
{
    /// <summary>
    /// Streaming xxHash64 (XXH64, Yann Collet), implemented from the public specification without
    /// external dependencies. Used for the world state hash (07 §4.4, SIM-07): append every table in
    /// canonical order, then call <see cref="Finish"/>. Multi-byte values are appended little-endian, so
    /// the hash is identical on every platform.
    /// </summary>
    /// <remarks>Not thread-safe. Appending after <see cref="Finish"/> is allowed (Finish does not reset).</remarks>
    public sealed class XxHash64
    {
        private const ulong Prime1 = 0x9E37_79B1_85EB_CA87UL;
        private const ulong Prime2 = 0xC2B2_AE3D_27D4_EB4FUL;
        private const ulong Prime3 = 0x1656_67B1_9E37_79F9UL;
        private const ulong Prime4 = 0x85EB_CA77_C2B2_AE63UL;
        private const ulong Prime5 = 0x27D4_EB2F_1656_67C5UL;

        private readonly ulong _seed;
        private readonly byte[] _buffer = new byte[32];
        private readonly byte[] _scratch = new byte[8];
        private ulong _v1;
        private ulong _v2;
        private ulong _v3;
        private ulong _v4;
        private int _bufferLength;
        private ulong _totalLength;

        /// <summary>Creates a hasher with the given seed.</summary>
        public XxHash64(ulong seed = 0)
        {
            _seed = seed;
            Reset();
        }

        /// <summary>Total number of bytes appended so far.</summary>
        public ulong Length => _totalLength;

        /// <summary>Restarts the hash with the original seed.</summary>
        public void Reset()
        {
            unchecked
            {
                _v1 = _seed + Prime1 + Prime2;
                _v2 = _seed + Prime2;
                _v3 = _seed;
                _v4 = _seed - Prime1;
            }

            _bufferLength = 0;
            _totalLength = 0;
        }

        /// <summary>One-shot hash of a byte sequence.</summary>
        public static ulong Hash(ReadOnlySpan<byte> data, ulong seed = 0)
        {
            var h = new XxHash64(seed);
            h.Append(data);
            return h.Finish();
        }

        /// <summary>One-shot hash of the UTF-8 encoding of a string.</summary>
        public static ulong Hash(string text, ulong seed = 0) => Hash(Encoding.UTF8.GetBytes(text), seed);

        /// <summary>Appends raw bytes.</summary>
        public void Append(ReadOnlySpan<byte> data)
        {
            _totalLength += (ulong)data.Length;
            int offset = 0;

            if (_bufferLength > 0)
            {
                int take = Math.Min(32 - _bufferLength, data.Length);
                data.Slice(0, take).CopyTo(_buffer.AsSpan(_bufferLength));
                _bufferLength += take;
                offset = take;
                if (_bufferLength < 32)
                {
                    return;
                }

                ProcessStripe(_buffer);
                _bufferLength = 0;
            }

            while (data.Length - offset >= 32)
            {
                ProcessStripe(data.Slice(offset, 32));
                offset += 32;
            }

            if (offset < data.Length)
            {
                data.Slice(offset).CopyTo(_buffer);
                _bufferLength = data.Length - offset;
            }
        }

        /// <summary>Appends a 64-bit value (little-endian).</summary>
        public void Append(ulong value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(_scratch, value);
            Append(_scratch);
        }

        /// <summary>Appends a 64-bit value (little-endian).</summary>
        public void Append(long value) => Append(unchecked((ulong)value));

        /// <summary>Appends a 32-bit value (little-endian).</summary>
        public void Append(int value) => Append(unchecked((uint)value));

        /// <summary>Appends a 32-bit value (little-endian).</summary>
        public void Append(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_scratch, value);
            Append(_scratch.AsSpan(0, 4));
        }

        /// <summary>Appends a 16-bit value (little-endian).</summary>
        public void Append(ushort value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(_scratch, value);
            Append(_scratch.AsSpan(0, 2));
        }

        /// <summary>Appends one byte.</summary>
        public void Append(byte value)
        {
            _scratch[0] = value;
            Append(_scratch.AsSpan(0, 1));
        }

        /// <summary>Appends a boolean as one byte (0 or 1).</summary>
        public void Append(bool value) => Append(value ? (byte)1 : (byte)0);

        /// <summary>Appends a fixed-point value (its raw bits).</summary>
        public void Append(Fx value) => Append(value.Raw);

        /// <summary>Appends a fixed-point value (its raw bits).</summary>
        public void Append(Fx16 value) => Append(value.Raw);

        /// <summary>Appends a date (its day number).</summary>
        public void Append(GameDate value) => Append(value.Days);

        /// <summary>Appends a string as length-prefixed UTF-8 (so "ab"+"c" differs from "a"+"bc").</summary>
        public void Append(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            Append(bytes.Length);
            Append(bytes);
        }

        /// <summary>Computes the hash of everything appended so far.</summary>
        public ulong Finish()
        {
            unchecked
            {
                ulong h;
                if (_totalLength >= 32)
                {
                    h = RotateLeft(_v1, 1) + RotateLeft(_v2, 7) + RotateLeft(_v3, 12) + RotateLeft(_v4, 18);
                    h = MergeRound(h, _v1);
                    h = MergeRound(h, _v2);
                    h = MergeRound(h, _v3);
                    h = MergeRound(h, _v4);
                }
                else
                {
                    h = _seed + Prime5;
                }

                h += _totalLength;

                ReadOnlySpan<byte> tail = _buffer.AsSpan(0, _bufferLength);
                int i = 0;
                while (i + 8 <= tail.Length)
                {
                    ulong k1 = Round(0, BinaryPrimitives.ReadUInt64LittleEndian(tail.Slice(i)));
                    h ^= k1;
                    h = (RotateLeft(h, 27) * Prime1) + Prime4;
                    i += 8;
                }

                if (i + 4 <= tail.Length)
                {
                    h ^= BinaryPrimitives.ReadUInt32LittleEndian(tail.Slice(i)) * Prime1;
                    h = (RotateLeft(h, 23) * Prime2) + Prime3;
                    i += 4;
                }

                while (i < tail.Length)
                {
                    h ^= tail[i] * Prime5;
                    h = RotateLeft(h, 11) * Prime1;
                    i++;
                }

                h ^= h >> 33;
                h *= Prime2;
                h ^= h >> 29;
                h *= Prime3;
                h ^= h >> 32;
                return h;
            }
        }

        private void ProcessStripe(ReadOnlySpan<byte> stripe)
        {
            _v1 = Round(_v1, BinaryPrimitives.ReadUInt64LittleEndian(stripe));
            _v2 = Round(_v2, BinaryPrimitives.ReadUInt64LittleEndian(stripe.Slice(8)));
            _v3 = Round(_v3, BinaryPrimitives.ReadUInt64LittleEndian(stripe.Slice(16)));
            _v4 = Round(_v4, BinaryPrimitives.ReadUInt64LittleEndian(stripe.Slice(24)));
        }

        private static ulong Round(ulong acc, ulong input)
        {
            unchecked
            {
                acc += input * Prime2;
                acc = RotateLeft(acc, 31);
                return acc * Prime1;
            }
        }

        private static ulong MergeRound(ulong acc, ulong val)
        {
            unchecked
            {
                val = Round(0, val);
                acc ^= val;
                return (acc * Prime1) + Prime4;
            }
        }

        private static ulong RotateLeft(ulong value, int count) => (value << count) | (value >> (64 - count));
    }
}
