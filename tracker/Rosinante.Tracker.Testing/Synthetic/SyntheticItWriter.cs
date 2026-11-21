using System;
using System.Collections.Generic;
using System.IO;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Testing.Synthetic;

/// <summary>
/// Minimal Impulse Tracker writer used for the instrument-mode fixtures. It
/// emits uncompressed 8-bit samples, a 120-note keymap, volume envelopes and
/// the NNA/DCT/DNA fields; it is test data, not a general IT exporter.
/// </summary>
public static class SyntheticItWriter
{
    private const int HeaderSize = 192;
    private const int InstrumentSize = 554;
    private const int SampleHeaderSize = 80;
    private const int SampleFrames = 8000;
    private const int C5Speed = 8363;
    private const int Rows = 16;
    private const int Speed = 6;
    private const int Tempo = 125;

    /// <summary>
    /// Four channels, one instrument each: NNA continue / cut / note-off /
    /// note-fade. Notes at rows 0, 2 and 4 on every channel.
    /// </summary>
    public static byte[] BuildInstrumentFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("continue", Nna: NewNoteAction.Continue, FadeOut: 0,
                Envelope: SustainEnvelope(40, 64)),
            new InstrumentSpec("cut", Nna: NewNoteAction.NoteCut, FadeOut: 0, Envelope: null),
            new InstrumentSpec("noteoff", Nna: NewNoteAction.NoteOff, FadeOut: 0,
                Envelope: ReleaseEnvelope(40, 0)),
            new InstrumentSpec("notefade", Nna: NewNoteAction.NoteFade, FadeOut: 128, Envelope: null),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>();
        for (int channel = 0; channel < instruments.Length; channel++)
        {
            cells.Add((0, channel, 61, channel + 1));
            cells.Add((2, channel, 65, channel + 1));
            cells.Add((4, channel, 68, channel + 1));
        }

        return Build("Rosinante IT instrument test", instruments, cells, channels: 4);
    }

    /// <summary>
    /// One instrument with DCT = note and DNA = note-off. The same note is
    /// repeated on one channel, so the duplicate action must release the old
    /// voice before it becomes an NNA voice.
    /// </summary>
    public static byte[] BuildDuplicateFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("dna", Nna: NewNoteAction.Continue, FadeOut: 0,
                Envelope: ReleaseEnvelope(40, 0),
                DuplicateCheck: DuplicateCheckType.Note,
                DuplicateAction: DuplicateNoteAction.NoteOff),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (2, 0, 61, 1),
            (4, 0, 61, 1),
        };

        return Build("Rosinante IT duplicate test", instruments, cells, channels: 1);
    }

    /// <summary>
    /// One instrument with panning and pitch envelopes and no new-note action
    /// test: two notes exercise the envelope sweeps.
    /// </summary>
    public static byte[] BuildEnvelopeFixture() => BuildEnvelopeFixture(pan: true, pitch: true);

    /// <summary>Sample auto-vibrato (IT sine, sweep-in).</summary>
    public static byte[] BuildAutoVibratoFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("autovib", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
        };

        return Build("Rosinante IT auto-vibrato test", instruments, cells, channels: 1,
            new SampleVibrato(Rate: 16, Depth: 16, Sweep: 6, Type: 0));
    }

    /// <summary>Volume envelope with carry: a retrigger resumes the old position.</summary>
    public static byte[] BuildCarryFixture()
    {
        var envelope = new EnvelopeSpec(false,
            new byte[] { 0, 64, 0 },
            new ushort[] { 0, 20, 40 },
            Carry: true);

        var instruments = new[]
        {
            new InstrumentSpec("carry", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: envelope),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (4, 0, 61, 1),
        };

        return Build("Rosinante IT envelope carry test", instruments, cells, channels: 1);
    }

    /// <summary>One note plus an S6x fine pattern delay.</summary>
    public static byte[] BuildFrameDelayFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("delay", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (1, 0, 65, 1),
        };
        var effects = new List<(int Row, int Channel, int Command, byte Param)>
        {
            (1, 0, 'S' - 0x40, 0x63),
        };

        return Build("Rosinante IT frame delay test", instruments, cells, channels: 1,
            effects: effects);
    }

    /// <summary>Instrument cutoff/resonance filter.</summary>
    public static byte[] BuildFilterFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("filter", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null, FilterCutoff: 64, FilterResonance: 32,
                FilterCutoffEnabled: true, FilterResonanceEnabled: true),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (8, 0, 68, 1),
        };

        return Build("Rosinante IT filter test", instruments, cells, channels: 1);
    }

    /// <summary>Zxx cutoff and resonance macros on top of an unfiltered note.</summary>
    public static byte[] BuildFilterMacroFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("filterz", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (8, 0, 68, 1),
        };
        var effects = new List<(int Row, int Channel, int Command, byte Param)>
        {
            (3, 0, 'Z' - 0x40, 0x40), // cutoff 64
            (6, 0, 'Z' - 0x40, 0x84), // resonance 32
        };

        return Build("Rosinante IT filter macro test", instruments, cells, channels: 1,
            effects: effects);
    }

    /// <summary>Filter pitch envelope (cutoff sweeps open and closed).</summary>
    public static byte[] BuildFilterEnvelopeFixture()
    {
        var pitch = new EnvelopeSpec(false,
            new byte[] { 0, 64, 0 },
            new ushort[] { 0, 20, 40 },
            Filter: true);

        var instruments = new[]
        {
            new InstrumentSpec("filterenv", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null, PitchEnvelope: pitch,
                FilterCutoff: 0, FilterCutoffEnabled: true),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
        };

        return Build("Rosinante IT filter envelope test", instruments, cells, channels: 1);
    }

    /// <summary>S7x instrument control: NNA change and past-note actions.</summary>
    public static byte[] BuildS7xFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("s7x", Nna: NewNoteAction.Continue, FadeOut: 0,
                Envelope: SustainEnvelope(40, 64)),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (2, 0, 65, 1),
            (6, 0, 68, 1),
            (10, 0, 73, 1),
        };
        var effects = new List<(int Row, int Channel, int Command, byte Param)>
        {
            (4, 0, 'S' - 0x40, 0x73), // S73: future NNA = note cut
            (8, 0, 'S' - 0x40, 0x71), // S71: note-off all past notes
        };

        return Build("Rosinante IT S7x test", instruments, cells, channels: 1,
            effects: effects);
    }

    /// <summary>Volume/pan swing; deterministic here, random in OpenMPT.</summary>
    public static byte[] BuildSwingFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("swing", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null, VolumeSwing: 100, PanSwing: 64),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (2, 0, 65, 1),
            (4, 0, 68, 1),
            (6, 0, 61, 1),
        };

        return Build("Rosinante IT swing test", instruments, cells, channels: 1);
    }

    /// <summary>Ping-pong loop with a non-zero loop start: the intro must play.</summary>
    public static byte[] BuildPingPongFixture()
    {
        var instruments = new[]
        {
            new InstrumentSpec("pingpong", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
        };

        return Build("Rosinante IT ping-pong test", instruments, cells, channels: 1,
            loop: new SampleLoop(Start: 2000, End: 7000, PingPong: true));
    }

    private sealed record SampleVibrato(int Rate, int Depth, int Sweep, int Type);
    private sealed record SampleLoop(int Start, int End, bool PingPong);

    /// <summary>Panning envelope only.</summary>
    public static byte[] BuildPanEnvelopeFixture() => BuildEnvelopeFixture(pan: true, pitch: false);

    /// <summary>Pitch envelope only.</summary>
    public static byte[] BuildPitchEnvelopeFixture() => BuildEnvelopeFixture(pan: false, pitch: true);

    private static byte[] BuildEnvelopeFixture(bool pan, bool pitch)
    {
        var panEnvelope = new EnvelopeSpec(false,
            new byte[]
            {
                unchecked((byte)(sbyte)-32),
                unchecked((byte)(sbyte)32),
                unchecked((byte)(sbyte)-32),
            },
            new ushort[] { 0, 20, 40 });
        var pitchEnvelope = new EnvelopeSpec(false,
            new byte[]
            {
                0, unchecked((byte)(sbyte)32), 0, 0,
            },
            new ushort[] { 0, 8, 16, 30 });

        var instruments = new[]
        {
            new InstrumentSpec("envelopes", Nna: NewNoteAction.NoteCut, FadeOut: 0,
                Envelope: null,
                PanEnvelope: pan ? panEnvelope : null,
                PitchEnvelope: pitch ? pitchEnvelope : null),
        };

        var cells = new List<(int Row, int Channel, int Note, int Instrument)>
        {
            (0, 0, 61, 1),
            (8, 0, 68, 1),
        };

        return Build("Rosinante IT envelope test", instruments, cells, channels: 1);
    }

    private sealed record InstrumentSpec(
        string Name,
        NewNoteAction Nna,
        int FadeOut,
        EnvelopeSpec? Envelope,
        DuplicateCheckType DuplicateCheck = DuplicateCheckType.None,
        DuplicateNoteAction DuplicateAction = DuplicateNoteAction.NoteCut,
        EnvelopeSpec? PanEnvelope = null,
        EnvelopeSpec? PitchEnvelope = null,
        int FilterCutoff = 127,
        int FilterResonance = 0,
        bool FilterCutoffEnabled = false,
        bool FilterResonanceEnabled = false,
        int VolumeSwing = 0,
        int PanSwing = 0);

    private sealed record EnvelopeSpec(bool Sustain, byte[] Values, ushort[] Ticks,
        bool Carry = false, bool Filter = false);

    private static EnvelopeSpec? SustainEnvelope(int lastTick, int lastValue)
    {
        return new EnvelopeSpec(true,
            new byte[] { 64, (byte)lastValue },
            new ushort[] { 0, (ushort)lastTick });
    }

    private static EnvelopeSpec? ReleaseEnvelope(int lastTick, int lastValue)
    {
        return new EnvelopeSpec(true,
            new byte[] { 64, (byte)lastValue },
            new ushort[] { 0, (ushort)lastTick });
    }

    private static byte[] Build(string title, InstrumentSpec[] instruments,
        List<(int Row, int Channel, int Note, int Instrument)> cells, int channels,
        SampleVibrato? vibrato = null,
        List<(int Row, int Channel, int Command, byte Param)>? effects = null,
        SampleLoop? loop = null)
    {
        int ordinalCount = 1;
        int instrumentCount = instruments.Length;
        int sampleCount = 1;
        int patternCount = 1;

        int tableStart = HeaderSize + ordinalCount;
        int instrumentBase = tableStart + (instrumentCount + sampleCount + patternCount) * 4;
        int sampleBase = instrumentBase + instrumentCount * InstrumentSize;
        int patternBase = sampleBase + sampleCount * SampleHeaderSize;

        byte[] pattern = BuildPattern(cells, channels, effects);
        int sampleDataBase = patternBase + 8 + pattern.Length;
        var data = new byte[sampleDataBase + SampleFrames];

        WriteHeader(data, title, ordinalCount, instrumentCount, sampleCount, patternCount);

        int table = tableStart;
        data[HeaderSize] = 0; // one order, pattern 0
        for (int i = 0; i < instrumentCount; i++)
            WriteU32(data, table + i * 4, instrumentBase + i * InstrumentSize);
        table += instrumentCount * 4;
        WriteU32(data, table, sampleBase);
        table += sampleCount * 4;
        WriteU32(data, table, patternBase);

        for (int i = 0; i < instrumentCount; i++)
        {
            int offset = instrumentBase + i * InstrumentSize;
            data[offset + 0] = (byte)'I';
            data[offset + 1] = (byte)'M';
            data[offset + 2] = (byte)'P';
            data[offset + 3] = (byte)'I';
            data[offset + 17] = (byte)instruments[i].Nna;
            data[offset + 18] = (byte)instruments[i].DuplicateCheck;
            data[offset + 19] = (byte)instruments[i].DuplicateAction;
            WriteU16(data, offset + 20, (ushort)instruments[i].FadeOut);
            data[offset + 24] = 128; // gbv: global volume 64
            data[offset + 25] = 0x80; // dfp: ignore panning
            data[offset + 26] = (byte)instruments[i].VolumeSwing;
            data[offset + 27] = (byte)instruments[i].PanSwing;
            WriteText(data, offset + 32, 26, instruments[i].Name);
            data[offset + 58] = instruments[i].FilterCutoffEnabled
                ? (byte)((instruments[i].FilterCutoff & 0x7F) | 0x80)
                : (byte)0;
            data[offset + 59] = instruments[i].FilterResonanceEnabled
                ? (byte)((instruments[i].FilterResonance & 0x7F) | 0x80)
                : (byte)0;
            for (int note = 0; note < 120; note++)
            {
                data[offset + 64 + note * 2] = (byte)note;
                data[offset + 64 + note * 2 + 1] = 1;
            }

            if (instruments[i].Envelope is { } envelope)
                WriteEnvelope(data, offset + 304, envelope);
            if (instruments[i].PanEnvelope is { } pan)
                WriteEnvelope(data, offset + 386, pan);
            if (instruments[i].PitchEnvelope is { } pitch)
                WriteEnvelope(data, offset + 468, pitch);
        }

        int sampleOffset = sampleBase;
        data[sampleOffset + 0] = (byte)'I';
        data[sampleOffset + 1] = (byte)'M';
        data[sampleOffset + 2] = (byte)'P';
        data[sampleOffset + 3] = (byte)'S';
        data[sampleOffset + 17] = 64;       // global volume
        data[sampleOffset + 18] = 0x01;     // sample data present
        data[sampleOffset + 19] = 64;       // volume
        WriteText(data, sampleOffset + 20, 26, "sine");
        data[sampleOffset + 46] = 0x01;     // signed
        data[sampleOffset + 47] = 0x80;     // ignore sample panning
        WriteU32(data, sampleOffset + 48, SampleFrames);
        WriteU32(data, sampleOffset + 60, C5Speed);
        WriteU32(data, sampleOffset + 72, sampleDataBase);
        if (loop is not null)
        {
            data[sampleOffset + 18] = (byte)(data[sampleOffset + 18]
                | 0x10 | (loop.PingPong ? 0x40 : 0x00));
            WriteU32(data, sampleOffset + 52, loop.Start);
            WriteU32(data, sampleOffset + 56, loop.End);
        }
        if (vibrato is not null)
        {
            data[sampleOffset + 76] = (byte)vibrato.Rate;
            data[sampleOffset + 77] = (byte)vibrato.Depth;
            data[sampleOffset + 78] = (byte)vibrato.Sweep;
            data[sampleOffset + 79] = (byte)vibrato.Type;
        }

        WriteU16(data, patternBase, (ushort)pattern.Length);
        WriteU16(data, patternBase + 2, Rows);
        Array.Copy(pattern, 0, data, patternBase + 8, pattern.Length);

        for (int i = 0; i < SampleFrames; i++)
        {
            double phase = 2 * Math.PI * 440.0 * i / C5Speed;
            double value = Math.Sin(phase) * 0.6 + Math.Sin(phase * 2) * 0.2;
            data[sampleDataBase + i] = unchecked((byte)(sbyte)(value * 127));
        }

        return data;
    }

    private static void WriteHeader(byte[] data, string title, int ordinalCount,
        int instrumentCount, int sampleCount, int patternCount)
    {
        data[0] = (byte)'I';
        data[1] = (byte)'M';
        data[2] = (byte)'P';
        data[3] = (byte)'M';
        WriteText(data, 4, 26, title);
        data[30] = 0x14; // highlight minor
        data[31] = 0x02; // highlight major
        WriteU16(data, 32, (ushort)ordinalCount);
        WriteU16(data, 34, (ushort)instrumentCount);
        WriteU16(data, 36, (ushort)sampleCount);
        WriteU16(data, 38, (ushort)patternCount);
        WriteU16(data, 40, 0x0214); // cwtv
        WriteU16(data, 42, 0x0214); // cmwt
        WriteU16(data, 44, 0x0004 | 0x0008); // instrument mode + linear slides
        WriteU16(data, 46, 0); // special
        data[48] = 128; // global volume
        data[49] = 48;  // mix volume
        data[50] = Speed;
        data[51] = Tempo;
        data[52] = 128; // pan separation
        data[53] = 0;   // pitch wheel depth

        for (int i = 0; i < 64; i++)
        {
            data[64 + i] = 32;  // centre pan
            data[128 + i] = 64; // full channel volume
        }
    }

    private static byte[] BuildPattern(
        List<(int Row, int Channel, int Note, int Instrument)> cells, int channels,
        List<(int Row, int Channel, int Command, byte Param)>? effects = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        for (int row = 0; row < Rows; row++)
        {
            foreach (var cell in cells)
            {
                if (cell.Row != row)
                    continue;
                if ((uint)cell.Channel >= (uint)channels)
                    throw new ArgumentOutOfRangeException(nameof(cells));

                int effectIndex = effects?.FindIndex(e =>
                    e.Row == row && e.Channel == cell.Channel) ?? -1;

                writer.Write((byte)((cell.Channel + 1) | 0x80));
                writer.Write((byte)(0x03 | (effectIndex >= 0 ? 0x08 : 0x00)));
                writer.Write((byte)(cell.Note - 1));
                writer.Write((byte)cell.Instrument);
                if (effectIndex >= 0)
                {
                    writer.Write((byte)effects![effectIndex].Command);
                    writer.Write(effects[effectIndex].Param);
                }
            }

            if (effects is not null)
            {
                for (int i = 0; i < effects.Count; i++)
                {
                    var effect = effects[i];
                    if (effect.Row != row)
                        continue;
                    if (cells.Exists(c => c.Row == row && c.Channel == effect.Channel))
                        continue;

                    writer.Write((byte)((effect.Channel + 1) | 0x80));
                    writer.Write((byte)0x08); // command + parameter
                    writer.Write((byte)effect.Command);
                    writer.Write(effect.Param);
                }
            }

            writer.Write((byte)0); // end of row
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteEnvelope(byte[] data, int offset, EnvelopeSpec envelope)
    {
        int count = envelope.Values.Length;
        data[offset] = (byte)(0x01 | (envelope.Sustain ? 0x04 : 0x00)
            | (envelope.Carry ? 0x08 : 0x00)
            | (envelope.Filter ? 0x80 : 0x00));
        data[offset + 1] = (byte)count;
        data[offset + 2] = 0;
        data[offset + 3] = (byte)(count - 1);
        data[offset + 4] = 0;
        data[offset + 5] = 0; // sustain start = end: hold the first node until key-off

        for (int i = 0; i < count; i++)
        {
            int node = offset + 6 + i * 3;
            data[node] = envelope.Values[i];
            WriteU16(data, node + 1, envelope.Ticks[i]);
        }
    }

    private static void WriteText(byte[] data, int offset, int length, string text)
    {
        for (int i = 0; i < length && i < text.Length; i++)
            data[offset + i] = (byte)text[i];
    }

    private static void WriteU16(byte[] data, int offset, ushort value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteU32(byte[] data, int offset, int value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16);
        data[offset + 3] = (byte)(value >> 24);
    }
}
