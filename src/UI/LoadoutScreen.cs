using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rosinante.Core;
using Rosinante.Core.Notes;
using Rosinante.Weapons;
using Rosinante.TrackerGodot;

namespace Rosinante.UI;

/// <summary>
/// Loadout screen (PLAN §12): pick a module, preview its instruments, bind two
/// weapons to instruments, then launch. The instrument list shows whole-track
/// play counts and flashes when the selected instrument sounds.
/// </summary>
public partial class LoadoutScreen : Control
{
    private const int UnlockedSlots = 2;
    private const int TotalSlots = 4;

    private static readonly Color SlotAColor = new("62fff0");
    private static readonly Color SlotBColor = new("ffb86b");
    private static readonly Color UnassignedAccent = new("4a6182");
    private static readonly Color RowTextColor = new("dbe7f5");
    private static readonly Color CardBase = new("0d1524");

    private sealed class SlotCard
    {
        public required int Index;
        public required OptionButton WeaponPicker;
        public required OptionButton InstrumentPicker;
        public readonly List<int> InstrumentIds = new();
        public WeaponKind Weapon = WeaponKind.MachineGun;
        public int Instrument;
        public string InstrumentName = "";
        public bool Unlocked;

        public PanelContainer? Panel;
        public StyleBoxFlat? Style;
        public Color Accent = SlotAColor;
        public float Flash;
    }

    private sealed class InstrumentInfo
    {
        public int Index;
        public string Name = "";
        public int Plays;
        public float FirstSeconds = -1f;
        public float MaxGapSeconds;

        public string Display => string.IsNullOrWhiteSpace(Name) ? $"sample {Index}" : Name.Trim();

        public string ShortDisplay => Display.Length > 26 ? Display[..26] : Display;

        public string RowDisplay => Display.Length > 20 ? Display[..20] : Display;

        public string FirstClock => TrackTimeline.Clock(FirstSeconds);
    }

    /// <summary>One browser row; keeps its own flash so every sample can light up as it plays.</summary>
    private sealed class InstrumentRow
    {
        public required Button Button;
        public required StyleBoxFlat Style;
        public int Instrument;
        public Color Accent = UnassignedAccent;
        public float Flash;
    }

    private readonly List<TrackEntry> _tracks = new();
    private readonly List<InstrumentInfo> _instruments = new();
    private readonly List<SlotCard> _cards = new();
    private readonly List<InstrumentRow> _instrumentRows = new();
    private TrackerPlayer _player = null!;
    private TrackerNoteSource _source = null!;
    private OptionButton _trackPicker = null!;
    private VBoxContainer _instrumentList = null!;
    private TimelineBar _timeline = null!;
    private Label _previewLabel = null!;
    private Label _validation = null!;
    private Button _launch = null!;

    private int _trackIndex;
    private int _auditionInstrument;
    private bool _smokeQuit;
    private bool _smokeLaunch;

    public override void _Ready()
    {
        GameSettings.Load();
        Loc.Load();
        Loc.SetLanguage(GameSettings.Language);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        BuildLayout();
        CreatePlayer();

        _tracks.AddRange(TrackLibrary.Discover());
        if (_tracks.Count == 0)
        {
            _validation.Text = Loc.T("loadout.noModules");
            return;
        }

        foreach (var track in _tracks) _trackPicker.AddItem(track.Title);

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

        SelectTrack(requestedTrack);

        bool smoke = Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke") >= 0;
        if (smoke)
        {
            GD.Print($"Loadout smoke: {_tracks.Count} track(s), {_instruments.Count} instruments, " +
                     $"{_cards.Count} slot cards, validation='{_validation.Text}'");
            _smokeQuit = true;
        }

        // End-to-end check: build a loadout and hand it to the run scene.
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

        foreach (var row in _instrumentRows)
        {
            if (row.Flash <= 0f) continue;

            row.Flash = Mathf.Max(0f, row.Flash - (float)delta * 3f);
            ApplyRowVisual(row);
        }

        foreach (var card in _cards)
        {
            if (card.Flash <= 0f) continue;

            card.Flash = Mathf.Max(0f, card.Flash - (float)delta * 2.5f);
            ApplySlotHighlight(card);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
            GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
    }

    public override void _ExitTree()
    {
        _source?.Detach();
    }

    // ---------------------------------------------------------------- layout

    private void BuildLayout()
    {
        var background = new ColorRect { Color = new Color("070a12") };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        AddLabel(Loc.T("loadout.title"), new Vector2(24, 16), 26, new Color("9ff5ff"));

        AddLabel(Loc.T("loadout.track"), new Vector2(24, 66), 15, new Color("8fa3bf"));

        _trackPicker = new OptionButton
        {
            Position = new Vector2(90, 62),
            Size = new Vector2(380, 34),
        };
        _trackPicker.ItemSelected += index => SelectTrack((int)index);
        AddChild(_trackPicker);

        var previewButton = MakeButton(Loc.T("loadout.preview"), new Vector2(486, 62), new Vector2(110, 34));
        previewButton.Pressed += RestartPreview;
        AddChild(previewButton);

        AddLabel(Loc.T("loadout.instruments"), new Vector2(24, 116), 15, new Color("8fa3bf"));
        _previewLabel = AddLabel("", new Vector2(24, 506), 13, new Color("5f7796"));

        var scroll = new ScrollContainer
        {
            Position = new Vector2(24, 146),
            Size = new Vector2(400, 340),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(scroll);

        _instrumentList = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(378, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _instrumentList.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_instrumentList);

        _timeline = new TimelineBar
        {
            Position = new Vector2(24, 490),
            Size = new Vector2(400, 10),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_timeline);

        AddLabel(Loc.T("loadout.slots"), new Vector2(460, 116), 15, new Color("8fa3bf"));

        for (int i = 0; i < TotalSlots; i++) BuildSlotCard(i);

        var autoButton = MakeButton(Loc.T("loadout.autosuggest"), new Vector2(460, 610), new Vector2(170, 40));
        autoButton.Pressed += AutoSuggest;
        AddChild(autoButton);

        var menuButton = MakeButton(Loc.T("loadout.menu"), new Vector2(760, 610), new Vector2(120, 40));
        menuButton.Pressed += () => GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn");
        AddChild(menuButton);

        var quitButton = MakeButton(Loc.T("loadout.quit"), new Vector2(890, 610), new Vector2(120, 40));
        quitButton.Pressed += () => GetTree().Quit();
        AddChild(quitButton);

        _launch = MakeButton(Loc.T("loadout.launch"), new Vector2(1080, 610), new Vector2(170, 48));
        _launch.AddThemeFontSizeOverride("font_size", 20);
        _launch.Pressed += Launch;
        AddChild(_launch);

        _validation = AddLabel("", new Vector2(24, 596), 13, new Color("c9d6e8"));
        _validation.Size = new Vector2(410, 100);
        _validation.AutowrapMode = TextServer.AutowrapMode.Word;

        AddLabel(Loc.T("loadout.hint"), new Vector2(460, 690), 12, new Color("5f7796"));
    }

    private void BuildSlotCard(int index)
    {
        var panel = new PanelContainer
        {
            Position = new Vector2(460, 146 + index * 112),
            CustomMinimumSize = new Vector2(790, 100),
            Size = new Vector2(790, 100),
        };

        bool unlocked = index < UnlockedSlots;
        Color accent = unlocked ? (index == 1 ? SlotBColor : SlotAColor) : UnassignedAccent;

        var style = new StyleBoxFlat
        {
            BgColor = CardBase.Lerp(accent, 0.10f),
            BorderColor = new Color(accent, 0.35f),
            BorderWidthLeft = 4,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthRight = 1,
            ContentMarginLeft = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        };

        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);

        var content = new Control();
        panel.AddChild(content);

        AddLabelTo(content, Loc.T("loadout.slot", index + 1), new Vector2(14, 10), 15, new Color("9ff5ff"));

        if (!unlocked)
        {
            AddLabelTo(content, Loc.T("loadout.locked"), new Vector2(14, 50), 14, new Color("5f7796"));
            _cards.Add(new SlotCard
            {
                Index = index,
                WeaponPicker = new OptionButton(),
                InstrumentPicker = new OptionButton(),
                Unlocked = false,
                Panel = panel,
                Style = style,
                Accent = accent,
            });
            return;
        }

        AddLabelTo(content, Loc.T("loadout.weapon"), new Vector2(14, 54), 13, new Color("8fa3bf"));
        var weaponPicker = new OptionButton { Position = new Vector2(80, 46), Size = new Vector2(190, 34) };
        weaponPicker.AddItem(Loc.T("weapon.mg"), (int)WeaponKind.MachineGun);
        weaponPicker.AddItem(Loc.T("weapon.laser"), (int)WeaponKind.Laser);
        weaponPicker.AddItem(Loc.T("weapon.torpedo"), (int)WeaponKind.Torpedo);
        weaponPicker.Selected = 0;
        content.AddChild(weaponPicker);

        AddLabelTo(content, Loc.T("loadout.instrument"), new Vector2(300, 54), 13, new Color("8fa3bf"));
        var instrumentPicker = new OptionButton { Position = new Vector2(390, 46), Size = new Vector2(260, 34) };
        instrumentPicker.AddItem(Loc.T("loadout.none"), 0);
        content.AddChild(instrumentPicker);

        var card = new SlotCard
        {
            Index = index,
            WeaponPicker = weaponPicker,
            InstrumentPicker = instrumentPicker,
            Unlocked = true,
            Panel = panel,
            Style = style,
            Accent = accent,
        };

        weaponPicker.ItemSelected += selected =>
        {
            card.Weapon = (WeaponKind)selected;
            UpdateValidation();
        };

        instrumentPicker.ItemSelected += selected =>
        {
            int position = (int)selected;
            int engine = position >= 0 && position < card.InstrumentIds.Count ? card.InstrumentIds[position] : 0;
            SetSlotInstrument(card, engine);
        };

        _cards.Add(card);
    }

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

    private Label AddLabel(string text, Vector2 position, int fontSize, Color color)
    {
        var label = new Label { Text = text, Position = position };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        AddChild(label);
        return label;
    }

    private static void AddLabelTo(Control parent, string text, Vector2 position, int fontSize, Color color)
    {
        var label = new Label { Text = text, Position = position };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
    }

    private static Button MakeButton(string text, Vector2 position, Vector2 size)
    {
        return new Button
        {
            Text = text,
            Position = position,
            Size = size,
            CustomMinimumSize = size,
        };
    }

    // ---------------------------------------------------------------- tracks

    private void SelectTrack(int index)
    {
        if (_tracks.Count == 0) return;

        _trackIndex = Math.Clamp(index, 0, _tracks.Count - 1);
        var track = _tracks[_trackIndex];

        _player.Song = track.Song;
        if (!_player.Load(track.Song))
        {
            GD.PushError($"Loadout: could not load '{track.Path}'.");
            return;
        }

        _player.PlaySong();
        _trackPicker.Selected = _trackIndex;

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
    }

    private bool TryRestoreLoadout()
    {
        var saved = RunConfig.Loadout;
        if (saved.Count == 0) return false;

        int restored = 0;
        for (int i = 0; i < _cards.Count; i++)
        {
            if (i >= saved.Count) break;

            var card = _cards[i];
            if (!card.Unlocked) continue;

            card.Weapon = saved[i].Weapon;
            card.WeaponPicker.Selected = (int)card.Weapon;
            RebuildInstrumentPicker(card);
            SetSlotInstrument(card, saved[i].InstrumentIndex);
            RebuildInstrumentPicker(card);
            restored++;
        }

        return restored > 0;
    }

    private void RestartPreview()
    {
        _player.StopSong();
        _player.PlaySong();

        foreach (var row in _instrumentRows)
        {
            row.Flash = 0f;
            ApplyRowVisual(row);
        }
    }

    private void RefreshInstruments()
    {
        _instruments.Clear();

        var song = _tracks.Count > 0 && _trackIndex >= 0 && _trackIndex < _tracks.Count
            ? _tracks[_trackIndex].Song
            : null;

        foreach (var entry in _player.GetInstrumentPlayCounts())
        {
            var info = new InstrumentInfo
            {
                Index = entry["index"].AsInt32(),
                Name = entry["name"].AsString(),
                Plays = entry["count"].AsInt32(),
            };

            if (song is not null)
            {
                info.FirstSeconds = TrackTimeline.FirstPlay(song, info.Index);
                info.MaxGapSeconds = TrackTimeline.MaxGap(song, info.Index);
            }

            _instruments.Add(info);
        }

        // Busiest samples first: the list is a loadout tool, not a sample dump.
        _instruments.Sort(static (a, b) =>
        {
            int byPlays = b.Plays.CompareTo(a.Plays);
            return byPlays != 0 ? byPlays : a.Index.CompareTo(b.Index);
        });

        foreach (Node child in _instrumentList.GetChildren()) child.QueueFree();
        _instrumentRows.Clear();

        _auditionInstrument = _instruments.Count > 0 ? _instruments[0].Index : 0;
        _previewLabel.Text = _instruments.Count > 0
            ? Loc.T("loadout.listening", NameFor(_auditionInstrument))
            : "";

        foreach (var instrument in _instruments)
        {
            var style = new StyleBoxFlat
            {
                BgColor = new Color(UnassignedAccent, 0.10f),
                BorderColor = new Color(UnassignedAccent, 0.45f),
                BorderWidthLeft = 3,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                BorderWidthRight = 1,
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                ContentMarginLeft = 12,
                ContentMarginTop = 5,
                ContentMarginBottom = 5,
            };

            var button = new Button
            {
                Text = $"{instrument.ShortDisplay}    ×{instrument.Plays}",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(376, 32),
            };
            button.AddThemeFontSizeOverride("font_size", 14);
            button.AddThemeColorOverride("font_color", RowTextColor);
            button.AddThemeColorOverride("font_hover_color", RowTextColor);
            button.AddThemeColorOverride("font_pressed_color", RowTextColor);
            button.AddThemeColorOverride("font_focus_color", RowTextColor);
            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("hover", style);
            button.AddThemeStyleboxOverride("pressed", style);
            button.AddThemeStyleboxOverride("focus", style);
            button.AddThemeStyleboxOverride("disabled", style);

            int index = instrument.Index;
            button.Pressed += () =>
            {
                _auditionInstrument = index;
                _previewLabel.Text = Loc.T("loadout.listening", NameFor(index));
            };

            _instrumentList.AddChild(button);
            _instrumentRows.Add(new InstrumentRow
            {
                Button = button,
                Style = style,
                Instrument = index,
            });
        }

        foreach (var card in _cards)
        {
            if (!card.Unlocked) continue;
            RebuildInstrumentPicker(card);
        }

        RefreshInstrumentRows();
        RefreshTimeline();
    }

    private void ApplyRowVisual(InstrumentRow row)
    {
        float flash = Mathf.Clamp(row.Flash, 0f, 1f);

        Color baseBackground = new(row.Accent, 0.10f);
        Color flashBackground = new(row.Accent.Lerp(Colors.White, 0.30f), 0.55f);

        row.Style.BgColor = baseBackground.Lerp(flashBackground, flash);
        row.Style.BorderColor = new Color(row.Accent, Mathf.Lerp(0.45f, 1f, flash));
    }

    /// <summary>
    /// Marks each sample with the slot(s) it feeds and tints it with that slot's
    /// accent, so the instrument browser and the slot cards read as one map.
    /// </summary>
    private void RefreshInstrumentRows()
    {
        foreach (var row in _instrumentRows)
        {
            var info = FindInfo(row.Instrument);
            if (info is null) continue;

            bool slotA = false;
            bool slotB = false;

            foreach (var card in _cards)
            {
                if (!card.Unlocked || card.Instrument != row.Instrument) continue;
                if (card.Index == 0) slotA = true;
                else if (card.Index == 1) slotB = true;
            }

            Color color = UnassignedAccent;
            string marker = "     ";

            if (slotA && slotB)
            {
                color = SlotAColor.Lerp(SlotBColor, 0.5f);
                marker = "[1+2]";
            }
            else if (slotA)
            {
                color = SlotAColor;
                marker = "[1]  ";
            }
            else if (slotB)
            {
                color = SlotBColor;
                marker = "[2]  ";
            }

            row.Accent = color;
            row.Button.Text = $"{marker} {info.RowDisplay}  ×{info.Plays}  {info.FirstClock}";
            ApplyRowVisual(row);
        }
    }

    private InstrumentInfo? FindInfo(int engineIndex)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == engineIndex) return instrument;
        return null;
    }

    private void RefreshTimeline()
    {
        var bound = new List<(int Index, Color Accent)>();
        foreach (var card in _cards)
        {
            if (!card.Unlocked || card.Instrument <= 0) continue;
            bound.Add((card.Instrument, card.Index == 1 ? SlotBColor : SlotAColor));
        }

        _timeline.Configure(CurrentSong(), bound);
    }

    private void RebuildInstrumentPicker(SlotCard card)
    {
        card.InstrumentPicker.Clear();
        card.InstrumentPicker.AddItem(Loc.T("loadout.none"), 0);
        card.InstrumentIds.Clear();
        card.InstrumentIds.Add(0);

        foreach (var instrument in _instruments)
        {
            card.InstrumentPicker.AddItem($"{instrument.ShortDisplay}  ×{instrument.Plays}", instrument.Index);
            card.InstrumentIds.Add(instrument.Index);
        }

        int position = card.InstrumentIds.IndexOf(card.Instrument);
        card.InstrumentPicker.Selected = position >= 0 ? position : 0;
        if (position <= 0)
        {
            card.Instrument = 0;
            card.InstrumentName = "";
        }

        RefreshInstrumentRows();
    }

    private void OnPreviewNote(NoteEvent note)    {
        // Light every row whose sample sounds, whether or not it is selected.
        foreach (var row in _instrumentRows)
        {
            if (row.Instrument != note.InstrumentIndex) continue;

            row.Flash = 1f;
            ApplyRowVisual(row);
        }

        // Pulse every slot that this note would trigger.
        foreach (var card in _cards)
        {
            if (!card.Unlocked || card.Instrument <= 0) continue;
            if (card.Instrument != note.InstrumentIndex) continue;

            card.Flash = 1f;
            ApplySlotHighlight(card);
        }
    }

    private static void ApplySlotHighlight(SlotCard card)
    {
        if (card.Style is null) return;

        float flash = Mathf.Clamp(card.Flash, 0f, 1f);

        Color baseBackground = CardBase.Lerp(card.Accent, 0.10f);
        Color flashBackground = CardBase.Lerp(card.Accent.Lerp(Colors.White, 0.20f), 0.55f);

        card.Style.BgColor = baseBackground.Lerp(flashBackground, flash);
        card.Style.BorderColor = new Color(card.Accent, Mathf.Lerp(0.35f, 1f, flash));
    }

    // ---------------------------------------------------------------- loadout

    private void SetSlotInstrument(SlotCard card, int engineIndex)
    {
        card.Instrument = engineIndex;
        card.InstrumentName = NameFor(engineIndex);
        RefreshInstrumentRows();
        RefreshTimeline();
        UpdateValidation();
    }

    private string NameFor(int engineIndex)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == engineIndex) return instrument.Display;
        return "";
    }

    private int PlaysFor(int engineIndex)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == engineIndex) return instrument.Plays;
        return 0;
    }

    private float FirstFor(int engineIndex)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == engineIndex) return instrument.FirstSeconds;
        return -1f;
    }

    private TrackerSong? CurrentSong()
    {
        return _tracks.Count > 0 && _trackIndex >= 0 && _trackIndex < _tracks.Count
            ? _tracks[_trackIndex].Song
            : null;
    }

    private void AutoSuggest()
    {
        if (_instruments.Count == 0) return;

        var ranked = new List<InstrumentInfo>(_instruments);
        ranked.Sort(static (a, b) => b.Plays.CompareTo(a.Plays));

        // Availability beats popularity: an instrument that starts late leaves
        // the intro unarmed. Prefer samples that are already playing early.
        var early = new List<InstrumentInfo>();
        foreach (var instrument in ranked)
            if (instrument.FirstSeconds >= 0f && instrument.FirstSeconds <= 8f)
                early.Add(instrument);
        if (early.Count == 0) early = ranked;

        int threshold = Math.Max(2, ranked[0].Plays / 50);

        int machineGun = MatchAny(early, threshold, "hat", "hh", "perc", "snare", "sd", "clap", "shaker", "drum");
        int torpedo = MatchAny(early, threshold, "kick", "bd", "bass", "sub", "tom");

        if (machineGun <= 0) machineGun = FirstBlank(early, 0);
        if (machineGun <= 0) machineGun = FirstMusical(early, 0);
        if (machineGun <= 0) machineGun = ranked[0].Index;

        if (torpedo <= 0 || torpedo == machineGun) torpedo = FirstBlank(early, machineGun);
        if (torpedo <= 0 || torpedo == machineGun) torpedo = FirstMusical(early, machineGun);
        if (torpedo <= 0 || torpedo == machineGun) torpedo = FirstBlank(ranked, machineGun);
        if (torpedo <= 0) torpedo = NextDistinct(ranked, machineGun);

        var song = CurrentSong();
        if (song is not null)
        {
            float picked = TrackTimeline.Coverage(song, machineGun, torpedo);

            // A pair can be "early" and still cover a tiny slice (short jingles,
            // busy intros). Search the plausible candidates for better coverage.
            if (picked < 0.6f)
            {
                var candidates = new List<InstrumentInfo>();
                foreach (var instrument in ranked)
                {
                    if (instrument.Plays < threshold) continue;
                    if (instrument.FirstSeconds < 0f || instrument.FirstSeconds > 8f) continue;
                    candidates.Add(instrument);
                }
                if (candidates.Count < 2) candidates = ranked;

                int limit = Math.Min(candidates.Count, 24);
                int bestA = machineGun;
                int bestB = torpedo;
                float best = picked;

                for (int a = 0; a < limit; a++)
                {
                    for (int b = a + 1; b < limit; b++)
                    {
                        float coverage = TrackTimeline.Coverage(song, candidates[a].Index, candidates[b].Index);
                        if (coverage <= best) continue;

                        best = coverage;
                        bestA = candidates[a].Index;
                        bestB = candidates[b].Index;
                    }
                }

                if (best > picked)
                {
                    machineGun = bestA;
                    torpedo = bestB;
                    GD.Print($"Loadout auto-suggest: coverage fallback {best * 100f:F0}%");
                }
            }
        }

        foreach (var card in _cards)
        {
            if (!card.Unlocked) continue;

            card.Weapon = card.Index == 0 ? WeaponKind.MachineGun : WeaponKind.Torpedo;
            SetSlotInstrument(card, card.Index == 0 ? machineGun : torpedo);
            card.WeaponPicker.Selected = (int)card.Weapon;
            RebuildInstrumentPicker(card);
        }

        GD.Print($"Loadout auto-suggest: MG←{NameFor(machineGun)} ({PlaysFor(machineGun)}×), " +
                 $"torpedo←{NameFor(torpedo)} ({PlaysFor(torpedo)}×)");
    }

    private static int MatchAny(List<InstrumentInfo> ranked, int minPlays, params string[] tokens)
    {
        foreach (var instrument in ranked)
        {
            if (instrument.Plays < minPlays) continue;
            if (IsCreditName(instrument.Name)) continue;

            string lower = instrument.Name.ToLowerInvariant();
            foreach (string token in tokens)
                if (lower.Contains(token, StringComparison.Ordinal))
                    return instrument.Index;
        }

        return 0;
    }

    /// <summary>Blank sample names are usually real instruments, not credits.</summary>
    private static int FirstBlank(List<InstrumentInfo> ranked, int exclude)
    {
        foreach (var instrument in ranked)
            if (instrument.Index != exclude && instrument.Plays > 0 && string.IsNullOrWhiteSpace(instrument.Name))
                return instrument.Index;

        return 0;
    }

    private static int FirstMusical(List<InstrumentInfo> ranked, int exclude)
    {
        foreach (var instrument in ranked)
            if (instrument.Index != exclude && instrument.Plays > 0 && !IsCreditName(instrument.Name))
                return instrument.Index;

        return 0;
    }

    private static int NextDistinct(List<InstrumentInfo> ranked, int exclude)
    {
        foreach (var instrument in ranked)
            if (instrument.Index != exclude && instrument.Plays > 0)
                return instrument.Index;

        return ranked.Count > 0 ? ranked[0].Index : 0;
    }

    /// <summary>Tracker sample names are frequently credits or blank.</summary>
    private static bool IsCreditName(string name) => InstrumentNaming.IsCreditName(name);

    private void UpdateValidation()
    {
        var text = new StringBuilder();
        bool blocking = false;
        var seen = new Dictionary<int, int>();
        var boundIndices = new List<int>();
        int bound = 0;

        foreach (var card in _cards)
        {
            if (!card.Unlocked) continue;

            if (card.Instrument <= 0)
            {
                text.AppendLine(Loc.T("loadout.noInstrument", card.Index + 1));
                blocking = true;
                continue;
            }

            bound++;
            boundIndices.Add(card.Instrument);
            int plays = PlaysFor(card.Instrument);
            if (plays < 4)
                text.AppendLine(Loc.T("loadout.rare", card.Index + 1, card.InstrumentName, plays));

            float first = FirstFor(card.Instrument);
            if (first > 10f)
                text.AppendLine(Loc.T("loadout.lateFirst", card.Index + 1, TrackTimeline.Clock(first)));

            if (seen.TryGetValue(card.Instrument, out int other))
                text.AppendLine(Loc.T("loadout.shared", other + 1, card.Index + 1, card.InstrumentName));
            else
                seen[card.Instrument] = card.Index;
        }

        if (bound == 0) blocking = true;

        var song = CurrentSong();
        if (song is not null && boundIndices.Count > 0)
        {
            float coverage = TrackTimeline.Coverage(song, boundIndices);
            if (coverage < 0.7f)
                text.AppendLine(Loc.T("loadout.coverage", Mathf.RoundToInt((1f - coverage) * 100f)));
        }

        _validation.Text = text.Length == 0
            ? Loc.T("loadout.ready")
            : text.ToString().TrimEnd();

        _launch.Disabled = blocking;
    }

    private void Launch()
    {
        var slots = new List<LoadoutSlotConfig>();
        foreach (var card in _cards)
        {
            if (!card.Unlocked || card.Instrument <= 0) continue;
            slots.Add(new LoadoutSlotConfig
            {
                Weapon = card.Weapon,
                InstrumentIndex = card.Instrument,
                InstrumentName = card.InstrumentName,
            });
        }

        if (slots.Count == 0) return;

        RunConfig.SetLoadout(_tracks[_trackIndex].Path, slots);
        GetTree().ChangeSceneToFile("res://scenes/Playground.tscn");
    }
}
