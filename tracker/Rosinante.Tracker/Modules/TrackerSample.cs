using System;

namespace Rosinante.Tracker.Modules;

/// <summary>
/// A sample slot. Lengths and loop points are in frames for 8-bit samples and
/// in frame pairs for 16-bit samples (the mixer works in frames).
/// MOD fills this from the raw 30-byte header; XM/S3M add their own fields.
/// </summary>
public sealed class TrackerSample
{
    public static readonly TrackerSample Empty = new();

    public string Name { get; init; } = string.Empty;

    /// <summary>Sample length in frames.</summary>
    public int Length { get; init; }

    public int LoopStart { get; init; }

    /// <summary>Loop length in frames; 0 = one-shot.</summary>
    public int LoopLength { get; init; }

    /// <summary>0..64, the tracker's header volume.</summary>
    public int Volume { get; init; } = 64;

    /// <summary>
    /// MOD finetune in eighths of a semitone, -8..+7. Formats with finer
    /// resolution convert into this unit at load time.
    /// </summary>
    public int Finetune { get; init; }

    /// <summary>Playback rate of note C-5, in Hz. MOD uses 8363.</summary>
    public int C5Speed { get; init; } = 8363;

    /// <summary>Default panning, 0..255 (128 = centre).</summary>
    public int DefaultPan { get; init; } = 128;

    /// <summary>True when <see cref="DefaultPan"/> should override the channel pan.</summary>
    public bool HasDefaultPan { get; init; }

    /// <summary>Sustain loop start in frames (IT).</summary>
    public int SustainStart { get; init; }

    /// <summary>Sustain loop length in frames; 0 = none (IT).</summary>
    public int SustainLength { get; init; }

    /// <summary>IT ping-pong sustain loop.</summary>
    public bool SustainPingPong { get; init; }

    public bool Is16Bit { get; init; }

    /// <summary>XM ping-pong loop (direction reverses at the loop edges).</summary>
    public bool PingPong { get; init; }

    public bool IsStereo { get; init; }

    /// <summary>Raw PCM exactly as stored (MOD: signed 8-bit mono).</summary>
    public byte[] Data { get; init; } = Array.Empty<byte>();

    public bool HasLoop => LoopLength > 0 && LoopStart + LoopLength <= Length;

    /// <summary>Loop end in frames, exclusive.</summary>
    public int LoopEnd => HasLoop ? LoopStart + LoopLength : 0;

    /// <summary>IT sustain loop: loops until note-off, then the normal loop/end applies.</summary>
    public bool HasSustainLoop => SustainLength > 0 && SustainStart + SustainLength <= Length;

    public int SustainEnd => HasSustainLoop ? SustainStart + SustainLength : 0;

    // IT/XM sample auto-vibrato; zero depth = off.
    public int VibratoType { get; init; }
    public int VibratoSweep { get; init; }
    public int VibratoDepth { get; init; }
    public int VibratoRate { get; init; }
}
