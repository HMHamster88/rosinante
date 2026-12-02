using System;
using Godot;

namespace Rosinante.UI;

/// <summary>
/// One modal for level-up, pause and results. The run owns the state machine, so
/// this class only renders a title, a subtitle and a vertical button list.
/// </summary>
public partial class ModalOverlay : CanvasLayer
{
    private ColorRect _dim = null!;
    private PanelContainer _panel = null!;
    private Label _title = null!;
    private Label _subtitle = null!;
    private VBoxContainer _list = null!;

    public bool IsShown => Visible;

    public override void _Ready()
    {
        Layer = 20;

        _dim = new ColorRect { Color = new Color(RetrowaveTheme.Void, 0.8f) };
        _dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_dim);

        _panel = new PanelContainer
        {
            Position = new Vector2(240f, 120f),
            Size = new Vector2(800f, 480f),
        };
        _panel.AddThemeStyleboxOverride("panel", RetrowaveTheme.PanelStyle(
            new Color(RetrowaveTheme.Cyan, 0.55f), 0.96f, 1, 10));
        _panel.Theme = RetrowaveTheme.CreateControlTheme();
        AddChild(_panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 22);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        _panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        margin.AddChild(box);

        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 28);
        _title.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _title.AddThemeColorOverride("font_shadow_color", new Color(RetrowaveTheme.Magenta, 0.7f));
        _title.AddThemeConstantOverride("shadow_offset_x", 3);
        _title.AddThemeConstantOverride("shadow_offset_y", 3);

        _subtitle = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
        _subtitle.AddThemeFontSizeOverride("font_size", 15);
        _subtitle.AddThemeColorOverride("font_color", RetrowaveTheme.Muted);

        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 10);

        box.AddChild(_title);
        box.AddChild(_subtitle);
        box.AddChild(_list);

        Visible = false;
    }

    public void ShowModal(string title, string subtitle, params (string Label, Action OnPressed)[] buttons)
    {
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        _title.Text = title;
        _subtitle.Text = subtitle;

        foreach (var (label, action) in buttons)
        {
            var button = new Button
            {
                Text = label,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(700f, 54f),
                AutowrapMode = TextServer.AutowrapMode.Word,
            };
            button.AddThemeFontSizeOverride("font_size", 16);
            button.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
            button.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
            button.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
            button.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
                new Color(RetrowaveTheme.Cyan, 0.35f), new Color(RetrowaveTheme.Panel, 0.85f)));
            button.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
                RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.9f)));
            button.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
                RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
            button.Pressed += action;
            _list.AddChild(button);
        }

        Visible = true;
    }

    public void HideModal() => Visible = false;
}
