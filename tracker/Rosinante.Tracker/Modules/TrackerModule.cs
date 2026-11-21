using System;
using System.Collections.Generic;

namespace Rosinante.Tracker.Modules;

/// <summary>
/// An immutable parsed module. Format loaders produce this; playback and the
/// timeline read it. Nothing here is format-specific: game code only sees
/// <see cref="ITrackerEngine"/>.
/// </summary>
public sealed class TrackerModule
{
    public TrackerModule(
        TrackerSongInfo info,
        IReadOnlyList<int> orderList,
        IReadOnlyList<TrackerPattern> patterns,
        IReadOnlyList<TrackerSample> samples,
        int initialSpeed,
        int initialTempo,
        int restartOrder,
        TrackerPitchMode pitchMode = TrackerPitchMode.C5Speed,
        TrackerStyle style = TrackerStyle.ProTracker,
        IReadOnlyList<int>? channelPans = null,
        int initialGlobalVolume = 64,
        IReadOnlyList<TrackerInstrument>? instruments = null,
        bool linearFrequency = false,
        int samplePreAmp = 48,
        IReadOnlyList<int>? channelVolumes = null,
        IReadOnlyList<bool>? channelMuted = null,
        bool oldEffects = false,
        bool extendedFilterRange = false)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(orderList);
        ArgumentNullException.ThrowIfNull(patterns);
        ArgumentNullException.ThrowIfNull(samples);

        if (initialSpeed <= 0) throw new ArgumentOutOfRangeException(nameof(initialSpeed));
        if (initialTempo <= 0) throw new ArgumentOutOfRangeException(nameof(initialTempo));

        Info = info;
        OrderList = orderList;
        Patterns = patterns;
        Samples = samples;
        InitialSpeed = initialSpeed;
        InitialTempo = initialTempo;
        RestartOrder = restartOrder >= 0 && restartOrder < orderList.Count ? restartOrder : 0;
        PitchMode = pitchMode;
        Style = style;
        ChannelPans = channelPans ?? Array.Empty<int>();
        InitialGlobalVolume = Math.Clamp(initialGlobalVolume, 0, 64);
        Instruments = instruments ?? Array.Empty<TrackerInstrument>();
        LinearFrequency = linearFrequency;
        SamplePreAmp = Math.Clamp(samplePreAmp, 0, 128);
        ChannelVolumes = channelVolumes ?? Array.Empty<int>();
        ChannelMuted = channelMuted ?? Array.Empty<bool>();
        OldEffects = oldEffects;
        ExtendedFilterRange = extendedFilterRange;
    }

    public TrackerSongInfo Info { get; }
    public IReadOnlyList<int> OrderList { get; }
    public IReadOnlyList<TrackerPattern> Patterns { get; }

    /// <summary>Sample slots, index 0 = instrument 1 (cell instruments are 1-based).</summary>
    public IReadOnlyList<TrackerSample> Samples { get; }

    public int ChannelCount => Info.Channels;
    public int InitialSpeed { get; }
    public int InitialTempo { get; }
    public int RestartOrder { get; }
    public TrackerPitchMode PitchMode { get; }
    public TrackerStyle Style { get; }

    /// <summary>Initial panning per channel (0..255); empty means centre.</summary>
    public IReadOnlyList<int> ChannelPans { get; }
    public int InitialGlobalVolume { get; }
    public IReadOnlyList<TrackerInstrument> Instruments { get; }
    public bool LinearFrequency { get; }

    /// <summary>
    /// OpenMPT's sample pre-amp, 0..128 (128 = our unattenuated mix). It is
    /// format-dependent: MOD derives it from the channel count, XM/IT default
    /// to 48, and S3M derives it from the header's master volume.
    /// </summary>
    public int SamplePreAmp { get; }

    /// <summary>Initial channel volumes (0..64); empty means all 64.</summary>
    public IReadOnlyList<int> ChannelVolumes { get; }

    /// <summary>Channels muted by the module header (IT).</summary>
    public IReadOnlyList<bool> ChannelMuted { get; }

    /// <summary>IT "old effects" compatibility flag.</summary>
    public bool OldEffects { get; }

    /// <summary>IT extended filter range (wider cutoff mapping).</summary>
    public bool ExtendedFilterRange { get; }

    public TrackerSample? GetSample(byte instrument)
    {
        int index = instrument - 1;
        return (uint)index < (uint)Samples.Count ? Samples[index] : null;
    }

    public bool TryGetCell(int pattern, int row, int channel, out TrackerCell cell)
    {
        if ((uint)pattern >= (uint)Patterns.Count)
        {
            cell = TrackerCell.Empty;
            return false;
        }

        return Patterns[pattern].TryGetCell(row, channel, out cell);
    }
}
