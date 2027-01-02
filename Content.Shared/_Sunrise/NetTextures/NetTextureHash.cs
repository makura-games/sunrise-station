using System.Buffers.Binary;
using System.IO;

namespace Content.Shared._Sunrise.NetTextures;

/// <summary>
/// Потоковый расчёт SHA-256 без платформенных зависимостей, совместимый с клиентской песочницей.
/// </summary>
public static class NetTextureHash
{
    private static readonly uint[] K =
    [
        0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
        0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
        0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
        0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
        0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
        0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
        0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
        0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u
    ];

    /// <summary>
    /// Вычисляет 32-байтовый SHA-256 хеш для буфера памяти.
    /// </summary>
    public static byte[] ComputeBytes(ReadOnlySpan<byte> data)
    {
        var state = State.Create();
        state.Update(data);
        return state.FinalizeHash();
    }

    /// <summary>
    /// Вычисляет 32-байтовый SHA-256 хеш для потока без загрузки всего файла в память целиком.
    /// </summary>
    public static byte[] ComputeBytes(Stream stream)
    {
        var state = State.Create();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var read = stream.Read(buffer, 0, buffer.Length);
            if (read <= 0)
                break;

            state.Update(buffer.AsSpan(0, read));
        }

        return state.FinalizeHash();
    }

    /// <summary>
    /// Вычисляет шестнадцатеричную строку SHA-256 (64 символа в верхнем регистре) для буфера памяти.
    /// </summary>
    public static string ComputeHex(ReadOnlySpan<byte> data)
    {
        return Convert.ToHexString(ComputeBytes(data));
    }

    /// <summary>
    /// Вычисляет шестнадцатеричную строку SHA-256 (64 символа в верхнем регистре) для потока.
    /// </summary>
    public static string ComputeHex(Stream stream)
    {
        return Convert.ToHexString(ComputeBytes(stream));
    }

    /// <summary>
    /// Проверяет, что строка является корректным 64-символьным шестнадцатеричным хешем в верхнем регистре.
    /// </summary>
    public static bool IsValidHex(string? value)
    {
        if (value == null || value.Length != NetTextureConstants.HashHexLength)
            return false;

        foreach (var ch in value)
        {
            var isDigit = ch is >= '0' and <= '9';
            var isUpperHex = ch is >= 'A' and <= 'F';
            if (!isDigit && !isUpperHex)
                return false;
        }

        return true;
    }

    private struct State
    {
        private uint _h0;
        private uint _h1;
        private uint _h2;
        private uint _h3;
        private uint _h4;
        private uint _h5;
        private uint _h6;
        private uint _h7;
        private byte[] _block;
        private uint[] _w;
        private int _blockLength;
        private ulong _totalBytes;

        public static State Create()
        {
            return new State
            {
                _h0 = 0x6a09e667u,
                _h1 = 0xbb67ae85u,
                _h2 = 0x3c6ef372u,
                _h3 = 0xa54ff53au,
                _h4 = 0x510e527fu,
                _h5 = 0x9b05688cu,
                _h6 = 0x1f83d9abu,
                _h7 = 0x5be0cd19u,
                _block = new byte[64],
                _w = new uint[64]
            };
        }

        public void Update(ReadOnlySpan<byte> input)
        {
            _totalBytes += (ulong) input.Length;
            var offset = 0;

            if (_blockLength > 0)
            {
                var needed = 64 - _blockLength;
                if (input.Length < needed)
                {
                    input.CopyTo(_block.AsSpan(_blockLength));
                    _blockLength += input.Length;
                    return;
                }

                input.Slice(0, needed).CopyTo(_block.AsSpan(_blockLength));
                ProcessBlock(_block);
                _blockLength = 0;
                offset += needed;
            }

            while (input.Length - offset >= 64)
            {
                ProcessBlock(input.Slice(offset, 64));
                offset += 64;
            }

            var remaining = input.Length - offset;
            if (remaining > 0)
            {
                input.Slice(offset, remaining).CopyTo(_block);
                _blockLength = remaining;
            }
        }

        public byte[] FinalizeHash()
        {
            var bitLength = _totalBytes * 8UL;
            _block[_blockLength++] = 0x80;

            if (_blockLength > 56)
            {
                _block.AsSpan(_blockLength, 64 - _blockLength).Clear();
                ProcessBlock(_block);
                _blockLength = 0;
            }

            _block.AsSpan(_blockLength, 56 - _blockLength).Clear();
            BinaryPrimitives.WriteUInt64BigEndian(_block.AsSpan(56, 8), bitLength);
            ProcessBlock(_block);

            var output = new byte[NetTextureConstants.HashByteLength];
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(0, 4), _h0);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4, 4), _h1);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(8, 4), _h2);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(12, 4), _h3);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(16, 4), _h4);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(20, 4), _h5);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(24, 4), _h6);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(28, 4), _h7);
            return output;
        }

        private void ProcessBlock(ReadOnlySpan<byte> block)
        {
            var w = _w;
            for (var i = 0; i < 16; i++)
            {
                w[i] = BinaryPrimitives.ReadUInt32BigEndian(block.Slice(i * 4, 4));
            }

            for (var i = 16; i < 64; i++)
            {
                var w15 = w[i - 15];
                var s0 = RotateRight(w15, 7) ^ RotateRight(w15, 18) ^ (w15 >> 3);
                var w2 = w[i - 2];
                var s1 = RotateRight(w2, 17) ^ RotateRight(w2, 19) ^ (w2 >> 10);
                w[i] = w[i - 16] + s0 + w[i - 7] + s1;
            }

            var a = _h0;
            var b = _h1;
            var c = _h2;
            var d = _h3;
            var e = _h4;
            var f = _h5;
            var g = _h6;
            var h = _h7;

            for (var i = 0; i < 64; i++)
            {
                var s1 = RotateRight(e, 6) ^ RotateRight(e, 11) ^ RotateRight(e, 25);
                var ch = (e & f) ^ (~e & g);
                var temp1 = h + s1 + ch + K[i] + w[i];
                var s0 = RotateRight(a, 2) ^ RotateRight(a, 13) ^ RotateRight(a, 22);
                var maj = (a & b) ^ (a & c) ^ (b & c);
                var temp2 = s0 + maj;

                h = g;
                g = f;
                f = e;
                e = d + temp1;
                d = c;
                c = b;
                b = a;
                a = temp1 + temp2;
            }

            _h0 += a;
            _h1 += b;
            _h2 += c;
            _h3 += d;
            _h4 += e;
            _h5 += f;
            _h6 += g;
            _h7 += h;
        }

        private static uint RotateRight(uint value, int bits)
        {
            return (value >> bits) | (value << (32 - bits));
        }
    }
}
