using System;
using System.Collections.Generic;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class PlayerTests
{
    private const int Rate = 44100;

    public static IEnumerable<object[]> FixtureNames() =>
        ModFixtureCatalog.All.Select(fixture => new object[] { fixture.Name });

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void DurationMatchesTheHandAuthoredTimeline(string name)
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == name);
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));

        double milliseconds = SongLength.Seconds(module) * 1000;
        Assert.Equal(fixture.TotalMilliseconds, milliseconds, precision: 6);
    }

    [Fact]
    public void RendersSilenceWhenTheModuleHasNoSamples()
    {
        TrackerEngine engine = Create("timing-baseline");
        float[] audio = Render(engine, Rate);

        Assert.All(audio, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void RendersNotesInStereo()
    {
        TrackerEngine engine = Create("audio-notes");
        engine.SetRepeat(false);

        int frames = (int)Math.Round(engine.DurationSeconds * Rate);
        float[] audio = Render(engine, frames);

        Assert.Equal(frames * 2, audio.Length);

        float peak = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            float left = audio[frame * 2];
            float right = audio[frame * 2 + 1];
            peak = Math.Max(peak, Math.Abs(left));
            Assert.Equal(left, right, 5); // default pan is centred
        }

        Assert.InRange(peak, 0.05f, 1f);
    }

    [Fact]
    public void RowProgressFollowsTheTickClock()
    {
        TrackerEngine engine = Create("audio-notes");
        Render(engine, Rate); // exactly one second

        Assert.Equal(0, engine.CurrentOrder);
        Assert.InRange(engine.CurrentRow, 7, 9); // 120 ms per row
    }

    [Fact]
    public void SeekPositionsTheNextRow()
    {
        TrackerEngine engine = Create("audio-notes");
        engine.SeekToOrderRow(0, 32);
        Render(engine, 1000); // less than one row

        Assert.Equal(0, engine.CurrentOrder);
        Assert.Equal(32, engine.CurrentRow);
    }

    [Fact]
    public void ReachesTheEndWhenRepeatIsOff()
    {
        TrackerEngine engine = Create("audio-notes");
        engine.SetRepeat(false);

        var buffer = new float[4096 * 2];
        long frames = 0;
        while (true)
        {
            int read = engine.Read(buffer);
            if (read == 0)
                break;
            frames += read;
        }

        Assert.True(engine.Ended);
        double seconds = frames / (double)Rate;
        Assert.InRange(seconds, engine.DurationSeconds - 0.02, engine.DurationSeconds + 0.02);
    }

    [Fact]
    public void WrapsAtTheRestartPointWhenRepeatIsOn()
    {
        TrackerEngine engine = Create("restart-loop");
        engine.SetRepeat(true);

        Render(engine, (int)Math.Round((engine.DurationSeconds + 1.0) * Rate));

        Assert.False(engine.Ended);
        Assert.Equal(1, engine.CurrentOrder); // restart order of this fixture
        Assert.InRange(engine.CurrentRow, 0, 63);
    }

    [Fact]
    public void StereoFramesAreInterleaved()
    {
        TrackerEngine engine = Create("audio-notes");
        var buffer = new float[64 * 2];
        int read = engine.Read(buffer);

        Assert.Equal(64, read);
        for (int frame = 0; frame < read; frame++)
            Assert.Equal(buffer[frame * 2], buffer[frame * 2 + 1], 5);
    }

    private static TrackerEngine Create(string fixtureName)
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == fixtureName);
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));
        return new TrackerEngine(module, Rate);
    }

    private static float[] Render(TrackerEngine engine, int frames)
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

        return audio;
    }
}
