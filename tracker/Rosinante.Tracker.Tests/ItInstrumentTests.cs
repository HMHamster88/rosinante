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

public sealed class ItInstrumentTests
{
    private readonly ITestOutputHelper _output;

    public ItInstrumentTests(ITestOutputHelper output) => _output = output;

    private static string FixtureDir => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules");

    [Fact]
    public void InstrumentFixtureLoadsItsInstruments()
    {
        TrackerModule module = Load("it-instrument.it");

        Assert.Equal("IT", module.Info.Format);
        Assert.Equal(4, module.ChannelCount);
        Assert.Equal(4, module.Instruments.Count);
        Assert.Equal(NewNoteAction.Continue, module.Instruments[0].NewNoteAction);
        Assert.Equal(NewNoteAction.NoteCut, module.Instruments[1].NewNoteAction);
        Assert.Equal(NewNoteAction.NoteOff, module.Instruments[2].NewNoteAction);
        Assert.Equal(NewNoteAction.NoteFade, module.Instruments[3].NewNoteAction);
        Assert.Equal(128 << 5, module.Instruments[3].FadeOut);

        Assert.All(module.Instruments, instrument =>
        {
            Assert.All(instrument.KeyMap, sample => Assert.Equal(1, sample));
            Assert.Equal(TrackerInstrument.NoteCount, instrument.NoteMap.Length);
            Assert.Equal(61, instrument.NoteMap[60]);
        });

        TrackerInstrument first = module.Instruments[0];
        Assert.NotNull(first.VolumeEnvelope);
        Assert.True(first.VolumeEnvelope!.Enabled);
        Assert.True(first.VolumeEnvelope.Sustain);
        Assert.Equal(new[] { 0, 40 }, first.VolumeEnvelope.Ticks);
        Assert.Equal(new[] { 64, 64 }, first.VolumeEnvelope.Values);
    }

    [Fact]
    public void DuplicateFixtureLoadsDctAndDna()
    {
        TrackerModule module = Load("it-duplicate.it");
        TrackerInstrument instrument = Assert.Single(module.Instruments);

        Assert.Equal(DuplicateCheckType.Note, instrument.DuplicateCheckType);
        Assert.Equal(DuplicateNoteAction.NoteOff, instrument.DuplicateNoteAction);
        Assert.Equal(NewNoteAction.Continue, instrument.NewNoteAction);
    }

    [Fact]
    public void EnvelopeFixtureLoadsPanAndPitch()
    {
        TrackerModule module = Load("it-envelopes.it");
        TrackerInstrument instrument = Assert.Single(module.Instruments);

        Assert.NotNull(instrument.PanningEnvelope);
        Assert.NotNull(instrument.PitchEnvelope);
        Assert.False(instrument.PitchEnvelopeIsFilter);
        Assert.Equal(new[] { 0, 64, 0 }, instrument.PanningEnvelope!.Values);
        Assert.Equal(new[] { 32, 64, 32, 32 }, instrument.PitchEnvelope!.Values);
        Assert.Equal(new[] { 0, 8, 16, 30 }, instrument.PitchEnvelope.Ticks);
    }

    [Fact]
    public void AutoVibratoFixtureLoadsSampleSettings()
    {
        TrackerModule module = Load("it-autovibrato.it");
        TrackerSample sample = Assert.Single(module.Samples);

        Assert.Equal(16, sample.VibratoRate);
        Assert.Equal(16, sample.VibratoDepth);
        Assert.Equal(6, sample.VibratoSweep);
        Assert.Equal(0, sample.VibratoType);
        Assert.Equal(1, Assert.Single(module.Instruments).KeyMap[60]);
    }

    [Fact]
    public void PingPongFixtureKeepsItsIntro()
    {
        TrackerModule module = Load("it-pingpong.it");
        TrackerSample sample = Assert.Single(module.Samples);
        Assert.True(sample.PingPong);
        Assert.Equal(2000, sample.LoopStart);
        Assert.Equal(5000, sample.LoopLength);
    }

    [Fact]
    public void SwingIsDeterministicAndChangesPlayback()
    {
        TrackerModule module = Load("it-swing.it");
        Assert.Equal(100, module.Instruments[0].VolumeSwing);
        Assert.Equal(64, module.Instruments[0].PanSwing);

        short[] first = RenderModule(module);
        short[] second = RenderModule(module);
        Assert.Equal(first, second);

        TrackerModule noSwing = WithFirstInstrument(module, new TrackerInstrument
        {
            Name = module.Instruments[0].Name,
            KeyMap = module.Instruments[0].KeyMap,
            NoteMap = module.Instruments[0].NoteMap,
            NewNoteAction = NewNoteAction.NoteCut,
        });
        short[] plain = RenderModule(noSwing);
        Assert.False(first.SequenceEqual(plain), "swing should change playback");
    }

    private static short[] RenderModule(TrackerModule module)
    {
        using var engine = new TrackerEngine(module, 44100);
        engine.SetRepeat(false);
        int frames = (int)Math.Round(engine.DurationSeconds * 44100);
        return RenderShort(engine, frames);
    }

    [Fact]
    public void FilterFixturesLoadCutoffAndResonance()
    {
        TrackerInstrument instrument = Assert.Single(Load("it-filter.it").Instruments);
        Assert.True(instrument.FilterCutoffEnabled);
        Assert.True(instrument.FilterResonanceEnabled);
        Assert.Equal(64, instrument.FilterCutoff);
        Assert.Equal(32, instrument.FilterResonance);

        TrackerInstrument envelope = Assert.Single(Load("it-filter-env.it").Instruments);
        Assert.True(envelope.PitchEnvelopeIsFilter);
        Assert.True(envelope.FilterCutoffEnabled);
        Assert.Equal(0, envelope.FilterCutoff);
    }

    [Fact]
    public void FrameDelayAddsTicksToTheRow()
    {
        TrackerModule module = Load("it-delay.it");
        Assert.True(module.Patterns[0].TryGetCell(1, 0, out TrackerCell cell));
        Assert.Equal(TrackerEffect.S3MCommandExtended, cell.Effect);
        Assert.Equal(0x63, cell.EffectParam);

        double seconds = SongLength.Seconds(module);
        _output.WriteLine($"duration {seconds:F3}s");
        Assert.InRange(seconds, 1.975, 1.985);

        RowTiming row = SongLength.Rows(module)[1];
        Assert.InRange(row.DurationSeconds, 0.179, 0.181);
    }

    [Fact]
    public void CarryFixtureLoadsTheEnvelopeFlag()
    {
        TrackerModule module = Load("it-carry.it");
        TrackerEnvelope envelope = Assert.Single(module.Instruments).VolumeEnvelope!;
        Assert.True(envelope.Carry);
        Assert.False(envelope.Loop);
        Assert.False(envelope.Sustain);
        Assert.Equal(new[] { 0, 64, 0 }, envelope.Values);
    }

    [Theory]
    [InlineData("it-instrument.it", 0.95)]
    [InlineData("it-duplicate.it", 0.95)]
    [InlineData("it-envelopes.it", 0.90)]
    [InlineData("it-pan.it", 0.90)]
    [InlineData("it-pitch.it", 0.90)]
    [InlineData("it-autovibrato.it", 0.95)]
    [InlineData("it-carry.it", 0.95)]
    [InlineData("it-delay.it", 0.95)]
    [InlineData("it-filter.it", 0.90)]
    [InlineData("it-filter-zxx.it", 0.90)]
    [InlineData("it-filter-env.it", 0.90)]
    [InlineData("it-s7x.it", 0.95)]
    [InlineData("it-pingpong.it", 0.95)]
    public void InstrumentModulesTrackTheOpenMptEnvelope(string name, double threshold)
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
    [InlineData("it-instrument.it")]
    [InlineData("it-duplicate.it")]
    [InlineData("it-envelopes.it")]
    [InlineData("it-pan.it")]
    [InlineData("it-pitch.it")]
    [InlineData("it-autovibrato.it")]
    [InlineData("it-carry.it")]
    [InlineData("it-delay.it")]
    [InlineData("it-filter.it")]
    [InlineData("it-filter-zxx.it")]
    [InlineData("it-filter-env.it")]
    [InlineData("it-s7x.it")]
    [InlineData("it-pingpong.it")]
    public void InstrumentDurationsMatchTheReference(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        double ours = SongLength.Seconds(Load(name));
        _output.WriteLine($"{name}: {ours:F3}s vs reference {reference.DurationSeconds:F3}s");
        Assert.InRange(ours, reference.DurationSeconds - 0.3, reference.DurationSeconds + 0.15);
    }

    [Fact]
    public void EnvelopeCarryChangesPlayback()
    {
        TrackerModule module = Load("it-carry.it");
        TrackerEnvelope carried = module.Instruments[0].VolumeEnvelope!;
        var resetEnvelope = new TrackerEnvelope
        {
            Enabled = carried.Enabled,
            Sustain = carried.Sustain,
            Loop = carried.Loop,
            Carry = false,
            Ticks = carried.Ticks,
            Values = carried.Values,
            SustainStart = carried.SustainStart,
            SustainEnd = carried.SustainEnd,
            LoopStart = carried.LoopStart,
            LoopEnd = carried.LoopEnd,
        };
        TrackerModule noCarry = WithFirstInstrument(module, new TrackerInstrument
        {
            Name = module.Instruments[0].Name,
            KeyMap = module.Instruments[0].KeyMap,
            NoteMap = module.Instruments[0].NoteMap,
            VolumeEnvelope = resetEnvelope,
            NewNoteAction = NewNoteAction.NoteCut,
        });

        double carry = WindowRms(module, 0.50, 0.90);
        double reset = WindowRms(noCarry, 0.50, 0.90);
        _output.WriteLine($"carry {carry:F1} vs reset {reset:F1}");

        Assert.True(Math.Abs(carry - reset) > 50,
            $"envelope carry should change playback ({carry:F1} vs {reset:F1})");
    }

    [Fact]
    public void ContinueNnaKeepsTheReplacedNoteAudible()
    {
        TrackerModule module = Load("it-instrument.it");
        TrackerModule cut = WithFirstInstrument(module, new TrackerInstrument
        {
            Name = module.Instruments[0].Name,
            KeyMap = module.Instruments[0].KeyMap,
            NoteMap = module.Instruments[0].NoteMap,
            VolumeEnvelope = module.Instruments[0].VolumeEnvelope,
            NewNoteAction = NewNoteAction.NoteCut,
        });

        double continued = WindowRms(module, 0.90, 1.30);
        double cutRms = WindowRms(cut, 0.90, 1.30);
        _output.WriteLine($"continue {continued:F1} vs cut {cutRms:F1}");

        Assert.True(continued > cutRms * 1.02,
            $"NNA continue should keep earlier notes audible ({continued:F1} vs {cutRms:F1})");
    }

    [Fact]
    public void DuplicateNoteActionReleasesTheOldVoice()
    {
        TrackerModule module = Load("it-duplicate.it");
        TrackerModule noAction = WithFirstInstrument(module, new TrackerInstrument
        {
            Name = module.Instruments[0].Name,
            KeyMap = module.Instruments[0].KeyMap,
            NoteMap = module.Instruments[0].NoteMap,
            VolumeEnvelope = module.Instruments[0].VolumeEnvelope,
            NewNoteAction = NewNoteAction.Continue,
        });

        double withDna = WindowRms(module, 0.90, 1.40);
        double withoutDna = WindowRms(noAction, 0.90, 1.40);
        _output.WriteLine($"dna note-off {withDna:F1} vs no DNA {withoutDna:F1}");

        Assert.True(Math.Abs(withDna - withoutDna) > 50,
            $"DCT/DNA should change playback ({withDna:F1} vs {withoutDna:F1})");
    }

    private static TrackerModule WithFirstInstrument(TrackerModule module, TrackerInstrument instrument)
    {
        return new TrackerModule(
            module.Info,
            module.OrderList,
            module.Patterns,
            module.Samples,
            module.InitialSpeed,
            module.InitialTempo,
            module.RestartOrder,
            module.PitchMode,
            module.Style,
            module.ChannelPans,
            module.InitialGlobalVolume,
            new[] { instrument },
            module.LinearFrequency,
            module.SamplePreAmp,
            module.ChannelVolumes,
            module.ChannelMuted,
            module.OldEffects);
    }

    private static double WindowRms(TrackerModule module, double start, double end)
    {
        const int rate = 44100;
        using var engine = new TrackerEngine(module, rate);
        engine.SetRepeat(false);

        int frames = (int)Math.Round(end * rate);
        var audio = new float[frames * 2];
        int written = 0;
        while (written < frames)
        {
            int read = engine.Read(audio.AsSpan(written * 2));
            if (read == 0) break;
            written += read;
        }

        int first = (int)Math.Round(start * rate);
        double sum = 0;
        int count = 0;
        for (int i = first * 2; i < written * 2; i++)
        {
            sum += audio[i] * (double)audio[i];
            count++;
        }
        return count == 0 ? 0 : Math.Sqrt(sum / count) * 32768;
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

    [Theory]
    [InlineData("it-instrument.it")]
    [InlineData("it-duplicate.it")]
    [InlineData("it-envelopes.it")]
    [InlineData("it-pan.it")]
    [InlineData("it-pitch.it")]
    [InlineData("it-autovibrato.it")]
    [InlineData("it-carry.it")]
    [InlineData("it-delay.it")]
    [InlineData("it-filter.it")]
    [InlineData("it-filter-zxx.it")]
    [InlineData("it-filter-env.it")]
    [InlineData("it-s7x.it")]
    [InlineData("it-pingpong.it")]
    public void HeadExcerptCorrelatesWithOpenMpt(string name)
    {
        ReferenceTrack reference = ReferenceJson.Read(
            Path.Combine(RepoPaths.Reference, name + ".json"));
        ReferenceExcerpt excerpt = reference.Excerpts.First(e => e.File.EndsWith(".head.wav"));
        WavData expected = WavFile.Read(Path.Combine(RepoPaths.Reference, excerpt.File));

        TrackerModule module = Load(name);
        using var engine = new TrackerEngine(module, 44100);
        engine.SetRepeat(false);
        short[] ours = RenderShort(engine, expected.Frames);

        short[] referenceMono = EnvelopeBuilder.DownmixToMono(expected.Samples, expected.Channels);
        short[] ourMono = EnvelopeBuilder.DownmixToMono(ours, 2);

        double correlation = SignalCompare.WaveformCorrelation(referenceMono, ourMono);
        double residualDb = SignalCompare.NullResidualDb(referenceMono, ourMono);
        _output.WriteLine($"{name}: waveform {correlation:F4}, null {residualDb:F1} dB");

        Assert.True(correlation > 0.85, $"{name}: waveform correlation {correlation:F3} is too low");
        Assert.True(residualDb < -5, $"{name}: null residual {residualDb:F1} dB is too high");
    }

    private static short[] RenderShort(TrackerEngine engine, int frames)
    {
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
        return pcm;
    }

    private static TrackerModule Load(string name) =>
        TrackerLoader.Load(File.ReadAllBytes(Path.Combine(FixtureDir, name)));
}
