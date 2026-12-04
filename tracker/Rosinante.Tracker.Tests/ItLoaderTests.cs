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
    [InlineData("Foregone.it")]
    public void DurationsMatchTheReference(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        double ours = SongLength.Seconds(Load(name));
        _output.WriteLine($"{name}: {ours:F3}s vs reference {reference.DurationSeconds:F3}s");
        Assert.InRange(ours, reference.DurationSeconds - 0.3, reference.DurationSeconds + 0.15);
    }

    private static TrackerModule Load(string name) =>
        TrackerLoader.Load(File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));
}
