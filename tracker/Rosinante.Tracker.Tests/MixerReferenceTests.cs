using System;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Testing;
using Rosinante.Tracker.Testing.Reference;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;
using Xunit.Abstractions;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// M2 gate: the mixer's output must agree with the committed openmpt123 render
/// on the audio fixture. The fixture uses a smooth sine so the comparison is not
/// dominated by resampler roll-off; OpenMPT's default is an 8-tap windowed sinc
/// while M2 uses cubic, which is why waveform correlation is gated at 0.95 and
/// the null residual at -20 dB rather than tighter.
/// </summary>
public sealed class MixerReferenceTests
{
    private const int Rate = 44100;
    private const string Fixture = "audio-notes";

    private readonly ITestOutputHelper _output;

    public MixerReferenceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void EnvelopeTracksTheOpenMptRender()
    {
        ReferenceTrack reference = LoadReference();
        TrackerEngine engine = CreateEngine();
        engine.SetRepeat(false);

        // The reference render carries OpenMPT's standard five-tick tail.
        int frames = (int)Math.Round((engine.DurationSeconds + 0.1) * Rate);
        short[] pcm = RenderShort(engine, frames);
        EnvelopeData envelope = EnvelopeBuilder.Build(pcm, 2, Rate);

        double cosine = SignalCompare.EnvelopeCosine(envelope, reference.Envelope);
        _output.WriteLine($"envelope cosine = {cosine:F6}");
        _output.WriteLine($"duration ours = {engine.DurationSeconds:F3}s, " +
                          $"reference = {reference.DurationSeconds:F3}s (includes 0.1 s tail)");

        Assert.True(cosine > 0.99, $"envelope cosine {cosine:F4} is too low");
        Assert.InRange(engine.DurationSeconds,
            reference.DurationSeconds - 0.15,
            reference.DurationSeconds - 0.05);
    }

    [Fact]
    public void HeadExcerptCorrelatesWithOpenMpt()
    {
        ReferenceTrack reference = LoadReference();
        ReferenceExcerpt excerpt = reference.Excerpts.First(e => e.File.EndsWith(".head.wav"));
        WavData expected = WavFile.Read(Path.Combine(RepoPaths.Reference, excerpt.File));

        TrackerEngine engine = CreateEngine();
        engine.SetRepeat(false);
        short[] ours = RenderShort(engine, expected.Frames);

        short[] referenceMono = EnvelopeBuilder.DownmixToMono(expected.Samples, expected.Channels);
        short[] ourMono = EnvelopeBuilder.DownmixToMono(ours, 2);

        double correlation = SignalCompare.WaveformCorrelation(referenceMono, ourMono);
        double residualDb = SignalCompare.NullResidualDb(referenceMono, ourMono);
        double levelDb = SignalCompare.RmsDb(ourMono);

        _output.WriteLine($"waveform correlation = {correlation:F4}");
        _output.WriteLine($"null residual = {residualDb:F2} dB");
        _output.WriteLine($"output level = {levelDb:F2} dBFS");

        Assert.True(correlation > 0.95, $"waveform correlation {correlation:F3} is too low");
        Assert.True(residualDb < -20, $"null residual {residualDb:F1} dB is too high");
    }

    private static ReferenceTrack LoadReference() =>
        ReferenceJson.Read(Path.Combine(RepoPaths.Reference, Fixture + ".mod.json"));

    private static TrackerEngine CreateEngine()
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == Fixture);
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));
        return new TrackerEngine(module, Rate);
    }

    private static short[] RenderShort(TrackerEngine engine, int frames)
    {
        var audio = new float[frames * 2];
        int written = 0;
        while (written < frames)
        {
            int read = engine.Read(audio.AsSpan(written * 2));
            if (read == 0)
                break;
            written += read;
        }

        var pcm = new short[written * 2];
        for (int i = 0; i < pcm.Length; i++)
            pcm[i] = (short)Math.Clamp(audio[i] * 32768f, short.MinValue, short.MaxValue);
        return pcm;
    }
}
