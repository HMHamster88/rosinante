using Godot;

namespace Rosinante.Core;

/// <summary>
/// User settings persisted to <c>user://settings.cfg</c>. The sync offset is
/// per-machine (audio hardware differs), which is why it lives here and not in
/// a run save (PLAN §4.2).
/// </summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private const string AudioSection = "audio";
    private const string UiSection = "ui";
    private const string MusicSection = "music";

    public static double SyncOffsetMs { get; set; }
    public static float MusicVolume { get; set; } = 0.8f;
    public static bool ShowDebugOverlay { get; set; } = true;
    public static string Language { get; set; } = "system";
    /// <summary>Extra folder scanned for modules; empty means only the packaged library and user://tracks.</summary>
    public static string TracksFolder { get; set; } = "";

    public static void Load()
    {
        var config = new ConfigFile();
        Error error = config.Load(Path);
        if (error != Error.Ok) return; // first run: keep defaults

        SyncOffsetMs = config.GetValue(AudioSection, "sync_offset_ms", 0.0).AsDouble();
        MusicVolume = (float)config.GetValue(AudioSection, "music_volume", 0.8).AsDouble();
        ShowDebugOverlay = config.GetValue(UiSection, "debug_overlay", true).AsBool();
        Language = config.GetValue(UiSection, "language", "system").AsString();
        TracksFolder = config.GetValue(MusicSection, "tracks_folder", "").AsString();
        ControlBindings.Load(config);
    }

    public static void Save()
    {
        var config = new ConfigFile();
        config.SetValue(AudioSection, "sync_offset_ms", SyncOffsetMs);
        config.SetValue(AudioSection, "music_volume", MusicVolume);
        config.SetValue(UiSection, "debug_overlay", ShowDebugOverlay);
        config.SetValue(UiSection, "language", Language);
        config.SetValue(MusicSection, "tracks_folder", TracksFolder);
        ControlBindings.Save(config);

        Error error = config.Save(Path);
        if (error != Error.Ok)
            GD.PushWarning($"Rosinante: could not save settings ({error}).");
    }
}
