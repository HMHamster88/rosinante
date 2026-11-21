using Godot;
using System;

namespace Rosinante.TrackerGodot;

/// <summary>
/// PCM helpers. The managed tracker writes interleaved float stereo frames,
/// while Godot's <see cref="AudioStreamGenerator"/> consumes one Vector2 per
/// frame.
/// </summary>
internal static class TrackerAudio
{
    /// <summary>Converts interleaved float stereo PCM into Godot audio frames.</summary>
    public static void ToFrames(float[] interleaved, Span<Vector2> frames, int frameCount)
    {
        int count = Math.Min(frames.Length, frameCount);
        for (int i = 0; i < count; i++)
        {
            int o = i * 2;
            frames[i] = new Vector2(interleaved[o], interleaved[o + 1]);
        }

        // A short read means end-of-song: keep the ring deterministic.
        for (int i = count; i < frames.Length; i++)
            frames[i] = Vector2.Zero;
    }
}
