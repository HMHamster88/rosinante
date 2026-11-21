using System;
using System.Collections.Generic;
using Godot;
using SharpModGodot;

namespace Rosinante.Core;

public sealed class TrackEntry
{
    public required string Path;
    public required SharpModSong Song;
    public string Title => string.IsNullOrEmpty(Song.ModuleTitle) ? System.IO.Path.GetFileName(Path) : Song.ModuleTitle;
}

/// <summary>
/// Scans the music folder for importable modules. Editor/desktop only for now:
/// exported builds may list remapped files differently (checked in M7).
/// </summary>
public static class TrackLibrary
{
    private static readonly string[] Extensions = { ".mod", ".s3m", ".xm", ".stm", ".669" };

    public static List<TrackEntry> Discover()
    {
        var tracks = new List<TrackEntry>();

        using var directory = DirAccess.Open("res://assets/music");
        if (directory is null)
        {
            GD.PushWarning("TrackLibrary: res://assets/music is missing.");
            return tracks;
        }

        foreach (string file in directory.GetFiles())
        {
            if (!HasModuleExtension(file)) continue;

            string path = $"res://assets/music/{file}";
            SharpModSong? song = GD.Load<SharpModSong>(path) ?? SharpModSong.FromFile(path);
            if (song is null)
            {
                GD.PushWarning($"TrackLibrary: '{file}' is not a valid module.");
                continue;
            }

            tracks.Add(new TrackEntry { Path = path, Song = song });
        }

        tracks.Sort(static (a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return tracks;
    }

    private static bool HasModuleExtension(string file)
    {
        string lower = file.ToLowerInvariant();
        foreach (string extension in Extensions)
            if (lower.EndsWith(extension, StringComparison.Ordinal)) return true;
        return false;
    }
}
