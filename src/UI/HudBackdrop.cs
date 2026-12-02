using Godot;

namespace Rosinante.UI;

/// <summary>
/// Dark Retrowave panels, corner brackets and scanlines drawn behind the HUD
/// controls. Keeps the in-run overlay legible over the neon arena.
/// </summary>
public partial class HudBackdrop : Control
{
    private int _weaponRows = 5;

    /// <summary>Number of visible rack rows; the panel shrinks to fit them.</summary>
    public int WeaponRows
    {
        get => _weaponRows;
        set
        {
            int rows = Mathf.Clamp(value, 1, 5);
            if (rows == _weaponRows) return;
            _weaponRows = rows;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X <= 1f || size.Y <= 1f) return;

        DrawRect(new Rect2(0f, 0f, size.X, 42f),
            new Color(RetrowaveTheme.Void, 0.62f));
        DrawLine(new Vector2(0f, 42f), new Vector2(size.X, 42f),
            new Color(RetrowaveTheme.Cyan, 0.35f), 1f);

        // Rows start at y=510 and are 20 px tall, so 20 px of padding keeps the
        // panel border clear above and below the last row.
        DrawStyleBox(RetrowaveTheme.PanelStyle(
                new Color(RetrowaveTheme.Cyan, 0.5f), 0.82f),
            new Rect2(8f, 500f, 292f, 20f + _weaponRows * 20f));
        DrawStyleBox(RetrowaveTheme.PanelStyle(
                new Color(RetrowaveTheme.Magenta, 0.45f), 0.82f),
            new Rect2(8f, 622f, 292f, 52f));
        DrawStyleBox(RetrowaveTheme.PanelStyle(
                new Color(RetrowaveTheme.Purple, 0.4f), 0.78f),
            new Rect2(936f, 628f, 332f, 46f));

        DrawCorner(new Vector2(0f, 0f), 1f, 1f, RetrowaveTheme.Cyan);
        DrawCorner(new Vector2(size.X, 0f), -1f, 1f, RetrowaveTheme.Magenta);
        DrawCorner(new Vector2(0f, size.Y), 1f, -1f, RetrowaveTheme.Magenta);
        DrawCorner(new Vector2(size.X, size.Y), -1f, -1f, RetrowaveTheme.Cyan);

        for (float y = 0f; y < size.Y; y += 4f)
            DrawLine(new Vector2(0f, y), new Vector2(size.X, y),
                new Color(1f, 1f, 1f, 0.014f), 1f);

        DrawLine(new Vector2(0f, size.Y - 2f), new Vector2(size.X, size.Y - 2f),
            new Color(RetrowaveTheme.Magenta, 0.22f), 2f);
    }

    private void DrawCorner(Vector2 origin, float dx, float dy, Color color)
    {
        const float length = 34f;
        Color faded = new(color, 0.55f);
        DrawLine(origin, origin + new Vector2(length * dx, 0f), faded, 2f);
        DrawLine(origin, origin + new Vector2(0f, length * dy), faded, 2f);
    }
}
