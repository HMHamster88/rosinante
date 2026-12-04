using System;
using System.Collections.Generic;
using System.IO;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Xunit;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// Integration checks for the LibOpenMPTSharp playback adapter. These do not
/// compare audio with the classic engine; the port's bit-exact rendering is
/// covered by LibOpenMPTSharp's own native/golden suites.
/// </summary>
public sealed class LibOpenMPTEngineTests
{
    private const int Rate = 44100;

    public static IEnumerable<object[]> RealTracks => new[]
    {
        new object[] { "ELYSIUM.MOD" },
        new object[] { "2nd_pm.s3m" },
        new object[] { "DEADLOCK.XM" },
        new object[] { "Foregone.it" },
    };

    [Theory]
    [MemberData(nameof(RealTracks))]
    public void LoadsEveryFormatAndRendersNonSilentAudio(string name)
    {
        string path = Path.Combine(RepoPaths.Music, name);
        byte[] data = File.ReadAllBytes(path);
        TrackerModule module = TrackerLoader.Load(data);

        using var engine = new LibOpenMPTEngine(module, data, Rate);
        engine.SetRepeat(false);

        Assert.Equal(Rate, engine.SampleRate);
        Assert.Equal(module.Info.Format, engine.Info.Format);
        Assert.Equal(module.Info.Channels, engine.Info.Channels);
        Assert.True(engine.OrderCount > 0);
        Assert.True(engine.DurationSeconds > 0);

        var audio = new float[Rate * 2 * 2]; // two seconds
        int frames = engine.Read(audio);

        float peak = 0;
        for (int i = 0; i < frames * 2; i++)
            peak = Math.Max(peak, Math.Abs(audio[i]));

        Assert.True(frames > 0);
        Assert.True(peak > 1e-4f, $"{name} rendered silence");
    }

    [Fact]
    public void SeekMuteAndRowEventsWorkThroughTheAdapter()
    {
        byte[] data = File.ReadAllBytes(Fixture("audio-notes.mod"));
        TrackerModule module = TrackerLoader.Load(data);

        using var engine = new LibOpenMPTEngine(module, data, Rate);
        engine.SetRepeat(false);

        int rows = 0;
        engine.RowStarted += (_, _, _) => rows++;

        var audio = new float[4096 * 2];
        Assert.True(engine.Read(audio) > 0);
        Assert.True(rows > 0);

        Assert.True(engine.TryGetChannelState(0, out var state));
        Assert.True(state.Active);
        Assert.True(state.SampleNumber > 0);

        Assert.False(engine.GetChannelMute(0));
        engine.SetChannelMute(0, true);
        Assert.True(engine.GetChannelMute(0));
        engine.SetChannelMute(0, false);
        Assert.False(engine.GetChannelMute(0));

        engine.SeekToOrderRow(0, 0, 0.5);
        Assert.Equal(0, engine.CurrentOrder);
        Assert.Equal(0, engine.CurrentRow);
        Assert.InRange(engine.PositionSeconds, 0.49, 0.51);

        Assert.True(engine.Read(audio) > 0);
        Assert.InRange(engine.PositionSeconds, 0.5, 1.5);
    }

    [Fact]
    public void RepeatCanResumeAnEndedSong()
    {
        byte[] data = File.ReadAllBytes(Fixture("audio-notes.mod"));
        TrackerModule module = TrackerLoader.Load(data);

        using var engine = new LibOpenMPTEngine(module, data, Rate);
        engine.SetRepeat(false);

        var audio = new float[4096 * 2];
        int guard = 0;
        while (engine.Read(audio) > 0 && guard++ < 4096)
        {
        }

        Assert.True(engine.Ended);
        engine.SetRepeat(true);
        Assert.False(engine.Ended);
        Assert.True(engine.Read(audio) > 0);
        Assert.False(engine.Ended);
    }

    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", name);
}
