using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Rosinante.Tracker.Testing.Synthetic;

namespace Rosinante.Tracker.Testing.Reference;

/// <summary>
/// Committed, reviewable description of a synthetic fixture: which rows are
/// played and at what speed. Tests compare the catalog against this manifest so
/// a fixture change cannot silently change its own expectations.
/// </summary>
public sealed class ModFixtureManifest
{
    public int Schema { get; set; } = 1;
    public string Name { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double TotalMilliseconds { get; set; }
    public int? LoopOrder { get; set; }
    public List<TimelineSegmentSpec> Segments { get; set; } = new();

    public static ModFixtureManifest From(ModFixture fixture) => new()
    {
        Name = fixture.Name,
        File = fixture.FileName,
        Description = fixture.Description,
        TotalMilliseconds = fixture.TotalMilliseconds,
        LoopOrder = fixture.LoopOrder,
        Segments = fixture.Segments.Select(TimelineSegmentSpec.From).ToList(),
    };

    public static ModFixtureManifest Read(string path) =>
        JsonSerializer.Deserialize<ModFixtureManifest>(System.IO.File.ReadAllText(path), ReferenceJson.Options)
        ?? throw new InvalidDataException($"{path}: empty fixture manifest");

    public static void Write(string path, ModFixtureManifest manifest) =>
        System.IO.File.WriteAllText(path, JsonSerializer.Serialize(manifest, ReferenceJson.Options));
}

public sealed class TimelineSegmentSpec
{
    public int Order { get; set; }
    public int FirstRow { get; set; }
    public int LastRow { get; set; }
    public int TicksPerRow { get; set; }
    public int Bpm { get; set; }
    public int Repeats { get; set; } = 1;
    public int FirstTickBpm { get; set; }

    public static TimelineSegmentSpec From(TimelineSegment segment) => new()
    {
        Order = segment.Order,
        FirstRow = segment.FirstRow,
        LastRow = segment.LastRow,
        TicksPerRow = segment.TicksPerRow,
        Bpm = segment.Bpm,
        Repeats = segment.Repeats,
        FirstTickBpm = segment.FirstTickBpm,
    };

    public TimelineSegment ToSegment() =>
        new(Order, FirstRow, LastRow, TicksPerRow, Bpm, Repeats, FirstTickBpm);
}
