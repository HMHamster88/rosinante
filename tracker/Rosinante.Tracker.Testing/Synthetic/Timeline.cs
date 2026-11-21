using System;
using System.Collections.Generic;
using System.Linq;

namespace Rosinante.Tracker.Testing.Synthetic;

/// <summary>
/// A contiguous run of rows played at one speed/tempo. Fixtures describe the
/// *structure* (which order/row ranges are visited, in which order, at which
/// speed) and derive the millisecond timeline arithmetically, so expectations
/// stay reviewable instead of being a wall of numbers.
///
/// <para>
/// <see cref="FirstTickBpm"/> models ProTracker/OpenMPT tempo semantics: a tempo
/// command takes effect after the row's first tick, so that tick still runs at
/// the old tempo. Speed commands have no such exception — the whole row uses the
/// new speed.
/// </para>
/// </summary>
public readonly record struct TimelineSegment(
    int Order,
    int FirstRow,
    int LastRow,
    int TicksPerRow,
    int Bpm,
    int Repeats = 1,
    int FirstTickBpm = 0)
{
    public double Milliseconds
    {
        get
        {
            int passes = Math.Max(1, Repeats);
            int rows = (LastRow - FirstRow + 1) * passes;
            int tick = TickSamples(Bpm);
            double total = rows * (double)TicksPerRow * tick * 1000.0 / ReferenceRate;
            if (FirstTickBpm > 0)
                total += (TickSamples(FirstTickBpm) - tick) * 1000.0 / ReferenceRate;
            return total;
        }
    }

    /// <summary>OpenMPT's classic tempo tick at the reference render rate.</summary>
    public const int ReferenceRate = 44100;

    /// <summary>muldiv(rate, 5, bpm * 2) with OpenMPT's truncating division.</summary>
    public static int TickSamples(int bpm) =>
        (ReferenceRate * 5) / (bpm * 2);
}

public readonly record struct ExpectedRow(int Order, int Row, double TimeMilliseconds);

public sealed class ModFixture
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required SyntheticModSpec Spec { get; init; }
    public IReadOnlyList<TimelineSegment> Segments { get; init; } = Array.Empty<TimelineSegment>();
    public int? LoopOrder { get; init; }

    public string FileName => Name + ".mod";

    public double TotalMilliseconds => Segments.Sum(segment => segment.Milliseconds);

    /// <summary>Expands the structural segments into concrete (order, row, time) rows.</summary>
    public IEnumerable<ExpectedRow> ExpandRows()
    {
        double time = 0;
        foreach (TimelineSegment segment in Segments)
        {
            int passes = Math.Max(1, segment.Repeats);
            for (int pass = 0; pass < passes; pass++)
            {
                for (int row = segment.FirstRow; row <= segment.LastRow; row++)
                {
                    yield return new ExpectedRow(segment.Order, row, time);

                    bool firstTick = pass == 0 && row == segment.FirstRow && segment.FirstTickBpm > 0;
                    int tick = TimelineSegment.TickSamples(segment.Bpm);
                    double rowMs = segment.TicksPerRow * (double)tick * 1000.0 / TimelineSegment.ReferenceRate;
                    if (firstTick)
                        rowMs += (TimelineSegment.TickSamples(segment.FirstTickBpm) - tick)
                                 * 1000.0 / TimelineSegment.ReferenceRate;
                    time += rowMs;
                }
            }
        }
    }
}
