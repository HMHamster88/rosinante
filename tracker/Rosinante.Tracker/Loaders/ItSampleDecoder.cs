using System;
using System.IO;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Port of OpenMPT's IT 2.14/2.15 sample decompressor
/// (<c>soundlib/ITCompression.cpp</c>, <c>ITDecompression</c>).
///
/// Each block is a <c>uint16</c> byte count followed by a LSB-first bitstream.
/// The bit width changes between 1 and 9 (8-bit) or 1 and 17 (16-bit); samples
/// are variable-length deltas, integrated once (2.14) or twice (2.15), which is
/// what makes IT compression different from XM's fixed-width delta stream.
/// </summary>
internal static class ItSampleDecoder
{
    private const int BlockSize = 0x8000; // bytes per block, per channel

    /// <summary>
    /// Decodes <paramref name="frames"/> frames from <paramref name="data"/> at
    /// <paramref name="offset"/>. Returns signed little-endian PCM, mono.
    /// A truncated stream yields the frames decoded so far and zero padding.
    /// </summary>
    public static byte[] Decode(ReadOnlySpan<byte> data, int offset, int frames,
        int bytesPerSample, bool it215, bool stereo)
    {
        int channels = stereo ? 2 : 1;
        var planar = new byte[channels][];
        for (int channel = 0; channel < channels; channel++)
            planar[channel] = new byte[frames * bytesPerSample];

        int position = offset;
        for (int channel = 0; channel < channels; channel++)
        {
            int written = 0;
            while (written < frames)
            {
                if (position + 2 > data.Length)
                    break;

                int blockBytes = data[position] | (data[position + 1] << 8);
                position += 2;
                if (blockBytes == 0)
                {
                    if (position >= data.Length)
                        break;
                    continue;
                }

                int available = Math.Min(blockBytes, data.Length - position);
                var bits = new BitReader(data.Slice(position, available));
                int blockFrames = Math.Min(frames - written, BlockSize / bytesPerSample);
                int produced = DecodeBlock(bits, planar[channel], written, blockFrames,
                    bytesPerSample, it215);
                position += blockBytes;
                written += produced;
                if (produced == 0)
                    break; // malformed block, avoid spinning
            }
        }

        if (!stereo)
            return planar[0];

        var mono = new byte[frames * bytesPerSample];
        for (int i = 0; i < mono.Length; i++)
            mono[i] = (byte)((planar[0][i] + planar[1][i]) / 2);
        return mono;
    }

    private static int DecodeBlock(BitReader bits, byte[] target, int frameOffset,
        int blockFrames, int bytesPerSample, bool it215)
    {
        bool wide = bytesPerSample == 2;
        int definition = wide ? 17 : 9;
        int fetch = wide ? 4 : 3;
        int lowerB = wide ? -8 : -4;
        int upperB = wide ? 7 : 3;

        int mem1 = 0, mem2 = 0;
        int width = definition;
        int produced = 0;

        try
        {
            while (produced < blockFrames)
            {
                if (width > definition)
                    break;

                int value = (int)bits.Read(width);
                int topBit = 1 << (width - 1);

                if (width <= 6)
                {
                    if (value == topBit)
                    {
                        width = ChangeWidth(width, (int)bits.Read(fetch));
                        continue;
                    }
                }
                else if (width < definition)
                {
                    if (value >= topBit + lowerB && value <= topBit + upperB)
                    {
                        width = ChangeWidth(width, value - (topBit + lowerB));
                        continue;
                    }
                }
                else
                {
                    if ((value & topBit) != 0)
                    {
                        width = (value & ~topBit) + 1;
                        continue;
                    }

                    value &= ~topBit;
                    topBit = 0;
                }

                if ((value & topBit) != 0)
                    value -= topBit << 1;

                mem1 += value;
                mem2 += mem1;
                int sample = it215 ? mem2 : mem1;

                int index = (frameOffset + produced) * bytesPerSample;
                if (bytesPerSample == 1)
                {
                    target[index] = unchecked((byte)(sbyte)sample);
                }
                else
                {
                    target[index] = (byte)sample;
                    target[index + 1] = (byte)(sample >> 8);
                }
                produced++;
            }
        }
        catch (EndOfStreamException)
        {
            // Truncated block: keep what was decoded.
        }

        return produced;
    }

    private static int ChangeWidth(int current, int requested)
    {
        int width = requested + 1;
        if (width >= current)
            width++;
        return width;
    }

    private ref struct BitReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;
        private uint _buffer;
        private int _bits;

        public BitReader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _position = 0;
            _buffer = 0;
            _bits = 0;
        }

        public uint Read(int count)
        {
            if (count <= 0)
                return 0;

            while (_bits < count)
            {
                if (_position >= _data.Length)
                    throw new EndOfStreamException();
                _buffer |= (uint)_data[_position++] << _bits;
                _bits += 8;
            }

            uint value = _buffer & ((1u << count) - 1);
            _buffer >>= count;
            _bits -= count;
            return value;
        }
    }
}
