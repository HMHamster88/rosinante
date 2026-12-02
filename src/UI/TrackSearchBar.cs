using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core;

namespace Rosinante.UI;

/// <summary>
/// Searchable track picker: a filter field, the selected track chip and a
/// popup result list. In-run mode replaces the controls with a read-only chip.
/// </summary>
public partial class TrackSearchBar : HBoxContainer
{
    private static readonly Color TextColor = new("#dbe7f5");
    private static readonly Color Muted = new("#7d91ad");

    private readonly List<TrackEntry> _tracks = new();
    private readonly List<int> _visible = new();
    private LineEdit _search = null!;
    private Button _selected = null!;
    private PopupMenu _menu = null!;
    private Label _readOnly = null!;
    private int _selectedIndex;
    private bool _inRun;

    public event Action<int>? TrackSelected;

    public int SelectedIndex => _selectedIndex;
    public bool InRun => _inRun;

    /// <summary>Number of tracks matching a search string (smoke/tests).</summary>
    public int MatchCount(string filter)
    {
        string needle = (filter ?? "").Trim();
        int count = 0;
        foreach (TrackEntry track in _tracks)
        {
            string haystack = $"{track.Title} {track.Path} {track.Song.Format}";
            if (needle.Length == 0 || haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                count++;
        }
        return count;
    }

    public void FocusSearch()
    {
        if (!_inRun)
            _search.GrabFocus();
    }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 8);

        _search = new LineEdit
        {
            PlaceholderText = Loc.T("loadout.searchPlaceholder"),
            CustomMinimumSize = new Vector2(250, 34),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClearButtonEnabled = true,
        };
        _search.AddThemeFontSizeOverride("font_size", 12);
        _search.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _search.AddThemeColorOverride("font_placeholder_color", RetrowaveTheme.Dim);
        _search.AddThemeColorOverride("caret_color", RetrowaveTheme.Cyan);
        _search.AddThemeColorOverride("selection_color",
            new Color(RetrowaveTheme.Magenta, 0.35f));
        _search.AddThemeStyleboxOverride("normal", RetrowaveTheme.PanelStyle(
            new Color(RetrowaveTheme.Cyan, 0.35f), 0.8f, 1, 5));
        _search.AddThemeStyleboxOverride("focus", RetrowaveTheme.PanelStyle(
            RetrowaveTheme.Cyan, 0.9f, 1, 5));
        _search.TextChanged += OnSearchChanged;
        _search.TextSubmitted += _ => SelectFirstVisible();
        _search.GuiInput += OnSearchInput;
        AddChild(_search);

        _selected = new Button
        {
            CustomMinimumSize = new Vector2(360, 34),
            Alignment = HorizontalAlignment.Left,
        };
        _selected.AddThemeFontSizeOverride("font_size", 12);
        _selected.AddThemeColorOverride("font_color", TextColor);
        _selected.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        _selected.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        _selected.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.35f), new Color(RetrowaveTheme.Panel, 0.9f)));
        _selected.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.92f)));
        _selected.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
        _selected.AddThemeStyleboxOverride("focus", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.8f), new Color(RetrowaveTheme.Indigo, 0.4f), true));
        _selected.Pressed += OpenMenu;
        AddChild(_selected);

        _readOnly = new Label
        {
            CustomMinimumSize = new Vector2(620, 34),
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
        };
        _readOnly.AddThemeFontSizeOverride("font_size", 12);
        _readOnly.AddThemeColorOverride("font_color", Muted);
        AddChild(_readOnly);

        _menu = new PopupMenu
        {
            Size = new Vector2I(460, 320),
        };
        _menu.AddThemeStyleboxOverride("panel", RetrowaveTheme.PanelStyle(
            new Color(RetrowaveTheme.Cyan, 0.5f), 0.97f, 1, 6));
        _menu.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _menu.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Void);
        _menu.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = RetrowaveTheme.Cyan,
        });
        _menu.IdPressed += id =>
        {
            SelectTrack((int)id);
            _menu.Hide();
        };
        AddChild(_menu);
    }

    public void SetTracks(IReadOnlyList<TrackEntry> tracks, int selected)
    {
        _tracks.Clear();
        _tracks.AddRange(tracks);
        _selectedIndex = Math.Clamp(selected, 0, Math.Max(0, _tracks.Count - 1));
        RefreshSelected();
        RebuildMenu(null);
    }

    public void SetInRun(bool inRun, string title = "", string format = "", double seconds = 0)
    {
        _inRun = inRun;
        _search.Visible = !inRun;
        _selected.Visible = !inRun;
        _readOnly.Visible = inRun;
        if (inRun)
        {
            _readOnly.Text = $"🔒  {title}  ·  {format}  ·  {Clock(seconds)}  ·  {Loc.T("loadout.trackLocked")}";
            _menu.Hide();
        }
    }

    public void SelectTrack(int index)
    {
        if (index < 0 || index >= _tracks.Count) return;
        _selectedIndex = index;
        RefreshSelected();
        TrackSelected?.Invoke(index);
    }

    private void RefreshSelected()
    {
        if (_tracks.Count == 0)
        {
            _selected.Text = Loc.T("loadout.noTracks");
            return;
        }

        TrackEntry track = _tracks[_selectedIndex];
        string format = string.IsNullOrEmpty(track.Song.Format) ? "" : $"  ·  {track.Song.Format}";
        _selected.Text = $"{track.Title}{format}  ·  {Clock(track.Song.LengthSeconds)}  ▾";
    }

    private void OnSearchChanged(string text)
    {
        RebuildMenu(text);
        if (_menu.ItemCount > 0)
            ShowMenu();
        else
            _menu.Hide();
    }

    private void OpenMenu()
    {
        _search.Text = "";
        RebuildMenu(null);
        ShowMenu();
    }

    private void ShowMenu()
    {
        if (_menu.ItemCount == 0) return;
        Vector2 global = GlobalPosition;
        _menu.Position = new Vector2I((int)global.X, (int)(global.Y + Size.Y + 4));
        _menu.Size = new Vector2I(Mathf.RoundToInt(Size.X), Math.Min(360, 28 + _menu.ItemCount * 26));
        _menu.Popup();
    }

    private void RebuildMenu(string? filter)
    {
        _menu.Clear();
        _visible.Clear();
        string needle = (filter ?? "").Trim();

        for (int i = 0; i < _tracks.Count; i++)
        {
            TrackEntry track = _tracks[i];
            string haystack = $"{track.Title} {track.Path} {track.Song.Format}";
            if (needle.Length > 0
                && haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            _visible.Add(i);
            _menu.AddItem($"{track.Title}   ·   {track.Song.Format}   ·   {Clock(track.Song.LengthSeconds)}", i);
        }
    }

    private void SelectFirstVisible()
    {
        if (_visible.Count == 0) return;
        SelectTrack(_visible[0]);
        _menu.Hide();
        _search.Text = "";
    }

    private void OnSearchInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (key.Keycode == Key.Down || key.Keycode == Key.Enter)
        {
            if (_menu.ItemCount == 0) RebuildMenu(_search.Text);
            ShowMenu();
            AcceptEvent();
        }
        else if (key.Keycode == Key.Escape)
        {
            _menu.Hide();
            _search.Text = "";
            AcceptEvent();
        }
    }

    private static string Clock(double seconds)
    {
        if (seconds <= 0) return "0:00";
        int total = (int)Math.Round(seconds);
        return $"{total / 60}:{total % 60:00}";
    }
}
