using System;
using Rosinante.Tracker.IO;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Port of OpenMPT's Impulse Tracker loader
/// (<c>soundlib/Load_it.cpp</c>, <c>soundlib/ITTools.cpp</c>), M8.1 scope:
/// IT 2.14/2.15 headers, orders, packed patterns, sample mode (no instruments
/// yet), compressed and uncompressed 8/16-bit samples, sustain loops and the
/// IT effect/volume-column sets.
/// </summary>
public static class ItLoader
{
    private const int HeaderSize = 192;
    private const int MaxChannels = 64;
    private const int MaxRows = 1024;

    private const byte FlagInstrumentMode = 0x04;
    private const byte FlagLinearSlides = 0x08;
    private const byte FlagOldEffects = 0x10;
    private const int FlagExtendedFilterRange = 0x1000;

    private const byte SampleDataPresent = 0x01;
    private const byte Sample16Bit = 0x02;
    private const byte SampleStereo = 0x04;
    private const byte SampleCompressed = 0x08;
    private const byte SampleLoop = 0x10;
    private const byte SampleSustain = 0x20;
    private const byte SampleBidiLoop = 0x40;
    private const byte SampleBidiSustain = 0x80;

    private const byte ConvertSigned = 0x01;
    private const byte ConvertBigEndian = 0x02;
    private const byte ConvertDelta = 0x04;

    public static bool LooksLikeIt(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[..4].SequenceEqual("IMPM"u8);

    public static TrackerModule Load(ReadOnlySpan<byte> data)
    {
        if (!LooksLikeIt(data))
            throw new UnsupportedModuleException("not an Impulse Tracker module");
        if (data.Length < HeaderSize)
            throw new UnsupportedModuleException("truncated IT header");

        var reader = new ByteReader(data);
        reader.Seek(4);
        string title = reader.Text(26);

        reader.Seek(30);
        reader.Skip(2); // highlight minor/major
        int orderCount = Math.Clamp((int)reader.U16Le(), 0, 256);
        int instrumentCount = Math.Clamp((int)reader.U16Le(), 0, 256);
        int sampleCount = Math.Clamp((int)reader.U16Le(), 0, 256);
        int patternCount = Math.Clamp((int)reader.U16Le(), 0, 256);
        int cwtv = reader.U16Le();
        int cmwt = reader.U16Le();
        int flags = reader.U16Le();
        reader.Skip(2); // special (message/edit history flags)
        int globalVolume = reader.U8();
        int mixVolume = reader.U8();
        int initialSpeed = reader.U8();
        int initialTempo = reader.U8();
        reader.Skip(1); // pan separation
        reader.Skip(1); // pitch wheel depth
        reader.Skip(2 + 4 + 4); // message length/offset + reserved

        bool instrumentMode = (flags & FlagInstrumentMode) != 0;
        int instruments = instrumentMode ? instrumentCount : 0;
        if (instrumentMode && cmwt < 0x0200)
            throw new UnsupportedModuleException(
                "IT 1.x instrument format is not supported (M8 handles IT 2.00+)");

        int offset = HeaderSize;
        if (offset + orderCount > data.Length)
            throw new UnsupportedModuleException("truncated IT order list");

        var orders = new int[orderCount];
        for (int i = 0; i < orderCount; i++)
            orders[i] = data[offset + i];
        offset += orderCount;

        if (offset + instrumentCount * 4 + sampleCount * 4 + patternCount * 4 > data.Length)
            throw new UnsupportedModuleException("truncated IT offset tables");

        var instrumentOffsets = new int[instruments];
        for (int i = 0; i < instruments; i++)
            instrumentOffsets[i] = ReadInt32(data, offset + i * 4);
        offset += instrumentCount * 4;
        var sampleOffsets = new int[sampleCount];
        for (int i = 0; i < sampleCount; i++)
            sampleOffsets[i] = ReadInt32(data, offset + i * 4);
        offset += sampleCount * 4;
        var patternOffsets = new int[patternCount];
        for (int i = 0; i < patternCount; i++)
            patternOffsets[i] = ReadInt32(data, offset + i * 4);

        int channels = ScanChannelCount(data, patternOffsets);
        int maxInstrument = instrumentMode ? instrumentCount : sampleCount;

        int trimmedOrders = orderCount;
        while (trimmedOrders > 0 && orders[trimmedOrders - 1] == 0xFF)
            trimmedOrders--;
        if (trimmedOrders == 0)
            trimmedOrders = 1;

        var patterns = new TrackerPattern[patternCount];
        for (int i = 0; i < patternCount; i++)
        {
            patterns[i] = patternOffsets[i] > 0
                ? ReadPattern(data, patternOffsets[i], channels, maxInstrument)
                : EmptyPattern(64, channels);
        }

        var samples = new TrackerSample[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            samples[i] = sampleOffsets[i] > 0
                ? ReadSample(data, sampleOffsets[i], cmwt, cwtv)
                : TrackerSample.Empty;
        }

        var instrumentList = new TrackerInstrument[instruments];
        for (int i = 0; i < instruments; i++)
        {
            instrumentList[i] = instrumentOffsets[i] > 0
                ? ReadInstrument(data, instrumentOffsets[i], cmwt)
                : new TrackerInstrument();
        }

        var channelPans = new int[channels];
        var channelVolumes = new int[channels];
        var channelMuted = new bool[channels];
        for (int i = 0; i < channels && 64 + i < data.Length; i++)
        {
            byte pan = data[64 + i];
            channelPans[i] = 128;
            if (pan != 0xFF)
            {
                channelMuted[i] = (pan & 0x80) != 0;
                int value = pan & 0x7F;
                if (value <= 64)
                    channelPans[i] = Math.Min(255, value * 4);
            }

            if (128 + i < data.Length)
                channelVolumes[i] = Math.Clamp((int)data[128 + i], 0, 64);
            else
                channelVolumes[i] = 64;
        }

        string tracker = cwtv >= 0x5000
            ? "OpenMPT"
            : cmwt >= 0x0215 ? "Impulse Tracker 2.15" : "Impulse Tracker 2.14";

        var info = new TrackerSongInfo(
            Title: title,
            Tracker: tracker,
            Format: "IT",
            Channels: channels,
            Orders: trimmedOrders,
            Patterns: patternCount,
            Instruments: instruments,
            Samples: sampleCount,
            DurationSeconds: 0);

        return new TrackerModule(
            info,
            orders.AsSpan(0, trimmedOrders).ToArray(),
            patterns,
            samples,
            initialSpeed: initialSpeed is > 0 and < 0x20 ? initialSpeed : 6,
            initialTempo: initialTempo >= 0x20 ? initialTempo : 125,
            restartOrder: 0,
            pitchMode: TrackerPitchMode.IT,
            style: TrackerStyle.ImpulseTracker,
            instruments: instrumentList,
            channelPans: channelPans,
            initialGlobalVolume: Math.Clamp(globalVolume / 2, 0, 64),
            linearFrequency: (flags & FlagLinearSlides) != 0,
            samplePreAmp: Math.Clamp(mixVolume, 0, 128),
            channelVolumes: channelVolumes,
            channelMuted: channelMuted,
            oldEffects: (flags & FlagOldEffects) != 0,
            extendedFilterRange: (flags & FlagExtendedFilterRange) != 0);
    }

    private static int ReadInt32(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset + 4 <= data.Length
            ? data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24)
            : 0;

    private static TrackerPattern EmptyPattern(int rows, int channels)
    {
        var cells = new TrackerCell[rows * channels];
        Array.Fill(cells, TrackerCell.Empty);
        return new TrackerPattern(rows, channels, cells);
    }

    /// <summary>Finds the highest channel referenced by any packed pattern.</summary>
    private static int ScanChannelCount(ReadOnlySpan<byte> data, int[] patternOffsets)
    {
        int highest = 1;
        var masks = new byte[128];

        foreach (int patternOffset in patternOffsets)
        {
            if (patternOffset <= 0 || patternOffset + 8 > data.Length)
                continue;

            var reader = new ByteReader(data);
            reader.Seek(patternOffset);
            int length = reader.U16Le();
            int rows = reader.U16Le();
            int start = patternOffset + 8;
            int end = Math.Min(start + length, data.Length);
            Array.Clear(masks);

            int position = start;
            int row = 0;
            while (row < rows && position < end)
            {
                int channelByte = data[position++];
                if (channelByte == 0)
                {
                    row++;
                    continue;
                }

                int channel = channelByte & 0x7F;
                if (channel != 0)
                    channel--;

                int mask;
                if ((channelByte & 0x80) != 0)
                {
                    if (position >= end) break;
                    mask = data[position++];
                }
                else
                {
                    mask = channel < masks.Length ? masks[channel] : 0;
                }

                if (channel >= 0 && channel < masks.Length)
                    masks[channel] = (byte)mask;

                if (channel >= 0 && channel + 1 > highest)
                    highest = channel + 1;

                position += SkipBytes(mask);
            }
        }

        return Math.Clamp((int)highest, 1, MaxChannels);
    }

    private static int SkipBytes(int mask) =>
        ((mask & 0x01) != 0 ? 1 : 0) +
        ((mask & 0x02) != 0 ? 1 : 0) +
        ((mask & 0x04) != 0 ? 1 : 0) +
        ((mask & 0x08) != 0 ? 2 : 0);

    private static TrackerPattern ReadPattern(ReadOnlySpan<byte> data, int offset, int channels, int maxInstrument)
    {
        if (offset <= 0 || offset + 8 > data.Length)
            return EmptyPattern(64, channels);

        var reader = new ByteReader(data);
        reader.Seek(offset);
        int length = reader.U16Le();
        int rows = Math.Clamp((int)reader.U16Le(), 1, MaxRows);
        reader.Skip(4);

        int start = offset + 8;
        int end = Math.Min(start + length, data.Length);
        var cells = new TrackerCell[rows * channels];
        Array.Fill(cells, TrackerCell.Empty);

        var masks = new byte[channels];
        var lastNote = new byte[channels];
        var lastInstrument = new byte[channels];
        var lastVolume = new byte[channels];
        var lastPan = new byte[channels];
        var lastVolumeColumn = new byte[channels];
        var lastEffect = new TrackerEffect[channels];
        var lastParam = new byte[channels];

        Array.Fill(lastNote, TrackerCell.NoNote);
        Array.Fill(lastVolume, TrackerCell.NoVolume);
        Array.Fill(lastPan, TrackerCell.NoPan);
        Array.Fill(lastVolumeColumn, TrackerCell.NoVolumeColumn);

        int position = start;
        int row = 0;
        while (row < rows && position < end)
        {
            int channelByte = data[position++];
            if (channelByte == 0)
            {
                row++;
                continue;
            }

            int channel = channelByte & 0x7F;
            if (channel != 0)
                channel--;

            int mask;
            if ((channelByte & 0x80) != 0)
            {
                if (position >= end) break;
                mask = data[position++];
            }
            else
            {
                mask = channel >= 0 && channel < channels ? masks[channel] : 0;
            }

            if (channel < 0 || channel >= channels)
            {
                position += SkipBytes(mask);
                continue;
            }

            masks[channel] = (byte)mask;

            byte note = (mask & 0x10) != 0 ? lastNote[channel] : TrackerCell.NoNote;
            byte instrument = (mask & 0x20) != 0 ? lastInstrument[channel] : (byte)0;
            byte volume = (mask & 0x40) != 0 ? lastVolume[channel] : TrackerCell.NoVolume;
            byte pan = (mask & 0x40) != 0 ? lastPan[channel] : TrackerCell.NoPan;
            byte volumeColumn = (mask & 0x40) != 0 ? lastVolumeColumn[channel] : TrackerCell.NoVolumeColumn;
            TrackerEffect effect = (mask & 0x80) != 0 ? lastEffect[channel] : TrackerEffect.None;
            byte param = (mask & 0x80) != 0 ? lastParam[channel] : (byte)0;

            if ((mask & 0x01) != 0 && position < end)
            {
                note = MapNote(data[position++]);
                lastNote[channel] = note;
            }

            if ((mask & 0x02) != 0 && position < end)
            {
                instrument = data[position++];
                if (instrument > maxInstrument) instrument = 0;
                lastInstrument[channel] = instrument;
            }

            if ((mask & 0x04) != 0 && position < end)
            {
                MapVolumeColumn(data[position++], out volume, out pan, out volumeColumn);
                lastVolume[channel] = volume;
                lastPan[channel] = pan;
                lastVolumeColumn[channel] = volumeColumn;
            }

            if ((mask & 0x08) != 0 && position + 2 <= end)
            {
                int command = data[position++];
                byte value = data[position++];
                (effect, param) = MapEffect(command, value);
                lastEffect[channel] = effect;
                lastParam[channel] = param;
            }

            cells[row * channels + channel] = new TrackerCell(
                note, instrument, volume, pan, volumeColumn, effect, param);
        }

        return new TrackerPattern(rows, channels, cells);
    }

    private static byte MapNote(byte raw)
    {
        if (raw < 0x80)
            return (byte)Math.Clamp(raw + 1, 1, 120);
        if (raw == 0xFF) return TrackerCell.NoteFade;
        if (raw == 0xFE) return TrackerCell.NoteCut;
        return TrackerCell.NoNote; // 0xFD and unspecified special notes
    }

    private static void MapVolumeColumn(byte raw, out byte volume, out byte pan, out byte volumeColumn)
    {
        volume = TrackerCell.NoVolume;
        pan = TrackerCell.NoPan;
        volumeColumn = TrackerCell.NoVolumeColumn;

        if (raw <= 64)
        {
            volume = raw;
            return;
        }

        if (raw is >= 128 and <= 192)
        {
            pan = (byte)Math.Min(255, (raw - 128) * 4);
            return;
        }

        if (raw < 75) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.FineUp, raw - 65);
        else if (raw < 85) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.FineDown, raw - 75);
        else if (raw < 95) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.SlideUp, raw - 85);
        else if (raw < 105) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.SlideDown, raw - 95);
        else if (raw < 115) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.PitchDown, raw - 105);
        else if (raw < 125) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.PitchUp, raw - 115);
        else if (raw is >= 193 and <= 202) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.TonePorta, raw - 193);
        else if (raw is >= 203 and <= 212) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.VibratoDepth, raw - 203);
        else if (raw is >= 223 and <= 232) volumeColumn = ItVolumeColumn.Encode(ItVolumeColumn.Offset, raw - 223);
    }

    private static (TrackerEffect Effect, byte Param) MapEffect(int command, byte param)
    {
        if (command == 0)
            return (TrackerEffect.None, param);

        // IT/S3M command bytes are 1..26 for A..Z; specials use ASCII chars.
        switch (command | 0x40)
        {
            case 'A': return (TrackerEffect.SetSpeed, param);
            case 'B': return (TrackerEffect.PositionJump, param);
            case 'C': return (TrackerEffect.PatternBreak, param); // IT uses decimal rows
            case 'D': return (TrackerEffect.VolumeSlide, param);
            case 'E': return (TrackerEffect.PortamentoDown, param);
            case 'F': return (TrackerEffect.PortamentoUp, param);
            case 'G': return (TrackerEffect.TonePortamento, param);
            case 'H': return (TrackerEffect.Vibrato, param);
            case 'I': return (TrackerEffect.Tremor, param);
            case 'J': return (TrackerEffect.Arpeggio, param);
            case 'K': return (TrackerEffect.VibratoVolumeSlide, param);
            case 'L': return (TrackerEffect.TonePortamentoVolumeSlide, param);
            case 'M': return (TrackerEffect.ChannelVolume, param);
            case 'N': return (TrackerEffect.ChannelVolumeSlide, param);
            case 'O': return (TrackerEffect.SampleOffset, param);
            case 'P': return (TrackerEffect.PanningSlide, param);
            case 'Q': return (TrackerEffect.Retrigger, param);
            case 'R': return (TrackerEffect.Tremolo, param);
            case 'S': return (TrackerEffect.S3MCommandExtended, param);
            case 'T': return (TrackerEffect.SetTempo, param);
            case 'U': return (TrackerEffect.FineVibrato, param);
            case 'V': return (TrackerEffect.GlobalVolume, param);
            case 'W': return (TrackerEffect.GlobalVolumeSlide, param);
            case 'X': return (TrackerEffect.Panning8, param);
            case 'Y': return (TrackerEffect.Panbrello, param);
            case 'Z': return (TrackerEffect.Midi, param);
            case '\\': return (TrackerEffect.Midi, param);
            case 'r': return (TrackerEffect.KeyOff, param); // BeRoTracker extension
            default: return (TrackerEffect.None, param);
        }
    }

    private static TrackerSample ReadSample(ReadOnlySpan<byte> data, int offset, int cmwt, int cwtv)
    {
        if (offset <= 0 || offset + 80 > data.Length)
            return TrackerSample.Empty;

        var reader = new ByteReader(data);
        reader.Seek(offset);
        reader.Skip(4); // IMPS magic
        reader.Skip(13); // DOS filename
        int globalVolume = reader.U8();
        int flags = reader.U8();
        int volume = reader.U8();
        string name = reader.Text(26);
        int convert = reader.U8();
        int defaultPan = reader.U8();
        int length = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int loopStart = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int loopEnd = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int c5speed = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int sustainStart = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int sustainEnd = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int samplePointer = (int)Math.Min(reader.U32Le(), int.MaxValue);
        int vibratoRate = reader.U8();
        int vibratoDepth = reader.U8();
        int vibratoSweep = reader.U8();
        int vibratoType = reader.U8();

        if ((flags & SampleDataPresent) == 0 || length <= 0)
            return new TrackerSample { Name = name };

        length = Math.Min(length, 50_000_000);
        bool is16Bit = (flags & Sample16Bit) != 0;
        bool stereo = (flags & SampleStereo) != 0 && cwtv >= 0x0214;
        bool compressed = (flags & SampleCompressed) != 0;
        int bytesPerSample = is16Bit ? 2 : 1;

        byte[] pcm;
        if (compressed)
        {
            bool it215 = (convert & ConvertDelta) != 0;
            pcm = ItSampleDecoder.Decode(data, samplePointer, length, bytesPerSample,
                it215, stereo);
        }
        else
        {
            pcm = ReadUncompressed(data, samplePointer, length, bytesPerSample, stereo, convert);
        }

        int frames = length;
        int loopLength = 0;
        int cleanLoopStart = 0;
        if ((flags & SampleLoop) != 0 && loopEnd > loopStart && loopStart < frames)
        {
            cleanLoopStart = loopStart;
            loopLength = Math.Min(loopEnd, frames) - cleanLoopStart;
            if (loopLength <= 0)
            {
                cleanLoopStart = 0;
                loopLength = 0;
            }
        }

        int sustainLength = 0;
        int cleanSustainStart = 0;
        if ((flags & SampleSustain) != 0 && sustainEnd > sustainStart && sustainStart < frames)
        {
            cleanSustainStart = sustainStart;
            sustainLength = Math.Min(sustainEnd, frames) - cleanSustainStart;
            if (sustainLength <= 0)
            {
                cleanSustainStart = 0;
                sustainLength = 0;
            }
        }

        int effectiveVolume = (Math.Clamp(volume, 0, 64) * Math.Clamp(globalVolume, 0, 64) + 32) / 64;

        return new TrackerSample
        {
            Name = name,
            Length = frames,
            LoopStart = cleanLoopStart,
            LoopLength = loopLength,
            Volume = effectiveVolume,
            Finetune = 0,
            C5Speed = c5speed > 0 ? Math.Max(256, c5speed) : 8363,
            DefaultPan = (defaultPan & 0x80) != 0
                ? Math.Min(255, (defaultPan & 0x7F) * 4)
                : 128,
            HasDefaultPan = (defaultPan & 0x80) != 0,
            Is16Bit = is16Bit,
            IsStereo = false,
            PingPong = (flags & SampleBidiLoop) != 0,
            SustainStart = cleanSustainStart,
            SustainLength = sustainLength,
            SustainPingPong = (flags & SampleBidiSustain) != 0,
            VibratoRate = vibratoRate,
            VibratoDepth = vibratoDepth,
            VibratoSweep = vibratoSweep,
            VibratoType = vibratoType,
            Data = pcm,
        };
    }

    private static TrackerInstrument ReadInstrument(ReadOnlySpan<byte> data, int offset, int cmwt)
    {
        if (cmwt < 0x0200)
            throw new UnsupportedModuleException(
                "IT 1.x instrument format is not supported (M8 handles IT 2.00+)");
        if (offset <= 0 || offset + 554 > data.Length)
            return new TrackerInstrument();

        var reader = new ByteReader(data);
        reader.Seek(offset);
        reader.Skip(4);   // IMPI magic
        reader.Skip(13);  // DOS filename
        int nna = reader.U8();
        int dct = reader.U8();
        int dna = reader.U8();
        int fadeout = reader.U16Le();
        int pps = reader.S8();
        int ppc = reader.U8();
        int gbv = reader.U8();
        int dfp = reader.U8();
        int rv = reader.U8();
        int rp = reader.U8();
        reader.Skip(2);   // tracker version
        reader.Skip(1);   // embedded sample count
        reader.Skip(1);   // reserved
        string name = reader.Text(26);
        int ifc = reader.U8();
        int ifr = reader.U8();
        reader.Skip(2);   // MIDI channel/program
        reader.Skip(2);   // MIDI bank

        int keyBase = offset + 64;
        var keyMap = new int[TrackerInstrument.NoteCount];
        var noteMap = new int[TrackerInstrument.NoteCount];
        for (int i = 0; i < TrackerInstrument.NoteCount; i++)
        {
            int note = data[keyBase + i * 2];
            keyMap[i] = data[keyBase + i * 2 + 1];
            noteMap[i] = note < TrackerInstrument.NoteCount ? note + 1 : i + 1;
        }

        TrackerEnvelope? volume = ReadEnvelope(data, offset + 304, 0);
        TrackerEnvelope? panning = ReadEnvelope(data, offset + 386, 32);
        TrackerEnvelope? pitch = ReadEnvelope(data, offset + 468, 32);
        bool pitchIsFilter = (data[offset + 468] & 0x80) != 0;

        int pan = (dfp & 0x7F) * 4;
        if (pan > 255)
            pan = 128;

        return new TrackerInstrument
        {
            Name = name,
            KeyMap = keyMap,
            NoteMap = noteMap,
            VolumeEnvelope = volume,
            PanningEnvelope = panning,
            PitchEnvelope = pitch,
            PitchEnvelopeIsFilter = pitchIsFilter,
            GlobalVolume = Math.Clamp(gbv / 2, 0, 64),
            DefaultPan = pan,
            HasDefaultPan = (dfp & 0x80) == 0,
            FadeOut = Math.Min(fadeout, 1024) << 5,
            NewNoteAction = (NewNoteAction)Math.Clamp(nna, 0, 3),
            DuplicateCheckType = (DuplicateCheckType)Math.Clamp(dct, 0, 4),
            DuplicateNoteAction = (DuplicateNoteAction)Math.Clamp(dna, 0, 2),
            PitchPanSeparation = pps,
            PitchPanCenter = ppc,
            VolumeSwing = Math.Min(rv, 100),
            PanSwing = Math.Min(rp, 64),
            FilterCutoff = ifc & 0x7F,
            FilterResonance = ifr & 0x7F,
            FilterCutoffEnabled = (ifc & 0x80) != 0,
            FilterResonanceEnabled = (ifr & 0x80) != 0,
        };
    }

    /// <summary>Reads an 82-byte IT envelope; <paramref name="valueOffset"/> shifts IT's 0..64 base.</summary>
    private static TrackerEnvelope? ReadEnvelope(ReadOnlySpan<byte> data, int offset, int valueOffset)
    {
        if (offset < 0 || offset + 82 > data.Length)
            return null;

        int flags = data[offset];
        int count = Math.Min((int)data[offset + 1], 25);
        if (count == 0)
            return null;

        var ticks = new int[count];
        var values = new int[count];
        for (int i = 0; i < count; i++)
        {
            int node = offset + 6 + i * 3;
            int value = (sbyte)data[node] + valueOffset;
            ticks[i] = data[node + 1] | (data[node + 2] << 8);
            values[i] = Math.Clamp(value, 0, 64);
        }

        int last = count - 1;
        int loopStart = Math.Min((int)data[offset + 2], last);
        int loopEnd = Math.Clamp((int)data[offset + 3], loopStart, last);
        int sustainStart = Math.Min((int)data[offset + 4], last);
        int sustainEnd = Math.Clamp((int)data[offset + 5], sustainStart, last);

        return new TrackerEnvelope
        {
            Enabled = (flags & 0x01) != 0,
            Loop = (flags & 0x02) != 0,
            Sustain = (flags & 0x04) != 0,
            Carry = (flags & 0x08) != 0,
            Ticks = ticks,
            Values = values,
            LoopStart = loopStart,
            LoopEnd = loopEnd,
            SustainStart = sustainStart,
            SustainEnd = sustainEnd,
        };
    }

    private static byte[] ReadUncompressed(ReadOnlySpan<byte> data, int offset, int frames,
        int bytesPerSample, bool stereo, int convert)
    {
        int channels = stereo ? 2 : 1;
        int total = frames * bytesPerSample * channels;
        var raw = new byte[total];

        int available = Math.Max(0, Math.Min(total, data.Length - offset));
        if (available > 0)
            data.Slice(offset, available).CopyTo(raw);

        bool signed = (convert & ConvertSigned) != 0;
        if (!signed)
        {
            if (bytesPerSample == 1)
            {
                for (int i = 0; i < raw.Length; i++) raw[i] ^= 0x80;
            }
            else
            {
                for (int i = 0; i + 1 < raw.Length; i += 2)
                {
                    int value = (raw[i] | (raw[i + 1] << 8)) - 0x8000;
                    raw[i] = (byte)value;
                    raw[i + 1] = (byte)(value >> 8);
                }
            }
        }

        if ((convert & ConvertBigEndian) != 0 && bytesPerSample == 2)
        {
            for (int i = 0; i + 1 < raw.Length; i += 2)
                (raw[i], raw[i + 1]) = (raw[i + 1], raw[i]);
        }

        if ((convert & ConvertDelta) != 0)
        {
            if (bytesPerSample == 1)
            {
                int accumulator = 0;
                for (int i = 0; i < raw.Length; i++)
                {
                    accumulator = (sbyte)(accumulator + (sbyte)raw[i]);
                    raw[i] = unchecked((byte)(sbyte)accumulator);
                }
            }
            else
            {
                int accumulator = 0;
                for (int i = 0; i + 1 < raw.Length; i += 2)
                {
                    short delta = (short)(raw[i] | (raw[i + 1] << 8));
                    accumulator = (short)(accumulator + delta);
                    raw[i] = (byte)accumulator;
                    raw[i + 1] = (byte)(accumulator >> 8);
                }
            }
        }

        if (!stereo)
            return raw;

        var mono = new byte[frames * bytesPerSample];
        int plane = frames * bytesPerSample;
        for (int i = 0; i < plane; i++)
            mono[i] = (byte)((raw[i] + raw[plane + i]) / 2);
        return mono;
    }
}
