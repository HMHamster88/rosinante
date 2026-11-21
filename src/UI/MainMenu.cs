using System;
using System.Linq;
using Godot;
using Rosinante.Core;
using SharpMod;

namespace Rosinante.UI;

/// <summary>Main menu (PLAN §12): Play → loadout, Settings, Quit.</summary>
public partial class MainMenu : Control
{
    private Label _title = null!;
    private Label _subtitle = null!;
    private Label _hint = null!;
    private Button _play = null!;
    private Button _settingsButton = null!;
    private Button _quit = null!;
    private SettingsOverlay _settings = null!;
    private bool _smokeQuit;
    private bool _launchRun;

    public override void _Ready()
    {
        EngineChoice.ConfigureFromCommandLine();
        GameSettings.Load();
        Loc.Load();
        Loc.SetLanguage(GameSettings.Language);

        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var background = new ColorRect { Color = new Color("070a12") };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        _title = new Label
        {
            Position = new Vector2(0f, 132f),
            Size = new Vector2(1280f, 70f),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _title.AddThemeFontSizeOverride("font_size", 54);
        _title.AddThemeColorOverride("font_color", new Color("9ff5ff"));
        AddChild(_title);

        _subtitle = new Label
        {
            Position = new Vector2(0f, 208f),
            Size = new Vector2(1280f, 30f),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _subtitle.AddThemeFontSizeOverride("font_size", 16);
        _subtitle.AddThemeColorOverride("font_color", new Color("8fa3bf"));
        AddChild(_subtitle);

        var buttons = new VBoxContainer
        {
            Position = new Vector2(490f, 300f),
            Size = new Vector2(300f, 220f),
        };
        buttons.AddThemeConstantOverride("separation", 14);
        AddChild(buttons);

        _play = MakeButton();
        _play.Pressed += () => GetTree().ChangeSceneToFile("res://scenes/Loadout.tscn");
        buttons.AddChild(_play);

        _settingsButton = MakeButton();
        _settingsButton.Pressed += () => _settings.ShowPanel();
        buttons.AddChild(_settingsButton);

        _quit = MakeButton();
        _quit.Pressed += () => GetTree().Quit();
        buttons.AddChild(_quit);

        _hint = new Label
        {
            Position = new Vector2(0f, 662f),
            Size = new Vector2(1280f, 30f),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _hint.AddThemeFontSizeOverride("font_size", 12);
        _hint.AddThemeColorOverride("font_color", new Color("5f7796"));
        AddChild(_hint);

        _settings = new SettingsOverlay { Name = "Settings" };
        AddChild(_settings);
        _settings.Closed += () => _play.GrabFocus();
        _settings.LanguageChanged += RefreshTexts;

        RefreshTexts();
        _play.GrabFocus();

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke") >= 0)
        {
            GD.Print($"Menu smoke: language {Loc.Language}, " +
                     $"{Loc.Keys("en").Count} en keys, {Loc.Keys("ru").Count} ru keys");
            _smokeQuit = true;
        }

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--list-tracks") >= 0)
        {
            var tracks = TrackLibrary.Discover();
            GD.Print($"Tracks: {tracks.Count}");
            foreach (var track in tracks) GD.Print($"  {track.Path}");
            _smokeQuit = true;
        }

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--track-info") >= 0)
        {
            foreach (var track in TrackLibrary.Discover())
            {
                var song = track.Song;
                GD.Print($"INFO|{System.IO.Path.GetFileName(track.Path)}|{song.Format}|" +
                         $"{song.LengthSeconds:F1}|{song.Channels}|{song.SampleCount}|" +
                         $"{song.TimelineTotalRows}");
            }
            _smokeQuit = true;
        }

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--effect-stats") >= 0)
        {
            foreach (var track in TrackLibrary.Discover())
            {
                var file = new SoundFile(track.Song.Data, 44100, true, true, false);
                int inc = file.Type == SharpMod.SoundFile.Types.MOD ? 4 : 6;
                var counts = new System.Collections.Generic.Dictionary<string, int>();

                foreach (byte[] pattern in file.Patterns)
                {
                    if (pattern == null) continue;
                    for (int i = 0; i + inc <= pattern.Length; i += inc)
                    {
                        string key;
                        if (inc == 4)
                        {
                            int cmd = pattern[i + 2] & 0x0F;
                            if (cmd == 0) continue;
                            key = $"MOD {cmd:X}|{pattern[i + 3] >> 4:X}";
                        }
                        else
                        {
                            int letter = pattern[i + 4];
                            if (letter == 0) continue;
                            char name = (char)('A' + letter - 1);
                            int value = pattern[i + 5];
                            // Speed/tempo and the extended (S) command are reported with their
                            // full parameter; everything else groups by high nibble to stay short.
                            key = name is 'A' or 'T' or 'S'
                                ? $"{name}|{value:X2}"
                                : $"{name}|{value >> 4:X}";
                        }
                        counts[key] = counts.TryGetValue(key, out int seen) ? seen + 1 : 1;
                    }
                }

                GD.Print($"EFFECTS|{System.IO.Path.GetFileName(track.Path)}|" +
                         string.Join(";", System.Linq.Enumerable.Select(
                             System.Linq.Enumerable.Take(
                                 System.Linq.Enumerable.OrderByDescending(counts, kv => kv.Value), 30),
                             kv => $"{kv.Key}={kv.Value}")));
            }
            _smokeQuit = true;
        }

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--render-durations") >= 0 ||
            HasPrefix("--render-one="))
        {
            string? only = null;
            int limit = 900;

            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--render-one=", StringComparison.Ordinal))
                    only = arg["--render-one=".Length..];
                else if (arg.StartsWith("--render-limit=", StringComparison.Ordinal) &&
                         int.TryParse(arg["--render-limit=".Length..], out int parsed))
                    limit = Math.Clamp(parsed, 1, 3600);
            }

            foreach (var track in TrackLibrary.Discover())
            {
                string name = System.IO.Path.GetFileName(track.Path);
                if (only is not null && !name.Equals(only, StringComparison.OrdinalIgnoreCase)) continue;

                GD.Print($"BEFORE|{name}");

                try
                {
                    var file = new SoundFile(track.Song.Data, 44100, true, true, false);
                    var buffer = new byte[44100 * 4];
                    ulong frames = 0;
                    uint capFrames = (uint)limit * 44100u;
                    int lastProgress = -1;
                    uint lastPattern = file.CurrentPattern;

                    uint read;
                    while ((read = file.Read(buffer, (uint)buffer.Length)) > 0)
                    {
                        frames += read / 4ul;

                        if (file.CurrentPattern < lastPattern)
                        {
                            GD.Print($"LOOPAT|{name}|{frames / 44100.0:F1}|" +
                                     $"{lastPattern}->{file.CurrentPattern}");
                        }
                        lastPattern = file.CurrentPattern;

                        if (frames >= capFrames)
                        {
                            GD.Print($"RENDERLIMIT|{name}|{frames / 44100.0:F1}");
                            break;
                        }

                        int seconds = (int)(frames / 44100ul);
                        if (seconds / 60 != lastProgress)
                        {
                            lastProgress = seconds / 60;
                            GD.Print($"PROGRESS|{name}|{seconds}");
                        }
                    }

                    if (frames < capFrames)
                        GD.Print($"ENDAT|{name}|{frames / 44100.0:F1}");
                }
                catch (Exception exception)
                {
                    GD.Print($"RENDERFAIL|{name}|{exception.GetType().Name}: {exception.Message}");
                }
            }
            _smokeQuit = true;
        }

        // Exported binaries cannot run a scene path from the command line, so the
        // menu can hand off to the run directly (packaged smoke tests).
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--play") >= 0 ||
            Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke-launch") >= 0)
        {
            var tracks = TrackLibrary.Discover();
            if (tracks.Count > 0) RunConfig.UseTrack(tracks[0].Path);
            _launchRun = true;
        }
    }

    public override void _Process(double delta)
    {
        if (_launchRun)
        {
            _launchRun = false;
            GetTree().ChangeSceneToFile("res://scenes/Playground.tscn");
            return;
        }

        if (!_smokeQuit) return;

        _smokeQuit = false;
        GetTree().Quit();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (key.Keycode != Key.Escape) return;

        if (_settings.IsShown)
        {
            _settings.HidePanel();
            return;
        }

        GetTree().Quit();
    }

    private static bool HasPrefix(string prefix) =>
        OS.GetCmdlineUserArgs().Any(arg => arg.StartsWith(prefix, StringComparison.Ordinal));

    private void RefreshTexts()    {
        _title.Text = Loc.T("menu.title");
        _subtitle.Text = Loc.T("menu.subtitle");
        _play.Text = Loc.T("menu.play");
        _settingsButton.Text = Loc.T("menu.settings");
        _quit.Text = Loc.T("menu.quit");
        _hint.Text = Loc.T("menu.hint");
    }

    private static Button MakeButton()
    {
        var button = new Button
        {
            CustomMinimumSize = new Vector2(300f, 54f),
        };
        button.AddThemeFontSizeOverride("font_size", 19);
        return button;
    }
}
