using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Rosinante.Tracker.Testing.Synthetic;

/// <summary>One MOD pattern cell: sample number, Amiga period, effect and parameter.</summary>
public readonly record struct ModCell(byte Sample, ushort Period, byte Effect, byte Parameter)
{
    public static readonly ModCell Empty = default;

    public static ModCell Note(byte sample, ushort period) => new(sample, period, 0, 0);
    public static ModCell Fx(byte effect, byte param) => new(0, 0, effect, param);
    public static ModCell NoteFx(byte sample, ushort period, byte effect, byte param) =>
        new(sample, period, effect, param);
}

public sealed class SyntheticPattern
{
    public const int Rows = 64;
    public const int Channels = 4;

    private readonly ModCell[,] _cells = new ModCell[Rows, Channels];

    public ModCell this[int row, int channel]
    {
        get => _cells[row, channel];
        set => _cells[row, channel] = value;
    }

    public ModCell Get(int row, int channel) => _cells[row, channel];
}

/// <summary>An 8-bit signed sample occupying instrument slot 1.</summary>
public sealed class SyntheticSample
{
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public int Volume { get; set; } = 64;
    public int Finetune { get; set; }
    public int LoopStart { get; set; }
    public int LoopLength { get; set; }

    public static SyntheticSample Square(int samples = 64, int amplitude = 100, bool loop = true)
    {
        var data = new byte[samples];
        for (int i = 0; i < samples; i++)
        {
            sbyte value = (sbyte)(i % 2 == 0 ? amplitude : -amplitude);
            data[i] = unchecked((byte)value);
        }

        return new SyntheticSample
        {
            Data = data,
            LoopStart = 0,
            LoopLength = loop ? samples : 0,
        };
    }

    /// <summary>A single sine cycle, looped. Used where the reference resampler must preserve the waveform.</summary>
    public static SyntheticSample Sine(int samples = 256, int amplitude = 100, bool loop = true)
    {
        var data = new byte[samples];
        for (int i = 0; i < samples; i++)
        {
            double value = amplitude * Math.Sin(2.0 * Math.PI * i / samples);
            data[i] = unchecked((byte)(sbyte)Math.Round(value));
        }

        return new SyntheticSample
        {
            Data = data,
            LoopStart = 0,
            LoopLength = loop ? samples : 0,
        };
    }
}

public sealed class SyntheticModSpec
{
    public string Title { get; set; } = "Rosinante fixture";
    public int InstrumentCount { get; set; } = 31;
    public string? Signature { get; set; } = "M.K.";
    public List<byte> Orders { get; } = new();
    public List<SyntheticPattern> Patterns { get; } = new();
    public int RestartOrder { get; set; }
    public SyntheticSample? Sample { get; set; }
}

/// <summary>
/// Writes a deterministic ProTracker-compatible MOD. No randomness, no
/// timestamps: the same spec always produces identical bytes, so fixtures can be
/// committed and reproduced in CI.
/// </summary>
public static class SyntheticModWriter
{
    public static byte[] Build(SyntheticModSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        Validate(spec);

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);

        WriteFixedText(writer, spec.Title, 20);

        for (int instrument = 0; instrument < spec.InstrumentCount; instrument++)
        {
            bool used = instrument == 0 && spec.Sample is not null;
            SyntheticSample? sample = used ? spec.Sample : null;

            WriteFixedText(writer, used ? "fixture" : string.Empty, 22);
            WriteBe16(writer, sample is null ? (ushort)0 : (ushort)(sample.Data.Length / 2));
            writer.Write((byte)(sample?.Finetune ?? 0));
            writer.Write((byte)(sample?.Volume ?? 0));
            WriteBe16(writer, sample is null ? (ushort)0 : (ushort)(sample.LoopStart / 2));
            WriteBe16(writer, sample is null ? (ushort)0 : (ushort)(sample.LoopLength / 2));
        }

        writer.Write((byte)spec.Orders.Count);
        writer.Write((byte)spec.RestartOrder);

        for (int i = 0; i < 128; i++)
            writer.Write(i < spec.Orders.Count ? spec.Orders[i] : (byte)0);

        if (spec.Signature is not null)
        {
            if (spec.Signature.Length != 4)
                throw new ArgumentException("MOD signature must be exactly four characters", nameof(spec));
            writer.Write(Encoding.ASCII.GetBytes(spec.Signature));
        }

        foreach (SyntheticPattern pattern in spec.Patterns)
        {
            for (int row = 0; row < SyntheticPattern.Rows; row++)
            {
                for (int channel = 0; channel < SyntheticPattern.Channels; channel++)
                {
                    ModCell cell = pattern.Get(row, channel);
                    writer.Write((byte)(((cell.Sample & 0xF0) | (cell.Period >> 8)) & 0xFF));
                    writer.Write((byte)(cell.Period & 0xFF));
                    writer.Write((byte)(((cell.Sample & 0x0F) << 4) | (cell.Effect & 0x0F)));
                    writer.Write(cell.Parameter);
                }
            }
        }

        if (spec.Sample is not null)
        {
            writer.Write(spec.Sample.Data);
            if (spec.Sample.Data.Length % 2 != 0)
                writer.Write((byte)0);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static void Validate(SyntheticModSpec spec)
    {
        if (spec.InstrumentCount is not (15 or 31))
            throw new ArgumentException("MOD supports 15 or 31 instruments", nameof(spec));
        if (spec.InstrumentCount == 15 && spec.Signature is not null)
            throw new ArgumentException("15-instrument modules carry no signature", nameof(spec));
        if (spec.InstrumentCount == 31 && spec.Signature is null)
            throw new ArgumentException("31-instrument modules need a signature", nameof(spec));
        if (spec.Orders.Count is 0 or > 128)
            throw new ArgumentException("order list must hold 1..128 entries", nameof(spec));
        if (spec.Patterns.Count is 0 or > 64)
            throw new ArgumentException("MOD holds 0..63 patterns", nameof(spec));
        if (spec.RestartOrder >= spec.Orders.Count)
            throw new ArgumentException("restart order is outside the order list", nameof(spec));

        foreach (byte order in spec.Orders)
        {
            if (order >= spec.Patterns.Count)
                throw new ArgumentException($"order entry {order} has no matching pattern", nameof(spec));
        }

        if (spec.Sample is { } sample)
        {
            if (sample.Data.Length < 2 || sample.Data.Length > 0xFFFF * 2)
                throw new ArgumentException("sample length must be 2..131070 bytes", nameof(spec));
            if (sample.Data.Length % 2 != 0)
                throw new ArgumentException("MOD sample length is counted in words", nameof(spec));
            if (sample.LoopLength % 2 != 0)
                throw new ArgumentException("MOD loop length is counted in words", nameof(spec));
            if (sample.LoopStart + sample.LoopLength > sample.Data.Length)
                throw new ArgumentException("loop exceeds the sample", nameof(spec));
        }
    }

    private static void WriteFixedText(BinaryWriter writer, string text, int length)
    {
        byte[] raw = Encoding.Latin1.GetBytes(text);
        int count = Math.Min(raw.Length, length);
        writer.Write(raw, 0, count);
        for (int i = count; i < length; i++)
            writer.Write((byte)0);
    }

    private static void WriteBe16(BinaryWriter writer, ushort value)
    {
        writer.Write((byte)(value >> 8));
        writer.Write((byte)value);
    }
}
