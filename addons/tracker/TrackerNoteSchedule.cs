using System;
using System.Collections.Generic;
using Rosinante.Tracker;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;

namespace Rosinante.TrackerGodot;

/// <summary>
/// Exact note-on times per sample slot, built from the module on demand. The
/// ribbon timeline is deliberately coarse (1024 buckets); a HUD countdown needs
/// the real row times so it can tick smoothly to the next trigger.
/// </summary>
public sealed class TrackerNoteSchedule
{
    private readonly float[][] _notes;

    public double LengthSeconds { get; }

    public int InstrumentCount => _notes.Length;

    /// <summary>Test/helper constructor with pre-sorted note times.</summary>
    public TrackerNoteSchedule(float[][] notes, double lengthSeconds)
    {
        _notes = notes;
        LengthSeconds = lengthSeconds;
    }

    /// <summary>Parses the song bytes and collects every note-on per sample slot.</summary>
    public static TrackerNoteSchedule? Build(TrackerSong song)
    {
        if (song.Data.Length == 0 || song.LengthSeconds <= 0.0) return null;

        TrackerModule module;
        try
        {
            module = TrackerLoader.Load(song.Data);
        }
        catch
        {
            return null;
        }

        IReadOnlyList<RowTiming> rows = SongLength.Rows(module);
        int samples = module.Samples.Count + 1;
        var notes = new List<float>[samples];
        for (int i = 0; i < samples; i++) notes[i] = new List<float>(64);

        int channels = Math.Max(1, module.ChannelCount);
        var channelInstrument = new int[channels];

        foreach (RowTiming timing in rows)
        {
            if (timing.Pattern < 0 || timing.Pattern >= module.Patterns.Count)
                continue;

            TrackerPattern pattern = module.Patterns[timing.Pattern];
            for (int channel = 0; channel < channels; channel++)
            {
                if (channel < module.ChannelMuted.Count && module.ChannelMuted[channel])
                    continue;
                if (!pattern.TryGetCell(timing.Row, channel, out TrackerCell cell))
                    continue;

                if (cell.HasInstrument)
                    channelInstrument[channel] = cell.Instrument;

                if (!cell.HasNote || cell.Note >= TrackerCell.NoteCut)
                    continue;

                int instrument = cell.HasInstrument ? cell.Instrument : channelInstrument[channel];
                int sample = TrackerNoteMap.ResolveSample(module, instrument, cell.Note);
                if (sample <= 0 || sample >= samples) continue;

                notes[sample].Add((float)timing.StartSeconds);
            }
        }

        var result = new float[samples][];
        for (int i = 0; i < samples; i++) result[i] = notes[i].ToArray();
        return new TrackerNoteSchedule(result, song.LengthSeconds);
    }

    /// <summary>
    /// Seconds until the next note for the instrument, looping at the end of the
    /// song. Returns -1 when the instrument has no notes at all.
    /// </summary>
    public double NextIn(int instrument, double songSeconds)
    {
        if (instrument <= 0 || instrument >= _notes.Length) return -1;
        float[] times = _notes[instrument];
        if (times.Length == 0) return -1;

        double length = LengthSeconds;
        if (length <= 0.0) return -1;
        double now = songSeconds % length;
        if (now < 0.0) now += length;

        int low = 0;
        int high = times.Length;
        while (low < high)
        {
            int mid = (low + high) / 2;
            if (times[mid] <= now) low = mid + 1;
            else high = mid;
        }

        return low < times.Length
            ? times[low] - now
            : times[0] + length - now;
    }
}
