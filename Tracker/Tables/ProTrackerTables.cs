using System;

namespace Rosinante.Tracker.Tables;

/// <summary>
/// ProTracker period tables. Values are copied verbatim from OpenMPT's
/// <c>soundlib/Tables.cpp</c> (ProTrackerPeriodTable), which is why the array is
/// wider than the three octaves a MOD file usually references: period 3424 is
/// the doubled first entry and appears in a few old modules.
/// </summary>
public static class ProTrackerTables
{
    /// <summary>OpenMPT's NOTE_MIN: note 1 = C-0.</summary>
    public const int NoteMin = 1;

    public static ReadOnlySpan<ushort> Periods => new ushort[]
    {
        2 * 1712, 2 * 1616, 2 * 1524, 2 * 1440, 2 * 1356, 2 * 1280,
        2 * 1208, 2 * 1140, 2 * 1076, 2 * 1016, 2 * 960, 2 * 906,
        1712, 1616, 1524, 1440, 1356, 1280, 1208, 1140, 1076, 1016, 960, 907,
        856, 808, 762, 720, 678, 640, 604, 570, 538, 508, 480, 453,
        428, 404, 381, 360, 339, 320, 302, 285, 269, 254, 240, 226,
        214, 202, 190, 180, 170, 160, 151, 143, 135, 127, 120, 113,
        107, 101, 95, 90, 85, 80, 75, 71, 67, 63, 60, 56,
        53, 50, 47, 45, 42, 40, 37, 35, 33, 31, 30, 28,
    };

    /// <summary>
    /// Port of OpenMPT's <c>ReadMODPatternEntry</c> period→note conversion
    /// (soundlib/MODTools.cpp). Periods between two entries snap to the nearer
    /// one, exactly as the original does, including its initial fallback value.
    /// </summary>
    public static byte PeriodToNote(ushort period)
    {
        if (period == 0 || period == 0xFFF)
            return TrackerCell.NoNote;

        ReadOnlySpan<ushort> table = Periods;
        int note = table.Length + 23 + NoteMin;

        for (int i = 0; i < table.Length; i++)
        {
            if (period < table[i])
                continue;

            if (period != table[i] && i != 0)
            {
                int previous = table[i - 1];
                int current = table[i];
                if (previous - period < period - current)
                {
                    note = i + 23 + NoteMin;
                    break;
                }
            }

            note = i + 24 + NoteMin;
            break;
        }

        return (byte)note;
    }

    /// <summary>Converts a MOD finetune nibble (0..15) to eighths of a semitone (-8..7).</summary>
    public static int FinetuneFromNibble(int nibble)
    {
        int value = nibble & 0x0F;
        return value >= 8 ? value - 16 : value;
    }
}
