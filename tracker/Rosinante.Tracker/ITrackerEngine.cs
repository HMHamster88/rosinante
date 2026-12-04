using System;
using Rosinante.Tracker.Playback;

namespace Rosinante.Tracker;

/// <summary>Immutable facts about a loaded module, for the loadout UI.</summary>
public sealed record TrackerSongInfo(
    string Title,
    string Tracker,
    string Format,
    int Channels,
    int Orders,
    int Patterns,
    int Instruments,
    int Samples,
    double DurationSeconds)
{
    public string DisplayName =>
        string.IsNullOrWhiteSpace(Title) ? "(untitled)" : Title.Trim();
}

/// <summary>
/// The only surface the game uses to drive music. Implemented by the current
/// SharpMod adapter and (from M2) by the managed port; gameplay code never sees
/// format-specific types.
/// </summary>
public interface ITrackerEngine : IDisposable
{
    TrackerSongInfo Info { get; }

    int SampleRate { get; }

    /// <summary>True once the song reached its end and repeat is disabled.</summary>
    bool Ended { get; }

    int OrderCount { get; }
    int CurrentOrder { get; }
    int CurrentPattern { get; }
    int CurrentRow { get; }
    int CurrentSpeed { get; }
    int CurrentTempo { get; }

    double DurationSeconds { get; }
    double PositionSeconds { get; }

    /// <summary>
    /// Fires when a row is generated (order, pattern, row). Rows may be very
    /// short, so polling the position between reads can miss them; this event
    /// cannot.
    /// </summary>
    event Action<int, int, int>? RowStarted;

    /// <summary>Enabled = wrap at the song's restart point (gameplay default).</summary>
    void SetRepeat(bool repeat);

    void SeekToOrderRow(int order, int row);

    /// <summary>
    /// Seeks with the speed/tempo that are in effect at the target row. Without
    /// them the engine resets to the module defaults, which changes the row rate
    /// for sections that use a different speed.
    /// </summary>
    void SeekToOrderRow(int order, int row, int speed, int tempo);

    /// <summary>
    /// Row-level seek with an explicit display position. The row is the seek
    /// granularity; <paramref name="startSeconds"/> places the transport
    /// playhead at the requested time within that row's start.
    /// </summary>
    void SeekToOrderRow(int order, int row, double startSeconds);

    /// <summary>Row-level seek with display position and row speed/tempo.</summary>
    void SeekToOrderRow(int order, int row, double startSeconds, int speed, int tempo);

    /// <summary>Mutes one channel without stopping it; the mixer skips its output.</summary>
    void SetChannelMute(int channel, bool muted);

    /// <summary>Returns the current mute state of one channel.</summary>
    bool GetChannelMute(int channel);

    /// <summary>Reads a cheap snapshot of one playing channel, for UI highlighting.</summary>
    bool TryGetChannelState(int channel, out ChannelState state);

    /// <summary>
    /// Fills <paramref name="interleavedStereo"/> with stereo frames (L,R,L,R…)
    /// in [-1,1] and returns the number of frames written. A short count means
    /// the song ended during this call.
    /// </summary>
    int Read(Span<float> interleavedStereo);

    /// <summary>
    /// Reads a cell from the pattern data. Returns false for an out-of-range
    /// pattern/row/channel or a format that cannot expose cells.
    /// </summary>
    bool TryGetCell(int pattern, int row, int channel, out TrackerCell cell);
}
