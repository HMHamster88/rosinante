using Godot;

namespace Rosinante.UI;

/// <summary>Simple filled bar drawn by the HUD.</summary>
public partial class Bar : Control
{
    public Color FillColor = new("62fff0");
    public Color BackColor = new(0f, 0f, 0f, 0.55f);

    public float Value { get; private set; }
    public float Max { get; private set; } = 1f;

    public void Set(float value, float max)
    {
        Value = value;
        Max = max;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), BackColor);
        float ratio = Max > 0f ? Mathf.Clamp(Value / Max, 0f, 1f) : 0f;
        if (ratio <= 0f) return;

        DrawRect(new Rect2(0f, 0f, Size.X * ratio, Size.Y), FillColor);
    }
}
