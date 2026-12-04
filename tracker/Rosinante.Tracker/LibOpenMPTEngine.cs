#if LIBOPENMPT_AVAILABLE
using System;
using System.Collections.Generic;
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
    /// <summary>
    /// How much audio is silently pre-rolled before a seek. This rebuilds
    /// sustained notes, portamento state and sample positions so a seek in the
    /// middle of a pattern sounds like continuous playback.
    /// </summary>
    private const double PreRollSeconds = 2.0;

    private readonly TrackerModule _module;
    private readonly Module _engine;
    private IReadOnlyList<RowTiming>? _rows;
    private double _positionOffsetSeconds;
    private bool _suppressRowEvents;
    private event Action<int, int, int>? _rowStarted;

    public LibOpenMPTEngine(TrackerModule module, byte[] data, int sampleRate = 44100)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(data);

        _module = module;
        _engine = Module.Load(data, sampleRate);
        _engine.RowStarted += OnEngineRowStarted;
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
        add => _rowStarted += value;
        remove => _rowStarted -= value;
    }

    private void OnEngineRowStarted(int order, int pattern, int row)
    {
        if (!_suppressRowEvents)
            _rowStarted?.Invoke(order, pattern, row);
    }

    private IReadOnlyList<RowTiming> Rows => _rows ??= SongLength.Rows(_module);

    public void SetRepeat(bool repeat) => _engine.SetRepeat(repeat);

    public void SeekToOrderRow(int order, int row) =>
        SeekCore(order, row, null, 0, 0);

    public void SeekToOrderRow(int order, int row, int speed, int tempo) =>
        SeekCore(order, row, null, speed, tempo);

    public void SeekToOrderRow(int order, int row, double startSeconds) =>
        SeekCore(order, row, startSeconds, 0, 0);

    public void SeekToOrderRow(int order, int row, double startSeconds, int speed, int tempo) =>
        SeekCore(order, row, startSeconds, speed, tempo);

    private void SeekCore(int order, int row, double? startSeconds, int speed, int tempo)
    {
        double desired = Math.Clamp(startSeconds ?? 0, 0, DurationSeconds);
        IReadOnlyList<RowTiming> rows = Rows;
        int targetIndex = FindTargetIndex(rows, order, row, startSeconds.HasValue ? desired : -1);
        if (targetIndex >= 0)
        {
            RowTiming target = rows[targetIndex];
            if (speed <= 0) speed = target.Speed;
            if (tempo <= 0) tempo = target.Tempo;

            // Rebuild the preceding seconds of playback state (sustained notes,
            // portamento slide and sample positions) without emitting audio.
            double preRollFrom = Math.Max(0, target.StartSeconds - PreRollSeconds);
            int startIndex = FindRowAtOrBefore(rows, preRollFrom);
            if (startIndex >= 0 && startIndex < targetIndex)
            {
                RowTiming start = rows[startIndex];
                double seconds = target.StartSeconds - start.StartSeconds;
                if (seconds > 0 && seconds <= PreRollSeconds + 1.0)
                {
                    _engine.SeekToOrderRow(start.Order, start.Row, start.Speed, start.Tempo);
                    _suppressRowEvents = true;
                    try
                    {
                        Discard(seconds);
                    }
                    finally
                    {
                        _suppressRowEvents = false;
                    }
                    _positionOffsetSeconds = desired - _engine.PositionSeconds;
                    return;
                }
            }
        }

        _engine.SeekToOrderRow(order, row, speed, tempo);
        _positionOffsetSeconds = desired - _engine.PositionSeconds;
    }

    private static int FindTargetIndex(IReadOnlyList<RowTiming> rows, int order, int row, double desired)
    {
        int first = -1;
        int best = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            RowTiming timing = rows[i];
            if (timing.Order != order || timing.Row != row)
                continue;
            if (first < 0) first = i;
            if (desired < 0)
                continue;
            if (timing.StartSeconds <= desired + 0.0005)
                best = i;
            else
                break;
        }
        return desired >= 0 && best >= 0 ? best : first;
    }

    private static int FindRowAtOrBefore(IReadOnlyList<RowTiming> rows, double seconds)
    {
        int low = 0;
        int high = rows.Count - 1;
        int found = 0;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (rows[middle].StartSeconds <= seconds)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return rows.Count > 0 ? found : -1;
    }

    private void Discard(double seconds)
    {
        long frames = (long)Math.Round(seconds * SampleRate);
        var buffer = new float[4096 * 2];
        long done = 0;
        while (done < frames)
        {
            int want = (int)Math.Min(4096, frames - done);
            int got = _engine.Read(buffer.AsSpan(0, want * 2));
            if (got <= 0)
                break;
            done += got;
        }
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
        _engine.RowStarted -= OnEngineRowStarted;
        _engine.Dispose();
    }
}
#endif
