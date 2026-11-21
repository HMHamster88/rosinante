using System;
using System.IO;
using Rosinante.Tracker.Testing;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class WavTests
{
    [Fact]
    public void RoundTrips16BitStereo()
    {
        string path = Path.Combine(Path.GetTempPath(), "rosinante-wav-test-" + Guid.NewGuid().ToString("N") + ".wav");
        short[] samples = { 0, 1000, -1000, 32767, -32768, 42 };

        try
        {
            WavFile.Write(path, 44100, 2, samples);
            WavData read = WavFile.Read(path);

            Assert.Equal(44100, read.SampleRate);
            Assert.Equal(2, read.Channels);
            Assert.Equal(3, read.Frames);
            Assert.Equal(samples, read.Samples);
            Assert.Equal(3 / 44100.0, read.DurationSeconds, 9);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void DownmixAveragesChannels()
    {
        short[] stereo = { 100, 300, -100, 100 };
        short[] mono = EnvelopeBuilder.DownmixToMono(stereo, 2);

        Assert.Equal(new short[] { 200, 0 }, mono);
    }

    [Fact]
    public void EnvelopeTracksConstantAmplitude()
    {
        const int rate = 8000;
        var samples = new short[rate]; // 1 second, mono
        for (int i = 0; i < samples.Length; i++)
            samples[i] = i % 2 == 0 ? (short)1000 : (short)-1000;

        EnvelopeData envelope = EnvelopeBuilder.Build(samples, 1, rate);

        Assert.Equal(EnvelopeBuilder.DefaultBucketSeconds, envelope.BucketSeconds, 6);
        Assert.Equal(40, envelope.Rms.Length);
        Assert.All(envelope.Rms, value => Assert.Equal(1000, value));
        Assert.All(envelope.Peak, value => Assert.Equal(1000, value));
    }

    [Fact]
    public void EnvelopeOfSilenceIsZero()
    {
        EnvelopeData envelope = EnvelopeBuilder.Build(new short[8000], 1, 8000);
        Assert.All(envelope.Rms, value => Assert.Equal(0, value));
        Assert.All(envelope.Peak, value => Assert.Equal(0, value));
    }
}
