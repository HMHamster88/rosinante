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

        _dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.72f) };
        _dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_dim);

        _panel = new PanelContainer
        {
            Position = new Vector2(240f, 120f),
            Size = new Vector2(800f, 480f),
        };
        _panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("0d1524"),
            BorderColor = new Color("2aa8c4"),
            BorderWidthBottom = 1,
            BorderWidthTop = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        });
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
        _title.AddThemeColorOverride("font_color", new Color("9ff5ff"));

        _subtitle = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
        _subtitle.AddThemeFontSizeOverride("font_size", 15);
        _subtitle.AddThemeColorOverride("font_color", new Color("c9d6e8"));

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
            button.Pressed += action;
            _list.AddChild(button);
        }

        Visible = true;
    }

    public void HideModal() => Visible = false;
}
