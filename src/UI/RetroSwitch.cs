using System;
using Godot;

namespace Rosinante.UI;

/// <summary>
/// Neon pill switch with a static label. Drawn rather than built from a
/// CheckButton icon so the pill stays smooth at any scale and hovering never
/// changes the label.
/// </summary>
public partial class RetroSwitch : Control
{
    private const float PillWidth = 46f;
    private const float PillHeight = 22f;
    private const float PillRadius = PillHeight * 0.5f;
    private const float Gap = 8f;
    private const int FontSize = 10;

    private readonly StyleBoxFlat _onPill;
    private readonly StyleBoxFlat _offPill;
    private bool _pressed;
    private string _text = "";

    public event Action<bool>? Toggled;

    public string Text
    {
        get => _text;
        set
        {
            _text = value ?? "";
            UpdateMinimumSize();
            QueueRedraw();
        }
    }

    public bool ButtonPressed
    {
        get => _pressed;
        set
        {
            if (_pressed == value) return;
            _pressed = value;
            QueueRedraw();
        }
    }

    public RetroSwitch()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusMode = FocusModeEnum.None;

        _onPill = new StyleBoxFlat
        {
            BgColor = RetrowaveTheme.Cyan,
            CornerRadiusTopLeft = (int)PillRadius,
            CornerRadiusTopRight = (int)PillRadius,
            CornerRadiusBottomLeft = (int)PillRadius,
            CornerRadiusBottomRight = (int)PillRadius,
        };
        _offPill = new StyleBoxFlat
        {
            BgColor = new Color(RetrowaveTheme.Indigo, 0.92f),
            BorderColor = new Color(RetrowaveTheme.Cyan, 0.45f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = (int)PillRadius,
            CornerRadiusTopRight = (int)PillRadius,
            CornerRadiusBottomLeft = (int)PillRadius,
            CornerRadiusBottomRight = (int)PillRadius,
        };
    }

    public override Vector2 _GetMinimumSize()
    {
        float width = PillWidth;
        if (!string.IsNullOrEmpty(_text))
        {
            width += RetrowaveTheme.BodyBoldFont
                .GetStringSize(_text, HorizontalAlignment.Left, -1, FontSize).X + Gap;
        }
        return new Vector2(width, PillHeight);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton
            {
                ButtonIndex: MouseButton.Left,
                Pressed: true,
            })
        {
            _pressed = !_pressed;
            QueueRedraw();
            Toggled?.Invoke(_pressed);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        float pillX = Size.X - PillWidth;
        float pillY = (Size.Y - PillHeight) * 0.5f;
        DrawStyleBox(_pressed ? _onPill : _offPill,
            new Rect2(pillX, pillY, PillWidth, PillHeight));

        float knobX = _pressed ? pillX + PillWidth - 11f : pillX + 11f;
        DrawCircle(new Vector2(knobX, pillY + PillRadius), 7.5f,
            _pressed ? RetrowaveTheme.Void : new Color(RetrowaveTheme.Cyan, 0.8f),
            true, -1f, true);

        if (string.IsNullOrEmpty(_text)) return;

        Font font = RetrowaveTheme.BodyBoldFont;
        float baseline = (Size.Y + font.GetAscent(FontSize) - font.GetDescent(FontSize)) * 0.5f;
        DrawString(font, new Vector2(0f, baseline), _text,
            HorizontalAlignment.Left, -1, FontSize, RetrowaveTheme.Chrome);
    }
}
