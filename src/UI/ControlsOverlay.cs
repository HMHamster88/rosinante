using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core;

namespace Rosinante.UI;

/// <summary>
/// Rebindable keyboard controls, opened from the settings panel. Changes are
/// applied and saved immediately; Esc cancels a capture or leaves the panel.
/// </summary>
public partial class ControlsOverlay : CanvasLayer
{
    public Action? Closed;

    private Label _title = null!;
    private Label _subtitle = null!;
    private Label _note = null!;
    private Label _flightHeader = null!;
    private Label _systemHeader = null!;
    private Button _reset = null!;
    private Button _back = null!;
    private readonly Dictionary<ControlAction, Label> _labels = new();
    private readonly Dictionary<ControlAction, Button> _buttons = new();
    private ControlAction? _listening;

    public bool IsShown => Visible;

    public override void _Ready()
    {
        Layer = 31;

        var dim = new ColorRect { Color = new Color(RetrowaveTheme.Void, 0.84f) };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer
        {
            Position = new Vector2(280f, 30f),
            Size = new Vector2(720f, 660f),
        };
        panel.AddThemeStyleboxOverride("panel", RetrowaveTheme.PanelStyle(
            new Color(RetrowaveTheme.Cyan, 0.5f), 0.96f, 1, 10));
        panel.Theme = RetrowaveTheme.CreateControlTheme();
        AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 22);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        margin.AddChild(box);

        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 26);
        _title.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _title.AddThemeColorOverride("font_shadow_color", new Color(RetrowaveTheme.Magenta, 0.7f));
        _title.AddThemeConstantOverride("shadow_offset_x", 3);
        _title.AddThemeConstantOverride("shadow_offset_y", 3);
        box.AddChild(_title);

        _subtitle = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
        _subtitle.AddThemeFontSizeOverride("font_size", 12);
        _subtitle.AddThemeColorOverride("font_color", RetrowaveTheme.Muted);
        box.AddChild(_subtitle);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0f, 440f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        box.AddChild(scroll);

        var listMargin = new MarginContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        listMargin.AddThemeConstantOverride("margin_right", 14);
        scroll.AddChild(listMargin);

        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 4);
        listMargin.AddChild(list);

        _flightHeader = AddHeader(list, "controls.flight");
        AddRow(list, ControlAction.Thrust);
        AddRow(list, ControlAction.Reverse);
        AddRow(list, ControlAction.TurnLeft);
        AddRow(list, ControlAction.TurnRight);

        AddSpacer(list);
        _systemHeader = AddHeader(list, "controls.system");
        AddRow(list, ControlAction.Pause);
        AddRow(list, ControlAction.Loadout);
        AddRow(list, ControlAction.LevelUp);
        AddRow(list, ControlAction.Bot);
        AddRow(list, ControlAction.Calibration);
        AddRow(list, ControlAction.Hitboxes);
        AddRow(list, ControlAction.DebugOverlay);

        _note = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
        _note.AddThemeFontSizeOverride("font_size", 11);
        _note.AddThemeColorOverride("font_color", new Color("6f89a8"));
        box.AddChild(_note);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);
        box.AddChild(actions);

        _reset = new Button
        {
            CustomMinimumSize = new Vector2(0f, 44f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        StyleNeonButton(_reset);
        _reset.Pressed += ResetDefaults;
        actions.AddChild(_reset);

        _back = new Button
        {
            CustomMinimumSize = new Vector2(0f, 44f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        StyleNeonButton(_back);
        _back.Pressed += HidePanel;
        actions.AddChild(_back);

        Visible = false;
    }

    public void ShowPanel()
    {
        _listening = null;
        RefreshTexts();
        RefreshKeys();
        _note.Text = Loc.T("controls.fixed");
        Visible = true;
        _back.GrabFocus();
    }

    public void HidePanel()
    {
        if (!Visible) return;

        _listening = null;
        RefreshKeys();
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible) return;
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (_listening is null)
        {
            if (key.Keycode != Key.Escape) return;
            GetViewport().SetInputAsHandled();
            HidePanel();
            return;
        }

        GetViewport().SetInputAsHandled();

        if (key.Keycode == Key.Escape)
        {
            _listening = null;
            RefreshKeys();
            _note.Text = Loc.T("controls.fixed");
            return;
        }

        Key bound = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        if (IsReserved(bound))
        {
            _note.Text = Loc.T("controls.reserved");
            return;
        }

        ControlBindings.Assign(_listening.Value, bound);
        GameSettings.Save();

        _listening = null;
        RefreshKeys();
        _note.Text = Loc.T("controls.fixed");
    }

    private void BeginListening(ControlAction action, Button button)
    {
        _listening = action;
        RefreshKeys();
        button.Text = Loc.T("controls.press");
        button.AddThemeColorOverride("font_color", new Color("ffb86b"));
        _note.Text = Loc.T("controls.listening");
    }

    private void RefreshKeys()
    {
        foreach (var pair in _buttons)
        {
            pair.Value.Text = ControlBindings.Display(ControlBindings.Get(pair.Key));
            pair.Value.AddThemeColorOverride("font_color", new Color("9ff5ff"));
        }
    }

    private void RefreshTexts()
    {
        _title.Text = Loc.T("controls.title");
        _subtitle.Text = Loc.T("controls.subtitle");
        _flightHeader.Text = Loc.T("controls.flight");
        _systemHeader.Text = Loc.T("controls.system");
        _reset.Text = Loc.T("controls.reset");
        _back.Text = Loc.T("controls.back");

        foreach (var pair in _labels)
            pair.Value.Text = Loc.T(ControlBindings.LabelKey(pair.Key));
    }

    private void ResetDefaults()
    {
        ControlBindings.ResetDefaults();
        GameSettings.Save();

        _listening = null;
        RefreshKeys();
        _note.Text = Loc.T("controls.fixed");
    }

    private static bool IsReserved(Key key) =>
        key is Key.None or Key.Escape or Key.Key1 or Key.Key2 or Key.Key3
            or Key.Kp1 or Key.Kp2 or Key.Kp3;

    private static Label AddHeader(VBoxContainer list, string textKey)
    {
        var header = new Label { Text = Loc.T(textKey) };
        header.AddThemeFontSizeOverride("font_size", 10);
        header.AddThemeColorOverride("font_color", RetrowaveTheme.Purple);
        list.AddChild(header);
        return header;
    }

    private static void AddSpacer(VBoxContainer list)
    {
        var spacer = new Control { CustomMinimumSize = new Vector2(0f, 8f) };
        list.AddChild(spacer);
    }

    private void AddRow(VBoxContainer list, ControlAction action)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);

        var label = new Label
        {
            Text = Loc.T(ControlBindings.LabelKey(action)),
            CustomMinimumSize = new Vector2(320f, 0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);

        var button = new Button
        {
            Text = ControlBindings.Display(ControlBindings.Get(action)),
            CustomMinimumSize = new Vector2(180f, 28f),
            FocusMode = Control.FocusModeEnum.None,
        };
        button.AddThemeFontSizeOverride("font_size", 12);
        button.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        button.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        button.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        button.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.3f), new Color(RetrowaveTheme.Panel, 0.9f)));
        button.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.92f)));
        button.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
        button.Pressed += () => BeginListening(action, button);

        row.AddChild(label);
        row.AddChild(button);
        list.AddChild(row);

        _labels[action] = label;
        _buttons[action] = button;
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
