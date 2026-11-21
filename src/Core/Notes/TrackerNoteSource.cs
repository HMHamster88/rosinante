using System;
using Godot;
using Rosinante.TrackerGodot;

namespace Rosinante.Core.Notes;

/// <summary>
/// Wraps <see cref="TrackerPlayer.RowChanged"/> into normalized
/// <see cref="NoteEvent"/> / <see cref="RowInfo"/> records.
///
/// The signal fires while the engine *generates* audio, i.e. before it is
/// audible. Timestamp handling and compensation live in
/// <see cref="FiringScheduler"/> — this class only reports what happened.
/// </summary>
public sealed class TrackerNoteSource : INoteSource
{
    private readonly TrackerPlayer _player;
    private int _rowSeq;

    public event Action<NoteEvent>? NoteOn;
    public event Action<RowInfo>? RowArrived;

    public TrackerNoteSource(TrackerPlayer player)
    {
        _player = player;
        _player.RowChanged += OnRowChanged;
    }

    public void Detach()
    {
        _player.RowChanged -= OnRowChanged;
    }

    private void OnRowChanged(int row, Godot.Collections.Array<Godot.Collections.Dictionary> notes)
    {
        int seq = ++_rowSeq;
        long now = (long)Time.GetTicksUsec();

        // Row events fire for every row, including empty ones — good, this is
        // the only reliable tempo signal the addon exposes.
        int order = _player.CurrentOrder;
        int pattern = _player.CurrentPattern;
        int noteCount = notes.Count;

        RowArrived?.Invoke(new RowInfo(row, order, pattern, noteCount, seq, now));

        foreach (var note in notes)
        {
            string name = note["note"].AsString();
            if (name is "OFF" or "CUT") continue;

            int instrument = note["instrument"].AsInt32();
            if (instrument <= 0) continue; // note continuing the channel's sample

            NoteOn?.Invoke(new NoteEvent(
                InstrumentIndex: instrument,
                InstrumentName: note["instrument_name"].AsString(),
                Channel: note["channel"].AsInt32(),
                NoteNumber: note["note_number"].AsInt32(),
                NoteName: name,
                Volume: note["volume"].AsInt32(),
                Looping: note["looping"].AsBool(),
                Duration: note["duration"].AsSingle(),
                Row: row,
                Order: note["order"].AsInt32(),
                Pattern: note["pattern"].AsInt32(),
                RowSeq: seq,
                ArrivalUsec: now));
        }
    }
}
