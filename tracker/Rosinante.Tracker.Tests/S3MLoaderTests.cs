using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;
using Rosinante.Tracker.Testing;
using Rosinante.Tracker.Testing.Reference;
using Xunit;
using Xunit.Abstractions;

namespace Rosinante.Tracker.Tests;

public sealed class S3MLoaderTests
{
    private readonly ITestOutputHelper _output;

    public S3MLoaderTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("2nd_pm.s3m")]
    [InlineData("aryx.s3m")]
    [InlineData("CRONOLOG.S3M")]
    public void LibraryModulesMatchTheOpenMptReferenceMetadata(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));

        Assert.Equal("S3M", module.Info.Format);
        Assert.Equal(reference.Orders, module.OrderList.Count);
        Assert.Equal(reference.Patterns, module.Patterns.Count);
        Assert.Equal(reference.Channels, module.ChannelCount);
        Assert.Equal(reference.Samples, module.Samples.Count);
        Assert.Equal(TrackerPitchMode.S3M, module.PitchMode);
        Assert.Equal(TrackerStyle.ScreamTracker, module.Style);
    }

    [Theory]
    [InlineData("2nd_pm.s3m")]
    [InlineData("aryx.s3m")]
    [InlineData("CRONOLOG.S3M")]
    public void LibraryModulesHaveSaneCellsAndSamples(string name)
    {
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));

        for (int pattern = 0; pattern < module.Patterns.Count; pattern++)
        {
            for (int row = 0; row < 64; row++)
            {
                for (int channel = 0; channel < module.ChannelCount; channel++)
                {
                    TrackerCell cell = module.Patterns[pattern][row, channel];
                    Assert.True(cell.Note == 0 || cell.Note == TrackerCell.NoteCut
                        || cell.Note is >= 1 and <= 120, $"{name}: note {cell.Note}");
                    Assert.True(cell.Instrument <= module.Samples.Count,
                        $"{name}: instrument {cell.Instrument} out of range");
                    Assert.NotEqual(TrackerEffect.Invalid, cell.Effect);
                }
            }
        }

        foreach (TrackerSample sample in module.Samples)
        {
            Assert.True(sample.Length >= 0);
            Assert.True(sample.Is16Bit ? sample.Data.Length == sample.Length * 2
                                       : sample.Data.Length == sample.Length);
            Assert.True(sample.C5Speed >= 1024);
            Assert.InRange(sample.Volume, 0, 64);
        }
    }

    [Theory]
    [InlineData("2nd_pm.s3m")]
    [InlineData("aryx.s3m")]
    [InlineData("CRONOLOG.S3M")]
    public void DurationMatchesTheReferenceWithinTheRenderTail(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));

        double ours = SongLength.Seconds(module);
        _output.WriteLine($"{name}: duration {ours:F3}s, reference {reference.DurationSeconds:F3}s");

        // openmpt123 reports the rendered length including its tail. Our integer
        // tick clock can land a few milliseconds above it, so allow a little
        // headroom on both sides.
        Assert.InRange(ours, reference.DurationSeconds - 0.3, reference.DurationSeconds + 0.15);
    }

    [Fact]
    public void AryxEffectCountsMatchTheIndependentDecoder()
    {
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, "aryx.s3m")));

        int Count(TrackerEffect effect)
        {
            int n = 0;
            foreach (TrackerPattern pattern in module.Patterns)
                for (int row = 0; row < 64; row++)
                    for (int ch = 0; ch < module.ChannelCount; ch++)
                        if (pattern[row, ch].Effect == effect) n++;
            return n;
        }

        Assert.Equal(292, Count(TrackerEffect.VolumeSlide));
        Assert.Equal(32, Count(TrackerEffect.PortamentoDown));
        Assert.Equal(5, Count(TrackerEffect.PortamentoUp));
        Assert.Equal(111, Count(TrackerEffect.TonePortamento));
        Assert.Equal(143, Count(TrackerEffect.SampleOffset));
        Assert.Equal(1, Count(TrackerEffect.SetSpeed));
        Assert.Equal(1, Count(TrackerEffect.SetTempo));
    }

    [Fact]
    public void SampleDataMatchesTheFileBytes()
    {
        byte[] raw = File.ReadAllBytes(Path.Combine(RepoPaths.Music, "aryx.s3m"));
        TrackerModule module = TrackerLoader.Load(raw);

        int ord = raw[32] | (raw[33] << 8);
        int pointer = raw[96 + ord] | (raw[97 + ord] << 8);
        int header = pointer * 16;
        int dp0 = raw[header + 13];
        int dp1 = raw[header + 14];
        int dp2 = raw[header + 15];
        int dataOffset = (dp1 << 4) | (dp2 << 12) | (dp0 << 20);
        int length = BitConverter.ToInt32(raw, header + 16);
        int c5 = BitConverter.ToInt32(raw, header + 32);

        TrackerSample sample = module.Samples[0];
        Assert.Equal(length, sample.Length);
        Assert.Equal(c5, sample.C5Speed);
        for (int i = 0; i < Math.Min(64, length); i++)
            Assert.Equal((byte)(raw[dataOffset + i] ^ 0x80), sample.Data[i]);
    }

    [Fact]
    public void UpstreamFixtureLoadsWith16BitSamples()
    {
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.s3m")));

        Assert.Equal("S3M", module.Info.Format);
        Assert.True(module.Samples.Any(sample => sample.Is16Bit),
            "test.s3m is expected to contain a 16-bit sample");
        Assert.All(module.Samples, sample => Assert.False(sample.IsStereo));
        Assert.True(module.Patterns.Count > 0);
        Assert.True(module.OrderList.Count > 0);
    }

    [Fact]
    public void VolumeOnlyCellsSilenceSustainedNotes()
    {
        // 2nd_pm.s3m writes volume 0 without a note on channel 3 at row 6 of
        // order 1. Ignoring volume-only cells let the sample ring through the
        // intro; OpenMPT is silent from ~1.25 s to ~1.55 s.
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, "2nd_pm.s3m")));
        using var engine = new TrackerEngine(module, 22050);
        engine.SetRepeat(false);

        var buffer = new float[4096 * 2];
        int frames = 0;
        float peak = 0;
        int end = (int)(1.6 * 22050);
        while (frames < end)
        {
            int want = Math.Min(4096, end - frames);
            int read = engine.Read(buffer.AsSpan(0, want * 2));
            if (read == 0) break;

            for (int i = 0; i < read; i++)
            {
                double time = (frames + i) / 22050.0;
                if (time < 1.25 || time >= 1.55) continue;
                peak = Math.Max(peak, Math.Abs(buffer[i * 2]));
                peak = Math.Max(peak, Math.Abs(buffer[i * 2 + 1]));
            }

            frames += read;
        }

        Assert.True(peak < 0.001f, $"intro peak after volume 0 was {peak:F4}");
    }

    [Theory]
    [InlineData("aryx.s3m", 0.995)]
    [InlineData("CRONOLOG.S3M", 0.997)]
    [InlineData("2nd_pm.s3m", 0.985)]
    public void LibraryModulesTrackTheOpenMptEnvelope(string name, double threshold)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        EnvelopeData envelope = RenderEnvelope(name, 22050);

        double cosine = SignalCompare.EnvelopeCosine(envelope, reference.Envelope);
        _output.WriteLine($"{name}: envelope cosine {cosine:F5} (gate {threshold:F2})");

        double oursRms = Math.Sqrt(envelope.Rms.Select(v => (double)v * v).Average());
        double refRms = Math.Sqrt(reference.Envelope.Rms.Select(v => (double)v * v).Average());
        double levelDb = 20 * Math.Log10(Math.Max(1e-9, oursRms) / Math.Max(1e-9, refRms));
        _output.WriteLine($"{name}: absolute level {levelDb:+0.00;-0.00} dB");

        Assert.True(cosine > threshold, $"{name}: envelope cosine {cosine:F4} is too low");
        Assert.InRange(levelDb, -4.0, 4.0);
    }

    private static EnvelopeData RenderEnvelope(string name, int sampleRate)
    {
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));
        using var engine = new TrackerEngine(module, sampleRate);
        engine.SetRepeat(false);

        int frames = (int)Math.Round((engine.DurationSeconds + 0.1) * sampleRate);
        var audio = new float[frames * 2];
        int written = 0;
        while (written < frames)
        {
            int read = engine.Read(audio.AsSpan(written * 2));
            if (read == 0) break;
            written += read;
        }

        var pcm = new short[written * 2];
        for (int i = 0; i < pcm.Length; i++)
            pcm[i] = (short)Math.Clamp(audio[i] * 32768f, short.MinValue, short.MaxValue);

        return EnvelopeBuilder.Build(pcm, 2, sampleRate);
    }
}
