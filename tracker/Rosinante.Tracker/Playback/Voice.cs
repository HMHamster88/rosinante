using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Playback;

/// <summary>
/// Per-channel playback state. Position and increment are 32.32 fixed point so
/// a note's pitch is exact enough for long renders without drift.
/// </summary>
internal struct Voice
{
    public const long FixedOne = 1L << 32;

    public TrackerSample? Sample;
    public int Note;
    public int Volume;       // 0..64
    public int Pan;          // 0..255, 128 = centre
    public long Position;    // 32.32 fixed point
    public long Increment;   // 32.32 fixed point
    public bool Active;

    public readonly int SampleIndex => (int)(Position >> 32);

    public readonly int SampleFraction =>
        (int)((Position & (FixedOne - 1)) >> 16); // 16 fractional bits

    public void Clear()
    {
        Sample = null;
        Note = 0;
        Volume = 0;
        Pan = 128;
        Position = 0;
        Increment = 0;
        Active = false;
    }
}
