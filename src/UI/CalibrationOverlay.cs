using Godot;

namespace Rosinante.UI;

/// <summary>
/// Calibration flash (PLAN §4.2). The ring is drawn the moment the weapon would
/// fire; the player nudges the offset until the flash lines up with the sound
/// they hear. Uses the real signal chain, so no separate click track is needed.
/// </summary>
public partial class CalibrationOverlay : Control
{
    private float _flash;

    public bool Active { get; private set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetActive(bool active)
    {
        Active = active;
        if (!active) _flash = 0f;
        QueueRedraw();
    }

    public void Flash()
    {
        _flash = 1f;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_flash <= 0f) return;

        _flash = Mathf.Max(0f, _flash - (float)delta / 0.16f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Active) return;

        Vector2 center = GetViewportRect().Size * 0.5f;

        DrawLine(center - new Vector2(320f, 0f), center + new Vector2(320f, 0f),
            new Color(1f, 1f, 1f, 0.12f), 1f);
        DrawLine(center - new Vector2(0f, 120f), center + new Vector2(0f, 120f),
            new Color(1f, 1f, 1f, 0.12f), 1f);
        DrawArc(center, 34f, 0f, Mathf.Tau, 40, new Color(1f, 1f, 1f, 0.28f), 2f, true);

        if (_flash <= 0f) return;

        float alpha = _flash * _flash;
        float radius = 34f + 46f * (1f - _flash);
        DrawCircle(center, 28f * _flash, new Color(0.45f, 1f, 0.9f, 0.35f * alpha));
        DrawArc(center, radius, 0f, Mathf.Tau, 48, new Color(0.45f, 1f, 0.9f, alpha), 3f, true);
    }
}
