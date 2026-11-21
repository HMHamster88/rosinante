using Godot;

namespace Rosinante.UI;

/// <summary>Circular readiness gauge used for the torpedo launcher.</summary>
public partial class CooldownCircle : Control
{
    public Color FillColor = new("ffb86b");

    public float Progress { get; private set; } = 1f;

    public void Set(float progress)
    {
        Progress = Mathf.Clamp(progress, 0f, 1f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        float radius = Mathf.Max(2f, Mathf.Min(Size.X, Size.Y) * 0.5f - 1.5f);

        DrawArc(center, radius, 0f, Mathf.Tau, 20, new Color(1f, 1f, 1f, 0.14f), 2f, false);

        if (Progress >= 0.999f)
        {
            DrawCircle(center, 2.5f, FillColor);
            return;
        }

        DrawArc(center, radius, -Mathf.Pi * 0.5f,
            -Mathf.Pi * 0.5f + Mathf.Tau * Progress, 20, FillColor, 2f, false);
    }
}
