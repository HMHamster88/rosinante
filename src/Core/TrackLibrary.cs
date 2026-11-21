using System;
using System.Collections.Generic;
using Godot;
using Rosinante.TrackerGodot;

namespace Rosinante.Core;

public sealed class TrackEntry
{
    public required string Path;
    public required TrackerSong Song;
    public string Title => string.IsNullOrEmpty(Song.ModuleTitle) ? System.IO.Path.GetFileName(Path) : Song.ModuleTitle;
}

/// <summary>
/// Track discovery (PLAN §3). Exported builds cannot list imported module files
/// with DirAccess, so the source of truth is a generated manifest
/// (<c>assets/music/tracks.txt</c>) that is explicitly included in the export.
/// The directory scan remains as a development fallback.
/// </summary>
public static class TrackLibrary
{
    private const string ManifestPath = "res://assets/music/tracks.txt";

    private static readonly string[] Extensions = { ".mod", ".s3m", ".xm", ".it", ".stm", ".669" };

    public static List<TrackEntry> Discover()
    {
        var tracks = new List<TrackEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (FileAccess.FileExists(ManifestPath))
        {
            foreach (string raw in FileAccess.GetFileAsString(ManifestPath).Split('\n'))
            {
                string path = raw.Trim();
                if (path.Length == 0 || path.StartsWith("#", StringComparison.Ordinal)) continue;
                AddTrack(path, tracks, seen);
            }
        }

        if (tracks.Count > 0) return tracks;

        using var directory = DirAccess.Open("res://assets/music");
        if (directory is null)
        {
            GD.PushWarning("TrackLibrary: res://assets/music is missing.");
            return tracks;
        }

        foreach (string file in directory.GetFiles())
        {
            if (!HasModuleExtension(file)) continue;
            AddTrack($"res://assets/music/{file}", tracks, seen);
        }

        tracks.Sort(static (a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return tracks;
    }

    private static void AddTrack(string path, List<TrackEntry> tracks, HashSet<string> seen)
    {
        if (!seen.Add(path)) return;

        TrackerSong? song = GD.Load<TrackerSong>(path) ?? TrackerSong.FromFile(path);
        if (song is null)
        {
            GD.PushWarning($"TrackLibrary: '{path}' is not a valid module.");
            return;
        }

        tracks.Add(new TrackEntry { Path = path, Song = song });
    }

    private static bool HasModuleExtension(string file)
    {
        string lower = file.ToLowerInvariant();
        foreach (string extension in Extensions)
            if (lower.EndsWith(extension, StringComparison.Ordinal)) return true;
        return false;
    }
}
