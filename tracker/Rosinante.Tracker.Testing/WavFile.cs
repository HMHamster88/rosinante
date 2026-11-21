using System;
using System.IO;
using System.Text;

namespace Rosinante.Tracker.Testing;

/// <summary>Minimal 16-bit PCM WAV reader/writer used by the reference pack.</summary>
public sealed record WavData(int SampleRate, int Channels, short[] Samples)
{
    public int Frames => Channels == 0 ? 0 : Samples.Length / Channels;
    public double DurationSeconds => SampleRate == 0 ? 0 : (double)Frames / SampleRate;
}

public static class WavFile
{
    public static WavData Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);

        if (bytes.Length < 12
            || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF"
            || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            throw new InvalidDataException($"{path} is not a RIFF/WAVE file");

        int sampleRate = 0;
        int channels = 0;
        int bitsPerSample = 0;
        short[]? samples = null;

        int offset = 12;
        while (offset + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, offset, 4);
            int size = BitConverter.ToInt32(bytes, offset + 4);
            int body = offset + 8;
            if (size < 0 || body + size > bytes.Length)
                throw new InvalidDataException($"{path}: chunk '{id}' overruns the file");

            if (id == "fmt ")
            {
                int format = BitConverter.ToUInt16(bytes, body);
                channels = BitConverter.ToUInt16(bytes, body + 2);
                sampleRate = BitConverter.ToInt32(bytes, body + 4);
                bitsPerSample = BitConverter.ToUInt16(bytes, body + 14);
                if (format != 1)
                    throw new InvalidDataException($"{path}: expected PCM, got format {format}");
                if (bitsPerSample != 16)
                    throw new InvalidDataException($"{path}: expected 16-bit samples, got {bitsPerSample}");
            }
            else if (id == "data")
            {
                samples = new short[size / 2];
                Buffer.BlockCopy(bytes, body, samples, 0, size);
            }

            offset = body + size + (size & 1);
        }

        if (samples is null || sampleRate == 0 || channels == 0)
            throw new InvalidDataException($"{path}: missing fmt/data chunks");

        return new WavData(sampleRate, channels, samples);
    }

    public static void Write(string path, int sampleRate, int channels, ReadOnlySpan<short> interleaved)
    {
        int dataBytes = interleaved.Length * 2;

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * 2);
        writer.Write((ushort)(channels * 2));
        writer.Write((ushort)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);

        // Write in blocks: full tracks are tens of millions of samples.
        Span<byte> block = stackalloc byte[8192];
        int index = 0;
        while (index < interleaved.Length)
        {
            int count = Math.Min(block.Length / 2, interleaved.Length - index);
            for (int i = 0; i < count; i++)
            {
                short sample = interleaved[index + i];
                block[i * 2] = (byte)sample;
                block[i * 2 + 1] = (byte)(sample >> 8);
            }
            writer.Write(block[..(count * 2)]);
            index += count;
        }
    }
}
