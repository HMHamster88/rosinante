using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core;
using Rosinante.TrackerGodot;

namespace Rosinante.UI;

/// <summary>
/// Track activity ribbon: total note density as bars, plus a coverage strip for
/// the currently bound instruments and a tick at each of their first plays.
/// Data comes from the import-time pattern scan (PLAN §12).
/// </summary>
public partial class TimelineBar : Control
{
    private static readonly Color Background = new(0.04f, 0.06f, 0.1f, 0.9f);
    private static readonly Color DensityColor = new(0.45f, 0.65f, 0.95f, 0.55f);

    private TrackerSong? _song;
    private (int Index, Color Accent)[] _bound = Array.Empty<(int, Color)>();

    public void Configure(TrackerSong? song, IReadOnlyList<(int Index, Color Accent)> bound)
    {
        _song = song;
        _bound = new (int, Color)[bound.Count];
        for (int i = 0; i < bound.Count; i++) _bound[i] = bound[i];

        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Background);

        if (_song is null || _song.TimelineBuckets <= 0) return;

        int buckets = _song.TimelineBuckets;
        float width = Size.X / buckets;
        float height = Size.Y;

        int peak = 1;
        for (int bucket = 0; bucket < buckets; bucket++)
        {
            int density = TrackTimeline.Density(_song, bucket);
            if (density > peak) peak = density;
        }

        for (int bucket = 0; bucket < buckets; bucket++)
        {
            int density = TrackTimeline.Density(_song, bucket);
            if (density <= 0) continue;

            float ratio = density / (float)peak;
            float barHeight = Mathf.Max(2f, height * ratio);
            DrawRect(
                new Rect2(bucket * width, height - barHeight, Mathf.Max(1f, width - 0.5f), barHeight),
                new Color(DensityColor, 0.25f + 0.55f * ratio));
        }

        // Coverage strip: which slices any bound slot can fire in.
        float stripY = height - 3f;
        for (int bucket = 0; bucket < buckets; bucket++)
        {
            Color? color = null;

            foreach (var (index, accent) in _bound)
            {
                int offset = index * buckets + bucket;
                if (offset < 0 || offset >= _song.InstrumentBuckets.Length) continue;
                if (_song.InstrumentBuckets[offset] <= 0) continue;

                color = accent;
                break;
            }

            if (color is null) continue;

            DrawRect(
                new Rect2(bucket * width, stripY, Mathf.Max(1f, width - 0.5f), 3f),
                color.Value);
        }

        // First-play ticks.
        if (_song.LengthSeconds <= 0.0) return;

        foreach (var (index, accent) in _bound)
        {
            float first = TrackTimeline.FirstPlay(_song, index);
            if (first < 0f) continue;

            float x = Mathf.Clamp((float)(first / _song.LengthSeconds), 0f, 1f) * Size.X;
            DrawLine(new Vector2(x, 0f), new Vector2(x, height), accent, 1f);
        }
    }
}
