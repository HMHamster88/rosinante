using System;
using System.Collections.Generic;
using System.Linq;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class ModFixtureCatalogTests
{
    private static ModFixture Fixture(string name) =>
        ModFixtureCatalog.All.Single(fixture => fixture.Name == name);

    [Theory]
    [InlineData("timing-baseline", 7680.0)]
    [InlineData("speed-03", 3840.0)]
    [InlineData("speed-0c", 15360.0)]
    [InlineData("break-08", 7800.0)]
    [InlineData("break-00", 9720.0)]
    [InlineData("jump-01", 11520.0)]
    [InlineData("jump-and-break", 6840.0)]
    [InlineData("loop-2", 8400.0)]
    [InlineData("loop-zero", 7680.0)]
    [InlineData("loop-nested", 9120.0)]
    [InlineData("delay-1", 7800.0)]
    [InlineData("speed-change-mid", 5760.0)]
    [InlineData("restart-loop", 15360.0)]
    [InlineData("orders-out-of-order", 23040.0)]
    public void TimelineArithmeticMatchesHandComputedTotals(string name, double expectedMs)
    {
        Assert.Equal(expectedMs, Fixture(name).TotalMilliseconds, precision: 6);
    }

    [Fact]
    public void TempoChangeLeavesTheFirstTickAtTheOldTempo()
    {
        ModFixture tempo150 = Fixture("tempo-150");
        ExpectedRow first = tempo150.ExpandRows().First();
        ExpectedRow second = tempo150.ExpandRows().ElementAt(1);

        double rowMs = second.TimeMilliseconds - first.TimeMilliseconds;

        // 20 ms at 125 BPM for the first tick, then 5 x 16.667 ms at 150 BPM.
        Assert.Equal(0, first.TimeMilliseconds, 6);
        Assert.Equal(103.3333333, rowMs, 6);
    }

    [Fact]
    public void RowsAreExpandedInOrderAndMonotonically()
    {
        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            double previous = -1;
            foreach (ExpectedRow row in fixture.ExpandRows())
            {
                Assert.True(row.TimeMilliseconds >= previous, fixture.Name);
                Assert.InRange(row.Row, 0, 63);
                Assert.InRange(row.Order, 0, 127);
                previous = row.TimeMilliseconds;
            }
        }
    }

    [Fact]
    public void LoopBodiesRepeatAsOpenMptDoes()
    {
        // E62 means "repeat twice more": the body is played three times in total.
        int bodyRows = Fixture("loop-2").ExpandRows()
            .Count(row => row.Order == 0 && row.Row is >= 2 and <= 4);
        Assert.Equal(9, bodyRows);
    }

    [Fact]
    public void RestartFixtureDeclaresItsLoopOrder()
    {
        Assert.Equal(1, Fixture("restart-loop").LoopOrder);
    }

    [Fact]
    public void SegmentsStayInsideTheirPatterns()
    {
        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            int orders = fixture.Spec.Orders.Count;
            var seen = new HashSet<int>();

            foreach (TimelineSegment segment in fixture.Segments)
            {
                Assert.InRange(segment.Order, 0, orders - 1);
                Assert.InRange(segment.FirstRow, 0, 63);
                Assert.InRange(segment.LastRow, segment.FirstRow, 63);
                Assert.True(segment.TicksPerRow > 0);
                Assert.True(segment.Bpm > 0);
                Assert.True(segment.Repeats >= 1);
                Assert.True(segment.FirstTickBpm == 0 || segment.FirstTickBpm > 0);
                seen.Add(segment.Order);
            }

            Assert.NotEmpty(seen);
        }
    }
}
