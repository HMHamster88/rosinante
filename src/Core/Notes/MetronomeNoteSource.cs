using System;

namespace Rosinante.Core.Notes;

/// <summary>
/// Deterministic synthetic source: a click every <c>60/bpm</c> seconds on one
/// instrument. Used by tests, and usable as a calibration/metronome track with
/// no audio dependency.
/// </summary>
public sealed class MetronomeNoteSource : INoteSource
{
    private readonly double _intervalSeconds;
    private readonly int _instrumentIndex;
    private readonly string _instrumentName;
    private readonly int _volume;
    private double _accumulator;
    private int _seq;
    private int _row;

    public event Action<NoteEvent>? NoteOn;
    public event Action<RowInfo>? RowArrived;

    public MetronomeNoteSource(double bpm = 120.0, int instrumentIndex = 1,
        string instrumentName = "metronome", int volume = 64)
    {
        if (bpm <= 0) throw new ArgumentOutOfRangeException(nameof(bpm));
        _intervalSeconds = 60.0 / bpm;
        _instrumentIndex = instrumentIndex;
        _instrumentName = instrumentName;
        _volume = volume;
    }

    public double IntervalSeconds => _intervalSeconds;

    /// <summary>
    /// Advances the clock. Call with the same delta as the frame and pass the
    /// wall clock so emitted events carry a real arrival timestamp.
    /// </summary>
    public void Tick(double deltaSeconds, long nowUsec)
    {
        _accumulator += deltaSeconds;
        while (_accumulator >= _intervalSeconds)
        {
            _accumulator -= _intervalSeconds;
            Emit(nowUsec);
        }
    }

    /// <summary>Emits immediately (tests, manual trigger).</summary>
    public void Emit(long nowUsec)
    {
        int seq = ++_seq;
        int row = _row;
        _row = (_row + 1) % 64;

        RowArrived?.Invoke(new RowInfo(row, 0, 0, 1, seq, nowUsec));
        NoteOn?.Invoke(new NoteEvent(
            InstrumentIndex: _instrumentIndex,
            InstrumentName: _instrumentName,
            Channel: 0,
            NoteNumber: 60,
            NoteName: "C-5",
            Volume: _volume,
            Looping: false,
            Duration: 0.05f,
            Row: row,
            Order: 0,
            Pattern: 0,
            RowSeq: seq,
            ArrivalUsec: nowUsec));
    }

    public void Detach()
    {
        NoteOn = null;
        RowArrived = null;
    }
}
