using System;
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

public sealed class ItLoaderTests
{
    private readonly ITestOutputHelper _output;

    public ItLoaderTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("Run.it", 16, 63, 48, 41)]
    [InlineData("Organic.it", 21, 50, 33, 32)]
    [InlineData("Uttitle.it", 26, 13, 16, 99)]
    [InlineData("Foregone.it", 16, 44, 32, 31)]
    public void MetadataMatchesOpenMpt(string name, int channels, int orders, int patterns, int samples)
    {
        TrackerModule module = Load(name);

        Assert.Equal("IT", module.Info.Format);
        Assert.Equal(channels, module.ChannelCount);
        Assert.Equal(orders, module.OrderList.Count);
        Assert.Equal(patterns, module.Patterns.Count);
        Assert.Equal(samples, module.Samples.Count);
        Assert.Empty(module.Instruments);
        Assert.Equal(TrackerPitchMode.IT, module.PitchMode);
        Assert.Equal(TrackerStyle.ImpulseTracker, module.Style);
        Assert.True(module.LinearFrequency);
        Assert.True(module.SamplePreAmp > 0);

        _output.WriteLine(
            $"{name}: {channels}ch {orders} orders {patterns} patterns {samples} samples " +
            $"global {module.InitialGlobalVolume} preamp {module.SamplePreAmp} " +
            $"duration {SongLength.Seconds(module):F2}s");
    }

    [Theory]
    [InlineData("Run.it")]
    [InlineData("Organic.it")]
    [InlineData("Uttitle.it")]
    [InlineData("Foregone.it")]
    public void SamplesDecodeToTheirDeclaredLength(string name)
    {
        TrackerModule module = Load(name);
        int nonEmpty = 0;
        int silent = 0;

        foreach (TrackerSample sample in module.Samples)
        {
            if (sample.Length == 0)
                continue;

            nonEmpty++;
            int expectedBytes = sample.Length * (sample.Is16Bit ? 2 : 1);
            Assert.Equal(expectedBytes, sample.Data.Length);
            if (!sample.Data.Any(value => value != 0))
                silent++;
        }

        // A few intentionally blank slots exist, but compression must not turn
        // whole samples into silence.
        Assert.True(nonEmpty > 0);
        Assert.True(silent * 4 < nonEmpty, $"{name}: {silent}/{nonEmpty} samples are silent");
        _output.WriteLine($"{name}: {nonEmpty} non-empty samples, {silent} silent");
    }

    [Theory]
    [InlineData("Run.it", 0.988)]
    [InlineData("Organic.it", 0.98)]
    [InlineData("Uttitle.it", 0.98)]
    [InlineData("Foregone.it", 0.99)]
    public void LibraryModulesTrackTheOpenMptEnvelope(string name, double threshold)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        EnvelopeData envelope = RenderEnvelope(name, 44100);

        double cosine = SignalCompare.EnvelopeCosine(envelope, reference.Envelope);
        double oursRms = Math.Sqrt(envelope.Rms.Select(v => (double)v * v).Average());
        double refRms = Math.Sqrt(reference.Envelope.Rms.Select(v => (double)v * v).Average());
        double levelDb = 20 * Math.Log10(Math.Max(1e-9, oursRms) / Math.Max(1e-9, refRms));

        _output.WriteLine($"{name}: envelope {cosine:F5} (gate {threshold:F2}), " +
                          $"level {levelDb:+0.00;-0.00} dB");

        Assert.True(cosine > threshold, $"{name}: envelope cosine {cosine:F4} is too low");
        Assert.InRange(levelDb, -4.0, 4.0);
    }

    [Theory]
    [InlineData("Run.it")]
    [InlineData("Organic.it")]
    [InlineData("Uttitle.it")]
    [InlineData("Foregone.it")]
    public void DurationsMatchTheReference(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        double ours = SongLength.Seconds(Load(name));
        _output.WriteLine($"{name}: {ours:F3}s vs reference {reference.DurationSeconds:F3}s");
        Assert.InRange(ours, reference.DurationSeconds - 0.3, reference.DurationSeconds + 0.15);
    }

    private static EnvelopeData RenderEnvelope(string name, int sampleRate)
    {
        TrackerModule module = Load(name);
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

    private static TrackerModule Load(string name) =>
        TrackerLoader.Load(File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));
}
