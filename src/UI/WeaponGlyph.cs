using Godot;
using Rosinante.Weapons;

namespace Rosinante.UI;

/// <summary>Per-weapon rack glyph: bullets, beam, torpedo or cannon shell.</summary>
public partial class WeaponGlyph : Control
{
    private WeaponKind _kind = WeaponKind.MachineGun;
    private Color _accent = RetrowaveTheme.Cyan;

    public WeaponKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value) return;
            _kind = value;
            QueueRedraw();
        }
    }

    public Color Accent
    {
        get => _accent;
        set
        {
            _accent = value;
            QueueRedraw();
        }
    }

    public WeaponGlyph()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        Color core = RetrowaveTheme.Chrome;

        switch (_kind)
        {
            case WeaponKind.MachineGun:
                for (int i = 0; i < 3; i++)
                {
                    DrawRect(new Rect2(center.X - 6f + i * 4.5f, center.Y - 4.5f,
                        2f, 9f), _accent);
                }
                break;

            case WeaponKind.Laser:
                DrawLine(new Vector2(center.X - 7f, center.Y + 3.5f),
                    new Vector2(center.X + 6f, center.Y - 3.5f), _accent, 1.8f);
                DrawCircle(new Vector2(center.X + 6f, center.Y - 3.5f), 2.2f, core);
                break;

            case WeaponKind.Torpedo:
                DrawColoredPolygon(new[]
                {
                    center + new Vector2(-7f, -3f),
                    center + new Vector2(3f, -3f),
                    center + new Vector2(7f, 0f),
                    center + new Vector2(3f, 3f),
                    center + new Vector2(-7f, 3f),
                }, _accent);
                DrawLine(center + new Vector2(-7f, 0f), center + new Vector2(-3f, 0f),
                    core, 1f);
                break;

            case WeaponKind.Cannon:
                DrawArc(center, 5.2f, 0f, Mathf.Tau, 18, _accent, 1.6f, true);
                DrawCircle(center, 2.1f, core);
                break;
        }
    }
}
