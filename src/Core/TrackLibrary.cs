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
///
/// Besides the packaged library, modules are also read from external folders:
/// <c>user://tracks</c> (created on first run), the folder picked in the loadout,
/// and any <c>--tracks-dir=PATH</c> command-line args. Folders are scanned
/// recursively; duplicates are ignored by physical path.
/// </summary>
public static class TrackLibrary
{
    private const string ManifestPath = "res://assets/music/tracks.txt";
    private const string UserTracksFolder = "user://tracks";

    private static readonly string[] Extensions = { ".mod", ".s3m", ".xm", ".it", ".stm", ".669", ".umx" };

    private sealed class CachedSong
    {
        public long Size;
        public long ModifiedTicks;
        public required TrackerSong Song;
    }

    // Parsing every external module on each Discover() call is wasteful (the
    // menu queries the library several times). Re-read only when the file
    // changes on disk.
    private static readonly Dictionary<string, CachedSong> ExternalCache =
        new(StringComparer.OrdinalIgnoreCase);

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

        if (tracks.Count == 0)
            ScanResources(tracks, seen);

        AddExternalFolder(UserTracksFolder, tracks, seen, 0);
        if (!string.IsNullOrWhiteSpace(GameSettings.TracksFolder))
            AddExternalFolder(GameSettings.TracksFolder, tracks, seen, 0);

        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            const string prefix = "--tracks-dir=";
            if (!arg.StartsWith(prefix, StringComparison.Ordinal)) continue;
            AddExternalFolder(arg[prefix.Length..], tracks, seen, 0);
        }

        return tracks;
    }

    /// <summary>Folder the loadout's folder picker writes to settings.</summary>
    public static string UserFolder => UserTracksFolder;

    private static void ScanResources(List<TrackEntry> tracks, HashSet<string> seen)
    {
        using var directory = DirAccess.Open("res://assets/music");
        if (directory is null)
        {
            GD.PushWarning("TrackLibrary: res://assets/music is missing.");
            return;
        }

        foreach (string file in directory.GetFiles())
        {
            if (!HasModuleExtension(file)) continue;
            AddTrack($"res://assets/music/{file}", tracks, seen);
        }

        tracks.Sort(static (a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
    }

    private static void AddExternalFolder(string folder, List<TrackEntry> tracks,
        HashSet<string> seen, int depth)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;

        string path = folder.Trim();
        if (path == UserTracksFolder)
            DirAccess.MakeDirRecursiveAbsolute(UserTracksFolder);

        string global = ProjectSettings.GlobalizePath(path);
        if (!path.StartsWith("res://", StringComparison.Ordinal)
            && !path.StartsWith("user://", StringComparison.Ordinal))
        {
            global = System.IO.Path.GetFullPath(global);
        }
        if (!DirAccess.DirExistsAbsolute(global))
        {
            if (depth == 0)
                GD.PushWarning($"TrackLibrary: tracks folder '{path}' does not exist.");
            return;
        }

        using var directory = DirAccess.Open(global);
        if (directory is null)
        {
            if (depth == 0)
                GD.PushWarning($"TrackLibrary: could not open tracks folder '{path}'.");
            return;
        }

        var files = new List<string>(directory.GetFiles());
        files.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            if (file.StartsWith(".", StringComparison.Ordinal)) continue;
            if (!HasModuleExtension(file)) continue;
            AddTrack(Combine(path, file), tracks, seen);
        }

        // One level of album folders is common; cap the walk so a symlink loop
        // cannot stall startup.
        if (depth >= 3) return;

        var folders = new List<string>(directory.GetDirectories());
        folders.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string child in folders)
        {
            if (child.StartsWith(".", StringComparison.Ordinal)) continue;
            AddExternalFolder(Combine(path, child), tracks, seen, depth + 1);
        }
    }

    private static void AddTrack(string path, List<TrackEntry> tracks, HashSet<string> seen)
    {
        string key = NormalizeKey(path);
        if (!seen.Add(key)) return;

        TrackerSong? song = path.StartsWith("res://", StringComparison.Ordinal)
            ? GD.Load<TrackerSong>(path) ?? TrackerSong.FromFile(path)
            : LoadExternal(path);
        if (song is null)
        {
            GD.PushWarning($"TrackLibrary: '{path}' is not a valid module.");
            return;
        }

        tracks.Add(new TrackEntry { Path = path, Song = song });
    }

    private static TrackerSong? LoadExternal(string path)
    {
        string key = NormalizeKey(path);
        System.IO.FileInfo info;
        try
        {
            info = new System.IO.FileInfo(key);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"TrackLibrary: cannot stat '{path}': {ex.Message}");
            return null;
        }

        if (!info.Exists)
        {
            GD.PushWarning($"TrackLibrary: '{path}' does not exist.");
            return null;
        }

        if (ExternalCache.TryGetValue(key, out CachedSong? cached)
            && cached.Size == info.Length
            && cached.ModifiedTicks == info.LastWriteTimeUtc.Ticks)
        {
            return cached.Song;
        }

        TrackerSong? song = TrackerSong.FromFile(key);
        if (song is not null)
        {
            ExternalCache[key] = new CachedSong
            {
                Size = info.Length,
                ModifiedTicks = info.LastWriteTimeUtc.Ticks,
                Song = song,
            };
        }
        return song;
    }

    private static string NormalizeKey(string path)
    {
        try
        {
            return System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath(path));
        }
        catch
        {
            return path;
        }
    }

    private static string Combine(string folder, string file)
    {
        if (folder.StartsWith("res://", StringComparison.Ordinal)
            || folder.StartsWith("user://", StringComparison.Ordinal))
        {
            return folder.TrimEnd('/') + "/" + file;
        }
        return System.IO.Path.Combine(folder, file);
    }

    private static bool HasModuleExtension(string file)
    {
        string lower = file.ToLowerInvariant();
        foreach (string extension in Extensions)
            if (lower.EndsWith(extension, StringComparison.Ordinal)) return true;
        return false;
    }
}
