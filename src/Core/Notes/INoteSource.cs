using System;

namespace Rosinante.Core.Notes;

/// <summary>
/// One tracker note, normalized out of the addon's dictionary form.
/// <see cref="RowSeq"/> is a monotonically increasing counter assigned by the
/// source for every row event, so dedupe works across pattern wraps and loops.
/// </summary>
public readonly record struct NoteEvent(
    int InstrumentIndex,
    string InstrumentName,
    int Channel,
    int NoteNumber,
    string NoteName,
    int Volume,
    bool Looping,
    float Duration,
    int Row,
    int Order,
    int Pattern,
    int RowSeq,
    long ArrivalUsec);

/// <summary>Per-row timing information, emitted even when the row has no notes.</summary>
public readonly record struct RowInfo(
    int Row,
    int Order,
    int Pattern,
    int NoteCount,
    int RowSeq,
    long ArrivalUsec);

/// <summary>
/// Anything that can produce note events: the managed tracker player, a synthetic
/// metronome, or a recorded replay. Gameplay never talks to the audio engine
/// directly, which is what makes the whole firing pipeline testable headlessly.
/// </summary>
public interface INoteSource
{
    event Action<NoteEvent>? NoteOn;
    event Action<RowInfo>? RowArrived;

    /// <summary>Unsubscribe from the underlying signal. Safe to call twice.</summary>
    void Detach();
}
