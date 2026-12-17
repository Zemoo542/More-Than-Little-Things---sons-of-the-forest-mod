using System;
using System.IO;

namespace MoreThanLittleThings.Forest;

internal static class ForestCrunch
{
    private static readonly byte[] CodelengthOrder = { 17, 18, 19, 20, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15, 16 };
    private static readonly byte[] Dxt1FromLinear = { 0, 2, 3, 1 };
    private static readonly byte[] Dxt5FromLinear = { 0, 2, 3, 4, 5, 6, 7, 1 };
    private static readonly byte[] TileCounts = { 1, 2, 2, 3, 3, 3, 3, 4 };

    private static readonly byte[][] TileIndices =
    {
        new byte[] { 0, 0, 0, 0 },
        new byte[] { 0, 0, 1, 1 },
        new byte[] { 0, 1, 0, 1 },
        new byte[] { 0, 0, 1, 2 },
        new byte[] { 1, 2, 0, 0 },
        new byte[] { 0, 1, 0, 2 },
        new byte[] { 1, 0, 2, 0 },
        new byte[] { 0, 1, 2, 3 }
    };

    internal static byte[] Unpack(byte[] data, out int width, out int height, out int levels, out bool dxt5)
    {
        if (data.Length < 74 || Be(data, 0, 2) != (('H' << 8) | 'x'))
        {
            throw new InvalidDataException("Not a crunch texture.");
        }

        width = (int)Be(data, 12, 2);
        height = (int)Be(data, 14, 2);
        levels = data[16];
        var format = data[18];
        if (format != 0 && (format < 2 || format > 6))
        {
            throw new InvalidDataException($"Unsupported crunch format {format}.");
        }

        dxt5 = format != 0;
        var crunch = new Unpacker(data);
        var blockSize = dxt5 ? 16 : 8;
        using var output = new MemoryStream();
        for (var level = 0; level < levels; level++)
        {
            var w = Math.Max(width >> level, 1);
            var h = Math.Max(height >> level, 1);
            var blocksX = (w + 3) >> 2;
            var blocksY = (h + 3) >> 2;
            var pixels = new byte[blocksX * blocksY * blockSize];
            var start = (int)Be(data, 70 + level * 4, 4);
            var end = level + 1 < levels ? (int)Be(data, 70 + (level + 1) * 4, 4) : data.Length;
            crunch.UnpackLevel(start, end - start, pixels, blocksX, blocksY, dxt5);
            output.Write(pixels, 0, pixels.Length);
        }

        return output.ToArray();
    }

    private static uint Be(byte[] data, int offset, int count)
    {
        uint value = 0;
        for (var i = 0; i < count; i++)
        {
            value = (value << 8) | data[offset + i];
        }

        return value;
    }

    private sealed class Huffman
    {
        internal readonly int[] Sorted;
        internal readonly int[] FirstCode = new int[17];
        internal readonly int[] Counts = new int[17];
        internal readonly int[] Offsets = new int[17];

        internal Huffman(byte[] sizes)
        {
            foreach (var size in sizes)
            {
                if (size > 16)
                {
                    throw new InvalidDataException("Bad crunch code size.");
                }

                if (size > 0)
                {
                    Counts[size]++;
                }
            }

            var code = 0;
            var used = 0;
            for (var length = 1; length <= 16; length++)
            {
                FirstCode[length] = code;
                Offsets[length] = used;
                code = (code + Counts[length]) << 1;
                used += Counts[length];
            }

            Sorted = new int[used];
            var next = (int[])Offsets.Clone();
            for (var symbol = 0; symbol < sizes.Length; symbol++)
            {
                if (sizes[symbol] > 0)
                {
                    Sorted[next[sizes[symbol]]++] = symbol;
                }
            }
        }
    }

    private sealed class BitReader
    {
        private readonly byte[] _data;
        private int _position;
        private int _end;
        private ulong _buffer;
        private int _count;

        internal BitReader(byte[] data) => _data = data;

        internal void Start(int offset, int size)
        {
            _position = offset;
            _end = offset + size;
            _buffer = 0;
            _count = 0;
        }

        private void Fill(int bits)
        {
            while (_count < bits)
            {
                ulong next = _position < _end ? _data[_position++] : (byte)0;
                _buffer |= next << (56 - _count);
                _count += 8;
            }
        }

        internal uint Bits(int bits)
        {
            if (bits == 0)
            {
                return 0;
            }

            Fill(bits);
            var value = (uint)(_buffer >> (64 - bits));
            _buffer <<= bits;
            _count -= bits;
            return value;
        }

        internal int Decode(Huffman model)
        {
            Fill(16);
            var peek = (int)(_buffer >> 48);
            for (var length = 1; length <= 16; length++)
            {
                var index = (peek >> (16 - length)) - model.FirstCode[length];
                if (index >= 0 && index < model.Counts[length])
                {
                    _buffer <<= length;
                    _count -= length;
                    return model.Sorted[model.Offsets[length] + index];
                }
            }

            throw new InvalidDataException("Bad crunch symbol.");
        }

        internal Huffman ReadModel()
        {
            var total = (int)Bits(14);
            if (total == 0)
            {
                throw new InvalidDataException("Empty crunch model.");
            }

            var sizes = new byte[total];
            var sent = (int)Bits(5);
            var lengthSizes = new byte[21];
            for (var i = 0; i < sent; i++)
            {
                lengthSizes[CodelengthOrder[i]] = (byte)Bits(3);
            }

            var lengths = new Huffman(lengthSizes);
            var offset = 0;
            while (offset < total)
            {
                var code = Decode(lengths);
                if (code <= 16)
                {
                    sizes[offset++] = (byte)code;
                }
                else if (code == 17)
                {
                    offset += (int)Bits(3) + 3;
                }
                else if (code == 18)
                {
                    offset += (int)Bits(7) + 11;
                }
                else
                {
                    var length = code == 19 ? (int)Bits(2) + 3 : (int)Bits(6) + 7;
                    var previous = sizes[offset - 1];
                    for (var end = offset + length; offset < end; offset++)
                    {
                        sizes[offset] = previous;
                    }
                }
            }

            return new Huffman(sizes);
        }
    }

    private sealed class Unpacker
    {
        private readonly byte[] _data;
        private readonly BitReader _reader;
        private readonly Huffman _chunkEncoding;
        private readonly Huffman?[] _endpointDelta = new Huffman?[2];
        private readonly Huffman?[] _selectorDelta = new Huffman?[2];
        private uint[] _colorEndpoints = Array.Empty<uint>();
        private uint[] _colorSelectors = Array.Empty<uint>();
        private ushort[] _alphaEndpoints = Array.Empty<ushort>();
        private ushort[] _alphaSelectors = Array.Empty<ushort>();

        internal Unpacker(byte[] data)
        {
            _data = data;
            _reader = new BitReader(data);
            var colorCount = (int)Be(data, 39, 2);
            var alphaCount = (int)Be(data, 55, 2);
            _reader.Start((int)Be(data, 67, 3), (int)Be(data, 65, 2));
            _chunkEncoding = _reader.ReadModel();
            if (colorCount > 0)
            {
                _endpointDelta[0] = _reader.ReadModel();
                _selectorDelta[0] = _reader.ReadModel();
            }

            if (alphaCount > 0)
            {
                _endpointDelta[1] = _reader.ReadModel();
                _selectorDelta[1] = _reader.ReadModel();
            }

            if (colorCount > 0)
            {
                ReadColorEndpoints(colorCount);
                ReadColorSelectors((int)Be(data, 47, 2));
            }

            if (alphaCount > 0)
            {
                ReadAlphaEndpoints(alphaCount);
                ReadAlphaSelectors((int)Be(data, 63, 2));
            }
        }

        private void StartPalette(int headerOffset) => _reader.Start((int)Be(_data, headerOffset, 3), (int)Be(_data, headerOffset + 3, 3));

        private void ReadColorEndpoints(int count)
        {
            StartPalette(33);
            var small = _reader.ReadModel();
            var large = _reader.ReadModel();
            _colorEndpoints = new uint[count];
            uint a = 0, b = 0, c = 0, d = 0, e = 0, f = 0;
            for (var i = 0; i < count; i++)
            {
                a = (uint)(a + _reader.Decode(small)) & 31;
                b = (uint)(b + _reader.Decode(large)) & 63;
                c = (uint)(c + _reader.Decode(small)) & 31;
                d = (uint)(d + _reader.Decode(small)) & 31;
                e = (uint)(e + _reader.Decode(large)) & 63;
                f = (uint)(f + _reader.Decode(small)) & 31;
                _colorEndpoints[i] = c | (b << 5) | (a << 11) | (f << 16) | (e << 21) | (d << 27);
            }
        }

        private void ReadColorSelectors(int count)
        {
            StartPalette(41);
            var model = _reader.ReadModel();
            var current = new int[16];
            _colorSelectors = new uint[count];
            for (var i = 0; i < count; i++)
            {
                for (var j = 0; j < 8; j++)
                {
                    var symbol = _reader.Decode(model);
                    current[j * 2] = (current[j * 2] + symbol % 7 - 3) & 3;
                    current[j * 2 + 1] = (current[j * 2 + 1] + symbol / 7 - 3) & 3;
                }

                uint value = 0;
                for (var k = 0; k < 16; k++)
                {
                    value |= (uint)Dxt1FromLinear[current[k]] << (k * 2);
                }

                _colorSelectors[i] = value;
            }
        }

        private void ReadAlphaEndpoints(int count)
        {
            StartPalette(49);
            var model = _reader.ReadModel();
            _alphaEndpoints = new ushort[count];
            uint a = 0, b = 0;
            for (var i = 0; i < count; i++)
            {
                a = (uint)(a + _reader.Decode(model)) & 255;
                b = (uint)(b + _reader.Decode(model)) & 255;
                _alphaEndpoints[i] = (ushort)(a | (b << 8));
            }
        }

        private void ReadAlphaSelectors(int count)
        {
            StartPalette(57);
            var model = _reader.ReadModel();
            var current = new int[16];
            _alphaSelectors = new ushort[count * 3];
            for (var i = 0; i < count; i++)
            {
                for (var j = 0; j < 8; j++)
                {
                    var symbol = _reader.Decode(model);
                    current[j * 2] = (current[j * 2] + symbol % 15 - 7) & 7;
                    current[j * 2 + 1] = (current[j * 2 + 1] + symbol / 15 - 7) & 7;
                }

                ulong bits = 0;
                for (var k = 0; k < 16; k++)
                {
                    bits |= (ulong)Dxt5FromLinear[current[k]] << (k * 3);
                }

                _alphaSelectors[i * 3] = (ushort)bits;
                _alphaSelectors[i * 3 + 1] = (ushort)(bits >> 16);
                _alphaSelectors[i * 3 + 2] = (ushort)(bits >> 32);
            }
        }

        private static int Wrap(int index, int count) => index >= count ? index - count : index;

        internal void UnpackLevel(int offset, int size, byte[] output, int blocksX, int blocksY, bool dxt5)
        {
            _reader.Start(offset, size);
            var blockSize = dxt5 ? 16 : 8;
            var rowPitch = blocksX * blockSize;
            var chunksX = (blocksX + 1) >> 1;
            var chunksY = (blocksY + 1) >> 1;
            uint encodingBits = 1;
            int colorEndpoint = 0, colorSelector = 0, alphaEndpoint = 0, alphaSelector = 0;
            var colors = new uint[4];
            var alphas = new uint[4];
            var alphaSelectorCount = _alphaSelectors.Length / 3;
            for (var y = 0; y < chunksY; y++)
            {
                var reverse = (y & 1) == 1;
                for (var step = 0; step < chunksX; step++)
                {
                    var x = reverse ? chunksX - 1 - step : step;
                    if (encodingBits == 1)
                    {
                        encodingBits = (uint)_reader.Decode(_chunkEncoding) | 512;
                    }

                    var encoding = (int)(encodingBits & 7);
                    encodingBits >>= 3;
                    var tiles = TileCounts[encoding];
                    if (dxt5)
                    {
                        for (var i = 0; i < tiles; i++)
                        {
                            alphaEndpoint = Wrap(alphaEndpoint + _reader.Decode(_endpointDelta[1]!), _alphaEndpoints.Length);
                            alphas[i] = _alphaEndpoints[alphaEndpoint];
                        }
                    }

                    for (var i = 0; i < tiles; i++)
                    {
                        colorEndpoint = Wrap(colorEndpoint + _reader.Decode(_endpointDelta[0]!), _colorEndpoints.Length);
                        colors[i] = _colorEndpoints[colorEndpoint];
                    }

                    var indices = TileIndices[encoding];
                    for (var by = 0; by < 2; by++)
                    {
                        for (var bx = 0; bx < 2; bx++)
                        {
                            if (dxt5)
                            {
                                alphaSelector = Wrap(alphaSelector + _reader.Decode(_selectorDelta[1]!), alphaSelectorCount);
                            }

                            colorSelector = Wrap(colorSelector + _reader.Decode(_selectorDelta[0]!), _colorSelectors.Length);
                            var blockX = x * 2 + bx;
                            var blockY = y * 2 + by;
                            if (blockX >= blocksX || blockY >= blocksY)
                            {
                                continue;
                            }

                            var tile = indices[bx + by * 2];
                            var at = blockY * rowPitch + blockX * blockSize;
                            if (dxt5)
                            {
                                Put(output, at, alphas[tile] | ((uint)_alphaSelectors[alphaSelector * 3] << 16));
                                Put(output, at + 4, _alphaSelectors[alphaSelector * 3 + 1] | ((uint)_alphaSelectors[alphaSelector * 3 + 2] << 16));
                                at += 8;
                            }

                            Put(output, at, colors[tile]);
                            Put(output, at + 4, _colorSelectors[colorSelector]);
                        }
                    }
                }
            }
        }

        private static void Put(byte[] output, int at, uint value)
        {
            output[at] = (byte)value;
            output[at + 1] = (byte)(value >> 8);
            output[at + 2] = (byte)(value >> 16);
            output[at + 3] = (byte)(value >> 24);
        }
    }
}
