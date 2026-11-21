namespace Rosinante.Tracker;

/// <summary>
/// Normalized IT volume-column codes. The low nibble is the command, the high
/// nibble the 0..9 value. IT volume (0..64) and panning (128..192) are stored
/// in <see cref="TrackerCell.Volume"/> / <see cref="TrackerCell.Pan"/> instead.
/// </summary>
internal static class ItVolumeColumn
{
    public const byte FineUp = 1;
    public const byte FineDown = 2;
    public const byte SlideUp = 3;
    public const byte SlideDown = 4;
    public const byte PitchDown = 5;
    public const byte PitchUp = 6;
    public const byte TonePorta = 7;
    public const byte VibratoDepth = 8;
    public const byte Offset = 9;

    public static byte Encode(byte code, int value) =>
        (byte)(((value & 0x0F) << 4) | (code & 0x0F));

    public static int Value(byte column) => column >> 4;

    public static byte Code(byte column) => (byte)(column & 0x0F);
}
