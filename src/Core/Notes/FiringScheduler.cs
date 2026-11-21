using System;
using System.Collections.Generic;

namespace Rosinante.Core.Notes;

/// <summary>
/// Delays note events by the audio pipeline latency so the shot lands when the
/// sound is heard, not when the row was generated (PLAN §4.2).
///
/// Events are scheduled against absolute microseconds, never chained timers, so
/// jitter cannot accumulate. A constant offset keeps the queue sorted, so
/// enqueueing is O(1) in the common case.
/// </summary>
public sealed class FiringScheduler
{
    private readonly struct Item
    {
        public readonly long DueUsec;
        public readonly NoteEvent Event;

        public Item(long dueUsec, NoteEvent note)
        {
            DueUsec = dueUsec;
            Event = note;
        }
    }

    private readonly List<Item> _items = new(512);

    /// <summary>Total delay applied to arriving events, in seconds.</summary>
    public double LatencySeconds { get; set; } = 0.15;

    /// <summary>Queue cap; a pathological track cannot grow it without bound.</summary>
    public int MaxQueue { get; set; } = 512;

    public long Fired { get; private set; }
    public long Dropped { get; private set; }
    public long LateCount { get; private set; }

    /// <summary>How late the most recent drain fired, in milliseconds.</summary>
    public double LastLateMs { get; private set; }

    /// <summary>How far ahead the most recent event was scheduled, in ms.</summary>
    public double LastLeadMs { get; private set; }

    public int Count => _items.Count;

    public void Enqueue(in NoteEvent note, long nowUsec)
    {
        if (_items.Count >= MaxQueue)
        {
            Dropped++;
            return;
        }

        long due = nowUsec + (long)Math.Round(LatencySeconds * 1_000_000.0);
        LastLeadMs = (due - nowUsec) / 1000.0;

        // Insert from the back: with a constant latency, due times are monotonic.
        int index = _items.Count;
        while (index > 0 && _items[index - 1].DueUsec > due) index--;
        _items.Insert(index, new Item(due, note));
    }

    /// <summary>Fires every event whose due time has passed.</summary>
    public void Drain(long nowUsec, Action<NoteEvent> fire)
    {
        int drained = 0;
        while (drained < _items.Count && _items[drained].DueUsec <= nowUsec)
        {
            var item = _items[drained++];
            LastLateMs = (nowUsec - item.DueUsec) / 1000.0;
            if (LastLateMs > 20.0) LateCount++;
            Fired++;
            fire(item.Event);
        }

        if (drained > 0) _items.RemoveRange(0, drained);
    }

    public void Flush()
    {
        _items.Clear();
    }

    public void ResetStats()
    {
        Fired = 0;
        Dropped = 0;
        LateCount = 0;
        LastLateMs = 0;
        LastLeadMs = 0;
    }
}
