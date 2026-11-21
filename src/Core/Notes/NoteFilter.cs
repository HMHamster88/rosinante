namespace Rosinante.Core.Notes;

/// <summary>
/// Collapses chords: several channels hitting the same instrument on the same
/// row must produce exactly one weapon trigger (PLAN §4.3). Uses the source's
/// row sequence number, so pattern wraps and loops never alias.
/// </summary>
public sealed class NoteFilter
{
    private const int MaxInstrumentIndex = 256;
    private readonly int[] _lastRowSeq = new int[MaxInstrumentIndex];
    private readonly bool[] _seen = new bool[MaxInstrumentIndex];
    private readonly bool[] _enabled = new bool[MaxInstrumentIndex];

    public NoteFilter()
    {
        for (int i = 0; i < MaxInstrumentIndex; i++) _enabled[i] = true;
    }

    /// <summary>Disables an instrument index (muted / unassigned slot).</summary>
    public void SetEnabled(int instrumentIndex, bool enabled)
    {
        if (instrumentIndex > 0 && instrumentIndex < MaxInstrumentIndex)
            _enabled[instrumentIndex] = enabled;
    }

    /// <summary>True when this event should produce a trigger.</summary>
    public bool Accept(in NoteEvent note)
    {
        int index = note.InstrumentIndex;
        if (index <= 0 || index >= MaxInstrumentIndex) return false;
        if (!_enabled[index]) return false;

        if (_seen[index] && _lastRowSeq[index] == note.RowSeq) return false;

        _seen[index] = true;
        _lastRowSeq[index] = note.RowSeq;
        return true;
    }

    public void Reset()
    {
        for (int i = 0; i < MaxInstrumentIndex; i++) _seen[i] = false;
    }
}
