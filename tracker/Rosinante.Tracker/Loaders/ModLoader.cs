using System;
using System.Collections.Generic;
using Rosinante.Tracker.IO;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Tables;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Port of OpenMPT's MOD loader (soundlib/Load_mod.cpp, Load_mod.cpp helpers in
/// soundlib/MODTools.cpp), restricted to what the shipped library and the test
/// corpus use: ProTracker/NoiseTracker 15- and 31-instrument files, the usual
/// 4-channel magics and the xCHN/xxCH multi-channel variants.
///
/// Deliberately not ported yet: Startrekker FLT8 split patterns, Startrekker
/// synthesized instruments, DTM byte-swapped files, WOW/Mod's Grave and the
/// extended heuristics for broken order lists.
/// </summary>
public static class ModLoader
{
    public const int RowsPerPattern = 64;
    private const int MaxPatterns = 128;
    private const int MaxChannels = 32;
    private const int SampleHeaderSize = 30;

    private readonly record struct Layout(
        int Channels,
        int SampleCount,
        int HeaderSize,
        bool HasMagic,
        string Tracker);

    public static bool LooksLikeMod(ReadOnlySpan<byte> data)
    {
        try
        {
            DetectLayout(data);
            return true;
        }
        catch (UnsupportedModuleException)
        {
            return false;
        }
    }    public static TrackerModule Load(ReadOnlySpan<byte> data)
    {
        Layout layout = DetectLayout(data);
        var reader = new ByteReader(data);

        string title = reader.Text(20);

        var headers = new SampleHeader[layout.SampleCount];
        for (int i = 0; i < headers.Length; i++)
            headers[i] = ReadSampleHeader(ref reader, layout.Channels);

        int songLength = reader.U8();
        int restart = reader.U8();
        ReadOnlySpan<byte> rawOrders = reader.Bytes(128);
        if (layout.HasMagic)
            reader.Skip(4);

        int orderCount = Math.Clamp(songLength == 0 ? 1 : songLength, 1, 128);
        var orders = new int[orderCount];
        int patternCount = 0;
        for (int i = 0; i < orderCount; i++)
        {
            int pattern = rawOrders[i];
            orders[i] = pattern;
            if (pattern < MaxPatterns && pattern >= patternCount)
                patternCount = pattern + 1;
        }

        var patterns = new TrackerPattern[patternCount];
        for (int pattern = 0; pattern < patternCount; pattern++)
            patterns[pattern] = ReadPattern(ref reader, layout.Channels);

        var samples = new TrackerSample[headers.Length];
        for (int i = 0; i < headers.Length; i++)
            samples[i] = ReadSampleData(ref reader, headers[i]);

        var info = new TrackerSongInfo(
            Title: title,
            Tracker: layout.Tracker,
            Format: "MOD",
            Channels: layout.Channels,
            Orders: orderCount,
            Patterns: patternCount,
            Instruments: 0,
            Samples: headers.Length,
            DurationSeconds: 0);

        var channelPans = new int[layout.Channels];
        for (int i = 0; i < channelPans.Length; i++)
            channelPans[i] = ((i & 3) is 1 or 2) ? 0xC0 : 0x40;

        return new TrackerModule(
            info,
            orders,
            patterns,
            samples,
            initialSpeed: 6,
            initialTempo: 125,
            restartOrder: restart < orderCount ? restart : 0,
            pitchMode: TrackerPitchMode.AmigaMod,
            style: TrackerStyle.ProTracker,
            channelPans: channelPans,
            // OpenMPT: Clamp(256 / channels, 32, 128).
            samplePreAmp: Math.Clamp(256 / layout.Channels, 32, 128));
    }

    private static TrackerPattern ReadPattern(ref ByteReader reader, int channels)
    {
        var cells = new TrackerCell[RowsPerPattern * channels];

        for (int row = 0; row < RowsPerPattern; row++)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                int index = row * channels + channel;
                if (reader.Remaining < 4)
                {
                    // OpenMPT zero-fills patterns cut short by a truncated file.
                    cells[index] = TrackerCell.Empty;
                    continue;
                }

                byte b0 = reader.U8();
                byte b1 = reader.U8();
                byte b2 = reader.U8();
                byte b3 = reader.U8();

                int period = ((b0 & 0x0F) << 8) | b1;
                int instrument = (b2 >> 4) | (b0 & 0x10);
                int command = b2 & 0x0F;

                (TrackerEffect effect, byte param) = MapEffect(command, b3);
                cells[index] = new TrackerCell(
                    ProTrackerTables.PeriodToNote((ushort)period),
                    (byte)instrument,
                    TrackerCell.NoVolume,
                    effect,
                    param);
            }
        }

        return new TrackerPattern(RowsPerPattern, channels, cells);
    }

    /// <summary>
    /// Port of <c>CSoundFile::ConvertModCommand</c> (MODTools.cpp). Break rows
    /// are BCD-decoded at load time, exactly as the original does.
    /// </summary>
    private static (TrackerEffect Effect, byte Param) MapEffect(int command, byte param)
    {
        if (command == 0 && param == 0)
            return (TrackerEffect.None, 0);

        if (command == 0x0F)
            return param < 0x20
                ? (TrackerEffect.SetSpeed, param)
                : (TrackerEffect.SetTempo, param);

        TrackerEffect effect = command switch
        {
            0x00 => TrackerEffect.Arpeggio,
            0x01 => TrackerEffect.PortamentoUp,
            0x02 => TrackerEffect.PortamentoDown,
            0x03 => TrackerEffect.TonePortamento,
            0x04 => TrackerEffect.Vibrato,
            0x05 => TrackerEffect.TonePortamentoVolumeSlide,
            0x06 => TrackerEffect.VibratoVolumeSlide,
            0x07 => TrackerEffect.Tremolo,
            0x08 => TrackerEffect.Panning8,
            0x09 => TrackerEffect.SampleOffset,
            0x0A => TrackerEffect.VolumeSlide,
            0x0B => TrackerEffect.PositionJump,
            0x0C => TrackerEffect.SetVolume,
            0x0D => TrackerEffect.PatternBreak,
            0x0E => TrackerEffect.ModCommandExtended,
            _ => TrackerEffect.None,
        };

        if (effect == TrackerEffect.PatternBreak)
            return (effect, (byte)(((param >> 4) * 10) + (param & 0x0F)));

        return (effect, param);
    }

    private readonly record struct SampleHeader(
        string Name,
        int Length,
        int Finetune,
        int Volume,
        int LoopStart,
        int LoopLength);

    /// <summary>Port of <c>MODSampleHeader::ConvertToMPT</c> (MODTools.cpp).</summary>
    private static SampleHeader ReadSampleHeader(ref ByteReader reader, int channels)
    {
        string name = reader.Text(22);
        int lengthWords = reader.U16Be();
        int finetune = reader.U8();
        int volume = reader.U8();
        int loopStartWords = reader.U16Be();
        int loopLengthWords = reader.U16Be();

        int length = lengthWords * 2;
        int loopStart = loopStartWords * 2;
        int loopLength = loopLengthWords * 2;

        // Some Soundtracker files store the loop start in words and the rest in bytes.
        if (loopLength > 2 && loopStart + loopLength > length && loopStart / 2 + loopLength <= length)
            loopStart /= 2;

        if (length == 2)
            length = 0;

        if (length == 0)
        {
            loopStart = 0;
            loopLength = 0;
        }
        else
        {
            if (loopStart >= length)
                loopStart = length - 1;

            int loopEnd = loopStart + loopLength;
            if (loopStart > loopEnd || loopEnd < 4 || loopEnd - loopStart < 4)
            {
                loopStart = 0;
                loopLength = 0;
            }
            else if (channels == 4 && loopEnd <= 8 && loopStart == 0 && length > loopEnd)
            {
                // Matches OpenMPT's "tiny loop at offset 0 in 4-channel MODs" fix.
                loopStart = 0;
                loopLength = 0;
            }
            else
            {
                loopLength = loopEnd - loopStart;
            }

            // ModSample::Sanitize() runs after loading in OpenMPT; mirror its clamp here.
            if (loopLength > 0)
            {
                int maxLoop = length - loopStart;
                if (loopLength > maxLoop)
                    loopLength = maxLoop;
                if (loopLength < 4)
                {
                    loopStart = 0;
                    loopLength = 0;
                }
            }
        }

        return new SampleHeader(
            Name: name,
            Length: length,
            Finetune: ProTrackerTables.FinetuneFromNibble(finetune),
            Volume: Math.Min(volume, 64),
            LoopStart: loopStart,
            LoopLength: loopLength);
    }

    private static TrackerSample ReadSampleData(ref ByteReader reader, SampleHeader header)
    {
        byte[] data = Array.Empty<byte>();
        if (header.Length > 0)
        {
            data = new byte[header.Length];
            int available = Math.Min(header.Length, reader.Remaining);
            if (available > 0)
                reader.Bytes(available).CopyTo(data);
        }

        return new TrackerSample
        {
            Name = header.Name,
            Length = header.Length,
            LoopStart = header.LoopStart,
            LoopLength = header.LoopLength,
            Volume = header.Volume,
            Finetune = header.Finetune,
            C5Speed = 8363,
            DefaultPan = 128,
            Is16Bit = false,
            IsStereo = false,
            Data = data,
        };
    }

    private static Layout DetectLayout(ReadOnlySpan<byte> data)
    {
        if (data.Length < 20 + 15 * SampleHeaderSize + 2 + 128)
            throw new UnsupportedModuleException($"file too short for a MOD ({data.Length} bytes)");

        if (data.Length >= 1084)
        {
            ReadOnlySpan<byte> magic = data.Slice(1080, 4);

            if (Matches(magic, "M.K.") || Matches(magic, "M!K!") || Matches(magic, "M&K!") ||
                Matches(magic, "N.T.") || Matches(magic, "PATT"))
                return new Layout(4, 31, 1084, true, "ProTracker");

            if (Matches(magic, "FLT4"))
                return new Layout(4, 31, 1084, true, "Startrekker");

            if (Matches(magic, "FLT8"))
                throw new UnsupportedModuleException(
                    "Startrekker FLT8 (split 8-channel patterns) is not supported yet");

            if (Matches(magic, "CD81"))
                return new Layout(8, 31, 1084, true, "Octalyser");

            if (Matches(magic, "OCTA") || Matches(magic, "OKTA"))
                return new Layout(8, 31, 1084, true, "OctaMED");

            if (magic[1] == (byte)'C' && magic[2] == (byte)'H' && magic[3] == (byte)'N' &&
                magic[0] >= (byte)'1' && magic[0] <= (byte)'9')
                return new Layout(magic[0] - '0', 31, 1084, true, "ProTracker-compatible");

            if (magic[2] == (byte)'C' && magic[3] == (byte)'H' &&
                magic[0] >= (byte)'0' && magic[0] <= (byte)'9' &&
                magic[1] >= (byte)'0' && magic[1] <= (byte)'9')
            {
                int channels = (magic[0] - '0') * 10 + (magic[1] - '0');
                if (channels is >= 10 and <= MaxChannels)
                    return new Layout(channels, 31, 1084, true, "ProTracker-compatible");
            }
        }

        if (LooksLike15InstrumentMod(data))
            return new Layout(4, 15, 600, false, "Soundtracker");

        throw new UnsupportedModuleException("not a recognisable MOD container");
    }

    /// <summary>
    /// A 15-instrument MOD has no magic, so reject the common false positives
    /// (zero-filled buffers, XM files) with a structural sanity check before
    /// claiming the file.
    /// </summary>
    private static bool LooksLike15InstrumentMod(ReadOnlySpan<byte> data)
    {
        const int headerSize = 20 + 15 * SampleHeaderSize; // 470: song length + restart follow
        if (data.Length < headerSize + 2 + 128)
            return false;

        int songLength = data[headerSize];
        if (songLength is 0 or > 128)
            return false;

        int maxOrder = 0;
        int orderBase = headerSize + 2;
        for (int i = 0; i < songLength; i++)
        {
            int order = data[orderBase + i];
            if (order >= MaxPatterns)
                return false;
            if (order > maxOrder)
                maxOrder = order;
        }

        int patternBytes = (maxOrder + 1) * RowsPerPattern * 4 * 4;
        return data.Length >= 600 + patternBytes;
    }

    private static bool Matches(ReadOnlySpan<byte> magic, string value) =>
        magic.SequenceEqual(System.Text.Encoding.ASCII.GetBytes(value));
}
