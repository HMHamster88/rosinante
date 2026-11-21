using Godot;
using System;

namespace SharpModGodot;

/// <summary>
/// PCM helpers. SharpMod emits interleaved 16-bit little-endian stereo frames,
/// while Godot's <see cref="AudioStreamGenerator"/> consumes one Vector2 per frame.
/// </summary>
internal static class SharpModAudio {
	/// <summary>Converts interleaved S16 stereo PCM into Godot audio frames.</summary>
	public static void S16StereoToFrames(byte[] pcm, Span<Vector2> frames) {
		int count = Math.Min(frames.Length, pcm.Length / 4);
		for(int i = 0; i < count; i++) {
			int o = i * 4;
			frames[i] = new Vector2(
				(short)(pcm[o] | (pcm[o + 1] << 8)) / 32768f,
				(short)(pcm[o + 2] | (pcm[o + 3] << 8)) / 32768f);
		}
	}
}
