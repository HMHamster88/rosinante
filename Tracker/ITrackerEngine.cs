using System;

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

    double DurationSeconds { get; }
    double PositionSeconds { get; }

    /// <summary>Enabled = wrap at the song's restart point (gameplay default).</summary>
    void SetRepeat(bool repeat);

    void SeekToOrderRow(int order, int row);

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
