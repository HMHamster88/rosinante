using System;
using System.Collections.Generic;
using Rosinante.Tracker.IO;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Port of OpenMPT's XM loader (soundlib/Load_xm.cpp, soundlib/XMTools.cpp):
/// header, orders, packed patterns, instruments with volume/panning envelopes
/// and keymaps, delta-encoded 8/16-bit samples, forward and ping-pong loops.
/// </summary>
public static class XmLoader
{
    private const int HeaderSize = 336;
    private const int InstrumentHeaderSize = 263;
    private const int XmInstrumentOffset = 33;
    private const int SampleHeaderSize = 40;
    private const byte NoVolume = 255;

    public static bool LooksLikeXm(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && data[..17].SequenceEqual("Extended Module: "u8);

    public static TrackerModule Load(ReadOnlySpan<byte> data)
    {
        if (!LooksLikeXm(data))
            throw new UnsupportedModuleException("not an XM module");

        var reader = new ByteReader(data);
        reader.Seek(17);
        string title = reader.Text(20);
        reader.Skip(1); // 0x1A
        reader.Skip(20); // tracker name
        int version = reader.U16Le();
        uint headerLength = reader.U32Le();
        int songLength = reader.U16Le();
        int restart = reader.U16Le();
        int channels = reader.U16Le();
        int patternCount = reader.U16Le();
        int instrumentCount = reader.U16Le();
        int flags = reader.U16Le();
        int initialSpeed = reader.U16Le();
        int initialTempo = reader.U16Le();

        int orderOffset = 80;
        int orderCount = Math.Clamp(songLength, 1, 256);
        var orders = new int[orderCount];
        for (int i = 0; i < orderCount; i++)
            orders[i] = data[orderOffset + i];

        int[] channelPans = new int[Math.Max(1, channels)];
        Array.Fill(channelPans, 128);

        int offset = (int)(60 + headerLength);
        var patterns = new TrackerPattern[patternCount];
        for (int i = 0; i < patternCount; i++)
        {
            patterns[i] = ReadPattern(data, ref offset, channels, version);
        }

        var samples = new List<TrackerSample>();
        var instruments = new List<TrackerInstrument>();
        for (int i = 0; i < instrumentCount; i++)
        {
            instruments.Add(ReadInstrument(data, ref offset, samples));
        }

        var info = new TrackerSongInfo(
            Title: title,
            Tracker: "FastTracker 2",
            Format: "XM",
            Channels: Math.Max(1, channels),
            Orders: orderCount,
            Patterns: patternCount,
            Instruments: instrumentCount,
            Samples: samples.Count,
            DurationSeconds: 0);

        return new TrackerModule(
            info,
            orders,
            patterns,
            samples,
            initialSpeed: initialSpeed is > 0 and < 0x20 ? initialSpeed : 6,
            initialTempo: initialTempo >= 0x20 ? initialTempo : 125,
            restartOrder: restart < orderCount ? restart : 0,
            pitchMode: TrackerPitchMode.XM,
            style: TrackerStyle.FastTracker2,
            channelPans: channelPans,
            instruments: instruments,
            linearFrequency: (flags & 0x01) != 0);
    }

    private static TrackerPattern ReadPattern(ReadOnlySpan<byte> data, ref int offset, int channels, int version)
    {
        if (offset + 9 > data.Length)
        {
            offset = data.Length;
            return EmptyPattern(64, channels);
        }

        var reader = new ByteReader(data);
        reader.Seek(offset);
        int patternHeaderSize = (int)reader.U32Le();
        reader.Skip(1); // packing type
        int rows = version == 0x0102 ? reader.U8() + 1 : reader.U16Le();
        int packedSize = reader.U16Le();

        if (patternHeaderSize < 8)
        {
            offset += 9;
            return EmptyPattern(Math.Max(1, rows), channels);
        }

        int dataOffset = offset + patternHeaderSize;
        offset = Math.Max(offset + 9, dataOffset + packedSize);

        if (packedSize == 0 || dataOffset + packedSize > data.Length)
            return EmptyPattern(Math.Max(1, rows), channels);

        rows = Math.Clamp(rows, 1, 256);
        var cells = new TrackerCell[rows * channels];
        Array.Fill(cells, TrackerCell.Empty);

        var patternReader = new ByteReader(data);
        patternReader.Seek(dataOffset);
        var chunk = data.Slice(dataOffset, packedSize);

        int position = 0;
        for (int row = 0; row < rows; row++)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                if (position >= chunk.Length)
                    break;

                int info = chunk[position++];
                byte note = TrackerCell.NoNote;
                byte instrument = 0;
                byte volumeColumn = TrackerCell.NoVolumeColumn;
                int command = 0;
                byte param = 0;

                if ((info & 0x80) != 0)
                {
                    if ((info & 0x01) != 0 && position < chunk.Length) note = chunk[position++];
                    if ((info & 0x02) != 0 && position < chunk.Length) instrument = chunk[position++];
                    if ((info & 0x04) != 0 && position < chunk.Length) volumeColumn = chunk[position++];
                    if ((info & 0x08) != 0 && position < chunk.Length) command = chunk[position++];
                    if ((info & 0x10) != 0 && position < chunk.Length) param = chunk[position++];
                }
                else
                {
                    note = (byte)info;
                    if (position + 4 <= chunk.Length)
                    {
                        instrument = chunk[position++];
                        volumeColumn = chunk[position++];
                        command = chunk[position++];
                        param = chunk[position++];
                    }
                }

                if (note == 97)
                    note = TrackerCell.NoteFade;
                else if (note is > 0 and < 97)
                    note = (byte)(note + 12);
                else
                    note = TrackerCell.NoNote;

                if (instrument == 0xFF)
                    instrument = 0;

                (TrackerEffect effect, byte effectParam) = MapEffect(command, param);
                cells[row * channels + channel] = new TrackerCell(
                    note, instrument, TrackerCell.NoVolume, TrackerCell.NoPan,
                    volumeColumn, effect, effectParam);
            }
        }

        return new TrackerPattern(rows, channels, cells);
    }

    private static TrackerPattern EmptyPattern(int rows, int channels)
    {
        var cells = new TrackerCell[rows * channels];
        Array.Fill(cells, TrackerCell.Empty);
        return new TrackerPattern(rows, channels, cells);
    }

    private static TrackerInstrument ReadInstrument(ReadOnlySpan<byte> data, ref int offset, List<TrackerSample> samples)
    {
        if (offset + 29 > data.Length)
        {
            offset = data.Length;
            return new TrackerInstrument();
        }

        var reader = new ByteReader(data);
        reader.Seek(offset);
        int headerSize = (int)reader.U32Le();
        string name = reader.Text(22);
        reader.Skip(1); // type
        int sampleCount = reader.U16Le();
        int sampleHeaderSize = (int)reader.U32Le();

        int instrumentData = offset + XmInstrumentOffset;
        int baseSample = samples.Count;

        var keyMap = new int[TrackerInstrument.NoteCount];
        if (instrumentData + 96 <= data.Length)
        {
            for (int i = 0; i < 96; i++)
            {
                int local = data[instrumentData + i];
                // XM notes 1..96 are OpenMPT notes 13..108.
                keyMap[i + 12] = local < sampleCount ? baseSample + local + 1 : 0;
            }
        }

        TrackerEnvelope? volumeEnvelope = ReadEnvelope(data, instrumentData + 96, panning: false);
        TrackerEnvelope? panningEnvelope = ReadEnvelope(data, instrumentData + 144, panning: true);

        int fadeOut = 0;
        int vibType = 0, vibSweep = 0, vibDepth = 0, vibRate = 0;
        if (instrumentData + 208 <= data.Length)
        {
            fadeOut = data[instrumentData + 206] | (data[instrumentData + 207] << 8);
            vibType = data[instrumentData + 202];
            vibSweep = data[instrumentData + 203];
            vibDepth = data[instrumentData + 204];
            vibRate = data[instrumentData + 205];
        }

        var instrument = new TrackerInstrument
        {
            Name = name,
            KeyMap = keyMap,
            VolumeEnvelope = volumeEnvelope,
            PanningEnvelope = panningEnvelope,
            FadeOut = fadeOut,
            VibratoType = vibType,
            VibratoSweep = vibSweep,
            VibratoDepth = vibDepth,
            VibratoRate = vibRate,
        };

        int sampleOffset = offset + Math.Max(headerSize, 29);
        int dataOffset = sampleOffset + sampleCount * Math.Max(sampleHeaderSize, SampleHeaderSize);

        for (int i = 0; i < sampleCount; i++)
        {
            int header = sampleOffset + i * Math.Max(sampleHeaderSize, SampleHeaderSize);
            var sample = ReadSample(data, header, dataOffset);
            dataOffset += sample.Data.Length;
            samples.Add(sample);
        }

        offset = dataOffset;
        return instrument;
    }

    private static TrackerEnvelope? ReadEnvelope(ReadOnlySpan<byte> data, int offset, bool panning)
    {
        if (offset + 48 + 8 > data.Length)
            return null;

        int pointsIndex = offset + 48;
        int points = data[pointsIndex];
        int flags = data[pointsIndex + 8];
        if ((flags & 0x01) == 0 || points == 0)
            return null;

        points = Math.Clamp(points, 1, 12);
        var ticks = new int[points];
        var values = new int[points];
        for (int i = 0; i < points; i++)
        {
            ticks[i] = data[offset + i * 4] | (data[offset + i * 4 + 1] << 8);
            values[i] = data[offset + i * 4 + 2] | (data[offset + i * 4 + 3] << 8);
            values[i] = Math.Clamp(values[i], 0, panning ? 63 : 64);
        }

        int sustain = data[pointsIndex + 2];
        int loopStart = data[pointsIndex + 3];
        int loopEnd = data[pointsIndex + 4];

        return new TrackerEnvelope
        {
            Enabled = true,
            Sustain = (flags & 0x02) != 0,
            Loop = (flags & 0x04) != 0,
            Ticks = ticks,
            Values = values,
            SustainStart = Math.Clamp(sustain, 0, points - 1),
            SustainEnd = Math.Clamp(sustain, 0, points - 1),
            LoopStart = Math.Clamp(loopStart, 0, points - 1),
            LoopEnd = Math.Clamp(loopEnd, 0, points - 1),
        };
    }

    private static TrackerSample ReadSample(ReadOnlySpan<byte> data, int header, int sampleDataOffset)
    {
        if (header + SampleHeaderSize > data.Length)
            return TrackerSample.Empty;

        var reader = new ByteReader(data);
        reader.Seek(header);
        int lengthBytes = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int loopStartBytes = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int loopLengthBytes = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int volume = reader.U8();
        int finetune = reader.S8();
        int flags = reader.U8();
        int pan = reader.U8();
        int relativeNote = reader.S8();
        reader.Skip(1);
        string name = reader.Text(22);

        bool is16Bit = (flags & 0x10) != 0;
        bool pingPong = (flags & 0x02) != 0;
        bool loop = (flags & 0x03) != 0;
        int bytesPerFrame = is16Bit ? 2 : 1;
        int frames = Math.Max(0, lengthBytes / bytesPerFrame);
        int loopStart = loopStartBytes / bytesPerFrame;
        int loopLength = loopLengthBytes / bytesPerFrame;

        if (frames == 0)
            return TrackerSample.Empty;

        if (loopStart > frames) loopStart = 0;
        if (loopStart + loopLength > frames) loopLength = Math.Max(0, frames - loopStart);
        if (!loop || loopLength < 1)
        {
            loopStart = 0;
            loopLength = 0;
        }

        byte[] raw = new byte[frames * bytesPerFrame];
        int available = Math.Min(raw.Length, Math.Max(0, data.Length - sampleDataOffset));
        if (available > 0)
            data.Slice(sampleDataOffset, available).CopyTo(raw);

        DecodeDelta(raw, is16Bit);

        double transposed = relativeNote + finetune / 128.0;
        int c5speed = (int)Math.Round(8363.0 * Math.Pow(2.0, transposed / 12.0));
        if (c5speed < 1024) c5speed = 1024;

        return new TrackerSample
        {
            Name = name,
            Length = frames,
            LoopStart = loopLength > 0 ? loopStart : 0,
            LoopLength = loopLength,
            Volume = Math.Min(volume, 64),
            Finetune = 0,
            C5Speed = c5speed,
            DefaultPan = pan,
            HasDefaultPan = true,
            Is16Bit = is16Bit,
            IsStereo = false,
            PingPong = pingPong,
            Data = raw,
        };
    }

    /// <summary>XM samples are stored as deltas; accumulate into PCM.</summary>
    private static void DecodeDelta(byte[] data, bool is16Bit)
    {
        if (is16Bit)
        {
            int acc = 0;
            for (int i = 0; i + 1 < data.Length; i += 2)
            {
                short delta = (short)(data[i] | (data[i + 1] << 8));
                acc = (short)(acc + delta);
                data[i] = (byte)acc;
                data[i + 1] = (byte)(acc >> 8);
            }
            return;
        }

        int accumulator = 0;
        for (int i = 0; i < data.Length; i++)
        {
            accumulator = (sbyte)(accumulator + (sbyte)data[i]);
            data[i] = unchecked((byte)(sbyte)accumulator);
        }
    }

    private static (TrackerEffect Effect, byte Param) MapEffect(int command, byte param)
    {
        if (command == 0x0F)
            return param < 0x20
                ? (TrackerEffect.SetSpeed, param)
                : (TrackerEffect.SetTempo, param);

        return command switch
        {
            0x00 => (TrackerEffect.Arpeggio, param),
            0x01 => (TrackerEffect.PortamentoUp, param),
            0x02 => (TrackerEffect.PortamentoDown, param),
            0x03 => (TrackerEffect.TonePortamento, param),
            0x04 => (TrackerEffect.Vibrato, param),
            0x05 => (TrackerEffect.TonePortamentoVolumeSlide, param),
            0x06 => (TrackerEffect.VibratoVolumeSlide, param),
            0x07 => (TrackerEffect.Tremolo, param),
            0x08 => (TrackerEffect.Panning8, param),
            0x09 => (TrackerEffect.SampleOffset, param),
            0x0A => (TrackerEffect.VolumeSlide, param),
            0x0B => (TrackerEffect.PositionJump, param),
            0x0C => (TrackerEffect.SetVolume, param),
            0x0D => (TrackerEffect.PatternBreak, param),
            0x0E => (TrackerEffect.ModCommandExtended, param),
            0x10 => (TrackerEffect.GlobalVolume, param),
            0x11 => (TrackerEffect.GlobalVolumeSlide, param),
            0x14 => (TrackerEffect.KeyOff, param),
            0x15 => (TrackerEffect.SetEnvelopePosition, param),
            0x19 => (TrackerEffect.PanningSlide, param),
            0x1D => (TrackerEffect.Tremor, param),
            0x21 => (TrackerEffect.ExtraFinePortamentoUpDown, param),
            _ => (TrackerEffect.None, param),
        };
    }
}
