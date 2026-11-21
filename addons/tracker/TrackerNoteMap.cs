using System;
using Rosinante.Tracker;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Tables;

namespace Rosinante.TrackerGodot;

/// <summary>
/// Sample resolution shared by the timeline, the play counts and the note
/// event builder. Format rules live here once so the three stay consistent:
/// MOD/S3M instrument == sample slot, XM instrument == keymap over its samples,
/// IT sample mode == sample slot (instrument mode is M8.2).
/// </summary>
internal static class TrackerNoteMap
{
    /// <summary>1-based sample slot for a cell's instrument + note, or 0.</summary>
    public static int ResolveSample(TrackerModule module, int instrument, int note)
    {
        if (instrument <= 0) return 0;

        if (module.Instruments.Count > 0)
        {
            if (instrument > module.Instruments.Count) return 0;

            int[] map = module.Instruments[instrument - 1].KeyMap;
            if (map.Length == 0) return 0;

            int index = Math.Clamp(note - 13, 0, map.Length - 1);
            int sample = map[index];
            return sample > 0 && sample <= module.Samples.Count ? sample : 0;
        }

        return instrument <= module.Samples.Count ? instrument : 0;
    }

    /// <summary>Playback frequency of a note on a sample, in Hz.</summary>
    public static double Frequency(TrackerModule module, TrackerSample sample, int note)
    {
        if (note < 1) return 0;

        return module.PitchMode == TrackerPitchMode.AmigaMod
            ? ProTrackerTables.ModFrequency(note, sample.Finetune)
            : sample.C5Speed * Math.Pow(2.0, (note - 61) / 12.0);
    }
}
