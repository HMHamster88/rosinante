using Godot;

namespace Rosinante.UI;

/// <summary>Top-left diagnostic panel. Text is rebuilt at ~10 Hz by Playground.</summary>
public partial class DebugOverlay : CanvasLayer
{
    private Label _label = null!;

    public override void _Ready()
    {
        _label = new Label
        {
            Name = "Text",
            Position = new Vector2(16, 12),
            Text = "",
        };
        _label.AddThemeFontSizeOverride("font_size", 14);
        _label.AddThemeColorOverride("font_color", new Color(0.82f, 0.93f, 1f));
        _label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        _label.AddThemeConstantOverride("outline_size", 4);
        AddChild(_label);
    }

    public void SetText(string text) => _label.Text = text;

    public void SetTextVisible(bool visible) => _label.Visible = visible;
}
