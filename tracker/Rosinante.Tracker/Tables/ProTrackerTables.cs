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

    /// <summary>
    /// Port of OpenMPT's <c>GetPeriodFromNote</c> (soundlib/Snd_fx.cpp) for
    /// Amiga/ProTracker modules, in OpenMPT's internal period units (4x the
    /// period stored in a MOD file).
    /// </summary>
    public static int PeriodFromNote(int note, int finetuneEighths)
    {
        int n = note - 1; // OpenMPT is 1-based, the tables are 0-based.
        if (n < 0 || n > 119)
            return 0;

        int finetune = finetuneEighths & 0x0F;
        if (finetune != 0 || n < 24 || n >= 24 + 84)
            return ((int)TunedPeriods[finetune * 12 + n % 12] << 5) >> (n / 12);

        return Periods[n - 24] << 2;
    }

    /// <summary>PAL Amiga clock divided by the internal period (14187580 / period).</summary>
    public static double FrequencyFromPeriod(int internalPeriod) =>
        internalPeriod <= 0 ? 0 : 14187580.0 / internalPeriod;

    /// <summary>OpenMPT's <c>GetPeriodFromNote</c> followed by the frequency conversion.</summary>
    public static double ModFrequency(int note, int finetuneEighths) =>
        FrequencyFromPeriod(PeriodFromNote(note, finetuneEighths));

    /// <summary>ProTracker's playable period range, in internal units (113..1712 file periods).</summary>
    public const int MinPeriod = 113 * 4;
    public const int MaxPeriod = 1712 * 4;

    public static int ClampPeriod(int period) =>
        period < MinPeriod ? MinPeriod : period > MaxPeriod ? MaxPeriod : period;

    /// <summary>Converts a MOD finetune nibble (0..15) to eighths of a semitone (-8..7).</summary>
    public static int FinetuneFromNibble(int nibble)
    {
        int value = nibble & 0x0F;
        return value >= 8 ? value - 16 : value;
    }

    /// <summary>OpenMPT's ProTrackerTunedPeriods: one octave per finetune value.</summary>
    public static ReadOnlySpan<ushort> TunedPeriods => new ushort[]
    {
        1712, 1616, 1524, 1440, 1356, 1280, 1208, 1140, 1076, 1016, 960, 907,
        1700, 1604, 1514, 1430, 1348, 1274, 1202, 1134, 1070, 1010, 954, 900,
        1688, 1592, 1504, 1418, 1340, 1264, 1194, 1126, 1064, 1004, 948, 894,
        1676, 1582, 1492, 1408, 1330, 1256, 1184, 1118, 1056, 996, 940, 888,
        1664, 1570, 1482, 1398, 1320, 1246, 1176, 1110, 1048, 990, 934, 882,
        1652, 1558, 1472, 1388, 1310, 1238, 1168, 1102, 1040, 982, 926, 874,
        1640, 1548, 1460, 1378, 1302, 1228, 1160, 1094, 1032, 974, 920, 868,
        1628, 1536, 1450, 1368, 1292, 1220, 1150, 1086, 1026, 968, 914, 862,
        1814, 1712, 1616, 1524, 1440, 1356, 1280, 1208, 1140, 1076, 1016, 960,
        1800, 1700, 1604, 1514, 1430, 1350, 1272, 1202, 1134, 1070, 1010, 954,
        1788, 1688, 1592, 1504, 1418, 1340, 1264, 1194, 1126, 1064, 1004, 948,
        1774, 1676, 1582, 1492, 1408, 1330, 1256, 1184, 1118, 1056, 996, 940,
        1762, 1664, 1570, 1482, 1398, 1320, 1246, 1176, 1110, 1048, 988, 934,
        1750, 1652, 1558, 1472, 1388, 1310, 1238, 1168, 1102, 1040, 982, 926,
        1736, 1640, 1548, 1460, 1378, 1302, 1228, 1160, 1094, 1032, 974, 920,
        1724, 1628, 1536, 1450, 1368, 1292, 1220, 1150, 1086, 1026, 968, 914,
    };
}
