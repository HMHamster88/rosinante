using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;
using Xunit;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// Integration checks for the LibOpenMPTSharp playback adapter. Rendering
/// bit-exactness is covered by LibOpenMPTSharp's own native/golden suites; these
/// tests cover the Rosinante-facing adapter, seek and metadata paths.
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
    public void SeekUsesTheRowsSpeedAndTempo()
    {
        byte[] data = File.ReadAllBytes(Path.Combine(RepoPaths.Music, "2nd_pm.s3m"));
        TrackerModule module = TrackerLoader.Load(data);
        RowTiming target = SongLength.Rows(module).First(r => r.Order == 65 && r.Row == 0);

        using var engine = new LibOpenMPTEngine(module, data, Rate);
        engine.SeekToOrderRow(target.Order, target.Row, target.StartSeconds, target.Speed, target.Tempo);

        int frames = (int)(Rate * 0.25);
        var audio = new float[frames * 2];
        Assert.Equal(frames, engine.Read(audio));
        Assert.Equal(target.Speed, engine.CurrentSpeed);
        Assert.Equal(target.Tempo, engine.CurrentTempo);
        Assert.InRange(engine.CurrentRow, 1, 3);
    }

    [Fact]
    public void SeekPreRollMatchesContinuousPlayback()
    {
        // 4:07 (247 s) is in the middle of sustained tone-portamento notes.
        // A plain reset loses them; the adapter's short pre-roll must rebuild
        // exactly the state continuous playback has at that row.
        byte[] data = File.ReadAllBytes(Path.Combine(RepoPaths.Music, "2nd_pm.s3m"));
        TrackerModule module = TrackerLoader.Load(data);
        RowTiming target = SongLength.Rows(module).First(r => r.Order == 71 && r.Row == 21);

        using var continuous = new LibOpenMPTEngine(module, data, Rate);
        Skip(continuous, target.StartSeconds);
        float[] expected = ReadExact(continuous, Rate / 2);

        using var seek = new LibOpenMPTEngine(module, data, Rate);
        seek.SeekToOrderRow(target.Order, target.Row, target.StartSeconds, target.Speed, target.Tempo);
        float[] actual = ReadExact(seek, Rate / 2);

        Assert.Equal(expected, actual);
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

    private static void Skip(ITrackerEngine engine, double seconds)
    {
        long frames = (long)Math.Round(seconds * Rate);
        var buffer = new float[4096 * 2];
        long done = 0;
        while (done < frames)
        {
            int want = (int)Math.Min(4096, frames - done);
            int got = engine.Read(buffer.AsSpan(0, want * 2));
            if (got <= 0)
                break;
            done += got;
        }
    }

    private static float[] ReadExact(ITrackerEngine engine, int frames)
    {
        var audio = new float[frames * 2];
        int done = 0;
        while (done < frames)
        {
            int got = engine.Read(audio.AsSpan(done * 2));
            if (got <= 0)
                break;
            done += got;
        }
        if (done < frames)
            Array.Resize(ref audio, done * 2);
        return audio;
    }

    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", name);
}
