namespace Rosinante.Tracker;

/// <summary>Format family, selecting the tracker's playback rules.</summary>
public enum TrackerStyle
{
    /// <summary>ProTracker/NoiseTracker: Amiga periods, high-nibble volume slide priority.</summary>
    ProTracker = 0,

    /// <summary>Scream Tracker 3: Amiga periods with S3M effects and low-nibble slide priority.</summary>
    ScreamTracker = 1,
}
