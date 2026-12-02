using System;
using Godot;

namespace Rosinante.UI;

/// <summary>
/// Instrument binding chip on a weapon slot card. Each card has two: A (primary)
/// and B (alternate). Chips accept drops directly, so dragging onto the second
/// chip binds the alternate channel.
/// </summary>
public partial class InstrumentChip : Button
{
    public int SlotIndex;
    public int Channel;

    public event Action<int, int>? PickRequested;
    public event Action<int, int, int>? InstrumentDropped;

    public override void _Ready()
    {
        Flat = true;
        ClipText = true;
        Alignment = HorizontalAlignment.Left;
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(0f, 18f);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeFontSizeOverride("font_size", 9);
        Pressed += () => PickRequested?.Invoke(SlotIndex, Channel);
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        TryReadInstrument(data, out _);

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (!TryReadInstrument(data, out int instrument)) return;
        InstrumentDropped?.Invoke(SlotIndex, Channel, instrument);
        AcceptEvent();
    }

    public static bool TryReadInstrument(Variant data, out int instrument)
    {
        instrument = 0;
        if (data.VariantType != Variant.Type.Dictionary) return false;
        var dictionary = data.AsGodotDictionary();
        if (!dictionary.ContainsKey("instrument")) return false;
        instrument = dictionary["instrument"].AsInt32();
        return instrument > 0;
    }
}
