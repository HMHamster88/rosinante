using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class SongLengthTests
{
    public static IEnumerable<object[]> FixtureNames() =>
        ModFixtureCatalog.All.Select(fixture => new object[] { fixture.Name });

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void RowTimingsCoverTheSongExactly(string name)
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == name);
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));

        IReadOnlyList<RowTiming> rows = SongLength.Rows(module);

        Assert.NotEmpty(rows);
        Assert.Equal(0.0, rows[0].StartSeconds, precision: 9);

        for (int i = 1; i < rows.Count; i++)
        {
            // Rows are contiguous: the next row starts where the previous ended.
            Assert.Equal(
                rows[i - 1].StartSeconds + rows[i - 1].DurationSeconds,
                rows[i].StartSeconds,
                precision: 9);
        }

        RowTiming last = rows[^1];
        Assert.Equal(SongLength.Seconds(module),
            last.StartSeconds + last.DurationSeconds, precision: 9);
    }

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void EveryRowHasAPositiveDuration(string name)
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == name);
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));

        foreach (RowTiming row in SongLength.Rows(module))
            Assert.True(row.DurationSeconds > 0,
                $"{name}: order {row.Order} row {row.Row} has {row.DurationSeconds}s");
    }

    [Fact]
    public void RowTimingCarriesTheSpeedAndTempoInEffect()
    {
        byte[] data = File.ReadAllBytes(Path.Combine(RepoPaths.Music, "2nd_pm.s3m"));
        TrackerModule module = TrackerLoader.Load(data);

        RowTiming row = SongLength.Rows(module).First(r => r.Order == 65 && r.Row == 0);

        Assert.Equal(6, row.Speed);
        Assert.Equal(130, row.Tempo);
    }
}
