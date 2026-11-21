using System;
using System.IO;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;
using Rosinante.Tracker.Tables;
using Rosinante.Tracker.Testing;
using Rosinante.Tracker.Testing.Reference;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;
using Xunit.Abstractions;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// M3: the MOD effect set. State assertions use the deterministic tick clock
/// (882 frames per tick at 44.1 kHz / 125 BPM), so each test advances a known
/// number of ticks and inspects the channel.
/// </summary>
public sealed class ModEffectTests
{
    private const int Rate = 44100;
    private const int TickFrames = 882;

    private readonly ITestOutputHelper _output;

    public ModEffectTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void PortamentoSlidesOnTicksNotOnTheRowStart()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x01, 0x08)));
        ChannelState state = State(engine);

        Assert.Equal(1712, state.Period);
        AdvanceTicks(engine, 1);
        Assert.Equal(1680, State(engine).Period);
        AdvanceTicks(engine, 1);
        Assert.Equal(1648, State(engine).Period);
    }

    [Fact]
    public void PortamentoDownSlidesOnTicks()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x02, 0x08)));
        AdvanceTicks(engine, 1);
        Assert.Equal(1744, State(engine).Period);
    }

    [Fact]
    public void FinePortamentoAppliesOnTheRowStart()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x0E, 0x12)));
        Assert.Equal(1704, State(engine).Period); // 1712 - 2*4
    }

    [Fact]
    public void PeriodIsClampedAtTheAmigaLimit()
    {
        var spec = new SyntheticModSpec { Sample = SyntheticSample.Sine() };
        spec.Orders.Add(0);
        var pattern = new SyntheticPattern();
        for (int row = 0; row < 64; row++)
            pattern[row, 0] = ModCell.Fx(0x01, 0x0F);
        spec.Patterns.Add(pattern);

        TrackerEngine engine = Create(spec);
        AdvanceTicks(engine, 32);
        Assert.Equal(ProTrackerTables.MinPeriod, State(engine).Period);
    }

    [Fact]
    public void VolumeSlideAppliesFromTheSecondTick()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x0A, 0x04)));
        Assert.Equal(64, State(engine).Volume);
        AdvanceTicks(engine, 1);
        Assert.Equal(60, State(engine).Volume);
        AdvanceTicks(engine, 1);
        Assert.Equal(56, State(engine).Volume);
    }

    [Fact]
    public void FineVolumeAppliesOnTheRowStart()
    {
        SyntheticSample sample = SyntheticSample.Sine();
        sample.Volume = 40;
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x0E, 0xA4), sample));
        Assert.Equal(44, State(engine).Volume);
    }

    [Fact]
    public void NoteCutSilencesAtTheGivenTick()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x0E, 0xC2)));
        Assert.Equal(64, State(engine).Volume);
        AdvanceTicks(engine, 2);
        Assert.Equal(0, State(engine).Volume);
    }

    [Fact]
    public void NoteDelayDefersTheTrigger()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x0E, 0xD3)));

        Assert.False(State(engine).Active);
        AdvanceTicks(engine, 2);
        Assert.False(State(engine).Active);
        AdvanceTicks(engine, 1);
        Assert.True(State(engine).Active);
        Assert.Equal(61, State(engine).Note);
    }

    [Fact]
    public void RetriggerRestartsTheSampleAtTheInterval()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x0E, 0x93)));

        AdvanceTicks(engine, 2);
        long beforeInterval = State(engine).Position;
        Assert.True(beforeInterval > 0);
        AdvanceTicks(engine, 1);
        Assert.True(State(engine).Position < beforeInterval);
    }

    [Fact]
    public void SampleOffsetStartsPlaybackAtTheOffset()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x09, 0x04)));
        Assert.Equal(4 * 256, State(engine).Position);
    }

    [Fact]
    public void ArpeggioCyclesThroughTheThreeNotes()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x00, 0x37)));

        Assert.Equal(1712, State(engine).Period);                       // tick 0: base
        AdvanceTicks(engine, 1);
        Assert.Equal(ProTrackerTables.PeriodFromNote(61 + 3, 0), State(engine).EffectivePeriod);
        AdvanceTicks(engine, 1);
        Assert.Equal(ProTrackerTables.PeriodFromNote(61 + 7, 0), State(engine).EffectivePeriod);
        AdvanceTicks(engine, 1);
        Assert.Equal(1712, State(engine).EffectivePeriod);
    }

    [Fact]
    public void VibratoModulatesThePeriodFromTheSecondTick()
    {
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x04, 0x48)));

        Assert.Equal(1712, State(engine).Period); // tick 0: untouched
        AdvanceTicks(engine, 1);                  // tick 1: position 0, no delta
        Assert.Equal(1712, State(engine).Period);

        AdvanceTicks(engine, 1);                  // tick 2: position 4, sine = 49
        int expected = 1712 + (-ModEffectTables.Delta(0, 4) * (8 * 4)) / 64;
        Assert.Equal(expected, State(engine).EffectivePeriod);
    }

    [Fact]
    public void TremoloModulatesTheVolumeFromTheSecondTick()
    {
        SyntheticSample sample = SyntheticSample.Sine();
        sample.Volume = 32;
        TrackerEngine engine = Create(Single(ModCell.NoteFx(1, 428, 0x07, 0x48), sample));

        Assert.Equal(32, State(engine).Volume); // tick 0
        AdvanceTicks(engine, 1);                // tick 1: position 0
        Assert.Equal(32, State(engine).Volume);
        AdvanceTicks(engine, 1);                // tick 2: sine 49, depth 32
        Assert.Equal(32 + (ModEffectTables.Delta(0, 4) * (8 << 2)) / 128, State(engine).Volume);
    }

    [Fact]
    public void TonePortamentoSlidesTowardTheTargetNote()
    {
        SyntheticModSpec spec = TwoRows(
            ModCell.Note(1, 428),
            ModCell.NoteFx(1, 339, 0x03, 0x04));

        TrackerEngine engine = Create(spec);
        AdvanceTicks(engine, 6); // into row 1, tick 0
        int start = State(engine).Period;

        AdvanceTicks(engine, 1); // tick 1
        Assert.Equal(start - 16, State(engine).Period);
        Assert.True(State(engine).Period > ProTrackerTables.PeriodFromNote(65, 0));
    }

    [Fact]
    public void TonePortamentoReachesTheTarget()
    {
        SyntheticModSpec spec = ThreeRows(
            ModCell.Note(1, 428),
            ModCell.NoteFx(1, 339, 0x03, 0x0F),
            ModCell.Fx(0x03, 0x00));

        TrackerEngine engine = Create(spec);
        AdvanceTicks(engine, 18); // three rows at speed 6

        Assert.Equal(ProTrackerTables.PeriodFromNote(65, 0), State(engine).Period);
    }

    [Fact]
    public void LibraryModsTrackTheOpenMptEnvelope()
    {
        foreach (string name in new[] { "ELYSIUM.MOD", "space_debris.mod", "stardstm.mod" })
        {
            ReferenceTrack reference = ReferenceJson.Read(
                Path.Combine(RepoPaths.Reference, name + ".json"));

            EnvelopeData envelope = RenderEnvelope(name, 22050);
            double cosine = SignalCompare.EnvelopeCosine(envelope, reference.Envelope);
            _output.WriteLine($"{name}: envelope cosine {cosine:F5}");

            Assert.True(cosine > 0.98, $"{name}: envelope cosine {cosine:F4} is too low");
        }
    }

    private static EnvelopeData RenderEnvelope(string name, int sampleRate)
    {
        TrackerModule module = ModLoader.Load(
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

    private static TrackerEngine Create(SyntheticModSpec spec) =>
        new(ModLoader.Load(SyntheticModWriter.Build(spec)), Rate);

    private static ChannelState State(TrackerEngine engine)
    {
        Assert.True(engine.TryGetChannelState(0, out ChannelState state));
        return state;
    }

    private static void AdvanceTicks(TrackerEngine engine, int ticks)
    {
        int frames = TickFrames * ticks + 1; // cross into the next tick so its effects run
        var buffer = new float[frames * 2];
        int written = 0;
        while (written < frames)
        {
            int read = engine.Read(buffer.AsSpan(written * 2));
            if (read == 0)
                break;
            written += read;
        }

        Assert.Equal(frames, written);
    }

    private static SyntheticModSpec Single(ModCell cell, SyntheticSample? sample = null)
    {
        var spec = new SyntheticModSpec { Sample = sample ?? SyntheticSample.Sine() };
        spec.Orders.Add(0);
        var pattern = new SyntheticPattern();
        pattern[0, 0] = cell;
        spec.Patterns.Add(pattern);
        return spec;
    }

    private static SyntheticModSpec TwoRows(ModCell first, ModCell second, SyntheticSample? sample = null)
    {
        var spec = new SyntheticModSpec { Sample = sample ?? SyntheticSample.Sine() };
        spec.Orders.Add(0);
        var pattern = new SyntheticPattern();
        pattern[0, 0] = first;
        pattern[1, 0] = second;
        spec.Patterns.Add(pattern);
        return spec;
    }

    private static SyntheticModSpec ThreeRows(ModCell first, ModCell second, ModCell third,
        SyntheticSample? sample = null)
    {
        SyntheticModSpec spec = TwoRows(first, second, sample);
        spec.Patterns[0][2, 0] = third;
        return spec;
    }
}
