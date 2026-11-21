using System;

namespace Rosinante.Tracker.Modules;

/// <summary>
/// A tracker envelope (XM volume or panning). Points are (tick, value); ticks
/// are relative to the note trigger and values are 0..64.
/// </summary>
public sealed class TrackerEnvelope
{
    public bool Enabled { get; init; }
    public bool Sustain { get; init; }
    public bool Loop { get; init; }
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

/// <summary>An XM instrument: keymap, envelopes, fadeout and auto-vibrato settings.</summary>
public sealed class TrackerInstrument
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Global 1-based sample number per OpenMPT note 13..108; 0 = none.</summary>
    public int[] KeyMap { get; init; } = new int[96];

    public TrackerEnvelope? VolumeEnvelope { get; init; }
    public TrackerEnvelope? PanningEnvelope { get; init; }
    public int FadeOut { get; init; }
    public int VibratoType { get; init; }
    public int VibratoSweep { get; init; }
    public int VibratoDepth { get; init; }
    public int VibratoRate { get; init; }
}
