using System;

namespace Rosinante.Tracker.Tables;

/// <summary>
/// Waveform tables copied verbatim from OpenMPT's <c>soundlib/Tables.cpp</c>,
/// used by vibrato and tremolo. Values are signed 8-bit (-128..127).
/// </summary>
public static class ModEffectTables
{
    public static ReadOnlySpan<sbyte> Sinus => new sbyte[]
    {
        0, 12, 25, 37, 49, 60, 71, 81, 90, 98, 106, 112, 117, 122, 125, 126,
        127, 126, 125, 122, 117, 112, 106, 98, 90, 81, 71, 60, 49, 37, 25, 12,
        0, -12, -25, -37, -49, -60, -71, -81, -90, -98, -106, -112, -117, -122, -125, -126,
        -127, -126, -125, -122, -117, -112, -106, -98, -90, -81, -71, -60, -49, -37, -25, -12,
    };

    public static ReadOnlySpan<sbyte> Random => new sbyte[]
    {
        98, -127, -43, 88, 102, 41, -65, -94, 125, 20, -71, -86, -70, -32, -16, -96,
        17, 72, 107, -5, 116, -69, -62, -40, 10, -61, 65, 109, -18, -38, -13, -76,
        -23, 88, 21, -94, 8, 106, 21, -112, 6, 109, 20, -88, -30, 9, -127, 118,
        42, -34, 89, -4, -51, -72, 21, -29, 112, 123, 84, -101, -92, 98, -54, -95,
    };

    /// <summary>
    /// Impulse Tracker's 256-entry auto-vibrato sine, computed from the same
    /// formula as OpenMPT's table (64 * sin(2*pi*i/256), rounded).
    /// </summary>
    public static ReadOnlySpan<sbyte> ItSinus => ItSinusValues;

    private static readonly sbyte[] ItSinusValues = BuildItSinus();

    private static sbyte[] BuildItSinus()
    {
        var table = new sbyte[256];
        for (int i = 0; i < table.Length; i++)
            table[i] = (sbyte)Math.Round(64 * Math.Sin(2 * Math.PI * i / 256));
        return table;
    }

    /// <summary>
    /// OpenMPT's GetVibratoDelta for non-IT formats. Position is masked to 0..63.
    /// </summary>
    public static int Delta(int waveform, int position)
    {
        position &= 0x3F;
        switch (waveform & 0x03)
        {
            case 1: // ramp down
                return (position < 32 ? 0 : 255) - position * 4;
            case 2: // square
                return position < 32 ? 127 : -127;
            case 3: // random
                return Random[position];
            default: // sine
                return Sinus[position];
        }
    }
}
