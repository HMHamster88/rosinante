using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Rosinante.Tracker.Testing.Reference;

/// <summary>
/// Committed ground truth for one module, produced once by the dev-only
/// <c>tools/ReferenceGen</c> driver from openmpt123 output. CI never runs the
/// native player; it only compares against these files.
/// </summary>
public sealed class ReferenceTrack
{
    public int Schema { get; set; } = 1;
    public string File { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public string Tracker { get; set; } = string.Empty;
    public int Channels { get; set; }
    public int Orders { get; set; }
    public int Patterns { get; set; }
    public int Instruments { get; set; }
    public int Samples { get; set; }
    public int Subsongs { get; set; }
    public int SampleRate { get; set; }
    public int DurationSamples { get; set; }
    public double DurationSeconds { get; set; }
    public EnvelopeData Envelope { get; set; } = new();
    public List<ReferenceExcerpt> Excerpts { get; set; } = new();
}

public sealed class ReferenceExcerpt
{
    public string File { get; set; } = string.Empty;
    public double StartSeconds { get; set; }
    public double Seconds { get; set; }
    public int SampleRate { get; set; }
    public int Channels { get; set; }
}

public static class ReferenceJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };

    public static ReferenceTrack Read(string path) =>
        JsonSerializer.Deserialize<ReferenceTrack>(File.ReadAllText(path), Options)
        ?? throw new InvalidDataException($"{path}: empty reference document");

    public static void Write(string path, ReferenceTrack track) =>
        File.WriteAllText(path, JsonSerializer.Serialize(track, Options));
}
