using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rosinante.Core;
using Rosinante.Weapons;

namespace Rosinante.UI;

/// <summary>
/// In-run HUD (PLAN §12): XP bar, level, timer, kills, hull and the hardpoint
/// rack. Fixed 1280x720 layout, matching the project viewport.
/// </summary>
public partial class Hud : CanvasLayer
{
    private Bar _xp = null!;
    private Bar _hull = null!;
    private Label _level = null!;
    private Label _timer = null!;
    private Label _kills = null!;
    private Label _hullText = null!;
    private Label _slots = null!;
    private Label _status = null!;
    private Button _levelUp = null!;
    private readonly Bar[] _chargeBars = new Bar[4];

    /// <summary>Raised when the player clicks the pending level-up prompt.</summary>
    public Action? LevelUpPressed;

    public override void _Ready()
    {
        Layer = 5;

        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _xp = new Bar
        {
            Position = new Vector2(0f, 0f),
            Size = new Vector2(1280f, 6f),
            FillColor = new Color("62fff0"),
        };
        root.AddChild(_xp);

        _level = AddLabel(root, "LV 1", new Vector2(16f, 10f), 17, new Color("9ff5ff"));
        _timer = AddLabel(root, "00:00", new Vector2(600f, 8f), 18, new Color("dbe7f5"));
        _kills = AddLabel(root, "0 KILLS", new Vector2(1130f, 12f), 14, new Color("8fa3bf"));

        _slots = AddLabel(root, "", new Vector2(20f, 552f), 13, new Color("9fb4cc"));
        _slots.Size = new Vector2(420f, 80f);

        for (int i = 0; i < _chargeBars.Length; i++)
        {
            _chargeBars[i] = new Bar
            {
                Position = new Vector2(340f, 556f + i * 18f),
                Size = new Vector2(100f, 8f),
                Visible = false,
            };
            root.AddChild(_chargeBars[i]);
        }

        _hullText = AddLabel(root, "HULL 100/100", new Vector2(20f, 632f), 13, new Color("c9d6e8"));
        _hull = new Bar
        {
            Position = new Vector2(20f, 654f),
            Size = new Vector2(240f, 12f),
            FillColor = new Color("7fe7ff"),
        };
        root.AddChild(_hull);

        _status = AddLabel(root, "", new Vector2(960f, 654f), 12, new Color("6f89a8"));
        _status.Size = new Vector2(300f, 40f);
        _status.HorizontalAlignment = HorizontalAlignment.Right;

        _levelUp = new Button
        {
            Position = new Vector2(500f, 34f),
            Size = new Vector2(280f, 48f),
            Visible = false,
            FocusMode = Control.FocusModeEnum.None,
        };
        _levelUp.AddThemeFontSizeOverride("font_size", 18);
        _levelUp.AddThemeColorOverride("font_color", new Color("070a12"));
        _levelUp.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = new Color("62fff0"),
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        });
        _levelUp.Pressed += () => LevelUpPressed?.Invoke();
        root.AddChild(_levelUp);
    }

    public void SetLevelUpPrompt(bool visible, int pending)
    {
        _levelUp.Visible = visible;
        if (!visible) return;

        string label = pending <= 1 ? Loc.T("hud.levelup") : Loc.T("hud.levelupCount", pending);
        _levelUp.Text = $"{label}  [E]";
    }

    public void UpdateValues(float hp, float maxHp, int level, int xp, int xpNext,
        double time, int kills, IReadOnlyList<WeaponSlot> slots, float intensity, int enemies)
    {
        _xp.Set(xp, xpNext);
        _hull.Set(hp, maxHp);

        _level.Text = Loc.T("hud.level", level);
        _timer.Text = $"{FormatTime(time)}";
        _kills.Text = Loc.T("hud.kills", kills);
        _hullText.Text = Loc.T("hud.hull", $"{hp:F0}", $"{maxHp:F0}");

        var text = new StringBuilder(160);
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            string weapon = slot.Weapon.Def.Kind switch
            {
                WeaponKind.MachineGun => Loc.T("weapon.mg.short"),
                WeaponKind.Laser => Loc.T("weapon.laser.short"),
                WeaponKind.Torpedo => Loc.T("weapon.torpedo.short"),
                _ => "?",
            };

            string line = $"{i + 1}  {weapon} Mk{slot.Weapon.Tier} ← {slot.InstrumentName}";
            if (slot.Weapon is LaserWeapon laser)
                line += $"  {laser.Charge01 * 100f:F0}%";

            text.AppendLine(line);
        }
        _slots.Text = text.ToString().TrimEnd();

        _status.Text = $"{Loc.T("hud.enemies")} {enemies}   {Loc.T("hud.intensity")} {intensity:F2}";
    }

    /// <summary>Charge bars update every frame; text can stay at 10 Hz.</summary>
    public void UpdateWeapons(IReadOnlyList<WeaponSlot> slots)
    {
        for (int i = 0; i < _chargeBars.Length; i++)
        {
            bool isLaser = i < slots.Count && slots[i].Weapon is LaserWeapon;
            _chargeBars[i].Visible = isLaser;
            if (!isLaser) continue;

            var laser = (LaserWeapon)slots[i].Weapon;
            _chargeBars[i].Set(laser.Charge01, 1f);
            _chargeBars[i].FillColor = LaserWeapon.ChargeColor(laser.Charge01);
        }
    }

    private static Label AddLabel(Control parent, string text, Vector2 position, int fontSize, Color color)
    {
        var label = new Label { Text = text, Position = position };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    private static string FormatTime(double seconds)
    {
        int total = (int)seconds;
        return $"{total / 60:00}:{total % 60:00}";
    }
}
