using System;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;

namespace Rosinante.Tracker;

/// <summary>
/// <see cref="ITrackerEngine"/> over the managed player. One instance owns one
/// module and is not thread-safe (the audio thread drives Read; the main thread
/// may seek between frames).
/// </summary>
public sealed class TrackerEngine : ITrackerEngine
{
    private readonly TrackerModule _module;
    private readonly Player _player;

    public TrackerEngine(TrackerModule module, int sampleRate = 44100)
    {
        ArgumentNullException.ThrowIfNull(module);
        _module = module;
        _player = new Player(module, sampleRate);
        Info = module.Info with { DurationSeconds = _player.DurationSeconds };
    }

    public TrackerSongInfo Info { get; }
    public int SampleRate => _player.SampleRate;
    public bool Ended => _player.Ended;
    public int OrderCount => _module.OrderList.Count;
    public int CurrentOrder => _player.CurrentOrder;
    public int CurrentPattern => _player.CurrentPattern;
    public int CurrentRow => _player.CurrentRow;
    public int CurrentSpeed => _player.CurrentSpeed;
    public int CurrentTempo => _player.CurrentTempo;
    public double DurationSeconds => _player.DurationSeconds;
    public double PositionSeconds => _player.PositionSeconds;

    public void SetRepeat(bool repeat) => _player.SetRepeat(repeat);
    public void SeekToOrderRow(int order, int row) => _player.SeekToOrderRow(order, row);
    public void SeekToOrderRow(int order, int row, int speed, int tempo) =>
        _player.SeekToOrderRow(order, row, speed, tempo);
    public void SeekToOrderRow(int order, int row, double startSeconds) =>
        _player.SeekToOrderRow(order, row, startSeconds);
    public void SeekToOrderRow(int order, int row, double startSeconds, int speed, int tempo) =>
        _player.SeekToOrderRow(order, row, startSeconds, speed, tempo);
    public int Read(Span<float> interleavedStereo) => _player.Read(interleavedStereo);

    /// <summary>
    /// Fires when a row is generated (order, pattern, row). Rows may be very
    /// short, so polling the position between reads can miss them; this event
    /// cannot.
    /// </summary>
    public event Action<int, int, int>? RowStarted
    {
        add => _player.RowStarted += value;
        remove => _player.RowStarted -= value;
    }

    public void SetChannelMute(int channel, bool muted) => _player.SetChannelMute(channel, muted);

    public bool GetChannelMute(int channel) => _player.GetChannelMute(channel);

    public bool TryGetCell(int pattern, int row, int channel, out TrackerCell cell) =>
        _module.TryGetCell(pattern, row, channel, out cell);

    public bool TryGetChannelState(int channel, out ChannelState state) =>
        _player.TryGetChannelState(channel, out state);

    public void Dispose()
    {
        // No native or unmanaged resources.
    }
}
