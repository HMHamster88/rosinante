using System;

namespace Rosinante.Tracker.Modules;

/// <summary>
/// A tracker envelope (XM or IT volume/panning/pitch). Points are (tick,
/// value); ticks are relative to the note trigger and values are 0..64 for
/// volume/panning and 0..64 (centre 32) for pitch.
/// </summary>
public sealed class TrackerEnvelope
{
    public bool Enabled { get; init; }
    public bool Sustain { get; init; }
    public bool Loop { get; init; }

    /// <summary>Envelope carry (IT): resume the previous note's envelope position.</summary>
    public bool Carry { get; init; }

    public int[] Ticks { get; init; } = Array.Empty<int>();
    public int[] Values { get; init; } = Array.Empty<int>();
    public int SustainStart { get; init; }
    public int SustainEnd { get; init; }
    public int LoopStart { get; init; }
    public int LoopEnd { get; init; }

    public bool IsEmpty => Ticks.Length == 0;

    /// <summary>Linear interpolation between envelope points.</summary>
    public int ValueAt(int tick)
    {
        if (Ticks.Length == 0)
            return 64;
        if (tick <= Ticks[0])
            return Values[0];

        for (int i = 1; i < Ticks.Length; i++)
        {
            if (tick > Ticks[i])
                continue;

            int previousTick = Ticks[i - 1];
            int span = Ticks[i] - previousTick;
            if (span <= 0)
                return Values[i];

            int from = Values[i - 1];
            int to = Values[i];
            return from + (to - from) * (tick - previousTick) / span;
        }

        return Values[^1];
    }
}

/// <summary>IT new-note action for the note that is replaced on a channel.</summary>
public enum NewNoteAction
{
    NoteCut = 0,
    Continue = 1,
    NoteOff = 2,
    NoteFade = 3,
}

/// <summary>IT duplicate-check type.</summary>
public enum DuplicateCheckType
{
    None = 0,
    Note = 1,
    Sample = 2,
    Instrument = 3,
    Plugin = 4,
}

/// <summary>IT action applied to a duplicate note.</summary>
public enum DuplicateNoteAction
{
    NoteCut = 0,
    NoteOff = 1,
    NoteFade = 2,
}

/// <summary>
/// A tracker instrument: keymap, envelopes, fadeout and IT new-note actions.
/// XM instruments use the volume/panning envelopes and auto-vibrato; IT
/// instruments additionally use NNA/DCT/DNA and the pitch envelope.
/// </summary>
public sealed class TrackerInstrument
{
    public const int NoteCount = 120;

    public static readonly int[] IdentityNoteMap = CreateIdentityNoteMap();

    public string Name { get; init; } = string.Empty;

    /// <summary>Global 1-based sample number per note 1..120; 0 = none.</summary>
    public int[] KeyMap { get; init; } = new int[NoteCount];

    /// <summary>Instrument note (1..120) per played note 1..120.</summary>
    public int[] NoteMap { get; init; } = IdentityNoteMap;

    public TrackerEnvelope? VolumeEnvelope { get; init; }
    public TrackerEnvelope? PanningEnvelope { get; init; }

    /// <summary>IT pitch envelope (centre 32); ignored while it is a filter envelope.</summary>
    public TrackerEnvelope? PitchEnvelope { get; init; }

    /// <summary>True when the pitch envelope drives the resonant filter (M8.3).</summary>
    public bool PitchEnvelopeIsFilter { get; init; }

    /// <summary>Instrument global volume, 0..64.</summary>
    public int GlobalVolume { get; init; } = 64;

    /// <summary>Default panning 0..255 and whether it overrides the channel pan.</summary>
    public int DefaultPan { get; init; } = 128;
    public bool HasDefaultPan { get; init; }

    /// <summary>Fadeout decrement per tick, in 1/65536 units (IT: fadeout &lt;&lt; 5).</summary>
    public int FadeOut { get; init; }

    public NewNoteAction NewNoteAction { get; init; } = NewNoteAction.NoteCut;
    public DuplicateCheckType DuplicateCheckType { get; init; } = DuplicateCheckType.None;
    public DuplicateNoteAction DuplicateNoteAction { get; init; } = DuplicateNoteAction.NoteCut;

    /// <summary>IT pitch/pan separation, -32..32; 0 = disabled.</summary>
    public int PitchPanSeparation { get; init; }

    /// <summary>IT pitch/pan separation centre note (OpenMPT note number, C-5 = 61).</summary>
    public int PitchPanCenter { get; init; } = 60;

    /// <summary>Random volume/pan variation (IT rv/rp); currently documented, not applied.</summary>
    public int VolumeSwing { get; init; }
    public int PanSwing { get; init; }

    /// <summary>IT resonant filter: cutoff/resonance 0..127 and enable bits.</summary>
    public int FilterCutoff { get; init; } = 127;
    public int FilterResonance { get; init; }
    public bool FilterCutoffEnabled { get; init; }
    public bool FilterResonanceEnabled { get; init; }

    // XM instrument auto-vibrato.
    public int VibratoType { get; init; }
    public int VibratoSweep { get; init; }
    public int VibratoDepth { get; init; }
    public int VibratoRate { get; init; }

    private static int[] CreateIdentityNoteMap()
    {
        var map = new int[NoteCount];
        for (int i = 0; i < map.Length; i++)
            map[i] = i + 1;
        return map;
    }
}
