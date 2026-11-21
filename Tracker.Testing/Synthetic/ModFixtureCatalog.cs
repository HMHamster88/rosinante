using System;
using System.Collections.Generic;

namespace Rosinante.Tracker.Testing.Synthetic;

/// <summary>
/// Hand-authored MOD fixtures that pin playback structure without an external
/// oracle: which order/row ranges are visited, in what order, at what speed.
/// Expected values come from the ProTracker/OpenMPT specifications
/// (docs/OPENMPT-BEHAVIOUR.md records the per-effect reasoning).
/// </summary>
public static class ModFixtureCatalog
{
    public static IReadOnlyList<ModFixture> All { get; } = Build();

    private static List<ModFixture> Build() => new()
    {
        Fixture("timing-baseline", "One pattern, no effects: 64 rows at default 6 ticks / 125 BPM.",
            Single(_ => { }),
            new[] { Seg(0, 0, 63, 6, 125) }),

        Fixture("speed-03", "F03 on row 0 halves the row length; every row is 3 ticks.",
            Single(p => p[0, 0] = ModCell.Fx(0x0F, 0x03)),
            new[] { Seg(0, 0, 63, 3, 125) }),

        Fixture("speed-0c", "F0C on row 0 makes rows 12 ticks long.",
            Single(p => p[0, 0] = ModCell.Fx(0x0F, 0x0C)),
            new[] { Seg(0, 0, 63, 12, 125) }),

        Fixture("tempo-150", "F96 on row 0: tempo 150. The first tick keeps 125 BPM (ProTracker timing).",
            Single(p => p[0, 0] = ModCell.Fx(0x0F, 0x96)),
            new[] { Seg(0, 0, 63, 6, 150, firstTickBpm: 125) }),

        Fixture("tempo-89", "F59 on row 0: tempo 89, again with the first tick at the old tempo.",
            Single(p => p[0, 0] = ModCell.Fx(0x0F, 0x59)),
            new[] { Seg(0, 0, 63, 6, 89, firstTickBpm: 125) }),

        Fixture("break-08", "D08 on row 8: order 0 stops after row 8, order 1 starts at row 8.",
            Two(p => p[8, 0] = ModCell.Fx(0x0D, 0x08), _ => { }),
            new[] { Seg(0, 0, 8, 6, 125), Seg(1, 8, 63, 6, 125) }),

        Fixture("break-00", "D00 on row 16: the next order starts at row 0.",
            Two(p => p[16, 0] = ModCell.Fx(0x0D, 0x00), _ => { }),
            new[] { Seg(0, 0, 16, 6, 125), Seg(1, 0, 63, 6, 125) }),

        Fixture("jump-01", "B01 on row 31 jumps to order 1, which starts at row 0.",
            Two(p => p[31, 0] = ModCell.Fx(0x0B, 0x01), _ => { }),
            new[] { Seg(0, 0, 31, 6, 125), Seg(1, 0, 63, 6, 125) }),

        Fixture("jump-and-break", "B01 + D16 on row 8: order 1 starts at row 16.",
            Two(p =>
            {
                p[8, 0] = ModCell.Fx(0x0B, 0x01);
                p[8, 1] = ModCell.Fx(0x0D, 0x16);
            }, _ => { }),
            new[] { Seg(0, 0, 8, 6, 125), Seg(1, 16, 63, 6, 125) }),

        Fixture("loop-2", "E60 on row 2, E62 on row 4: the body plays three times in total (OpenMPT PatternLoop).",
            Single(p =>
            {
                p[2, 0] = ModCell.Fx(0x0E, 0x60);
                p[4, 0] = ModCell.Fx(0x0E, 0x62);
            }),
            new[]
            {
                Seg(0, 0, 1, 6, 125),
                Seg(0, 2, 4, 6, 125, repeats: 3),
                Seg(0, 5, 63, 6, 125),
            }),

        Fixture("loop-zero", "E60 with no matching E6x: the loop start is recorded but nothing repeats.",
            Single(p => p[2, 0] = ModCell.Fx(0x0E, 0x60)),
            new[] { Seg(0, 0, 63, 6, 125) }),

        Fixture("loop-nested", "Two loop bodies: rows 1-3 and 5-7, three passes each.",
            Single(p =>
            {
                p[1, 0] = ModCell.Fx(0x0E, 0x60);
                p[3, 0] = ModCell.Fx(0x0E, 0x62);
                p[5, 0] = ModCell.Fx(0x0E, 0x60);
                p[7, 0] = ModCell.Fx(0x0E, 0x62);
            }),
            new[]
            {
                Seg(0, 0, 0, 6, 125),
                Seg(0, 1, 3, 6, 125, repeats: 3),
                Seg(0, 4, 4, 6, 125),
                Seg(0, 5, 7, 6, 125, repeats: 3),
                Seg(0, 8, 63, 6, 125),
            }),

        Fixture("delay-1", "EE1 on row 2: that row lasts two rows' worth of ticks (12).",
            Single(p => p[2, 0] = ModCell.Fx(0x0E, 0xE1)),
            new[]
            {
                Seg(0, 0, 1, 6, 125),
                Seg(0, 2, 2, 12, 125),
                Seg(0, 3, 63, 6, 125),
            }),

        Fixture("speed-change-mid", "F03 on row 0 and F06 on row 32: fast first half, default second half.",
            Single(p =>
            {
                p[0, 0] = ModCell.Fx(0x0F, 0x03);
                p[32, 0] = ModCell.Fx(0x0F, 0x06);
            }),
            new[] { Seg(0, 0, 31, 3, 125), Seg(0, 32, 63, 6, 125) }),

        Fixture("restart-loop", "Two orders with restart=1: a first pass plays both, then repeats from order 1.",
            Two(_ => { }, _ => { }, restartOrder: 1),
            new[] { Seg(0, 0, 63, 6, 125), Seg(1, 0, 63, 6, 125) },
            loopOrder: 1),

        Fixture("orders-out-of-order", "Order list [2,0,1]: playback follows the list, not the pattern number.",
            ThreePatterns(),
            new[] { Seg(0, 0, 63, 6, 125), Seg(1, 0, 63, 6, 125), Seg(2, 0, 63, 6, 125) }),

        Fixture("sample-note", "A note with an 8-bit square sample, looped: the M1/M2 audio path.",
            Single(p => p[0, 0] = ModCell.Note(1, 428), sample: SyntheticSample.Square()),
            new[] { Seg(0, 0, 63, 6, 125) }),

        Fixture("audio-notes", "Four notes on a looped sine; the M2 mixer reference.",
            Single(p =>
            {
                p[0, 0] = ModCell.Note(1, 428);   // C-5
                p[8, 0] = ModCell.Note(1, 339);   // E-5
                p[16, 0] = ModCell.Note(1, 285);  // G-5
                p[24, 0] = ModCell.Note(1, 214);  // C-6
            }, sample: SyntheticSample.Sine()),
            new[] { Seg(0, 0, 63, 6, 125) }),
    };

    private static TimelineSegment Seg(int order, int firstRow, int lastRow, int ticks, int bpm,
        int repeats = 1, int firstTickBpm = 0) =>
        new(order, firstRow, lastRow, ticks, bpm, repeats, firstTickBpm);

    private static ModFixture Fixture(string name, string description, SyntheticModSpec spec,
        IReadOnlyList<TimelineSegment> segments, int? loopOrder = null) =>
        new()
        {
            Name = name,
            Description = description,
            Spec = spec,
            Segments = segments,
            LoopOrder = loopOrder,
        };

    private static SyntheticModSpec Single(Action<SyntheticPattern> fill, SyntheticSample? sample = null)
    {
        var spec = new SyntheticModSpec { Sample = sample };
        spec.Orders.Add(0);
        var pattern = new SyntheticPattern();
        fill(pattern);
        spec.Patterns.Add(pattern);
        return spec;
    }

    private static SyntheticModSpec Two(Action<SyntheticPattern> first, Action<SyntheticPattern> second,
        SyntheticSample? sample = null, int restartOrder = 0)
    {
        var spec = new SyntheticModSpec { Sample = sample, RestartOrder = restartOrder };
        spec.Orders.Add(0);
        spec.Orders.Add(1);
        var a = new SyntheticPattern();
        first(a);
        spec.Patterns.Add(a);
        var b = new SyntheticPattern();
        second(b);
        spec.Patterns.Add(b);
        return spec;
    }

    private static SyntheticModSpec ThreePatterns()
    {
        var spec = new SyntheticModSpec();
        spec.Orders.Add(2);
        spec.Orders.Add(0);
        spec.Orders.Add(1);
        spec.Patterns.Add(new SyntheticPattern());
        spec.Patterns.Add(new SyntheticPattern());
        spec.Patterns.Add(new SyntheticPattern());
        return spec;
    }
}
