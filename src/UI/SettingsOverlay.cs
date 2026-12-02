using System;
using Godot;
using Rosinante.Core;

namespace Rosinante.UI;

/// <summary>
/// Settings panel (language, volume, sync offset). Settings are per-machine and
/// saved immediately.
/// </summary>
public partial class SettingsOverlay : CanvasLayer
{
    public Action? Closed;
    public Action? LanguageChanged;

    private Label _title = null!;
    private Label _languageLabel = null!;
    private Label _musicLabel = null!;
    private Label _syncLabel = null!;
    private Label _syncValue = null!;
    private Label _note = null!;
    private OptionButton _language = null!;
    private HSlider _music = null!;
    private HSlider _sync = null!;
    private Button _back = null!;
    private Button _controlsButton = null!;
    private ControlsOverlay _controls = null!;

    public bool IsShown => Visible;

    public override void _Ready()
    {
        Layer = 30;

        var dim = new ColorRect { Color = new Color(RetrowaveTheme.Void, 0.82f) };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer
        {
            Position = new Vector2(280f, 140f),
            Size = new Vector2(720f, 440f),
        };
        panel.AddThemeStyleboxOverride("panel", RetrowaveTheme.PanelStyle(
            new Color(RetrowaveTheme.Cyan, 0.55f), 0.96f, 1, 10));
        panel.Theme = RetrowaveTheme.CreateControlTheme();
        AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 22);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 16);
        margin.AddChild(box);

        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 26);
        _title.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _title.AddThemeColorOverride("font_shadow_color", new Color(RetrowaveTheme.Magenta, 0.7f));
        _title.AddThemeConstantOverride("shadow_offset_x", 3);
        _title.AddThemeConstantOverride("shadow_offset_y", 3);
        box.AddChild(_title);

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 20);
        grid.AddThemeConstantOverride("v_separation", 16);
        box.AddChild(grid);

        _languageLabel = MakeLabel();
        grid.AddChild(_languageLabel);

        _language = new OptionButton { CustomMinimumSize = new Vector2(300f, 34f) };
        _language.AddItem(Loc.T("settings.language.system"), 0);
        _language.AddItem(Loc.T("settings.language.en"), 1);
        _language.AddItem(Loc.T("settings.language.ru"), 2);
        _language.ItemSelected += OnLanguageSelected;
        grid.AddChild(_language);

        _musicLabel = MakeLabel();
        grid.AddChild(_musicLabel);

        _music = new HSlider
        {
            MinValue = 0.0,
            MaxValue = 100.0,
            Step = 1.0,
            CustomMinimumSize = new Vector2(300f, 24f),
        };
        _music.ValueChanged += value =>
        {
            GameSettings.MusicVolume = (float)value / 100f;
            GameSettings.Save();
        };
        grid.AddChild(_music);

        _syncLabel = MakeLabel();
        grid.AddChild(_syncLabel);

        var syncRow = new HBoxContainer();
        syncRow.AddThemeConstantOverride("separation", 10);
        _sync = new HSlider
        {
            MinValue = -250.0,
            MaxValue = 250.0,
            Step = 5.0,
            CustomMinimumSize = new Vector2(230f, 24f),
        };
        _sync.ValueChanged += value =>
        {
            GameSettings.SyncOffsetMs = value;
            _syncValue.Text = $"{value:+0;-0;0} ms";
            GameSettings.Save();
        };
        _syncValue = new Label { CustomMinimumSize = new Vector2(70f, 24f) };
        _syncValue.AddThemeColorOverride("font_color", new Color("c9d6e8"));
        syncRow.AddChild(_sync);
        syncRow.AddChild(_syncValue);
        grid.AddChild(syncRow);

        _note = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
        _note.AddThemeFontSizeOverride("font_size", 12);
        _note.AddThemeColorOverride("font_color", new Color("6f89a8"));
        box.AddChild(_note);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);
        box.AddChild(actions);

        _controlsButton = new Button
        {
            CustomMinimumSize = new Vector2(0f, 46f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        StyleNeonButton(_controlsButton);
        _controlsButton.Pressed += OpenControls;
        actions.AddChild(_controlsButton);

        _back = new Button
        {
            CustomMinimumSize = new Vector2(0f, 46f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        StyleNeonButton(_back);
        _back.Pressed += HidePanel;
        actions.AddChild(_back);

        _controls = new ControlsOverlay { Name = "Controls" };
        (GetParent() ?? this).AddChild(_controls);
        _controls.Closed += () =>
        {
            Visible = true;
            _controlsButton.GrabFocus();
        };

        Visible = false;
    }

    public void ShowPanel()
    {
        SyncFromSettings();
        RefreshTexts();
        Visible = true;
        _back.GrabFocus();
    }

    public void HidePanel()
    {
        if (!Visible) return;

        Visible = false;
        Closed?.Invoke();
    }

    public void RefreshTexts()
    {
        _title.Text = Loc.T("settings.title");
        _languageLabel.Text = Loc.T("settings.language");
        _musicLabel.Text = Loc.T("settings.music");
        _syncLabel.Text = Loc.T("settings.sync");
        _back.Text = Loc.T("settings.back");
        _controlsButton.Text = Loc.T("settings.controls");
        _note.Text = Loc.T("settings.note");

        _language.SetItemText(0, Loc.T("settings.language.system"));
        _language.SetItemText(1, Loc.T("settings.language.en"));
        _language.SetItemText(2, Loc.T("settings.language.ru"));
    }

    private void SyncFromSettings()
    {
        _language.Selected = GameSettings.Language switch
        {
            "en" => 1,
            "ru" => 2,
            _ => 0,
        };

        _music.Value = GameSettings.MusicVolume * 100f;
        _sync.Value = GameSettings.SyncOffsetMs;
        _syncValue.Text = $"{GameSettings.SyncOffsetMs:+0;-0;0} ms";
    }

    private void OpenControls()
    {
        Visible = false;
        _controls.ShowPanel();
    }

    private void OnLanguageSelected(long index)
    {
        GameSettings.Language = index switch
        {
            1 => "en",
            2 => "ru",
            _ => "system",
        };
        GameSettings.Save();

        Loc.SetLanguage(GameSettings.Language);
        RefreshTexts();
        LanguageChanged?.Invoke();
    }

    private static Label MakeLabel()
    {
        var label = new Label();
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        return label;
    }

    private static void StyleNeonButton(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 14);
        button.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        button.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        button.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.4f), new Color(RetrowaveTheme.Panel, 0.9f)));
        button.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.92f)));
        button.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
    }
}
