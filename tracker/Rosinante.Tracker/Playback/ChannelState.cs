namespace Rosinante.Tracker.Playback;

/// <summary>
/// A snapshot of one playback channel, used by the UI to highlight the sample
/// currently producing sound. Filled by the active engine adapter.
/// </summary>
public readonly record struct ChannelState(
    int Note,
    int Instrument,
    int Period,
    int Volume,
    int Pan,
    bool Active,
    long Position,
    int EffectivePeriod,
    int SampleNumber,
    bool Muted);
