using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rosinante.Core;
using Rosinante.TrackerGodot;
using Rosinante.Weapons;

namespace Rosinante.UI;

/// <summary>
/// In-run HUD: XP, level, timer, kills, hull, and the hardpoint rack.
///
/// Rack rows are custom controls rather than one text block: each row carries a
/// background that flashes when its weapon fires (matching the loadout), a laser
/// charge bar and a torpedo cooldown ring, all vertically centred on the row.
/// </summary>
public partial class Hud : CanvasLayer
{
    private static readonly Color[] SlotAccents =
    {
        new("00f0ff"), new("ff9e3d"), new("22e6c8"), new("9d4edd"), new("ff6ad5"),
    };

    private static readonly Color RowText = new("dfeef8");
    private static readonly Color BaseText = new("9fb4cc");

    private sealed class SlotRow
    {
        public required Control Root;
        public required ColorRect Background;
        public required WeaponGlyph Glyph;
        public required Label Name;
        public required Bar Charge;
        public required CooldownCircle Cooldown;
        public required Label Next;
        public WeaponRuntime? Weapon;
        public long LastFired;
        public float Flash;
    }

    private Bar _xp = null!;
    private Bar _hull = null!;
    private Label _level = null!;
    private Label _timer = null!;
    private Label _kills = null!;
    private Label _hullText = null!;
    private Label _status = null!;
    private Button _levelUp = null!;
    private Button _loadout = null!;
    private HudBackdrop _backdrop = null!;
    private readonly SlotRow[] _rows = new SlotRow[5];

    /// <summary>Raised when the player clicks the pending level-up prompt.</summary>
    public Action? LevelUpPressed;

    /// <summary>Raised when the player clicks the in-run loadout button.</summary>
    public Action? LoadoutPressed;

    public override void _Ready()
    {
        Layer = 5;

        var canvas = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        canvas.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        canvas.Theme = RetrowaveTheme.CreateControlTheme();
        AddChild(canvas);

        _backdrop = new HudBackdrop { MouseFilter = Control.MouseFilterEnum.Ignore };
        _backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        canvas.AddChild(_backdrop);

        _xp = new Bar
        {
            Position = new Vector2(0f, 0f),
            Size = new Vector2(1280f, 6f),
            FillColor = RetrowaveTheme.Cyan,
            BorderColor = new Color(RetrowaveTheme.Cyan, 0.35f),
        };
        canvas.AddChild(_xp);

        _level = AddLabel(canvas, "LV 1", new Vector2(16f, 10f), 17, RetrowaveTheme.Cyan);
        _level.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        _timer = AddLabel(canvas, "00:00", new Vector2(600f, 8f), 18, RetrowaveTheme.Chrome);
        _timer.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        _kills = AddLabel(canvas, "0 KILLS", new Vector2(1130f, 12f), 14, RetrowaveTheme.Muted);
        _kills.AddThemeFontOverride("font", RetrowaveTheme.BodyBoldFont);

        for (int i = 0; i < _rows.Length; i++)
        {
            var root = new Control
            {
                Position = new Vector2(20f, 510f + i * 20f),
                Size = new Vector2(268f, 20f),
                Visible = false,
            };
            canvas.AddChild(root);

            var background = new ColorRect { Color = new Color(SlotAccents[i], 0.06f) };
            root.AddChild(background);
            background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var stripe = new ColorRect { Color = SlotAccents[i], Size = new Vector2(3f, 20f) };
            root.AddChild(stripe);

            var glyph = new WeaponGlyph
            {
                Position = new Vector2(8f, 2f),
                Size = new Vector2(16f, 16f),
                Accent = SlotAccents[i],
            };
            root.AddChild(glyph);

            var name = new Label { Position = new Vector2(28f, 1f), Size = new Vector2(112f, 18f) };
            name.AddThemeFontOverride("font", RetrowaveTheme.BodyBoldFont);
            name.AddThemeFontSizeOverride("font_size", 13);
            name.AddThemeColorOverride("font_color", RowText);
            root.AddChild(name);

            var charge = new Bar
            {
                Position = new Vector2(144f, 6f),
                Size = new Vector2(52f, 8f),
                Visible = false,
            };
            root.AddChild(charge);

            var cooldown = new CooldownCircle
            {
                Position = new Vector2(200f, 2f),
                Size = new Vector2(16f, 16f),
                Visible = false,
                FillColor = SlotAccents[i],
            };
            root.AddChild(cooldown);

            var next = new Label
            {
                Position = new Vector2(220f, 1f),
                Size = new Vector2(48f, 18f),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            next.AddThemeFontOverride("font", RetrowaveTheme.BodyBoldFont);
            next.AddThemeFontSizeOverride("font_size", 10);
            next.AddThemeColorOverride("font_color", RowText);
            next.AddThemeColorOverride("font_shadow_color", new Color(RetrowaveTheme.Void, 0.8f));
            next.AddThemeConstantOverride("shadow_offset_x", 1);
            next.AddThemeConstantOverride("shadow_offset_y", 1);
            root.AddChild(next);

            _rows[i] = new SlotRow
            {
                Root = root,
                Background = background,
                Glyph = glyph,
                Name = name,
                Charge = charge,
                Cooldown = cooldown,
                Next = next,
            };
        }

        _hullText = AddLabel(canvas, "HULL 100/100", new Vector2(20f, 632f), 13,
            RetrowaveTheme.Chrome);
        _hull = new Bar
        {
            Position = new Vector2(20f, 654f),
            Size = new Vector2(268f, 12f),
            FillColor = RetrowaveTheme.Magenta,
            BorderColor = new Color(RetrowaveTheme.Magenta, 0.4f),
        };
        canvas.AddChild(_hull);

        _status = AddLabel(canvas, "", new Vector2(960f, 654f), 12, RetrowaveTheme.Muted);
        _status.Size = new Vector2(300f, 40f);
        _status.HorizontalAlignment = HorizontalAlignment.Right;

        _levelUp = new Button
        {
            Position = new Vector2(500f, 34f),
            Size = new Vector2(280f, 48f),
            Visible = false,
            FocusMode = Control.FocusModeEnum.None,
        };
        _levelUp.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        _levelUp.AddThemeFontSizeOverride("font_size", 18);
        _levelUp.AddThemeColorOverride("font_color", RetrowaveTheme.Void);
        _levelUp.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = RetrowaveTheme.Cyan,
            BorderColor = RetrowaveTheme.Chrome,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        });
        _levelUp.Pressed += () => LevelUpPressed?.Invoke();
        canvas.AddChild(_levelUp);

        _loadout = new Button
        {
            Position = new Vector2(1064f, 36f),
            Size = new Vector2(160f, 30f),
            Text = $"{Loc.T("hud.loadout")}  [{ControlBindings.Display(ControlBindings.Get(ControlAction.Loadout))}]",
            FocusMode = Control.FocusModeEnum.None,
        };
        _loadout.AddThemeFontSizeOverride("font_size", 12);
        _loadout.AddThemeColorOverride("font_color", RetrowaveTheme.Cyan);
        _loadout.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        _loadout.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        _loadout.AddThemeStyleboxOverride("normal", HudButtonStyle(
            new Color(RetrowaveTheme.Panel, 0.9f), new Color(RetrowaveTheme.Cyan, 0.5f)));
        _loadout.AddThemeStyleboxOverride("hover", HudButtonStyle(
            new Color(RetrowaveTheme.Indigo, 0.92f), RetrowaveTheme.Cyan));
        _loadout.AddThemeStyleboxOverride("pressed", HudButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
        _loadout.Pressed += () => LoadoutPressed?.Invoke();
        canvas.AddChild(_loadout);
    }

    public void UpdateValues(float hp, float maxHp, int level, int xp, int xpNext,
        double time, int kills, float intensity, int enemies)
    {
        _xp.Set(xp, xpNext);
        _hull.Set(hp, maxHp);

        float hullFraction = maxHp > 0f ? hp / maxHp : 0f;
        if (hullFraction <= 0.3f)
        {
            // Slow pulse so a low hull reads without covering the arena.
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.008f);
            _hull.FillColor = RetrowaveTheme.Magenta.Lerp(RetrowaveTheme.Pink, pulse);
            _hull.BorderColor = new Color(RetrowaveTheme.Danger, 0.45f + 0.4f * pulse);
            _hullText.Modulate = new Color(1f, 0.72f, 0.8f);
        }
        else
        {
            _hull.FillColor = RetrowaveTheme.Magenta;
            _hull.BorderColor = new Color(RetrowaveTheme.Magenta, 0.4f);
            _hullText.Modulate = Colors.White;
        }

        _level.Text = Loc.T("hud.level", level);
        _timer.Text = $"{FormatTime(time)}";
        _kills.Text = Loc.T("hud.kills", kills);
        _hullText.Text = Loc.T("hud.hull", $"{hp:F0}", $"{maxHp:F0}");

        _status.Text = $"{Loc.T("hud.enemies")} {enemies}   {Loc.T("hud.intensity")} {intensity:F2}";
    }

    /// <summary>
    /// Per-frame rack update: flash, laser charge and torpedo cooldown. Rows show
    /// weapon and tier only; the instrument binding lives in the loadout screen.
    /// </summary>
    public void UpdateWeapons(IReadOnlyList<WeaponSlot> slots, double delta,
        double now, double songTime, TrackerNoteSchedule? schedule)
    {
        float dt = (float)delta;
        int visible = 0;

        for (int i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            bool present = i < slots.Count;
            row.Root.Visible = present;
            if (!present)
            {
                row.Weapon = null;
                continue;
            }

            visible++;
            WeaponSlot slot = slots[i];
            var weapon = slot.Weapon;

            if (!ReferenceEquals(row.Weapon, weapon))
            {
                row.Weapon = weapon;
                row.LastFired = weapon.Fired;
                row.Flash = 0f;
            }

            if (weapon.Fired != row.LastFired)
            {
                row.LastFired = weapon.Fired;
                row.Flash = 1f;
            }

            row.Flash = Mathf.Max(0f, row.Flash - dt * 4f);

            Color accent = SlotAccents[i];
            row.Background.Color = new Color(accent, Mathf.Lerp(0.08f, 0.42f, row.Flash));
            row.Glyph.Kind = weapon.Def.Kind;

            string name = weapon.Def.Kind switch
            {
                WeaponKind.MachineGun => Loc.T("weapon.mg.short"),
                WeaponKind.Laser => Loc.T("weapon.laser.short"),
                WeaponKind.Torpedo => Loc.T("weapon.torpedo.short"),
                WeaponKind.Cannon => Loc.T("weapon.cannon.short"),
                _ => "?",
            };
            row.Name.Text = $"{i + 1}  {name} Mk{weapon.Tier}";

            bool isLaser = weapon is LaserWeapon;
            row.Charge.Visible = isLaser;
            if (isLaser)
            {
                var laser = (LaserWeapon)weapon;
                row.Charge.Set(laser.Charge01, 1f);
                row.Charge.FillColor = LaserWeapon.ChargeColor(laser.Charge01);
            }

            bool isTorpedo = weapon is TorpedoWeapon;
            row.Cooldown.Visible = isTorpedo;
            if (isTorpedo)
            {
                var launcher = (TorpedoWeapon)weapon;
                row.Cooldown.FillColor = accent;
                row.Cooldown.Set(launcher.Cooldown01);
            }

            double ready = weapon.ReadyIn(now);
            double noteIn = schedule?.NextIn(slot.Active, songTime) ?? -1.0;
            double nextIn;
            if (weapon.Banked > 0 || weapon is LaserWeapon { Beaming: true })
                nextIn = ready;
            else if (noteIn < 0.0)
                nextIn = -1.0;
            else
                nextIn = Math.Max(noteIn, ready);

            row.Next.Text = FormatNextFire(nextIn);
            row.Next.Modulate = Colors.White;
        }

        _backdrop.WeaponRows = Mathf.Max(1, visible);
    }

    private static string FormatNextFire(double seconds)
    {
        if (seconds < 0.0) return "—";
        if (seconds < 9.95) return $"{seconds:0.0}s";
        if (seconds < 99.5) return $"{seconds:0}s";
        return "—";
    }

    public void SetLevelUpPrompt(bool visible, int pending)
    {
        _levelUp.Visible = visible;
        if (!visible) return;

        string label = pending <= 1 ? Loc.T("hud.levelup") : Loc.T("hud.levelupCount", pending);
        _levelUp.Text = $"{label}  [{ControlBindings.Display(ControlBindings.Get(ControlAction.LevelUp))}]";
    }

    private static Label AddLabel(Control parent, string text, Vector2 position, int fontSize, Color color)
    {
        var label = new Label { Text = text, Position = position };
        label.AddThemeFontOverride("font", RetrowaveTheme.BodyFont);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    private static StyleBoxFlat HudButtonStyle(Color fill, Color border) => new()
    {
        BgColor = fill,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ContentMarginLeft = 6,
        ContentMarginRight = 6,
    };

    private static string FormatTime(double seconds)
    {
        int total = (int)seconds;
        return $"{total / 60:00}:{total % 60:00}";
    }
}
