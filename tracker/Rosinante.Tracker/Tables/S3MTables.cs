using System;

namespace Rosinante.Tracker.Tables;

/// <summary>
/// Scream Tracker 3 period and frequency conversion. Ported from OpenMPT's
/// <c>GetPeriodFromNote</c>/<c>GetFreqFromPeriod</c> for non-linear formats:
/// period = 8363 * (FreqS3MTable[note % 12] &lt;&lt; 5) / (c5speed &lt;&lt; (note / 12)),
/// frequency = 8363 * 1712 / period.
/// </summary>
public static class S3MTables
{
    public static ReadOnlySpan<ushort> FreqTable => new ushort[]
    {
        1712, 1616, 1524, 1440, 1356, 1280, 1208, 1140, 1076, 1016, 960, 907,
    };

    /// <summary>OpenMPT's internal period for a 1-based note and a sample C-5 speed.</summary>
    public static int PeriodFromNote(int note, int c5speed)
    {
        int n = note - 1;
        if (n < 0 || n > 119)
            return 0;

        if (c5speed <= 0)
            c5speed = 8363;
        else if (c5speed < 1024)
            c5speed = 1024;

        long numerator = 8363L * (FreqTable[n % 12] << 5);
        long denominator = (long)c5speed << (n / 12);
        return (int)((numerator + denominator / 2) / denominator);
    }

    public static double FrequencyFromPeriod(int period) =>
        period <= 0 ? 0 : 8363.0 * 1712.0 / period;

    public static int ClampPeriod(int period) =>
        period < 1 ? 1 : period > 0x7FFF ? 0x7FFF : period;
}
