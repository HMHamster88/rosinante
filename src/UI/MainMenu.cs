using System;
using System.Linq;
using Godot;
using Rosinante.Core;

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
        Theme = RetrowaveTheme.CreateControlTheme();

        var background = new RetrowaveBackdrop { Name = "RetrowaveBackdrop" };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        _title = new Label
        {
            Position = new Vector2(0f, 132f),
            Size = new Vector2(1280f, 70f),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _title.AddThemeFontSizeOverride("font_size", 58);
        _title.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _title.AddThemeColorOverride("font_shadow_color", RetrowaveTheme.Magenta);
        _title.AddThemeConstantOverride("shadow_offset_x", 4);
        _title.AddThemeConstantOverride("shadow_offset_y", 4);
        _title.AddThemeColorOverride("font_outline_color", RetrowaveTheme.Fade(RetrowaveTheme.Cyan, 0.6f));
        _title.AddThemeConstantOverride("outline_size", 2);
        AddChild(_title);

        _subtitle = new Label
        {
            Position = new Vector2(0f, 208f),
            Size = new Vector2(1280f, 30f),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _subtitle.AddThemeFontSizeOverride("font_size", 16);
        _subtitle.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        AddChild(_subtitle);

        var buttons = new VBoxContainer
        {
            Position = new Vector2(490f, 300f),
            Size = new Vector2(300f, 220f),
        };
        buttons.AddThemeConstantOverride("separation", 14);
        AddChild(buttons);

        _play = MakeButton(primary: true);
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
                var module = Rosinante.Tracker.Loaders.TrackerLoader.Load(track.Song.Data);
                var counts = new System.Collections.Generic.Dictionary<string, int>();

                foreach (var pattern in module.Patterns)
                {
                    for (int row = 0; row < pattern.RowCount; row++)
                    {
                        for (int channel = 0; channel < module.ChannelCount; channel++)
                        {
                            var cell = pattern[row, channel];
                            if (!cell.HasEffect) continue;

                            // Speed/tempo and the format's extended command are
                            // reported with their full parameter; everything else
                            // groups by high nibble to stay short.
                            string key = cell.Effect is Rosinante.Tracker.TrackerEffect.SetSpeed
                                    or Rosinante.Tracker.TrackerEffect.SetTempo
                                    or Rosinante.Tracker.TrackerEffect.ModCommandExtended
                                    or Rosinante.Tracker.TrackerEffect.S3MCommandExtended
                                ? $"{cell.Effect}|{cell.EffectParam:X2}"
                                : $"{cell.Effect}|{cell.EffectParam >> 4:X}";
                            counts[key] = counts.TryGetValue(key, out int seen) ? seen + 1 : 1;
                        }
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
                    var module = Rosinante.Tracker.Loaders.TrackerLoader.Load(track.Song.Data);
                    using var engine = new Rosinante.Tracker.TrackerEngine(module, 44100);
                    engine.SetRepeat(false);

                    var buffer = new float[44100 * 2];
                    long frames = 0;
                    long capFrames = (long)limit * 44100L;
                    int lastProgress = -1;
                    int lastOrder = engine.CurrentOrder;

                    int read;
                    while ((read = engine.Read(buffer)) > 0)
                    {
                        frames += read;

                        if (engine.CurrentOrder < lastOrder)
                        {
                            GD.Print($"LOOPAT|{name}|{frames / 44100.0:F1}|" +
                                     $"{lastOrder}->{engine.CurrentOrder}");
                        }
                        lastOrder = engine.CurrentOrder;

                        if (frames >= capFrames)
                        {
                            GD.Print($"RENDERLIMIT|{name}|{frames / 44100.0:F1}");
                            break;
                        }

                        int seconds = (int)(frames / 44100L);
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
            Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke-launch") >= 0 ||
            Array.IndexOf(OS.GetCmdlineUserArgs(), "--bot") >= 0)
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

    private static Button MakeButton(bool primary = false)
    {
        var button = new Button
        {
            CustomMinimumSize = new Vector2(300f, 54f),
            FocusMode = FocusModeEnum.All,
        };
        button.AddThemeFontSizeOverride("font_size", 19);

        Color border = primary ? RetrowaveTheme.Magenta : RetrowaveTheme.Cyan;
        Color hover = primary ? RetrowaveTheme.Pink : RetrowaveTheme.Teal;
        button.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        button.AddThemeColorOverride("font_focus_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_outline_color", RetrowaveTheme.Void);
        button.AddThemeConstantOverride("outline_size", 2);

        button.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            border, new Color(RetrowaveTheme.Panel, 0.86f), primary));
        button.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            hover, new Color(RetrowaveTheme.Indigo, 0.92f), true));
        button.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Void, border, true));
        button.AddThemeStyleboxOverride("focus", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Fade(hover, 0.8f), new Color(RetrowaveTheme.Indigo, 0.4f), true));
        return button;
    }
}
