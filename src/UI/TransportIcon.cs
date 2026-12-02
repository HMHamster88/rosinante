using Godot;

namespace Rosinante.UI;

/// <summary>
/// Small transport glyphs drawn instead of font characters, so play/pause/stop
/// keep the same weight and colour whatever font the theme uses.
/// </summary>
public partial class TransportIcon : Control
{
    public enum Shape
    {
        Play,
        Pause,
        Stop,
        Restart,
    }

    private Shape _icon = Shape.Play;
    private Color _color = RetrowaveTheme.Cyan;

    public Shape Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            QueueRedraw();
        }
    }

    public Color Color
    {
        get => _color;
        set
        {
            _color = value;
            QueueRedraw();
        }
    }

    public TransportIcon()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;

        switch (_icon)
        {
            case Shape.Play:
                DrawColoredPolygon(new[]
                {
                    center + new Vector2(-3.5f, -6.5f),
                    center + new Vector2(-3.5f, 6.5f),
                    center + new Vector2(7.5f, 0f),
                }, _color);
                break;

            case Shape.Pause:
                DrawRect(new Rect2(center.X - 6f, center.Y - 6.5f, 3.5f, 13f), _color);
                DrawRect(new Rect2(center.X + 2.5f, center.Y - 6.5f, 3.5f, 13f), _color);
                break;

            case Shape.Stop:
                DrawRect(new Rect2(center.X - 5f, center.Y - 5f, 10f, 10f), _color);
                break;

            case Shape.Restart:
                DrawArc(center, 7f, -Mathf.Pi * 0.75f, Mathf.Pi * 0.75f, 20,
                    _color, 2f, true);
                Vector2 tip = center + Vector2.FromAngle(Mathf.Pi * 0.75f) * 7f;
                DrawColoredPolygon(new[]
                {
                    tip + new Vector2(-1f, -5f),
                    tip + new Vector2(5.5f, 0.5f),
                    tip + new Vector2(-3.5f, 2.5f),
                }, _color);
                break;
        }
    }
}
