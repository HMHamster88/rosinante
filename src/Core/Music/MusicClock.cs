using System;
using Rosinante.Core.Notes;

namespace Rosinante.Core.Music;

/// <summary>
/// Measures tempo from row arrivals (the addon exposes no speed/tempo) and
/// derives a musical intensity signal for spawning (PLAN §9).
///
/// Row duration is measured, not assumed: our own test module came out at
/// ~0.18 s/row, not the classic 0.12 s, so any hard-coded 125 BPM would be wrong.
/// </summary>
public sealed class MusicClock
{
    private const int Window = 16;

    private readonly long[] _times = new long[Window];
    private readonly int[] _rows = new int[Window];
    private int _count;
    private int _head;

    private int _lastRow = -1;
    private long _lastTimeUsec;

    private double _notesPerRow = 1.0;

    /// <summary>Measured seconds per row, smoothed. Starts at a sane default.</summary>
    public double RowSeconds { get; private set; } = 0.12;

    /// <summary>0..1 musical density, smoothed over recent rows.</summary>
    public double Intensity01 => Math.Clamp(_notesPerRow / 2.5, 0.0, 1.0);

    public double NotesPerRow => _notesPerRow;

    public void OnRow(in RowInfo info)
    {
        long now = info.ArrivalUsec;

        if (_lastRow >= 0 && info.Row > _lastRow)
        {
            int deltaRows = info.Row - _lastRow;
            double delta = (now - _lastTimeUsec) / 1_000_000.0;
            if (delta > 0.0)
            {
                double perRow = delta / deltaRows;
                // Reject absurd values from seeks/pauses, then smooth.
                if (perRow is > 0.01 and < 1.0)
                {
                    RowSeconds += (perRow - RowSeconds) * 0.15;
                }
            }
        }

        _lastRow = info.Row;
        _lastTimeUsec = now;

        _times[_head] = now;
        _rows[_head] = info.Row;
        _head = (_head + 1) % Window;
        if (_count < Window) _count++;

        _notesPerRow += (info.NoteCount - _notesPerRow) * 0.08;
    }

    /// <summary>Seconds since the last row arrived (for HUD pulse / diagnostics).</summary>
    public double SecondsSinceRow(long nowUsec)
    {
        if (_count == 0) return 0.0;
        return (nowUsec - _times[(_head - 1 + Window) % Window]) / 1_000_000.0;
    }

    public void Reset()
    {
        _count = 0;
        _head = 0;
        _lastRow = -1;
        _notesPerRow = 1.0;
        RowSeconds = 0.12;
    }
}
