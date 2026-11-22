using Godot;
using System;
using System.Collections.Generic;
using Rosinante.Tracker;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;

namespace Rosinante.TrackerGodot;

/// <summary>
/// A tracker module (MOD / S3M / XM / IT) plus the metadata the managed engine can
/// extract from it. Instances are created by <see cref="TrackerSongImporter"/>
/// in the editor, or at runtime from <see cref="FromFile"/>.
/// </summary>
[GlobalClass]
public partial class TrackerSong : Resource
{
    /// <summary>Raw module file bytes. Embedded so exported games are self-contained.</summary>
    [Export] public byte[] Data { get; set; } = [];

    [Export] public string ModuleTitle { get; set; } = "";
    [Export] public string Tracker { get; set; } = "";
    /// <summary>"MOD", "S3M" or "XM".</summary>
    [Export] public string Format { get; set; } = "";
    /// <summary>Project path the importer read the module from (informational).</summary>
    [Export] public string SourceFile { get; set; } = "";
    [Export] public int Channels { get; set; }
    [Export] public int SampleCount { get; set; }
    [Export] public double LengthSeconds { get; set; }
    [Export] public string[] InstrumentNames { get; set; } = [];

    // ---- Pattern timeline (see TrackerTimeline) -----------------------------
    // Indexed by sample slot (0 = unused). FirstPlaySeconds is -1 for samples
    // that never play. InstrumentBuckets is [sampleSlot * Buckets + bucket].
    [Export] public int TimelineBuckets { get; set; }
    [Export] public int TimelineTotalRows { get; set; }
    [Export] public float TimelineRowSeconds { get; set; }
    [Export] public float[] FirstPlaySeconds { get; set; } = [];
    [Export] public float[] MaxGapSeconds { get; set; } = [];
    [Export] public int[] InstrumentBuckets { get; set; } = [];

    // ---- Exact seek map (full first pass) -----------------------------------
    // RowStartSeconds is sorted; RowOrder/RowRow give the seek target. Pair it
    // with OrderStartSeconds/OrderPatterns for order separators on ribbons.
    [Export] public float[] RowStartSeconds { get; set; } = [];
    [Export] public int[] RowOrder { get; set; } = [];
    [Export] public int[] RowRow { get; set; } = [];
    [Export] public float[] OrderStartSeconds { get; set; } = [];
    [Export] public int[] OrderPatterns { get; set; } = [];

    /// <summary>
    /// Parses a module and fills the metadata fields. Returns <c>null</c> when
    /// the data is not a supported / valid module.
    /// </summary>
    public static TrackerSong? FromBytes(byte[] data)
    {
        if (data == null || data.Length == 0) return null;

        TrackerModule module;
        try
        {
            module = TrackerLoader.Load(data);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Tracker: could not parse module: {ex.Message}");
            return null;
        }

        var names = new List<string>();
        foreach (TrackerSample sample in module.Samples)
        {
            if (sample.Length > 0) names.Add(sample.Name);
        }

        var song = new TrackerSong
        {
            Data = data,
            ModuleTitle = module.Info.Title,
            Tracker = module.Info.Tracker,
            Format = module.Info.Format,
            Channels = module.ChannelCount,
            SampleCount = module.Samples.Count,
            LengthSeconds = SongLength.Seconds(module),
            InstrumentNames = names.ToArray(),
        };

        TrackerTimeline.Fill(song, module);
        return song;
    }

    /// <summary>
    /// Loads a module from a Godot path (<c>res://</c>, <c>user://</c>) or an
    /// absolute filesystem path, returning <c>null</c> when it cannot be read.
    /// </summary>
    public static TrackerSong? FromFile(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        byte[] data;
        try
        {
            data = path.StartsWith("res://") || path.StartsWith("user://")
                ? FileAccess.GetFileAsBytes(path)
                : System.IO.File.ReadAllBytes(path);
        }
        catch (Exception ex)
        {
            GD.PushError($"Tracker: cannot read '{path}': {ex.Message}");
            return null;
        }

        return FromBytes(data);
    }
}
