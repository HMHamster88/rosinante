using System;
using Godot;
using Rosinante.Core;
using Rosinante.Weapons;

namespace Rosinante.UI;

/// <summary>Compact weapon slot card; also a drag-and-drop target for instruments.</summary>
public partial class WeaponSlotCard : PanelContainer
{
    private static readonly Color CardBase = RetrowaveTheme.Panel;
    private static readonly Color Dim = RetrowaveTheme.Dim;
    private static readonly Color Line = new("#16294a");

    private int _index;
    private bool _unlocked;
    private bool _selected;
    private bool _configuring;
    private Color _accent = new("#62fff0");
    private StyleBoxFlat _style = null!;
    private Label _slotLabel = null!;
    private OptionButton _weapon = null!;
    private InstrumentChip _primary = null!;
    private InstrumentChip _secondary = null!;
    private Label _locked = null!;

    public event Action<int>? Selected;
    public event Action<int, WeaponKind>? WeaponChanged;

    /// <summary>slot, channel (0 = A, 1 = B), instrument.</summary>
    public event Action<int, int, int>? InstrumentDropped;

    /// <summary>slot, channel (0 = A, 1 = B).</summary>
    public event Action<int, int>? InstrumentPickRequested;

    /// <summary>Test hook: the weapon dropdown must not swallow drags.</summary>
    public bool WeaponPickerPassesDrops => _weapon.MouseFilter == MouseFilterEnum.Pass;

    /// <summary>Test hook: every weapon kind is offered in the picker.</summary>
    public int WeaponOptionCount => _weapon.ItemCount;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(224, 76);
        MouseFilter = MouseFilterEnum.Stop;

        _style = new StyleBoxFlat
        {
            ContentMarginLeft = 10,
            ContentMarginTop = 6,
            ContentMarginRight = 8,
            ContentMarginBottom = 6,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7,
            CornerRadiusBottomRight = 7,
        };
        AddThemeStyleboxOverride("panel", _style);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        AddChild(column);

        _slotLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        _slotLabel.AddThemeFontOverride("font", RetrowaveTheme.DisplayFont);
        _slotLabel.AddThemeFontSizeOverride("font_size", 9);
        column.AddChild(_slotLabel);

        _weapon = new OptionButton
        {
            CustomMinimumSize = new Vector2(170, 26),
            Visible = false,
            // Pass (not Stop) so a drag dropped over the dropdown still walks up
            // to the card's drop handler instead of being rejected here.
            MouseFilter = MouseFilterEnum.Pass,
        };
        _weapon.AddThemeFontSizeOverride("font_size", 12);
        _weapon.AddItem(Loc.T("weapon.mg"), (int)WeaponKind.MachineGun);
        _weapon.AddItem(Loc.T("weapon.laser"), (int)WeaponKind.Laser);
        _weapon.AddItem(Loc.T("weapon.torpedo"), (int)WeaponKind.Torpedo);
        _weapon.AddItem(Loc.T("weapon.cannon"), (int)WeaponKind.Cannon);
        _weapon.AddThemeColorOverride("font_color", RetrowaveTheme.Chrome);
        _weapon.AddThemeColorOverride("font_hover_color", RetrowaveTheme.Chrome);
        _weapon.AddThemeColorOverride("font_pressed_color", RetrowaveTheme.Void);
        _weapon.AddThemeStyleboxOverride("normal", RetrowaveTheme.ButtonStyle(
            new Color(RetrowaveTheme.Cyan, 0.3f), new Color(RetrowaveTheme.Panel, 0.9f)));
        _weapon.AddThemeStyleboxOverride("hover", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, new Color(RetrowaveTheme.Indigo, 0.92f)));
        _weapon.AddThemeStyleboxOverride("pressed", RetrowaveTheme.ButtonStyle(
            RetrowaveTheme.Cyan, RetrowaveTheme.Cyan));
        _weapon.ItemSelected += selected =>
        {
            if (_unlocked && !_configuring)
                WeaponChanged?.Invoke(_index, (WeaponKind)selected);
        };
        column.AddChild(_weapon);

        var chips = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("separation", 6);
        column.AddChild(chips);

        _primary = new InstrumentChip
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = Loc.T("loadout.pickInstrument"),
        };
        _primary.PickRequested += (slot, channel) =>
        {
            if (_unlocked) InstrumentPickRequested?.Invoke(slot, channel);
        };
        _primary.InstrumentDropped += (slot, channel, instrument) =>
        {
            if (_unlocked) InstrumentDropped?.Invoke(slot, channel, instrument);
        };
        chips.AddChild(_primary);

        _secondary = new InstrumentChip
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = Loc.T("loadout.pickAltInstrument"),
        };
        _secondary.PickRequested += (slot, channel) =>
        {
            if (_unlocked) InstrumentPickRequested?.Invoke(slot, channel);
        };
        _secondary.InstrumentDropped += (slot, channel, instrument) =>
        {
            if (_unlocked) InstrumentDropped?.Invoke(slot, channel, instrument);
        };
        chips.AddChild(_secondary);

        _locked = new Label { MouseFilter = MouseFilterEnum.Ignore };
        _locked.AddThemeFontSizeOverride("font_size", 12);
        _locked.AddThemeColorOverride("font_color", Dim);
        column.AddChild(_locked);

        GuiInput += OnGuiInput;
    }

    public void Configure(int index, Color accent, bool unlocked, WeaponKind weapon,
        string instrumentName, int plays, string alternateName, int alternatePlays,
        bool selected)
    {
        _configuring = true;
        _index = index;
        _accent = accent;
        _unlocked = unlocked;
        _selected = selected;

        _slotLabel.Text = Loc.T("loadout.slot", index + 1);
        _slotLabel.AddThemeColorOverride("font_color", unlocked ? accent : Dim);

        _weapon.Selected = (int)weapon;
        _weapon.Visible = unlocked;
        if (unlocked)
        {
            _primary.SlotIndex = index;
            _secondary.SlotIndex = index;
            _primary.Channel = 0;
            _secondary.Channel = 1;

            bool hasPrimary = !string.IsNullOrEmpty(instrumentName);
            _primary.Text = hasPrimary
                ? $"A {instrumentName} · {plays}×"
                : $"A · {Loc.T("loadout.pickShort")}";
            _primary.TooltipText = hasPrimary ? instrumentName : Loc.T("loadout.pickInstrument");

            bool hasAlternate = !string.IsNullOrEmpty(alternateName);
            _secondary.Text = hasAlternate
                ? $"B {alternateName} · {alternatePlays}×"
                : $"B · +";
            _secondary.TooltipText = hasAlternate
                ? Loc.T("loadout.altBoundTooltip", alternateName)
                : Loc.T("loadout.pickAltInstrument");

            Color primaryColor = hasPrimary ? accent : RetrowaveTheme.Danger;
            _primary.AddThemeColorOverride("font_color", primaryColor);
            _primary.AddThemeColorOverride("font_hover_color", primaryColor.Lightened(0.2f));
            _primary.AddThemeColorOverride("font_pressed_color", primaryColor);

            Color alternateColor = hasAlternate
                ? new Color(accent, 0.85f)
                : RetrowaveTheme.Muted;
            _secondary.AddThemeColorOverride("font_color", alternateColor);
            _secondary.AddThemeColorOverride("font_hover_color",
                alternateColor.Lightened(0.2f));
            _secondary.AddThemeColorOverride("font_pressed_color", alternateColor);

            _locked.Visible = false;
            _primary.Visible = true;
            _secondary.Visible = true;
            TooltipText = Loc.T("loadout.dropTooltip");
        }
        else
        {
            _weapon.Visible = false;
            _primary.Visible = false;
            _secondary.Visible = false;
            _locked.Visible = true;
            _locked.Text = Loc.T("loadout.lockedLevel", LevelFor(index));
            TooltipText = Loc.T("loadout.unlockTooltip");
        }

        ApplyStyle();
        _configuring = false;
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        ApplyStyle();
    }

    private void ApplyStyle()
    {
        if (_unlocked)
        {
            _style.BgColor = _selected ? CardBase.Lerp(_accent, 0.18f) : CardBase;
            _style.BorderColor = _selected ? _accent : Line;
            _style.BorderWidthLeft = 3;
            _style.BorderWidthTop = 1;
            _style.BorderWidthRight = 1;
            _style.BorderWidthBottom = 1;
        }
        else
        {
            _style.BgColor = new Color("#0a101b");
            _style.BorderColor = new Color("#182337");
            _style.BorderWidthLeft = 1;
            _style.BorderWidthTop = 1;
            _style.BorderWidthRight = 1;
            _style.BorderWidthBottom = 1;
        }
    }

    private void OnGuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton button || !button.Pressed
            || button.ButtonIndex != MouseButton.Left)
        {
            return;
        }

        if (_unlocked)
            Selected?.Invoke(_index);
        AcceptEvent();
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        if (!_unlocked) return false;
        if (data.VariantType != Variant.Type.Dictionary) return false;
        var dictionary = data.AsGodotDictionary();
        return dictionary.ContainsKey("instrument");
    }

    public override void _DropData(Vector2 atPosition, Variant data) => TryDropInstrument(data);

    /// <summary>Binds a dropped instrument to A; also callable from smoke tests.</summary>
    public bool TryDropInstrument(Variant data) => TryDropChannel(data, 0);

    /// <summary>Binds a dropped instrument to B; also callable from smoke tests.</summary>
    public bool TryDropAlternate(Variant data) => TryDropChannel(data, 1);

    private bool TryDropChannel(Variant data, int channel)
    {
        if (!_unlocked) return false;
        if (!InstrumentChip.TryReadInstrument(data, out int instrument)) return false;

        InstrumentDropped?.Invoke(_index, channel, instrument);
        return true;
    }

    private static int LevelFor(int index) => index switch
    {
        2 => 5,
        3 => 8,
        4 => 12,
        _ => 1,
    };
}
