using System;

namespace Rosinante.Tracker.Testing;

/// <summary>
/// Coarse loudness profile of a render. Stored in the reference pack so a
/// timing or mixing regression shows up as an envelope shift without committing
/// hundreds of megabytes of PCM.
/// </summary>
public sealed class EnvelopeData
{
    public double BucketSeconds { get; set; }
    public int[] Rms { get; set; } = Array.Empty<int>();
    public int[] Peak { get; set; } = Array.Empty<int>();
}

public static class EnvelopeBuilder
{
    public const double DefaultBucketSeconds = 0.025;

    /// <summary>Averages stereo pairs so reference and candidate share one scale.</summary>
    public static short[] DownmixToMono(ReadOnlySpan<short> interleaved, int channels)
    {
        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));

        int frames = interleaved.Length / channels;
        var mono = new short[frames];
        for (int frame = 0; frame < frames; frame++)
        {
            int sum = 0;
            int baseIndex = frame * channels;
            for (int channel = 0; channel < channels; channel++)
                sum += interleaved[baseIndex + channel];
            mono[frame] = (short)(sum / channels);
        }
        return mono;
    }

    public static EnvelopeData Build(ReadOnlySpan<short> interleaved, int channels, int sampleRate,
        double bucketSeconds = DefaultBucketSeconds)
    {
        short[] mono = DownmixToMono(interleaved, channels);
        int bucketSize = Math.Max(1, (int)Math.Round(bucketSeconds * sampleRate));
        int buckets = (mono.Length + bucketSize - 1) / bucketSize;

        var rms = new int[buckets];
        var peak = new int[buckets];

        for (int bucket = 0; bucket < buckets; bucket++)
        {
            int start = bucket * bucketSize;
            int end = Math.Min(start + bucketSize, mono.Length);
            long sumSquares = 0;
            int max = 0;

            for (int i = start; i < end; i++)
            {
                int value = mono[i];
                sumSquares += (long)value * value;
                int magnitude = Math.Abs(value);
                if (magnitude > max) max = magnitude;
            }

            int count = Math.Max(1, end - start);
            rms[bucket] = (int)Math.Round(Math.Sqrt((double)sumSquares / count));
            peak[bucket] = max;
        }

        return new EnvelopeData
        {
            BucketSeconds = bucketSize / (double)sampleRate,
            Rms = rms,
            Peak = peak,
        };
    }
}
