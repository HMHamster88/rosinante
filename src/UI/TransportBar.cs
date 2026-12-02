using System;
using Godot;
using Rosinante.Core;
using Rosinante.TrackerGodot;

namespace Rosinante.UI;

/// <summary>Preview transport for the Loadout screen. Menu mode only.</summary>
public partial class TransportBar : HBoxContainer
{
    private static readonly Color Text = new("#dbe7f5");

    private TrackerPlayer? _player;
    private Button _playPause = null!;
    private TransportIcon _playIcon = null!;
    private Button _stop = null!;
    private Button _restart = null!;
    private CheckButton _loop = null!;
    private Label _time = null!;
    private HSlider _slider = null!;
    private bool _updating;
    private bool _dragging;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 5);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _playPause = MakeButton("", 38);
        _playIcon = AttachIcon(_playPause, TransportIcon.Shape.Play);
        _playPause.TooltipText = Loc.T("loadout.playPauseTooltip");
        _playPause.Pressed += TogglePlay;
        AddChild(_playPause);

        _stop = MakeButton("", 38);
        AttachIcon(_stop, TransportIcon.Shape.Stop);
        _stop.TooltipText = Loc.T("loadout.stopTooltip");
        _stop.Pressed += () =>
        {
            _player?.StopSong();
            Sync();
        };
        AddChild(_stop);

        _restart = MakeButton("", 38);
        AttachIcon(_restart, TransportIcon.Shape.Restart);
        _restart.TooltipText = Loc.T("loadout.restartTooltip");
        _restart.Pressed += Restart;
        AddChild(_restart);

        _loop = new CheckButton
        {
            Text = Loc.T("loadout.loop"),
            CustomMinimumSize = new Vector2(70, 34),
        };
        _loop.AddThemeFontSizeOverride("font_size", 9);
        _loop.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _loop.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Cyan);
        _loop.Toggled += toggled => _player?.SetLoop(toggled);
        AddChild(_loop);

        _time = new Label
        {
            CustomMinimumSize = new Vector2(92, 34),
            VerticalAlignment = VerticalAlignment.Center,
            Text = "0:00 / 0:00",
        };
        _time.AddThemeFontSizeOverride("font_size", 12);
        _time.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        AddChild(_time);

        _slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            CustomMinimumSize = new Vector2(120, 24),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _slider.AddThemeStyleboxOverride("slider", new StyleBoxFlat
        {
            BgColor = new Color(RetrowaveTheme.Cyan, 0.16f),
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        });
        _slider.AddThemeStyleboxOverride("grabber_area", new StyleBoxFlat
        {
            BgColor = new Color(RetrowaveTheme.Cyan, 0.7f),
        });
        _slider.AddThemeStyleboxOverride("grabber_area_highlight", new StyleBoxFlat
        {
            BgColor = RetrowaveTheme.Magenta,
        });
        _slider.DragStarted += () => _dragging = true;
        _slider.DragEnded += _ =>
        {
            _dragging = false;
            _player?.SeekToSeconds(_slider.Value);
        };
        _slider.ValueChanged += value =>
        {
            if (_updating) return;
            UpdateTime(value);
        };
        AddChild(_slider);
    }

    public void Configure(TrackerPlayer? player)
    {
        _player = player;
        if (_player is not null)
        {
            _loop.ButtonPressed = _player.Loop;
            _slider.MaxValue = Math.Max(1.0, _player.SongLength);
        }
        Sync();
    }

    public void SetInRun(bool inRun)
    {
        Visible = !inRun;
    }

    public override void _Process(double delta)
    {
        if (_player is null || !Visible) return;

        if (!_dragging)
        {
            _updating = true;
            _slider.MaxValue = Math.Max(1.0, _player.SongLength);
            _slider.Value = _player.PlaybackSeconds;
            _updating = false;
            UpdateTime(_player.PlaybackSeconds);
        }

        _playIcon.Icon = _player.IsSongPlaying
            ? TransportIcon.Shape.Pause
            : TransportIcon.Shape.Play;
    }

    private void TogglePlay()
    {
        if (_player is null) return;

        if (_player.IsSongPlaying)
            _player.PauseSong();
        else if (_player.PlaybackSeconds > 0 && !_player.IsSongPlaying)
            _player.ResumeSong();
        else
            _player.PlaySong();

        Sync();
    }

    public void TogglePlayback() => TogglePlay();

    private void Restart()
    {
        _player?.StopSong();
        _player?.PlaySong();
        Sync();
    }

    private void Sync()
    {
        if (_player is null) return;
        _loop.ButtonPressed = _player.Loop;
        _updating = true;
        _slider.MaxValue = Math.Max(1.0, _player.SongLength);
        _slider.Value = _player.PlaybackSeconds;
        _updating = false;
        UpdateTime(_player.PlaybackSeconds);
        _playIcon.Icon = _player.IsSongPlaying
            ? TransportIcon.Shape.Pause
            : TransportIcon.Shape.Play;
    }

    private void UpdateTime(double seconds)
    {
        double total = _player?.SongLength ?? 0;
        _time.Text = $"{Clock(seconds)} / {Clock(total)}";
    }

    private static string Clock(double seconds)
    {
        if (seconds < 0 || double.IsNaN(seconds)) seconds = 0;
        int total = (int)seconds;
        return $"{total / 60}:{total % 60:00}";
    }

    private static Button MakeButton(string text, float width)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(width, 34),
            FocusMode = Control.FocusModeEnum.None,
        };
        button.AddThemeFontSizeOverride("font_size", 13);
        button.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        button.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        button.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.3f), new Color(RetrowaveTheme.Panel, 0.9f)));
        button.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.92f)));
        button.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
        return button;
    }

    private static TransportIcon AttachIcon(Button button, TransportIcon.Shape shape)
    {
        var icon = new TransportIcon { Icon = shape };
        button.AddChild(icon);
        icon.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return icon;
    }
}
