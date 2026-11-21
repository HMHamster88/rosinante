using System;
using Godot;
using Rosinante.Core.Music;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;
using Rosinante.Weapons;

namespace Rosinante.Tests;

/// <summary>
/// Headless M1 smoke test. Runs without audio and without a scene tree beyond
/// this node, so it can gate CI on the parts of the pipeline that must never
/// regress: scheduling, chord dedupe, cooldown/bank, swept collision, measured
/// row timing.
///
/// godot --headless --path . res://scenes/tests/M1Smoke.tscn
/// </summary>
public partial class M1Smoke : Node
{
    private int _passed;
    private int _failed;

    public override void _Ready()
    {
        TestSchedulerOrdering();
        TestSchedulerQueueCap();
        TestChordDedupe();
        TestCannonCooldownAndBank();
        TestSweptCollision();
        TestMeasuredRowTiming();
        TestMetronome();

        GD.Print($"M1 smoke: {_passed} passed, {_failed} failed");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void TestSchedulerOrdering()
    {
        var scheduler = new FiringScheduler { LatencySeconds = 0.15 };
        long t0 = 1_000_000;
        int fires = 0;

        scheduler.Enqueue(Note("hat", rowSeq: 1, arrival: t0), t0);

        scheduler.Drain(t0 + 149_000, _ => fires++);
        Check("scheduler does not fire early", fires == 0);

        scheduler.Drain(t0 + 151_000, _ => fires++);
        Check("scheduler fires after latency", fires == 1);
        Check("scheduler empties the queue", scheduler.Count == 0);
        Check("scheduler records lateness", scheduler.LastLateMs > 0.0);

        // Out-of-order due times must still fire in due order.
        var ordered = new FiringScheduler();
        string first = "", second = "", third = "";
        long now = 5_000_000;

        ordered.LatencySeconds = 0.20;
        ordered.Enqueue(Note("late", rowSeq: 2, arrival: now), now);
        ordered.LatencySeconds = 0.05;
        ordered.Enqueue(Note("early", rowSeq: 3, arrival: now), now);
        ordered.LatencySeconds = 0.10;
        ordered.Enqueue(Note("middle", rowSeq: 4, arrival: now), now);

        int n = 0;
        ordered.Drain(now + 1_000_000, note =>
        {
            if (n == 0) first = note.InstrumentName;
            else if (n == 1) second = note.InstrumentName;
            else third = note.InstrumentName;
            n++;
        });

        Check("scheduler drains in due-time order", first == "early" && second == "middle" && third == "late");
    }

    private void TestSchedulerQueueCap()
    {
        var scheduler = new FiringScheduler { MaxQueue = 2 };
        long t0 = 2_000_000;
        for (int i = 0; i < 3; i++) scheduler.Enqueue(Note("hat", i, arrival: t0), t0);

        Check("scheduler queue cap", scheduler.Count == 2 && scheduler.Dropped == 1);
    }

    private void TestChordDedupe()
    {
        var filter = new NoteFilter();
        var a = Note("hat", rowSeq: 10, instrument: 2);
        var b = Note("hat", rowSeq: 10, instrument: 2);

        Check("first note accepted", filter.Accept(a));
        Check("chord collapses to one trigger", !filter.Accept(b));
        Check("next row accepted", filter.Accept(Note("hat", rowSeq: 11, instrument: 2)));

        filter.SetEnabled(2, false);
        Check("disabled instrument rejected", !filter.Accept(Note("hat", rowSeq: 12, instrument: 2)));
        filter.SetEnabled(2, true);

        filter.Reset();
        Check("reset re-enables dedupe", filter.Accept(Note("hat", rowSeq: 10, instrument: 2)));
    }

    private void TestCannonCooldownAndBank()
    {
        int shots = 0;
        var cannon = new PlaceholderCannon(() => shots++) { Bank = 2, MinInterval = 0.05 };

        cannon.Trigger(); // immediate
        cannon.Trigger(); // banked 1
        cannon.Trigger(); // banked 2
        cannon.Trigger(); // dropped

        Check("cannon fires immediately", shots == 1);
        Check("cannon banks up to limit", cannon.Charge == 2);
        Check("cannon drops overflow", cannon.Dropped == 1);

        cannon.Tick(0.051);
        Check("cannon releases one banked shot", shots == 2 && cannon.Charge == 1);

        cannon.Tick(0.051);
        Check("cannon releases the second banked shot", shots == 3 && cannon.Charge == 0);

        // A huge frame hitch must not dump the whole bank in one tick.
        cannon.Trigger();
        cannon.Trigger();
        cannon.Trigger();
        int before = shots;
        cannon.Tick(10.0);
        Check("cannon respects per-tick fire cap", shots - before <= cannon.MaxFiresPerTick);
    }

    private void TestSweptCollision()
    {
        Check("segment hits circle",
            CircleHit.SegmentIntersectsCircle(new Vector2(0, 0), new Vector2(0, 10), new Vector2(0, 5), 1f));
        Check("segment misses circle",
            !CircleHit.SegmentIntersectsCircle(new Vector2(0, 0), new Vector2(0, 10), new Vector2(5, 5), 1f));
        Check("segment tangent counts",
            CircleHit.SegmentIntersectsCircle(new Vector2(0, 0), new Vector2(0, 10), new Vector2(2, 5), 2f));

        // The reason sweeps exist: a point test at 1600 px/s skips this target.
        Check("fast projectile cannot tunnel",
            CircleHit.SegmentIntersectsCircle(new Vector2(-100, 0), new Vector2(100, 0), Vector2.Zero, 3f));
    }

    private void TestMeasuredRowTiming()
    {
        var clock = new MusicClock();
        long t = 0;
        for (int row = 0; row < 30; row++)
        {
            clock.OnRow(new RowInfo(row, 0, 0, 1, row + 1, t));
            t += 180_000; // 180 ms per row
        }

        Check($"row time measured (got {clock.RowSeconds * 1000.0:F1} ms)",
            Math.Abs(clock.RowSeconds - 0.180) < 0.005);
        Check("intensity rises with note density", clock.Intensity01 > 0.2);

        // Pattern wrap must not divide by a negative row delta.
        double before = clock.RowSeconds;
        clock.OnRow(new RowInfo(0, 1, 0, 1, 31, t));
        Check("wrap is ignored for timing",
            Math.Abs(clock.RowSeconds - before) < 1e-9 && clock.RowSeconds is > 0.01 and < 1.0);
    }

    private void TestMetronome()
    {
        var metronome = new MetronomeNoteSource(120.0);
        int notes = 0;
        int rows = 0;
        metronome.NoteOn += _ => notes++;
        metronome.RowArrived += _ => rows++;

        metronome.Tick(1.0, 0);
        Check("metronome emits two beats per second", notes == 2 && rows == 2);

        metronome.Tick(0.25, 1_000_000);
        Check("metronome accumulates fractional time", notes == 2);
        metronome.Tick(0.25, 1_250_000);
        Check("metronome fires on the full interval", notes == 3);
    }

    private static NoteEvent Note(string name, int rowSeq, int instrument = 2, long arrival = 0)
    {
        return new NoteEvent(
            InstrumentIndex: instrument,
            InstrumentName: name,
            Channel: 0,
            NoteNumber: 60,
            NoteName: "C-5",
            Volume: 64,
            Looping: false,
            Duration: 0.1f,
            Row: rowSeq % 64,
            Order: 0,
            Pattern: 0,
            RowSeq: rowSeq,
            ArrivalUsec: arrival);
    }

    private void Check(string label, bool condition)
    {
        if (condition)
        {
            _passed++;
            GD.Print($"  PASS  {label}");
        }
        else
        {
            _failed++;
            GD.PrintErr($"  FAIL  {label}");
        }
    }
}
