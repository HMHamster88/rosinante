using System;
using System.Collections.Generic;
using Rosinante.Tracker.IO;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Port of OpenMPT's S3M loader (soundlib/Load_s3m.cpp, soundlib/S3MTools.cpp),
/// restricted to what the library and the upstream fixture need: PCM samples
/// (8/16-bit, mono or split stereo), packed patterns, extended panning table
/// and the S3M effect letters. AdLib instruments and ADPCM samples are rejected
/// as empty slots.
/// </summary>
public static class S3MLoader
{
    private const int RowsPerPattern = 64;
    private const int HeaderSize = 96;
    private const int SampleHeaderSize = 80;
    private const int MaxChannels = 32;
    private const byte OrderSkip = 0xFE;
    private const byte OrderEnd = 0xFF;

    public static bool LooksLikeS3M(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize + 4 &&
        data[44] == (byte)'S' && data[45] == (byte)'C' &&
        data[46] == (byte)'R' && data[47] == (byte)'M';

    public static TrackerModule Load(ReadOnlySpan<byte> data)
    {
        if (!LooksLikeS3M(data))
            throw new UnsupportedModuleException("not a Scream Tracker 3 module");

        var reader = new ByteReader(data);
        string title = reader.Text(28);
        reader.Seek(28);
        reader.Skip(4); // DOS EOF + file type

        int orderCount = reader.U16Le();
        int sampleCount = reader.U16Le();
        int patternCount = reader.U16Le();
        int flags = reader.U16Le();
        int cwtv = reader.U16Le();
        int formatVersion = reader.U16Le();
        string magic = reader.Text(4);
        int globalVolume = reader.U8();
        int initialSpeed = reader.U8();
        int initialTempo = reader.U8();
        int masterVolume = reader.U8();
        reader.Skip(2); // ultraClicks + usePanningTable (re-read below)
        reader.Seek(52);
        int ultraClicks = reader.U8();
        int usePanningTable = reader.U8();

        if (magic != "SCRM")
            throw new UnsupportedModuleException("missing SCRM magic");

        int channels = 1;
        for (int i = 0; i < MaxChannels; i++)
        {
            if (data[64 + i] != 0xFF)
                channels = i + 1;
        }
        channels = Math.Clamp(channels, 1, MaxChannels);

        int[] channelPans = ReadChannelPans(data, channels, usePanningTable, orderCount, sampleCount, patternCount);

        orderCount = Math.Clamp(orderCount, 1, 256);
        sampleCount = Math.Min(sampleCount, 255);
        patternCount = Math.Min(patternCount, 256);
        var orders = new int[orderCount];
        for (int i = 0; i < orderCount; i++)
            orders[i] = data[HeaderSize + i];

        int trimmedOrders = orderCount;
        while (trimmedOrders > 0 && orders[trimmedOrders - 1] == OrderEnd)
            trimmedOrders--;
        if (trimmedOrders == 0)
            trimmedOrders = 1;

        int samplePointerBase = HeaderSize + orderCount;
        int patternPointerBase = samplePointerBase + sampleCount * 2;

        var samples = new TrackerSample[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            int pointer = ReadU16(data, samplePointerBase + i * 2);
            samples[i] = pointer == 0
                ? TrackerSample.Empty
                : ReadSample(data, pointer * 16, formatVersion, cwtv);
        }

        var patterns = new TrackerPattern[patternCount];
        for (int i = 0; i < patternCount; i++)
        {
            int pointer = ReadU16(data, patternPointerBase + i * 2);
            patterns[i] = pointer == 0
                ? new TrackerPattern(RowsPerPattern, channels,
                    EmptyCells(RowsPerPattern * channels))
                : ReadPattern(data, pointer * 16, channels, sampleCount);
        }

        var info = new TrackerSongInfo(
            Title: title,
            Tracker: TrackerName(cwtv),
            Format: "S3M",
            Channels: channels,
            Orders: trimmedOrders,
            Patterns: patternCount,
            Instruments: 0,
            Samples: sampleCount,
            DurationSeconds: 0);

        _ = flags;
        _ = ultraClicks;

        return new TrackerModule(
            info,
            orders[..trimmedOrders],
            patterns,
            samples,
            initialSpeed: initialSpeed > 0 ? initialSpeed : 6,
            initialTempo: initialTempo >= 0x20 ? initialTempo : 125,
            restartOrder: 0,
            pitchMode: TrackerPitchMode.S3M,
            style: TrackerStyle.ScreamTracker,
            channelPans: channelPans,
            initialGlobalVolume: Math.Clamp(globalVolume, 0, 64),
            samplePreAmp: ComputeSamplePreAmp(masterVolume, formatVersion));
    }

    /// <summary>
    /// Port of OpenMPT's S3M sample pre-amp (soundlib/Load_s3m.cpp): the master
    /// volume byte becomes the pre-amp, with the mono and old-version special
    /// cases.
    /// </summary>
    private static int ComputeSamplePreAmp(int masterVolume, int formatVersion)
    {
        int preAmp;
        if (formatVersion == 1 && masterVolume < 8)
            preAmp = Math.Min((masterVolume + 1) * 0x10, 0x7F);
        else if (masterVolume == 2 || masterVolume == (2 | 0x10))
            preAmp = 0x20;
        else if ((masterVolume & 0x7F) == 0)
            preAmp = 48;
        else
            preAmp = Math.Max(masterVolume & 0x7F, 0x10);

        // Bit 7 is the stereo flag; mono files are attenuated by 8/11.
        if ((masterVolume & 0x80) == 0)
            preAmp = (preAmp * 8) / 11;

        return Math.Clamp(preAmp, 0, 128);
    }

    private static int[] ReadChannelPans(ReadOnlySpan<byte> data, int channels, int usePanningTable,
        int orderCount, int sampleCount, int patternCount)
    {
        var pans = new int[channels];
        for (int i = 0; i < channels; i++)
        {
            int ctype = data[64 + i] & 0x7F;
            pans[i] = ctype < 16 ? ((ctype & 8) != 0 ? 0xCC : 0x33) : 128;
        }

        if (usePanningTable != 0xFC)
            return pans;

        int offset = HeaderSize + orderCount + (sampleCount + patternCount) * 2;
        if (offset + 32 > data.Length)
            return pans;

        for (int i = 0; i < channels; i++)
        {
            int pan = data[offset + i];
            if ((pan & 0x20) != 0)
                pans[i] = ((pan & 0x0F) * 256 + 8) / 15;
            else if (pan < 0x10)
                pans[i] = pan * 17;
        }

        return pans;
    }

    private static TrackerSample ReadSample(
        ReadOnlySpan<byte> data, int offset, int formatVersion, int cwtv)
    {
        if (offset < 0 || offset + SampleHeaderSize > data.Length)
            return TrackerSample.Empty;

        var reader = new ByteReader(data);
        reader.Seek(offset);

        int type = reader.U8();
        reader.Skip(12);
        int dp0 = reader.U8();
        int dp1 = reader.U8();
        int dp2 = reader.U8();
        int length = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int loopStart = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int loopEnd = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int volume = reader.U8();
        reader.Skip(2); // reserved + packing
        int sampleFlags = reader.U8();
        int c5speed = (int)Math.Min(reader.U32Le(), int.MaxValue);
        reader.Skip(4);
        reader.Skip(2); // GUS address
        reader.Skip(2); // SB512
        reader.Skip(4); // last used position
        string name = reader.Text(28);
        string sampleMagic = reader.Text(4);

        if (type is not (0 or 1) || sampleMagic != "SCRS")
            return TrackerSample.Empty;

        bool is16Bit = (sampleFlags & 0x04) != 0;
        bool isStereo = (sampleFlags & 0x02) != 0;
        bool hasLoop = (sampleFlags & 0x01) != 0;
        int bytesPerFrame = is16Bit ? 2 : 1;

        length = Math.Max(0, length);
        if (length == 0)
            return TrackerSample.Empty;

        int sampleOffset = (dp1 << 4) | (dp2 << 12) | (dp0 << 20);
        byte[] raw = new byte[length * bytesPerFrame];
        int available = Math.Min(raw.Length, Math.Max(0, data.Length - sampleOffset));
        if (available > 0)
            data.Slice(sampleOffset, available).CopyTo(raw);

        if (!is16Bit && formatVersion >= 2)
        {
            // ST3 writes unsigned 8-bit samples from format version 2 on.
            for (int i = 0; i < raw.Length; i++)
                raw[i] ^= 0x80;
        }

        if (isStereo)
        {
            raw = DownmixSplitStereo(raw, length, is16Bit);
            isStereo = false;
        }

        int start = Math.Min(loopStart, Math.Max(0, length - 1));
        int end = Math.Min(loopEnd, length);
        int loopLength = hasLoop && end >= 2 && start < end && end - start >= 1
            ? end - start
            : 0;
        if (loopLength == 0)
            start = 0;

        if (c5speed <= 0)
            c5speed = 8363;
        else if (c5speed < 1024)
            c5speed = 1024;
        if (((cwtv & 0xF000) == 0x1000) && c5speed > 0xFFFF)
            c5speed = 0xFFFF;

        return new TrackerSample
        {
            Name = name,
            Length = length,
            LoopStart = loopLength > 0 ? start : 0,
            LoopLength = loopLength,
            Volume = Math.Min(volume, 64),
            Finetune = 0,
            C5Speed = c5speed,
            DefaultPan = 128,
            Is16Bit = is16Bit,
            IsStereo = false,
            Data = raw,
        };
    }

    private static byte[] DownmixSplitStereo(byte[] raw, int frames, bool is16Bit)
    {
        int bytesPerFrame = is16Bit ? 2 : 1;
        int plane = frames * bytesPerFrame;
        var mono = new byte[plane];
        for (int frame = 0; frame < frames; frame++)
        {
            int left = frame * bytesPerFrame;
            int right = plane + left;
            if (right + bytesPerFrame > raw.Length)
            {
                Array.Copy(raw, left, mono, left, Math.Min(bytesPerFrame, raw.Length - left));
                continue;
            }

            if (is16Bit)
            {
                short l = (short)(raw[left] | (raw[left + 1] << 8));
                short r = (short)(raw[right] | (raw[right + 1] << 8));
                short m = (short)((l + r) / 2);
                mono[left] = (byte)m;
                mono[left + 1] = (byte)(m >> 8);
            }
            else
            {
                int l = (sbyte)raw[left];
                int r = (sbyte)raw[right];
                mono[left] = unchecked((byte)(sbyte)((l + r) / 2));
            }
        }

        return mono;
    }

    private static TrackerPattern ReadPattern(ReadOnlySpan<byte> data, int offset, int channels, int sampleCount)
    {
        var cells = EmptyCells(RowsPerPattern * channels);
        if (offset < 0 || offset + 2 > data.Length)
            return new TrackerPattern(RowsPerPattern, channels, cells);

        var reader = new ByteReader(data);
        reader.Seek(offset);
        reader.Skip(2); // packed length is unreliable in some modules

        int row = 0;
        while (row < RowsPerPattern && !reader.EndOfData)
        {
            int info = reader.U8();
            if (info == 0)
            {
                row++;
                continue;
            }

            int channel = info & 0x1F;
            byte note = TrackerCell.NoNote;
            byte instrument = 0;
            byte volume = TrackerCell.NoVolume;
            byte pan = TrackerCell.NoPan;
            TrackerEffect effect = TrackerEffect.None;
            byte param = 0;

            if ((info & 0x20) != 0 && reader.Remaining >= 2)
            {
                int rawNote = reader.U8();
                instrument = reader.U8();
                if (instrument > sampleCount) instrument = 0;
                if (rawNote < 0xF0)
                    note = (byte)Math.Clamp((rawNote & 0x0F) + 12 * (rawNote >> 4) + 12 + 1, 1, 120);
                else if (rawNote == 0xFE)
                    note = TrackerCell.NoteCut;
            }

            if ((info & 0x40) != 0 && reader.Remaining >= 1)
            {
                int v = reader.U8();
                if (v is >= 128 and <= 192)
                    pan = (byte)Math.Min(255, (v - 128) * 4);
                else
                    volume = (byte)Math.Min(v, 64);
            }

            if ((info & 0x80) != 0 && reader.Remaining >= 2)
            {
                int command = reader.U8();
                param = reader.U8();
                (effect, param) = MapEffect(command, param);
            }

            if (channel < channels)
                cells[row * channels + channel] = new TrackerCell(note, instrument, volume, pan, effect, param);
        }

        return new TrackerPattern(RowsPerPattern, channels, cells);
    }

    private static (TrackerEffect Effect, byte Param) MapEffect(int command, byte param) => command switch
    {
        1 => (TrackerEffect.SetSpeed, param),
        2 => (TrackerEffect.PositionJump, param),
        3 => (TrackerEffect.PatternBreak, param),
        4 => (TrackerEffect.VolumeSlide, param),
        5 => (TrackerEffect.PortamentoDown, param),
        6 => (TrackerEffect.PortamentoUp, param),
        7 => (TrackerEffect.TonePortamento, param),
        8 => (TrackerEffect.Vibrato, param),
        9 => (TrackerEffect.Tremor, param),
        10 => (TrackerEffect.Arpeggio, param),
        11 => (TrackerEffect.VibratoVolumeSlide, param),
        12 => (TrackerEffect.TonePortamentoVolumeSlide, param),
        13 => (TrackerEffect.ChannelVolume, param),
        14 => (TrackerEffect.ChannelVolumeSlide, param),
        15 => (TrackerEffect.SampleOffset, param),
        16 => (TrackerEffect.PanningSlide, param),
        17 => (TrackerEffect.Retrigger, param),
        18 => (TrackerEffect.Tremolo, param),
        19 => (TrackerEffect.S3MCommandExtended, param),
        20 => (TrackerEffect.SetTempo, param),
        21 => (TrackerEffect.FineVibrato, param),
        22 => (TrackerEffect.GlobalVolume, param),
        23 => (TrackerEffect.GlobalVolumeSlide, param),
        24 => (TrackerEffect.Panning8, param),
        25 => (TrackerEffect.Panbrello, param),
        26 => (TrackerEffect.Midi, param),
        _ => (TrackerEffect.None, param),
    };

    private static TrackerCell[] EmptyCells(int count)
    {
        var cells = new TrackerCell[count];
        Array.Fill(cells, TrackerCell.Empty);
        return cells;
    }

    private static int ReadU16(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset + 2 <= data.Length ? data[offset] | (data[offset + 1] << 8) : 0;

    private static string TrackerName(int cwtv) => (cwtv & 0xF000) switch
    {
        0x1000 => "Scream Tracker 3",
        0x2000 => "Imago Orpheus",
        0x3000 => "Impulse Tracker",
        0x4000 => "Schism Tracker",
        0x5000 => "OpenMPT",
        0x6000 => "BeRoTracker",
        0x7000 => "CreamTracker",
        _ => "Scream Tracker-compatible",
    };
}
