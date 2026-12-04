#if LIBOPENMPT_AVAILABLE
using System;
using LibOpenMPT;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;

namespace Rosinante.Tracker;

/// <summary>
/// <see cref="ITrackerEngine"/> backed by LibOpenMPTSharp's pure-C# libopenmpt
/// port. Pattern/timeline metadata still comes from the existing
/// <see cref="TrackerModule"/> parse so the UI keeps the same cell and sample
/// model; only playback is delegated to LibOpenMPTSharp.
///
/// One instance owns one module and is not thread-safe, matching
/// <see cref="TrackerEngine"/>: the audio thread drives <see cref="Read"/> and
/// the main thread may seek between frames.
/// </summary>
public sealed class LibOpenMPTEngine : ITrackerEngine
{
    private readonly TrackerModule _module;
    private readonly Module _engine;
    private double _positionOffsetSeconds;

    public LibOpenMPTEngine(TrackerModule module, byte[] data, int sampleRate = 44100)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(data);

        _module = module;
        _engine = Module.Load(data, sampleRate);
        Info = module.Info with { DurationSeconds = SongLength.Seconds(module) };
    }

    public TrackerSongInfo Info { get; }
    public int SampleRate => _engine.SampleRate;
    public bool Ended => _engine.Ended;
    public int OrderCount => _engine.OrderCount;
    public int CurrentOrder => _engine.CurrentOrder;
    public int CurrentPattern => _engine.CurrentPattern;
    public int CurrentRow => _engine.CurrentRow;
    public int CurrentSpeed => _engine.CurrentSpeed;
    public int CurrentTempo => _engine.CurrentTempo;
    public double DurationSeconds => Info.DurationSeconds;
    public double PositionSeconds => _positionOffsetSeconds + _engine.PositionSeconds;

    public event Action<int, int, int>? RowStarted
    {
        add => _engine.RowStarted += value;
        remove => _engine.RowStarted -= value;
    }

    public void SetRepeat(bool repeat) => _engine.SetRepeat(repeat);

    public void SeekToOrderRow(int order, int row)
    {
        _engine.SeekToOrderRow(order, row);
        _positionOffsetSeconds = 0;
    }

    public void SeekToOrderRow(int order, int row, int speed, int tempo)
    {
        _engine.SeekToOrderRow(order, row, speed, tempo);
        _positionOffsetSeconds = 0;
    }

    public void SeekToOrderRow(int order, int row, double startSeconds)
    {
        _engine.SeekToOrderRow(order, row);
        _positionOffsetSeconds = Math.Clamp(startSeconds, 0, DurationSeconds);
    }

    public void SeekToOrderRow(int order, int row, double startSeconds, int speed, int tempo)
    {
        _engine.SeekToOrderRow(order, row, speed, tempo);
        _positionOffsetSeconds = Math.Clamp(startSeconds, 0, DurationSeconds);
    }

    public int Read(Span<float> interleavedStereo) => _engine.Read(interleavedStereo);

    public void SetChannelMute(int channel, bool muted) => _engine.SetChannelMute(channel, muted);

    public bool GetChannelMute(int channel) => _engine.GetChannelMute(channel);

    public bool TryGetChannelState(int channel, out ChannelState state)
    {
        if (!_engine.TryGetChannelState(channel, out ModuleChannelState source))
        {
            state = default;
            return false;
        }

        state = new ChannelState(
            Note: source.Note,
            Instrument: source.Instrument,
            Period: source.Period,
            Volume: source.Volume,
            Pan: source.Pan,
            Active: source.Active,
            Position: source.Position,
            EffectivePeriod: source.EffectivePeriod,
            SampleNumber: source.SampleNumber,
            Muted: source.Muted);
        return true;
    }

    public bool TryGetCell(int pattern, int row, int channel, out TrackerCell cell) =>
        _module.TryGetCell(pattern, row, channel, out cell);

    public void Dispose()
    {
        _engine.Dispose();
    }
}
#endif
