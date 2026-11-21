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

public sealed class XmLoaderTests
{
    private readonly ITestOutputHelper _output;

    public XmLoaderTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("DEADLOCK.XM")]
    [InlineData("elw-sick.xm")]
    [InlineData("external.xm")]
    [InlineData("Godown.xm")]
    public void LibraryModulesMatchTheOpenMptReferenceMetadata(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));

        Assert.Equal("XM", module.Info.Format);
        Assert.Equal(reference.Orders, module.OrderList.Count);
        Assert.Equal(reference.Patterns, module.Patterns.Count);
        Assert.Equal(reference.Channels, module.ChannelCount);
        Assert.Equal(reference.Samples, module.Samples.Count);
        Assert.Equal(TrackerPitchMode.XM, module.PitchMode);
        Assert.Equal(TrackerStyle.FastTracker2, module.Style);
        Assert.Equal(reference.Instruments, module.Instruments.Count);
    }

    [Theory]
    [InlineData("DEADLOCK.XM")]
    [InlineData("elw-sick.xm")]
    [InlineData("external.xm")]
    [InlineData("Godown.xm")]
    public void LibraryModulesHaveSaneCellsAndSamples(string name)
    {
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));

        for (int pattern = 0; pattern < module.Patterns.Count; pattern++)
        {
            for (int row = 0; row < module.Patterns[pattern].RowCount; row++)
            {
                for (int channel = 0; channel < module.ChannelCount; channel++)
                {
                    TrackerCell cell = module.Patterns[pattern][row, channel];
                    Assert.True(cell.Note == 0 || cell.Note == TrackerCell.NoteFade
                        || cell.Note is >= 1 and <= 120, $"{name}: note {cell.Note}");
                    Assert.True(cell.Instrument <= module.Instruments.Count,
                        $"{name}: instrument {cell.Instrument} out of range");
                }
            }
        }

        foreach (TrackerInstrument instrument in module.Instruments)
        {
            Assert.All(instrument.KeyMap, sample =>
                Assert.True(sample >= 0 && sample <= module.Samples.Count));
        }

        foreach (TrackerSample sample in module.Samples)
        {
            Assert.True(sample.Is16Bit ? sample.Data.Length == sample.Length * 2
                                       : sample.Data.Length == sample.Length);
            Assert.InRange(sample.Volume, 0, 64);
        }
    }

    [Theory]
    [InlineData("DEADLOCK.XM")]
    [InlineData("elw-sick.xm")]
    [InlineData("external.xm")]
    [InlineData("Godown.xm")]
    public void DurationMatchesTheReferenceWithinHalfASecond(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Music, name)));

        double ours = SongLength.Seconds(module);
        _output.WriteLine($"{name}: duration {ours:F3}s, reference {reference.DurationSeconds:F3}s");

        Assert.InRange(ours, reference.DurationSeconds - 0.5, reference.DurationSeconds + 0.5);
    }

    [Fact]
    public void UpstreamFixtureLoads()
    {
        TrackerModule module = TrackerLoader.Load(
            File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.xm")));

        Assert.Equal("XM", module.Info.Format);
        Assert.True(module.Patterns.Count > 0);
        Assert.True(module.Samples.Count > 0);
    }

    [Theory]
    [InlineData("DEADLOCK.XM", 0.955)]
    [InlineData("elw-sick.xm", 0.965)]
    [InlineData("external.xm", 0.960)]
    [InlineData("Godown.xm", 0.980)]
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
