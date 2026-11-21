using System;
using Godot;
using Rosinante.TrackerGodot;

namespace Rosinante.Core.Notes;

/// <summary>
/// Estimates how far ahead of the speakers the engine is generating.
///
/// <see cref="TrackerPlayer"/> fills an AudioStreamGenerator as fast as the
/// ring buffer allows, so a row is generated roughly one buffer ahead of being
/// audible. Rather than trusting the configured <c>BufferLength</c>, read the
/// actual free space in the ring and add half a chunk plus the driver latency.
/// The user's calibration offset absorbs whatever is left (PLAN §4.2).
/// </summary>
public sealed class LatencyProbe
{
    private readonly TrackerPlayer _player;

    /// <summary>Player-facing calibration, in seconds (can be negative).</summary>
    public double CalibrationSeconds { get; set; }

    /// <summary>Smoothed estimate, exposed for the debug overlay.</summary>
    public double SmoothedSeconds { get; private set; }

    public LatencyProbe(TrackerPlayer player)
    {
        _player = player;
        Reset();
    }

    public void Reset()
    {
        SmoothedSeconds = Estimate();
    }

    public double Estimate()
    {
        // Before playback starts there is no generator playback to inspect, and
        // GetStreamPlayback() raises an engine error in that state.
        if (!_player.Playing) return 0.0;

        double queued = 0.0;
        float rate = Math.Max(8000f, _player.MixRate);

        if (_player.GetStreamPlayback() is AudioStreamGeneratorPlayback playback)
        {
            long capacity = (long)Math.Round(_player.BufferLength * rate);
            long free = playback.GetFramesAvailable();
            long used = Math.Clamp(capacity - free, 0, capacity);
            queued = used / rate;
        }

        double halfChunk = _player.ChunkFrames * 0.5 / rate;
        double driver = AudioServer.GetOutputLatency();

        return Math.Clamp(queued + halfChunk + driver + CalibrationSeconds, 0.0, 1.0);
    }

    /// <summary>Call once per frame; returns the smoothed value in seconds.</summary>
    public double Update(double delta)
    {
        double raw = Estimate();
        // Light smoothing: the ring depth oscillates by a chunk or two.
        SmoothedSeconds = SmoothedSeconds <= 0.0
            ? raw
            : SmoothedSeconds + (raw - SmoothedSeconds) * Math.Clamp(delta * 8.0, 0.0, 1.0);
        return SmoothedSeconds;
    }
}
