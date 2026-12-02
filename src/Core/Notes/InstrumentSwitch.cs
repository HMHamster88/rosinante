using Rosinante.TrackerGodot;

namespace Rosinante.Core.Notes;

/// <summary>
/// Decides when a dual-bound weapon slot should hand over to its alternate
/// instrument. The song timeline is scanned forward, so the switch happens before
/// the active instrument goes quiet rather than after it has already missed notes.
/// </summary>
public static class InstrumentSwitch
{
    /// <summary>How far ahead the timeline is checked.</summary>
    public const double LookaheadSeconds = 2.0;

    /// <summary>Minimum time between two switches on the same slot.</summary>
    public const double MinDwellSeconds = 0.5;

    public static bool ShouldSwitch(TrackerSong? song, int active, int alternate,
        double songSeconds)
    {
        if (song is null || active <= 0 || alternate <= 0 || alternate == active)
            return false;

        if (TrackTimeline.HasNotesInWindow(song, active, songSeconds, LookaheadSeconds))
            return false;

        return TrackTimeline.HasNotesInWindow(song, alternate, songSeconds, LookaheadSeconds);
    }
}
