using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rosinante.Core;
using Rosinante.Core.Notes;
using Rosinante.TrackerGodot;
using Rosinante.Weapons;

namespace Rosinante.UI;

/// <summary>
/// Loadout UI. In Menu mode it is the scene root; Playground instantiates the
/// same scene as an in-run overlay (InRun) so the live run is never reset.
/// </summary>
public partial class LoadoutScreen : Control
{
    private const int MenuUnlockedSlots = 2;
    private const int TotalSlots = 5;

    private static readonly Color SlotAColor = RetrowaveTheme.Cyan;
    private static readonly Color SlotBColor = RetrowaveTheme.Orange;
    private static readonly Color SlotCColor = RetrowaveTheme.Teal;
    private static readonly Color SlotDColor = RetrowaveTheme.Purple;
    private static readonly Color SlotEColor = RetrowaveTheme.Pink;
    private static readonly Color UnassignedAccent = RetrowaveTheme.Dim;
    private static readonly Color TextColor = RetrowaveTheme.Chrome;
    private static readonly Color Muted = RetrowaveTheme.Muted;
    private static readonly Color Dim = RetrowaveTheme.Dim;
    private static readonly Color CardBase = RetrowaveTheme.Panel;
    private static readonly Color Cyan = RetrowaveTheme.Cyan;
    private static readonly Color Amber = RetrowaveTheme.Orange;

    private sealed class SlotCardModel
    {
        public required int Index;
        public required WeaponSlotCard View;
        public WeaponKind Weapon = WeaponKind.MachineGun;
        public int Instrument;
        public string InstrumentName = "";
        public int Instrument2;
        public string Instrument2Name = "";
        public bool Unlocked = true;
    }

    private sealed class InstrumentInfo
    {
        public int Index;
        public string Name = "";
        public int Plays;
        public float Coverage;
        public float FirstSeconds = -1f;
        public float MaxGapSeconds;

        public string Display => string.IsNullOrWhiteSpace(Name) ? $"sample {Index}" : Name.Trim();
        public string ShortDisplay => Display.Length > 26 ? Display[..26] : Display;
    }

    private readonly List<TrackEntry> _tracks = new();
    private readonly List<InstrumentInfo> _instruments = new();
    private readonly List<SlotCardModel> _cards = new();
    private TrackerPlayer? _player;
    private TrackerNoteSource? _source;
    private TrackerSong? _song;

    private TrackSearchBar _trackBar = null!;
    private TransportBar _transport = null!;
    private InstrumentRibbonList _ribbons = null!;
    private HBoxContainer _slotStrip = null!;
    private Label _slotsHint = null!;
    private Label _instrumentCount = null!;
    private Label _validation = null!;
    private Label _detailKicker = null!;
    private Label _detailTitle = null!;
    private Label _detailBody = null!;
    private Label _detailStats = null!;
    private Label _detailTrigger = null!;
    private Label _inRunStatus = null!;
    private Button _launch = null!;
    private Button _auto = null!;
    private Button _close = null!;
    private RetroSwitch _audibleOnly = null!;
    private HSlider _zoom = null!;
    private PopupMenu _instrumentMenu = null!;
    private FileDialog? _folderDialog;

    private int _trackIndex;
    private bool _updatingTrack;
    private int _auditionInstrument;
    private int _selectedSlot;
    private int _pickSlot;
    private int _pickChannel;
    private bool _smokeQuit;
    private bool _smokeLaunch;
    private string _trackPath = "";

    // Set before AddChild by Playground for the in-run overlay.
    public bool InRun { get; set; }
    public TrackerSong? InRunSong { get; set; }
    public TrackerPlayer? InRunPlayer { get; set; }
    public IReadOnlyList<LoadoutSlotConfig> InRunSlots { get; set; } = Array.Empty<LoadoutSlotConfig>();
    public Action<IReadOnlyList<LoadoutSlotConfig>>? Applied;
    public Action? Closed;

    public override void _Ready()
    {
        GameSettings.Load();
        Loc.Load();
        Loc.SetLanguage(GameSettings.Language);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        BuildLayout();

        if (InRun)
        {
            ConfigureInRun();
            return;
        }

        CreatePlayer();
        _transport.Configure(_player);

        _tracks.AddRange(TrackLibrary.Discover());
        if (_tracks.Count == 0)
        {
            _validation.Text = Loc.T("loadout.noModules");
            return;
        }

        _trackBar.SetTracks(_tracks, 0);
        int requestedTrack = 0;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            const string prefix = "--track=";
            if (!arg.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (int.TryParse(arg.AsSpan(prefix.Length), out int requested) &&
                requested > 0 && requested < _tracks.Count)
            {
                requestedTrack = requested;
            }
        }

        BuildSlotCards(MenuUnlockedSlots);
        SelectTrack(requestedTrack);

        bool smoke = Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke") >= 0;
        if (smoke && _player is not null && _song is not null)
        {
            double target = _song.LengthSeconds * 0.5;
            _player.SeekToSeconds(target);
            double achieved = _player.PlaybackSeconds;
            GD.Print($"Loadout seek smoke: target {target:F2}s, achieved {achieved:F2}s, " +
                     $"row {_song.RowStartSeconds.Length}");
            if (Math.Abs(achieved - target) > 1.0)
            {
                GD.PushError("Loadout seek smoke: seek did not land within 1 s");
                GetTree().Quit(1);
                return;
            }
        }

        if (smoke)
        {
            int matches = _trackBar.MatchCount("Foregone");
            int external = 0;
            string? externalDir = null;
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--tracks-dir=", StringComparison.Ordinal))
                    externalDir = arg["--tracks-dir=".Length..];
            }
            foreach (TrackEntry track in _tracks)
                if (!track.Path.StartsWith("res://", StringComparison.Ordinal))
                    external++;
            bool externalOk = externalDir is null
                || _tracks.Exists(track => track.Path.StartsWith(externalDir,
                    StringComparison.OrdinalIgnoreCase));
            int beforeLocked = _cards.Count > 2 ? _cards[2].Instrument : 0;
            if (_cards.Count > 2 && _instruments.Count > 0)
                AssignInstrument(2, _instruments[0].Index);
            bool lockedRejected = _cards.Count > 2 && _cards[2].Instrument == beforeLocked;
            bool detailOk = _detailBody.Text.Length > 0;

            bool dropped = false;
            if (_cards.Count > 0 && _instruments.Count > 0)
            {
                int target = _instruments.Count > 1 ? _instruments[1].Index : _instruments[0].Index;
                var data = new Godot.Collections.Dictionary { { "instrument", target } };
                dropped = _cards[0].View.TryDropInstrument(data)
                    && _cards[0].Instrument == target;
            }

            bool secondDropped = false;
            if (_cards.Count > 1 && _instruments.Count > 0)
            {
                int target = _instruments[^1].Index;
                var data = new Godot.Collections.Dictionary { { "instrument", target } };
                secondDropped = _cards[1].View.TryDropInstrument(data)
                    && _cards[1].Instrument == target;
            }

            bool alternateDropped = false;
            if (_cards.Count > 0 && _instruments.Count > 2)
            {
                int target = _instruments[^2].Index;
                var data = new Godot.Collections.Dictionary { { "instrument", target } };
                alternateDropped = _cards[0].View.TryDropAlternate(data)
                    && _cards[0].Instrument2 == target;
            }

            float zoomBefore = _ribbons.Zoom01;
            _ribbons.AdjustZoom(1);
            bool zoomOk = _ribbons.Zoom01 > zoomBefore
                && Mathf.Abs((float)_zoom.Value - _ribbons.Zoom01) < 0.001f;
            _ribbons.AdjustZoom(-1);

            // The slider must also drive the ribbon.
            _zoom.Value = 0.5;
            zoomOk &= Mathf.Abs(_ribbons.Zoom01 - 0.5f) < 0.001f;
            _zoom.Value = 0;

            bool badgesOk = _cards.Count > 1
                && _cards[0].Instrument != _cards[1].Instrument
                && _ribbons.SlotFor(_cards[0].Instrument) == 1
                && _ribbons.SlotFor(_cards[1].Instrument) == 2;

            bool dropPassthrough = _cards.Count > 1 && _cards[1].View.WeaponPickerPassesDrops;
            bool fiveSlots = _cards.Count == TotalSlots;

            bool pickerOk = false;
            if (_cards.Count > 1)
            {
                ShowInstrumentPicker(1);
                pickerOk = _instrumentMenu.ItemCount == _instruments.Count;
                _instrumentMenu.Hide();
            }

            bool altPickerOk = false;
            if (_cards.Count > 1)
            {
                ShowInstrumentPicker(1, 1);
                // The alternate picker adds a "clear" row.
                altPickerOk = _instrumentMenu.ItemCount == _instruments.Count + 1;
                _instrumentMenu.Hide();
            }

            bool cannonListed = _cards.Count > 0 && _cards[0].View.WeaponOptionCount >= 4;

            bool externalPlayable = true;
            if (external > 0)
            {
                int externalIndex = _tracks.FindIndex(track =>
                    !track.Path.StartsWith("res://", StringComparison.Ordinal));
                externalPlayable = externalIndex >= 0;
                if (externalPlayable)
                {
                    SelectTrack(externalIndex);
                    externalPlayable = _song is not null && _player is not null
                        && _player.Song == _song && _player.SongLength > 0;
                }
            }
            externalOk &= externalPlayable;

            AutoSuggest();

            var suggested = new List<int>();
            var suggestedAlt = new List<int>();
            var allBindings = new HashSet<int>();
            bool uniqueOk = true;
            foreach (SlotCardModel card in _cards)
            {
                if (!card.Unlocked) continue;
                if (card.Instrument > 0)
                {
                    suggested.Add(card.Instrument);
                    if (!allBindings.Add(card.Instrument)) uniqueOk = false;
                }
                if (card.Instrument2 > 0)
                {
                    suggestedAlt.Add(card.Instrument2);
                    if (!allBindings.Add(card.Instrument2)) uniqueOk = false;
                }
            }
            int unlockedCards = 0;
            foreach (SlotCardModel card in _cards)
                if (card.Unlocked) unlockedCards++;
            var allSuggested = new List<int>(suggested);
            allSuggested.AddRange(suggestedAlt);
            float suggestedCoverage = _song is not null
                ? TrackTimeline.Coverage(_song, allSuggested)
                : 0f;
            bool suggestWeapons = _cards.Count >= 2
                && _cards[0].Weapon == WeaponKind.MachineGun
                && _cards[1].Weapon == WeaponKind.Cannon;
            bool suggestOk = suggested.Count == unlockedCards
                && suggestedAlt.Count == unlockedCards
                && uniqueOk
                && suggestedCoverage >= 0.4f && suggestWeapons;

            if (matches < 1 || matches >= _tracks.Count || _ribbons.RowCount == 0
                || !detailOk || !dropped || !secondDropped || !alternateDropped
                || !badgesOk || !fiveSlots || !dropPassthrough || !pickerOk
                || !altPickerOk || !zoomOk || !cannonListed || !lockedRejected
                || !externalOk || !suggestOk)
            {
                GD.PushError($"Loadout smoke failed: search={matches}, rows={_ribbons.RowCount}, " +
                             $"detail={detailOk}, dropped={dropped}/{secondDropped}/{alternateDropped}, " +
                             $"badges={badgesOk}, fiveSlots={fiveSlots}, " +
                             $"passthrough={dropPassthrough}, cannon={cannonListed}, " +
                             $"picker={pickerOk}/{altPickerOk}, zoom={zoomOk}, external={externalOk}, " +
                             $"lockedRejected={lockedRejected}, suggest={suggestOk} " +
                             $"({suggested.Count}+{suggestedAlt.Count}/{unlockedCards}, unique={uniqueOk}, " +
                             $"coverage {suggestedCoverage:P0}, weapons={suggestWeapons})");
                GetTree().Quit(1);
                return;
            }

            GD.Print($"Loadout smoke: {_tracks.Count} track(s), {external} external, " +
                     $"externalPlayable={(external > 0 ? externalPlayable.ToString() : "n/a")}, " +
                     $"{_instruments.Count} instruments, " +
                     $"{_cards.Count} slot cards, {_ribbons.RowCount} ribbon rows, " +
                     $"search(Foregone)={matches}, detail={_detailBody.Text.Length} chars, " +
                     $"drop={dropped}/{secondDropped}/{alternateDropped}, badges={badgesOk}, " +
                     $"passthrough={dropPassthrough}, cannon={cannonListed}, " +
                     $"picker={pickerOk}/{altPickerOk}, zoom={zoomOk}, " +
                     $"suggest={suggested.Count}+{suggestedAlt.Count}/{unlockedCards}" +
                     $"@{suggestedCoverage:P0} unique={uniqueOk} " +
                     $"weapons={suggestWeapons}, " +
                     $"timeline {_song?.TimelineBuckets ?? 0} buckets/" +
                     $"{_song?.RowStartSeconds.Length ?? 0} rows, validation='{_validation.Text}'");
            _smokeQuit = true;
        }

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke-launch") >= 0)
        {
            GD.Print("Loadout smoke-launch: launching with the auto-suggested loadout.");
            _smokeLaunch = true;
        }
    }

    public override void _Process(double delta)
    {
        if (_smokeLaunch)
        {
            _smokeLaunch = false;
            Launch();
            return;
        }

        if (_smokeQuit)
        {
            _smokeQuit = false;
            GetTree().Quit();
            return;
        }

        if (_player is not null)
            _ribbons.SetPlayhead(_player.PlaybackSeconds, _player.IsSongPlaying);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (!InRun)
        {
            switch (key.Keycode)
            {
                case Key.Slash:
                    _trackBar.FocusSearch();
                    AcceptEvent();
                    return;
                case Key.Space:
                    _transport.TogglePlayback();
                    AcceptEvent();
                    return;
                case Key.Equal:
                case Key.KpAdd:
                    AdjustZoom(1);
                    AcceptEvent();
                    return;
                case Key.Minus:
                case Key.KpSubtract:
                    AdjustZoom(-1);
                    AcceptEvent();
                    return;
            }
        }

        bool closeFromRun = InRun && ControlBindings.Matches(key, ControlAction.Loadout);
        if (key.Keycode != Key.Escape && !closeFromRun) return;

        if (InRun)
        {
            CloseOverlay();
            AcceptEvent();
        }
        else if (key.Keycode == Key.Escape)
        {
            GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
        }
    }

    private void AdjustZoom(int direction) => _ribbons.AdjustZoom(direction);

    public override void _ExitTree()
    {
        _source?.Detach();
    }

    // ---------------------------------------------------------------- layout

    private void BuildLayout()
    {
        Theme = RetrowaveTheme.CreateControlTheme();

        var background = new RetrowaveBackdrop
        {
            Name = "RetrowaveBackdrop",
            ShowSun = false,
        };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var dim = new ColorRect { Color = new Color(RetrowaveTheme.Void, 0.6f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        dim.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(dim);

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        AddChild(margin);

        var root = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        root.AddThemeConstantOverride("separation", 6);
        margin.AddChild(root);

        // Header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 10);
        root.AddChild(header);

        var titleColumn = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleColumn.AddThemeConstantOverride("separation", 0);
        header.AddChild(titleColumn);

        var title = new Label { Text = "ROSINANTE" };
        RetrowaveTheme.StyleTitle(title, 23);
        titleColumn.AddChild(title);

        var subtitle = new Label
        {
            Text = Loc.T(InRun ? "loadout.subtitlePaused" : "loadout.subtitle"),
        };
        subtitle.AddThemeFontSizeOverride("font_size", 10);
        subtitle.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        titleColumn.AddChild(subtitle);

        _inRunStatus = new Label
        {
            Text = InRun ? Loc.T("loadout.runPaused") : "",
            VerticalAlignment = VerticalAlignment.Center,
            Visible = InRun,
        };
        _inRunStatus.AddThemeFontSizeOverride("font_size", 11);
        _inRunStatus.AddThemeColorOverride("font_color", Amber);
        header.AddChild(_inRunStatus);

        if (!InRun)
        {
            var menu = MakeButton(Loc.T("loadout.menu"), new Vector2(90, 32));
            menu.Pressed += () => GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
            header.AddChild(menu);
        }

        // Track + transport
        var trackRow = new HBoxContainer();
        trackRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(trackRow);

        _trackBar = new TrackSearchBar
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _trackBar.TrackSelected += SelectTrack;
        trackRow.AddChild(_trackBar);

        _transport = new TransportBar();
        trackRow.AddChild(_transport);

        if (!InRun)
        {
            Button folder = MakeButton(Loc.T("loadout.tracksFolder"), new Vector2(160, 34));
            folder.AddThemeFontSizeOverride("font_size", 12);
            folder.TooltipText = Loc.T("loadout.tracksFolderTooltip");
            folder.Pressed += OpenTracksFolderDialog;
            trackRow.AddChild(folder);
        }

        // Instruments header
        var instrumentHeader = new HBoxContainer();
        instrumentHeader.AddThemeConstantOverride("separation", 8);
        root.AddChild(instrumentHeader);

        var instrumentsLabel = new Label { Text = Loc.T("loadout.instrumentsHeader") };
        instrumentsLabel.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        instrumentsLabel.AddThemeFontSizeOverride("font_size", 11);
        instrumentsLabel.AddThemeColorOverride("font_color", Muted);
        instrumentHeader.AddChild(instrumentsLabel);

        _instrumentCount = new Label { Text = "" };
        _instrumentCount.AddThemeFontSizeOverride("font_size", 10);
        _instrumentCount.AddThemeColorOverride("font_color", Dim);
        instrumentHeader.AddChild(_instrumentCount);

        var dragHint = new Label { Text = "  " + Loc.T("loadout.dragHint") };
        dragHint.AddThemeFontSizeOverride("font_size", 10);
        dragHint.AddThemeColorOverride("font_color", Dim);
        instrumentHeader.AddChild(dragHint);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        instrumentHeader.AddChild(spacer);

        var zoomLabel = new Label { Text = Loc.T("loadout.zoom") };
        zoomLabel.AddThemeFontSizeOverride("font_size", 9);
        zoomLabel.AddThemeColorOverride("font_color", Dim);
        instrumentHeader.AddChild(zoomLabel);

        _zoom = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            Value = 0,
            CustomMinimumSize = new Vector2(150, 24),
            TooltipText = Loc.T("loadout.zoom.tooltip"),
        };
        _zoom.AddThemeStyleboxOverride("slider", new StyleBoxFlat
        {
            BgColor = new Color(RetrowaveTheme.Cyan, 0.16f),
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        });
        _zoom.AddThemeStyleboxOverride("grabber_area", new StyleBoxFlat
        {
            BgColor = new Color(RetrowaveTheme.Cyan, 0.75f),
        });
        _zoom.AddThemeStyleboxOverride("grabber_area_highlight", new StyleBoxFlat
        {
            BgColor = RetrowaveTheme.Pink,
        });
        _zoom.ValueChanged += value => _ribbons.SetZoom((float)value);
        instrumentHeader.AddChild(_zoom);

        _audibleOnly = new RetroSwitch
        {
            Text = Loc.T("loadout.audible"),
            ButtonPressed = true,
        };
        _audibleOnly.Toggled += _ => RefreshInstruments();
        instrumentHeader.AddChild(_audibleOnly);

        _ribbons = new InstrumentRibbonList();
        _ribbons.InstrumentSelected += SelectInstrument;
        _ribbons.SeekRequested += seconds => _player?.SeekToSeconds(seconds);
        _ribbons.SlotBadgePressed += (instrument, slot, alternate) =>
            AssignInstrument(slot - 1, alternate ? 1 : 0, instrument);
        _ribbons.ZoomChanged += zoom =>
        {
            if (Mathf.Abs((float)_zoom.Value - zoom) > 0.001f)
                _zoom.Value = zoom;
        };
        _ribbons.SetZoom((float)_zoom.Value);
        root.AddChild(_ribbons);

        _instrumentMenu = new PopupMenu();
        _instrumentMenu.AddThemeStyleboxOverride("panel", RetrowaveTheme.PanelStyle(
            new Color(RetrowaveTheme.Cyan, 0.5f), 0.97f, 1, 6));
        _instrumentMenu.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _instrumentMenu.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Void);
        _instrumentMenu.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = RetrowaveTheme.Cyan,
        });
        _instrumentMenu.IdPressed += id =>
            AssignInstrument(_pickSlot, _pickChannel, (int)id);
        AddChild(_instrumentMenu);

        // Slots
        var slotsHeader = new HBoxContainer();
        slotsHeader.AddThemeConstantOverride("separation", 8);
        root.AddChild(slotsHeader);

        var slotsLabel = new Label { Text = Loc.T("loadout.slots") };
        slotsLabel.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        slotsLabel.AddThemeFontSizeOverride("font_size", 11);
        slotsLabel.AddThemeColorOverride("font_color", Muted);
        slotsHeader.AddChild(slotsLabel);

        _slotsHint = new Label
        {
            Text = Loc.T(InRun ? "loadout.slotsOwned" : "loadout.slotsUnlocked",
                InRun ? 0 : MenuUnlockedSlots, TotalSlots),
        };
        _slotsHint.AddThemeFontSizeOverride("font_size", 10);
        _slotsHint.AddThemeColorOverride("font_color", Dim);
        slotsHeader.AddChild(_slotsHint);

        _slotStrip = new HBoxContainer();
        _slotStrip.AddThemeConstantOverride("separation", 8);
        root.AddChild(_slotStrip);

        // Weapon detail
        var detailPanel = new PanelContainer { CustomMinimumSize = new Vector2(0, 96) };
        var detailStyle = new StyleBoxFlat
        {
            BgColor = CardBase,
            BorderColor = new Color(RetrowaveTheme.Magenta, 0.45f),
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12,
            ContentMarginTop = 7,
            ContentMarginRight = 10,
            ContentMarginBottom = 7,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7,
            CornerRadiusBottomRight = 7,
        };
        detailPanel.AddThemeStyleboxOverride("panel", detailStyle);
        root.AddChild(detailPanel);

        var detailColumn = new VBoxContainer();
        detailColumn.AddThemeConstantOverride("separation", 2);
        detailPanel.AddChild(detailColumn);

        _detailKicker = new Label { Text = Loc.T("loadout.weaponDetail") };
        _detailKicker.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        _detailKicker.AddThemeFontSizeOverride("font_size", 9);
        _detailKicker.AddThemeColorOverride("font_color", Cyan);
        detailColumn.AddChild(_detailKicker);

        _detailTitle = new Label { Text = "" };
        _detailTitle.AddThemeFontSizeOverride("font_size", 14);
        _detailTitle.AddThemeColorOverride("font_color", TextColor);
        detailColumn.AddChild(_detailTitle);

        _detailBody = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.Word };
        _detailBody.AddThemeFontSizeOverride("font_size", 10);
        _detailBody.AddThemeColorOverride("font_color",
            new Color(RetrowaveTheme.Chrome, 0.86f));
        detailColumn.AddChild(_detailBody);

        var detailBottom = new HBoxContainer();
        detailBottom.AddThemeConstantOverride("separation", 12);
        detailColumn.AddChild(detailBottom);

        _detailStats = new Label { Text = "", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detailStats.AddThemeFontSizeOverride("font_size", 9);
        _detailStats.AddThemeColorOverride("font_color", Muted);
        detailBottom.AddChild(_detailStats);

        _detailTrigger = new Label { Text = "" };
        _detailTrigger.AddThemeFontSizeOverride("font_size", 9);
        _detailTrigger.AddThemeColorOverride("font_color", Cyan);
        detailBottom.AddChild(_detailTrigger);

        // Footer
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);

        _validation = new Label
        {
            Text = "",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.Word,
        };
        _validation.AddThemeFontSizeOverride("font_size", 11);
        _validation.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        footer.AddChild(_validation);

        _auto = MakeButton(Loc.T("loadout.autosuggest"), new Vector2(150, 38));
        _auto.Pressed += AutoSuggest;
        footer.AddChild(_auto);

        _close = MakeButton(Loc.T("loadout.close"), new Vector2(100, 38));
        _close.Pressed += CloseOverlay;
        _close.Visible = InRun;
        footer.AddChild(_close);

        _launch = MakeButton(InRun ? Loc.T("loadout.apply") : Loc.T("loadout.launch"),
            new Vector2(140, 40));
        _launch.AddThemeFontSizeOverride("font_size", InRun ? 14 : 18);
        _launch.Pressed += Launch;
        footer.AddChild(_launch);

        var hint = new Label
        {
            Text = Loc.T(InRun ? "loadout.inRunHint" : "loadout.hint"),
        };
        hint.AddThemeFontSizeOverride("font_size", 9);
        hint.AddThemeColorOverride("font_color", Dim);
        root.AddChild(hint);
    }

    private void BuildSlotCards(int unlocked)
    {
        foreach (Node child in _slotStrip.GetChildren()) child.QueueFree();
        _cards.Clear();

        int count = InRun ? unlocked : TotalSlots;
        for (int i = 0; i < count; i++)
        {
            var card = new WeaponSlotCard
            {
                SizeFlagsHorizontal = InRun ? SizeFlags.ShrinkBegin : SizeFlags.ExpandFill,
            };
            _slotStrip.AddChild(card);

            int index = i;
            bool isUnlocked = i < unlocked;
            card.Selected += SelectSlot;
            card.WeaponChanged += (slot, weapon) =>
            {
                if (slot < _cards.Count)
                {
                    _cards[slot].Weapon = weapon;
                    RefreshDetail();
                }
            };
            card.InstrumentDropped += (slot, channel, instrument) =>
                AssignInstrument(slot, channel, instrument);
            card.InstrumentPickRequested += (slot, channel) =>
                ShowInstrumentPicker(slot, channel);

            _cards.Add(new SlotCardModel
            {
                Index = index,
                View = card,
                Unlocked = isUnlocked,
            });
        }

        if (!InRun)
        {
            // Keep the two locked menu cards for progression context.
            for (int i = _cards.Count; i < TotalSlots; i++)
            {
                var card = new WeaponSlotCard { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                _slotStrip.AddChild(card);
                _cards.Add(new SlotCardModel
                {
                    Index = i,
                    View = card,
                    Unlocked = false,
                });
            }
        }

        _slotsHint.Text = InRun
            ? Loc.T("loadout.slotsOwned", _cards.Count)
            : Loc.T("loadout.slotsUnlocked", MenuUnlockedSlots, TotalSlots);
    }

    // ---------------------------------------------------------------- player

    private void CreatePlayer()
    {
        _player = new TrackerPlayer
        {
            Name = "Preview",
            Loop = true,
            BufferLength = 0.08f,
            VolumeDb = -10f,
        };
        AddChild(_player);

        _source = new TrackerNoteSource(_player);
        _source.NoteOn += OnPreviewNote;
    }

    private void OnPreviewNote(NoteEvent note)
    {
        _ribbons.Flash(note.InstrumentIndex);
    }

    // ---------------------------------------------------------------- tracks

    private void SelectTrack(int index)
    {
        if (_updatingTrack) return;
        if (_tracks.Count == 0 || _player is null) return;

        _updatingTrack = true;
        _trackIndex = Math.Clamp(index, 0, _tracks.Count - 1);
        TrackEntry track = _tracks[_trackIndex];
        _trackPath = track.Path;
        _song = track.Song;

        _player.Song = track.Song;
        if (!_player.Load(track.Song))
        {
            GD.PushError($"Loadout: could not load '{track.Path}'.");
            _updatingTrack = false;
            return;
        }

        _player.PlaySong();
        _trackBar.SelectTrack(_trackIndex);

        RefreshInstruments();

        if (RunConfig.HasCustomLoadout && RunConfig.TrackPath == track.Path && TryRestoreLoadout())
        {
            // Returning from a run: keep the player's choices.
        }
        else
        {
            AutoSuggest();
        }

        UpdateValidation();
        SelectSlot(_selectedSlot);
        _updatingTrack = false;
    }

    private void OpenTracksFolderDialog()
    {
        if (_folderDialog is null)
        {
            _folderDialog = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenDir,
                Access = FileDialog.AccessEnum.Filesystem,
                Title = Loc.T("loadout.tracksFolder"),
                UseNativeDialog = true,
            };
            _folderDialog.DirSelected += path =>
            {
                GameSettings.TracksFolder = path;
                GameSettings.Save();
                ReloadTracks(_trackPath);
            };
            AddChild(_folderDialog);
        }

        string start = string.IsNullOrWhiteSpace(GameSettings.TracksFolder)
            ? ProjectSettings.GlobalizePath(TrackLibrary.UserFolder)
            : GameSettings.TracksFolder;
        if (DirAccess.DirExistsAbsolute(ProjectSettings.GlobalizePath(start)))
            _folderDialog.CurrentDir = start;

        _folderDialog.PopupCentered(new Vector2I(920, 560));
    }

    private void ReloadTracks(string? preferredPath)
    {
        _tracks.Clear();
        _tracks.AddRange(TrackLibrary.Discover());

        if (_tracks.Count == 0)
        {
            _trackBar.SetTracks(_tracks, 0);
            _validation.Text = Loc.T("loadout.noModules");
            return;
        }

        int index = 0;
        if (!string.IsNullOrEmpty(preferredPath))
        {
            int found = _tracks.FindIndex(track =>
                string.Equals(track.Path, preferredPath, StringComparison.OrdinalIgnoreCase));
            if (found >= 0) index = found;
        }

        _trackBar.SetTracks(_tracks, index);
        bool sameTrack = string.Equals(_tracks[index].Path, _trackPath,
            StringComparison.OrdinalIgnoreCase);
        _trackIndex = index;

        if (!sameTrack)
            SelectTrack(index);
    }

    private void ConfigureInRun()
    {
        _song = InRunSong;
        _player = InRunPlayer;
        _trackPath = "";

        if (_song is null || _player is null)
        {
            GD.PushError("Loadout: in-run overlay needs a song and player.");
            return;
        }

        _trackBar.SetInRun(true, _song.ModuleTitle, _song.Format, _player.PlaybackSeconds);
        _transport.SetInRun(true);

        BuildSlotCards(InRunSlots.Count);
        for (int i = 0; i < _cards.Count && i < InRunSlots.Count; i++)
        {
            _cards[i].Weapon = InRunSlots[i].Weapon;
            _cards[i].Instrument = InRunSlots[i].InstrumentIndex;
            _cards[i].InstrumentName = InRunSlots[i].InstrumentName;
            _cards[i].Instrument2 = InRunSlots[i].Instrument2Index;
            _cards[i].Instrument2Name = InRunSlots[i].Instrument2Name;
        }

        RefreshInstruments();
        _selectedSlot = _cards.Count > 0 ? 0 : -1;
        SelectSlot(_selectedSlot);
        UpdateValidation();

        GD.Print($"Loadout in-run: {_cards.Count} owned slot(s), track '{_song.ModuleTitle}', " +
                 $"position {_player.PlaybackSeconds:F1}s");
    }

    private bool TryRestoreLoadout()
    {
        var saved = RunConfig.Loadout;
        if (saved.Count == 0) return false;

        int restored = 0;
        for (int i = 0; i < _cards.Count && i < saved.Count; i++)
        {
            SlotCardModel card = _cards[i];
            if (!card.Unlocked) continue;
            card.Weapon = saved[i].Weapon;
            card.Instrument = saved[i].InstrumentIndex;
            card.InstrumentName = saved[i].InstrumentName;
            restored++;
        }

        RefreshInstruments();
        return restored > 0;
    }

    // ---------------------------------------------------------------- instruments

    private void RefreshInstruments()
    {
        if (_player is null) return;

        _instruments.Clear();
        foreach (var entry in _player.GetInstrumentPlayCounts())
        {
            var info = new InstrumentInfo
            {
                Index = entry["index"].AsInt32(),
                Name = entry["name"].AsString(),
                Plays = entry["count"].AsInt32(),
            };

            if (_song is not null)
            {
                info.Coverage = TrackTimeline.Coverage(_song, info.Index);
                info.FirstSeconds = TrackTimeline.FirstPlay(_song, info.Index);
                info.MaxGapSeconds = TrackTimeline.MaxGap(_song, info.Index);
            }

            _instruments.Add(info);
        }

        _instruments.Sort(static (a, b) =>
        {
            int byCoverage = b.Coverage.CompareTo(a.Coverage);
            if (byCoverage != 0) return byCoverage;
            int byPlays = b.Plays.CompareTo(a.Plays);
            return byPlays != 0 ? byPlays : a.Index.CompareTo(b.Index);
        });

        if (_audibleOnly.ButtonPressed)
            _instruments.RemoveAll(i => i.Plays <= 0);

        _instrumentCount.Text = Loc.T("loadout.instrumentCount", _instruments.Count,
            _song?.SampleCount ?? 0);
        if (_instruments.Count > 0)
        {
            int selected = _instruments.Exists(i =>
                    i.Index == _auditionInstrument && i.Coverage > 0f)
                ? _auditionInstrument
                : _instruments[0].Index;
            _auditionInstrument = selected;
        }

        RefreshRibbonRows();
        UpdateSlotCards();
    }

    private void RefreshRibbonRows()
    {
        var rows = new List<RibbonInstrument>(_instruments.Count);
        foreach (InstrumentInfo info in _instruments)
        {
            int card = SlotForInstrument(info.Index); // -1 = unassigned, 0-based card
            bool secondary = false;
            if (card < 0)
            {
                card = SlotForInstrumentAlternate(info.Index);
                secondary = card >= 0;
            }

            rows.Add(new RibbonInstrument
            {
                Index = info.Index,
                Name = info.Display,
                Plays = info.Plays,
                FirstSeconds = info.FirstSeconds,
                Slot = card >= 0 ? card + 1 : 0,
                Secondary = secondary,
                Accent = card >= 0 ? SlotColor(card) : UnassignedAccent,
                Selected = info.Index == _auditionInstrument,
            });
        }

        _ribbons.Configure(_song, rows, _auditionInstrument, canSeek: !InRun);
        _ribbons.SetZoom((float)_zoom.Value);
    }

    private void SelectInstrument(int index)
    {
        _auditionInstrument = index;
        int slot = SlotForInstrument(index);
        if (slot < 0) slot = SlotForInstrumentAlternate(index);
        if (slot >= 0)
        {
            _selectedSlot = slot;
            UpdateSlotCards();
            RefreshDetail();
        }
        RefreshRibbonRows();
        _ribbons.SetSelection(index);
        UpdateValidation();
    }

    // ---------------------------------------------------------------- slots

    private int SlotForInstrument(int instrument)
    {
        for (int i = 0; i < _cards.Count; i++)
            if (_cards[i].Unlocked && _cards[i].Instrument == instrument)
                return i;
        return -1;
    }

    private int SlotForInstrumentAlternate(int instrument)
    {
        for (int i = 0; i < _cards.Count; i++)
            if (_cards[i].Unlocked && _cards[i].Instrument2 == instrument)
                return i;
        return -1;
    }

    private void SelectSlot(int slot)
    {
        if (slot < 0 || slot >= _cards.Count || !_cards[slot].Unlocked) return;
        _selectedSlot = slot;
        int instrument = _cards[slot].Instrument;
        if (instrument > 0)
        {
            _auditionInstrument = instrument;
            RefreshRibbonRows();
            _ribbons.SetSelection(instrument);
        }
        UpdateSlotCards();
        RefreshDetail();
        UpdateValidation();
    }

    private void AssignInstrument(int slot, int instrument)
        => AssignInstrument(slot, 0, instrument);

    private void AssignInstrument(int slot, int channel, int instrument)
    {
        if (slot < 0 || slot >= _cards.Count || !_cards[slot].Unlocked) return;
        if (channel is < 0 or > 1) return;

        SlotCardModel card = _cards[slot];

        if (instrument <= 0)
        {
            if (channel == 1)
            {
                card.Instrument2 = 0;
                card.Instrument2Name = "";
                RefreshRibbonRows();
                UpdateSlotCards();
                RefreshDetail();
                UpdateValidation();
            }
            return;
        }

        // Keep bindings unique: an instrument appears at most once in the loadout.
        for (int i = 0; i < _cards.Count; i++)
        {
            SlotCardModel other = _cards[i];
            if (i == slot && channel == 0 && other.Instrument2 == instrument)
            {
                // Moving B into A keeps both bindings instead of dropping A.
                other.Instrument2 = other.Instrument;
                other.Instrument2Name = other.InstrumentName;
            }
            else if (i == slot && channel == 1 && other.Instrument == instrument)
            {
                other.Instrument = other.Instrument2;
                other.InstrumentName = other.Instrument2Name;
                other.Instrument2 = 0;
                other.Instrument2Name = "";
            }

            if (other.Instrument == instrument)
            {
                other.Instrument = 0;
                other.InstrumentName = "";
            }
            if (other.Instrument2 == instrument)
            {
                other.Instrument2 = 0;
                other.Instrument2Name = "";
            }
        }

        if (channel == 0)
        {
            card.Instrument = instrument;
            card.InstrumentName = NameFor(instrument);
        }
        else
        {
            card.Instrument2 = instrument;
            card.Instrument2Name = NameFor(instrument);
        }

        _selectedSlot = slot;
        _auditionInstrument = instrument;
        RefreshRibbonRows();
        _ribbons.SetSelection(instrument);
        UpdateSlotCards();
        RefreshDetail();
        UpdateValidation();
    }

    /// <summary>
    /// Click fallback for binding: a chip on a slot card opens a picker with every
    /// audible instrument. B additionally offers a clear entry.
    /// </summary>
    private void ShowInstrumentPicker(int slot) => ShowInstrumentPicker(slot, 0);

    private void ShowInstrumentPicker(int slot, int channel)
    {
        if (slot < 0 || slot >= _cards.Count || !_cards[slot].Unlocked) return;
        if (_instruments.Count == 0) return;

        _pickSlot = slot;
        _pickChannel = channel;
        _selectedSlot = slot;
        UpdateSlotCards();
        RefreshDetail();

        _instrumentMenu.Clear();
        int current = channel == 0 ? _cards[slot].Instrument : _cards[slot].Instrument2;
        if (channel == 1)
            _instrumentMenu.AddItem(Loc.T("loadout.altNone"), 0);

        foreach (InstrumentInfo info in _instruments)
        {
            int item = _instrumentMenu.ItemCount;
            _instrumentMenu.AddRadioCheckItem($"{info.Display}  ·  {info.Plays}×", info.Index);
            if (info.Index == current)
                _instrumentMenu.SetItemChecked(item, true);
        }

        int width = 360;
        int height = Math.Min(340, 20 + _instrumentMenu.ItemCount * 24);
        Vector2 card = _cards[slot].View.GlobalPosition;
        Rect2 visible = GetViewport().GetVisibleRect();
        int x = Mathf.RoundToInt(card.X);
        int y = Mathf.RoundToInt(card.Y + _cards[slot].View.Size.Y + 4f);
        if (y + height > visible.End.Y)
            y = Mathf.RoundToInt(Math.Max(visible.Position.Y, card.Y - height - 4f));
        if (x + width > visible.End.X)
            x = Mathf.RoundToInt(Math.Max(visible.Position.X, visible.End.X - width));

        _instrumentMenu.Position = new Vector2I(x, y);
        _instrumentMenu.Size = new Vector2I(width, height);
        _instrumentMenu.Popup();
    }

    private void UpdateSlotCards()
    {
        for (int i = 0; i < _cards.Count; i++)
        {
            SlotCardModel card = _cards[i];
            card.View.Configure(
                i,
                SlotColor(i),
                card.Unlocked,
                card.Weapon,
                card.InstrumentName,
                PlaysFor(card.Instrument),
                card.Instrument2Name,
                PlaysFor(card.Instrument2),
                i == _selectedSlot);
        }
    }

    private void RefreshDetail()
    {
        if (_selectedSlot < 0 || _selectedSlot >= _cards.Count)
        {
            _detailTitle.Text = Loc.T("loadout.selectSlot");
            _detailBody.Text = "";
            _detailStats.Text = "";
            _detailTrigger.Text = "";
            return;
        }

        SlotCardModel card = _cards[_selectedSlot];
        if (!card.Unlocked)
        {
            _detailTitle.Text = Loc.T("loadout.slotLocked");
            _detailBody.Text = Loc.T("loadout.slotLockedDesc");
            _detailStats.Text = "";
            _detailTrigger.Text = "";
            return;
        }

        string key = WeaponKey(card.Weapon);
        _detailTitle.Text = $"{Loc.T($"weapon.{key}")} · {Loc.T($"weapon.{key}.role")}";
        _detailBody.Text = Loc.T($"weapon.{key}.desc");
        _detailStats.Text = WeaponStats(card.Weapon);

        if (card.Instrument > 0)
        {
            _detailTrigger.Text = TriggerLine(card.Instrument, card.InstrumentName, "A", true);
            if (card.Instrument2 > 0)
                _detailTrigger.Text += "    " +
                    TriggerLine(card.Instrument2, card.Instrument2Name, "B", false);
        }
        else
        {
            _detailTrigger.Text = Loc.T("loadout.unbound");
        }
    }

    private string TriggerLine(int instrument, string name, string channel, bool full)
    {
        InstrumentInfo? info = FindInfo(instrument);
        int plays = info?.Plays ?? PlaysFor(instrument);
        float first = info?.FirstSeconds ?? FirstFor(instrument);
        float length = (float)(_song?.LengthSeconds ?? 0);
        int perMinute = length > 0 ? Mathf.RoundToInt(plays / (length / 60f)) : 0;
        return Loc.T(full ? "loadout.triggerEstimate" : "loadout.triggerEstimateShort",
            $"{channel} {name}", plays, TrackTimeline.Clock(first), perMinute);
    }

    private string WeaponStats(WeaponKind kind)
    {
        WeaponDef def = kind switch
        {
            WeaponKind.MachineGun => WeaponLibrary.MachineGun(),
            WeaponKind.Laser => WeaponLibrary.Laser(),
            WeaponKind.Torpedo => WeaponLibrary.Torpedo(),
            WeaponKind.Cannon => WeaponLibrary.Cannon(),
            _ => WeaponLibrary.MachineGun(),
        };

        string F(double value) => value.ToString("0.##");
        return kind switch
        {
            WeaponKind.MachineGun =>
                $"{Loc.T("weapon.stat.damage")} {F(def.Damage)}×{def.RoundsPerShot}   " +
                $"{Loc.T("weapon.stat.interval")} {F(def.MinInterval)} s   " +
                $"{Loc.T("weapon.stat.range")} {F(def.Range)}   " +
                $"{Loc.T("weapon.stat.bank")} {def.Bank}   " +
                $"{Loc.T("weapon.stat.spread")} {F(def.SpreadDegrees)}°",
            WeaponKind.Laser =>
                $"{Loc.T("weapon.stat.dps")} {F(def.DamagePerSecond)}   " +
                $"{Loc.T("weapon.stat.interval")} {F(def.MinInterval)} s   " +
                $"{Loc.T("weapon.stat.range")} {F(def.Range)}   " +
                $"{Loc.T("weapon.stat.bank")} {def.Bank}",
            WeaponKind.Torpedo =>
                $"{Loc.T("weapon.stat.damage")} {F(def.Damage)}   " +
                $"{Loc.T("weapon.stat.aoe")} {F(def.AoeRadius)}   " +
                $"{Loc.T("weapon.stat.range")} {F(def.Range)}   " +
                $"{Loc.T("weapon.stat.bank")} {def.Bank}   " +
                $"{Loc.T("weapon.stat.turnRate")} {F(def.TurnRateDegrees)}°",
            WeaponKind.Cannon =>
                $"{Loc.T("weapon.stat.damage")} {F(def.Damage)}   " +
                $"{Loc.T("weapon.stat.aoe")} {F(def.AoeRadius)}   " +
                $"{Loc.T("weapon.stat.interval")} {F(def.MinInterval)} s   " +
                $"{Loc.T("weapon.stat.range")} {F(def.Range)}   " +
                $"{Loc.T("weapon.stat.bank")} {def.Bank}",
            _ => "",
        };
    }

    // ---------------------------------------------------------------- validation

    private void UpdateValidation()
    {
        var text = new StringBuilder();
        bool blocking = false;
        var seen = new Dictionary<int, int>();
        var bound = new List<int>();
        int boundCount = 0;

        foreach (SlotCardModel card in _cards)
        {
            if (!card.Unlocked) continue;

            if (card.Instrument <= 0)
            {
                text.AppendLine(Loc.T("loadout.noInstrument", card.Index + 1));
                blocking = true;
                continue;
            }

            boundCount++;
            bound.Add(card.Instrument);
            if (card.Instrument2 > 0) bound.Add(card.Instrument2);
            ValidateBinding(card, card.Instrument, card.InstrumentName, "A", text, seen);

            if (card.Instrument2 > 0)
                ValidateBinding(card, card.Instrument2, card.Instrument2Name, "B", text, seen);

            // A dual slot is armed as soon as either binding starts playing.
            float first = FirstFor(card.Instrument);
            if (card.Instrument2 > 0)
                first = Mathf.Min(first, FirstFor(card.Instrument2));
            if (first > 10f)
                text.AppendLine(Loc.T("loadout.lateFirst", card.Index + 1,
                    TrackTimeline.Clock(first)));
        }

        if (boundCount == 0) blocking = true;

        if (_song is not null && bound.Count > 0)
        {
            float coverage = TrackTimeline.Coverage(_song, bound);
            if (coverage < 0.7f)
                text.AppendLine(Loc.T("loadout.coverage", Mathf.RoundToInt((1f - coverage) * 100f)));
        }

        _validation.Text = text.Length == 0 ? Loc.T("loadout.ready") : text.ToString().TrimEnd();
        _validation.AddThemeColorOverride("font_color",
            blocking ? RetrowaveTheme.Danger : RetrowaveTheme.Chrome);
        _launch.Disabled = blocking;
    }

    private void ValidateBinding(SlotCardModel card, int instrument, string name,
        string channel, StringBuilder text, Dictionary<int, int> seen)
    {
        string label = channel == "A" ? name : $"B · {name}";

        int plays = PlaysFor(instrument);
        if (plays < 4)
            text.AppendLine(Loc.T("loadout.rare", card.Index + 1, label, plays));

        if (seen.TryGetValue(instrument, out int other))
            text.AppendLine(Loc.T("loadout.shared", other + 1, card.Index + 1, label));
        else
            seen[instrument] = card.Index;
    }

    // ---------------------------------------------------------------- auto-suggest

    private void AutoSuggest()
    {
        if (_instruments.Count == 0) return;

        var candidates = new List<InstrumentInfo>();
        foreach (InstrumentInfo instrument in _instruments)
        {
            if (instrument.Plays <= 0 || instrument.Coverage <= 0f) continue;
            if (IsCreditName(instrument.Name)) continue;
            candidates.Add(instrument);
        }
        if (candidates.Count == 0) candidates.AddRange(_instruments);

        int unlocked = 0;
        foreach (SlotCardModel card in _cards)
            if (card.Unlocked) unlocked++;
        if (unlocked <= 0) return;

        int buckets = _song?.TimelineBuckets ?? 0;
        var covered = new bool[Math.Max(0, buckets)];
        var picks = new List<InstrumentInfo>();

        if (unlocked == 2)
            PickBestPair(candidates, covered, picks, buckets);
        else
            PickGreedy(candidates, covered, picks, unlocked, buckets);

        var used = new HashSet<int>();
        foreach (InstrumentInfo primary in picks) used.Add(primary.Index);

        int pick = 0;
        int backups = 0;
        var indices = new List<int>(picks.Count * 2);
        var labels = new List<string>(picks.Count * 2);

        for (int i = 0; i < _cards.Count; i++)
        {
            SlotCardModel card = _cards[i];
            if (!card.Unlocked) continue;

            InstrumentInfo? chosen = pick < picks.Count ? picks[pick] : null;
            pick++;

            card.Weapon = i switch
            {
                0 => WeaponKind.MachineGun,
                1 => WeaponKind.Cannon,
                2 => WeaponKind.Laser,
                3 => WeaponKind.Torpedo,
                _ => WeaponKind.Laser,
            };
            card.Instrument = chosen?.Index ?? 0;
            card.InstrumentName = chosen?.Display ?? "";

            InstrumentInfo? backup = null;
            if (chosen is not null && buckets > 0)
            {
                int bestUnion = -1;
                foreach (InstrumentInfo candidate in candidates)
                {
                    if (used.Contains(candidate.Index)) continue;
                    int union = CountUnion(chosen, candidate, buckets);
                    if (union < bestUnion) continue;
                    if (union == bestUnion && backup is not null &&
                        candidate.Coverage <= backup.Coverage) continue;
                    backup = candidate;
                    bestUnion = union;
                }
            }

            if (backup is not null)
            {
                card.Instrument2 = backup.Index;
                card.Instrument2Name = backup.Display;
                used.Add(backup.Index);
                backups++;
                indices.Add(backup.Index);
                labels.Add($"{backup.Display} ({Mathf.RoundToInt(backup.Coverage * 100f)}%)");
            }
            else
            {
                card.Instrument2 = 0;
                card.Instrument2Name = "";
            }

            if (chosen is not null)
            {
                indices.Add(chosen.Index);
                labels.Insert(0, $"{chosen.Display} ({Mathf.RoundToInt(chosen.Coverage * 100f)}%)");
            }
        }

        RefreshRibbonRows();
        UpdateSlotCards();
        RefreshDetail();
        UpdateValidation();

        float coverage = _song is not null ? TrackTimeline.Coverage(_song, indices) : 0f;
        GD.Print($"Loadout auto-suggest: {picks.Count} primary + {backups} backup " +
                 $"for {unlocked} slot(s), silent {Mathf.RoundToInt((1f - coverage) * 100f)}% " +
                 $"[{string.Join(", ", labels)}]");
    }

    /// <summary>Exact pair with the lowest combined silence for two mounts.</summary>
    private void PickBestPair(List<InstrumentInfo> candidates, bool[] covered,
        List<InstrumentInfo> picks, int buckets)
    {
        if (candidates.Count == 0) return;
        if (candidates.Count == 1)
        {
            picks.Add(candidates[0]);
            MarkCovered(candidates[0], covered, buckets);
            return;
        }

        InstrumentInfo? bestA = null;
        InstrumentInfo? bestB = null;
        int bestUnion = -1;
        float bestMin = -1f;

        for (int a = 0; a < candidates.Count; a++)
        {
            for (int b = a + 1; b < candidates.Count; b++)
            {
                int union = CountUnion(candidates[a], candidates[b], buckets);
                float min = Mathf.Min(candidates[a].Coverage, candidates[b].Coverage);
                if (union < bestUnion || (union == bestUnion && min <= bestMin)) continue;
                bestUnion = union;
                bestMin = min;
                bestA = candidates[a];
                bestB = candidates[b];
            }
        }

        if (bestA is null || bestB is null) return;

        // The denser instrument drives the machine gun; the other takes torpedoes.
        if (bestB.Coverage > bestA.Coverage) (bestA, bestB) = (bestB, bestA);
        picks.Add(bestA);
        MarkCovered(bestA, covered, buckets);
        picks.Add(bestB);
        MarkCovered(bestB, covered, buckets);
    }

    /// <summary>Greedy marginal coverage for three or more mounts.</summary>
    private void PickGreedy(List<InstrumentInfo> candidates, bool[] covered,
        List<InstrumentInfo> picks, int slots, int buckets)
    {
        for (int slot = 0; slot < slots && picks.Count < candidates.Count; slot++)
        {
            InstrumentInfo? best = null;
            int bestGain = -1;

            foreach (InstrumentInfo candidate in candidates)
            {
                if (picks.Contains(candidate)) continue;
                int gain = CountNew(candidate, covered, buckets);
                if (gain < bestGain) continue;
                if (gain == bestGain && best is not null &&
                    candidate.Coverage <= best.Coverage) continue;
                best = candidate;
                bestGain = gain;
            }

            if (best is null) return;
            picks.Add(best);
            MarkCovered(best, covered, buckets);
        }
    }

    private int CountNew(InstrumentInfo instrument, bool[] covered, int buckets)
    {
        if (_song is null || buckets <= 0) return 0;
        int offset = instrument.Index * buckets;
        if (offset < 0 || offset + buckets > _song.InstrumentBuckets.Length) return 0;

        int gain = 0;
        for (int bucket = 0; bucket < buckets; bucket++)
            if (!covered[bucket] && _song.InstrumentBuckets[offset + bucket] > 0)
                gain++;
        return gain;
    }

    private int CountUnion(InstrumentInfo first, InstrumentInfo second, int buckets)
    {
        if (_song is null || buckets <= 0) return 0;
        int offsetA = first.Index * buckets;
        int offsetB = second.Index * buckets;
        if (offsetA + buckets > _song.InstrumentBuckets.Length ||
            offsetB + buckets > _song.InstrumentBuckets.Length)
            return 0;

        int union = 0;
        for (int bucket = 0; bucket < buckets; bucket++)
            if (_song.InstrumentBuckets[offsetA + bucket] > 0 ||
                _song.InstrumentBuckets[offsetB + bucket] > 0)
                union++;
        return union;
    }

    private void MarkCovered(InstrumentInfo instrument, bool[] covered, int buckets)
    {
        if (_song is null || buckets <= 0) return;
        int offset = instrument.Index * buckets;
        if (offset < 0 || offset + buckets > _song.InstrumentBuckets.Length) return;

        for (int bucket = 0; bucket < buckets; bucket++)
            if (_song.InstrumentBuckets[offset + bucket] > 0) covered[bucket] = true;
    }

    private static bool IsCreditName(string name) => InstrumentNaming.IsCreditName(name);

    // ---------------------------------------------------------------- launch

    private void Launch()
    {
        var slots = new List<LoadoutSlotConfig>();
        foreach (SlotCardModel card in _cards)
        {
            if (!card.Unlocked || card.Instrument <= 0) continue;
            slots.Add(new LoadoutSlotConfig
            {
                Weapon = card.Weapon,
                InstrumentIndex = card.Instrument,
                InstrumentName = card.InstrumentName,
                Instrument2Index = card.Instrument2,
                Instrument2Name = card.Instrument2Name,
            });
        }

        if (slots.Count == 0) return;

        if (InRun)
        {
            RunConfig.SetLoadout(RunConfig.TrackPath, slots);
            Applied?.Invoke(slots);
            return;
        }

        RunConfig.SetLoadout(_trackPath, slots);
        GetTree().ChangeSceneToFile("res://scenes/Playground.tscn");
    }

    private void CloseOverlay()
    {
        if (InRun)
        {
            Closed?.Invoke();
            return;
        }

        GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
    }

    /// <summary>Smoke-test hook: apply the current in-run bindings.</summary>
    public void SmokeApply() => Launch();

    /// <summary>Smoke-test hook: change slot 0, then apply.</summary>
    public void SmokeApplyVariant()
    {
        if (_cards.Count > 0 && _instruments.Count > 0)
        {
            SlotCardModel card = _cards[0];
            card.Weapon = card.Weapon == WeaponKind.Laser ? WeaponKind.Torpedo : WeaponKind.Laser;
            InstrumentInfo chosen = _instruments[^1];
            card.Instrument = chosen.Index;
            card.InstrumentName = chosen.Display;
        }
        Launch();
    }

    // ---------------------------------------------------------------- helpers

    private InstrumentInfo? FindInfo(int instrument)
    {
        foreach (InstrumentInfo info in _instruments)
            if (info.Index == instrument) return info;
        return null;
    }

    private string NameFor(int instrument)
    {
        InstrumentInfo? info = FindInfo(instrument);
        return info?.Display ?? "";
    }

    private int PlaysFor(int instrument) => FindInfo(instrument)?.Plays ?? 0;

    private float FirstFor(int instrument) => FindInfo(instrument)?.FirstSeconds ?? -1f;

    private static Color SlotColor(int index) => index switch
    {
        0 => SlotAColor,
        1 => SlotBColor,
        2 => SlotCColor,
        3 => SlotDColor,
        4 => SlotEColor,
        _ => UnassignedAccent,
    };

    private static string WeaponKey(WeaponKind kind) => kind switch
    {
        WeaponKind.MachineGun => "mg",
        WeaponKind.Laser => "laser",
        WeaponKind.Torpedo => "torpedo",
        WeaponKind.Cannon => "cannon",
        _ => "mg",
    };

    private static Button MakeButton(string text, Vector2 size)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = size,
            Size = size,
            FocusMode = FocusModeEnum.None,
        };
        button.AddThemeFontSizeOverride("font_size", 11);
        button.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        button.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        button.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.45f), new Color(RetrowaveTheme.Panel, 0.9f)));
        button.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.92f)));
        button.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
        button.AddThemeStyleboxOverride("focus", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.8f),
            new Color(RetrowaveTheme.Indigo, 0.4f), true));
        return button;
    }
}
