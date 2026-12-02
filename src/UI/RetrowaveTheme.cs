using Godot;

namespace Rosinante.UI;

/// <summary>
/// Shared Retrowave palette and panel/button styles. Keep colour decisions here
/// so the run HUD, menus and loadout stay one visual family.
/// </summary>
public static class RetrowaveTheme
{
    public static readonly Color Void = new("05020c");
    public static readonly Color Deep = new("0c0520");
    public static readonly Color Indigo = new("1a0b34");
    public static readonly Color Panel = new("090f1e");
    public static readonly Color PanelRaised = new("101a30");

    public static readonly Color Magenta = new("ff2e97");
    public static readonly Color Pink = new("ff6ad5");
    public static readonly Color Cyan = new("00f0ff");
    public static readonly Color Teal = new("22e6c8");
    public static readonly Color Orange = new("ff9e3d");
    public static readonly Color Purple = new("9d4edd");
    public static readonly Color Chrome = new("dfeef8");
    public static readonly Color Muted = new("7d91ad");
    public static readonly Color Dim = new("4a6182");
    public static readonly Color Danger = new("ff5a64");

    private static Font? _displayFont;
    private static Font? _bodyFont;
    private static Font? _bodyBoldFont;

    public static Font DisplayFont =>
        _displayFont ??= LoadFont("res://assets/fonts/RussoOne-Regular.ttf");

    public static Font BodyFont =>
        _bodyFont ??= LoadFont("res://assets/fonts/Play-Regular.ttf");

    public static Font BodyBoldFont =>
        _bodyBoldFont ??= LoadFont("res://assets/fonts/Play-Bold.ttf");

    private static Font LoadFont(string path)
    {
        Font? font = GD.Load<Font>(path);
        return font ?? ThemeDB.FallbackFont;
    }

    /// <summary>Chrome-style display title with magenta shadow and cyan outline.</summary>
    public static void StyleTitle(Label label, int size)
    {
        label.AddThemeFontOverride("font", DisplayFont);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", Chrome);
        label.AddThemeColorOverride("font_shadow_color", new Color(Magenta, 0.72f));
        label.AddThemeConstantOverride("shadow_offset_x", 3);
        label.AddThemeConstantOverride("shadow_offset_y", 3);
        label.AddThemeColorOverride("font_outline_color", new Color(Cyan, 0.5f));
        label.AddThemeConstantOverride("outline_size", 2);
    }

    /// <summary>Display font without the chrome shadow, for section headers.</summary>
    public static void StyleDisplay(Label label, int size)
    {
        label.AddThemeFontOverride("font", DisplayFont);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", Chrome);
    }

    public static StyleBoxFlat PanelStyle(Color border, float fillAlpha = 0.88f,
        int borderWidth = 1, int radius = 8)
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(Panel, fillAlpha),
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };
    }

    public static StyleBoxFlat ButtonStyle(Color border, Color fill, bool bright = false)
    {
        return new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = border,
            BorderWidthLeft = bright ? 2 : 1,
            BorderWidthTop = bright ? 2 : 1,
            BorderWidthRight = bright ? 2 : 1,
            BorderWidthBottom = bright ? 2 : 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
    }

    public static Color Fade(Color color, float alpha) => new(color, alpha);

    private static Texture2D? _toggleOn;
    private static Texture2D? _toggleOff;

    /// <summary>Neon pill switch used by CheckButton/CheckBox controls.</summary>
    public static Texture2D ToggleTexture(bool on)
    {
        if (on && _toggleOn is not null) return _toggleOn;
        if (!on && _toggleOff is not null) return _toggleOff;

        const int width = 44;
        const int height = 20;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);

        Color fill = on ? Cyan : new Color(Indigo, 0.92f);
        Color border = on ? Chrome : new Color(Cyan, 0.45f);
        Color knob = on ? Void : new Color(Cyan, 0.72f);
        Color knobEdge = on ? new Color(Chrome, 0.9f) : new Color(Cyan, 0.45f);
        float radius = height * 0.5f;
        var knobCenter = new Vector2(on ? width - radius - 2f : radius + 2f, height * 0.5f);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f);
                float nearestX = Mathf.Clamp(point.X, radius, width - radius);
                float distance = point.DistanceTo(new Vector2(nearestX, height * 0.5f));
                if (distance > radius - 0.5f)
                {
                    image.SetPixel(x, y, Colors.Transparent);
                    continue;
                }

                Color color = fill;
                if (distance > radius - 1.7f) color = border;

                float knobDistance = point.DistanceTo(knobCenter);
                if (knobDistance <= radius - 4.5f) color = knob;
                else if (knobDistance <= radius - 3.4f) color = knobEdge;

                image.SetPixel(x, y, color);
            }
        }

        var texture = ImageTexture.CreateFromImage(image);
        if (on) _toggleOn = texture;
        else _toggleOff = texture;
        return texture;
    }

    private static Texture2D? _grabber;
    private static Texture2D? _grabberHot;

    /// <summary>Round neon knob for horizontal and vertical sliders.</summary>
    public static Texture2D GrabberTexture(bool hot)
    {
        if (hot && _grabberHot is not null) return _grabberHot;
        if (!hot && _grabber is not null) return _grabber;

        const int size = 18;
        float radius = size * 0.5f - 0.5f;
        Color fill = hot ? Magenta : Cyan;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x + 0.5f, y + 0.5f)
                    .DistanceTo(new Vector2(size * 0.5f, size * 0.5f));
                if (distance > radius)
                {
                    image.SetPixel(x, y, Colors.Transparent);
                    continue;
                }

                Color color = distance > radius - 1.8f ? Void : fill;
                if (distance < 2.6f) color = hot ? new Color("ffd9ef") : new Color("d9feff");
                image.SetPixel(x, y, color);
            }
        }

        var texture = ImageTexture.CreateFromImage(image);
        if (hot) _grabberHot = texture;
        else _grabber = texture;
        return texture;
    }

    private static Texture2D? _chevron;

    /// <summary>Small cyan chevron for OptionButton dropdowns.</summary>
    public static Texture2D ChevronTexture()
    {
        if (_chevron is not null) return _chevron;

        const int width = 14;
        const int height = 9;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                image.SetPixel(x, y, Colors.Transparent);
        }

        for (int i = 0; i < 6; i++)
        {
            int y = 1 + i;
            int left = 1 + i;
            int right = width - 2 - i;
            for (int dx = 0; dx < 2; dx++)
            {
                image.SetPixel(left + dx, y, Cyan);
                image.SetPixel(right - dx, y, Cyan);
            }
        }

        _chevron = ImageTexture.CreateFromImage(image);
        return _chevron;
    }

    /// <summary>Applies the neon switch icons and label colours to a toggle.</summary>
    public static void StyleToggle(CheckButton toggle)
    {
        toggle.AddThemeIconOverride("checked", ToggleTexture(true));
        toggle.AddThemeIconOverride("unchecked", ToggleTexture(false));
        toggle.AddThemeColorOverride("font_color", Chrome);
        toggle.AddThemeColorOverride("font_hover_color", Cyan);
        toggle.AddThemeColorOverride("font_pressed_color", Cyan);
        toggle.AddThemeColorOverride("font_hover_pressed_color", Chrome);
        toggle.AddThemeConstantOverride("h_separation", 8);
    }

    /// <summary>Default control theme for menu/loadout roots.</summary>
    public static Theme CreateControlTheme()
    {
        var theme = new Theme
        {
            DefaultFont = BodyFont,
            DefaultFontSize = 14,
        };
        theme.SetFont("font", "Button", BodyBoldFont);
        theme.SetFont("font", "OptionButton", BodyBoldFont);
        theme.SetFont("font", "PopupMenu", BodyFont);
        theme.SetFont("font", "TooltipLabel", BodyFont);
        theme.SetFontSize("font_size", "TooltipLabel", 12);
        theme.SetColor("font_color", "TooltipLabel", Chrome);
        theme.SetColor("font_color", "Label", Chrome);
        theme.SetColor("font_color", "Button", Cyan);
        theme.SetColor("font_hover_color", "Button", Chrome);
        theme.SetColor("font_pressed_color", "Button", Void);
        theme.SetColor("font_focus_color", "Button", Chrome);
        theme.SetColor("font_color", "CheckButton", Chrome);
        theme.SetColor("font_hover_color", "CheckButton", Cyan);
        theme.SetColor("font_pressed_color", "CheckButton", Chrome);
        theme.SetColor("font_hover_pressed_color", "CheckButton", Cyan);
        theme.SetColor("font_focus_color", "CheckButton", Chrome);
        theme.SetColor("font_color", "CheckBox", Chrome);
        theme.SetIcon("checked", "CheckButton", ToggleTexture(true));
        theme.SetIcon("unchecked", "CheckButton", ToggleTexture(false));
        theme.SetIcon("checked", "CheckBox", ToggleTexture(true));
        theme.SetIcon("unchecked", "CheckBox", ToggleTexture(false));

        // CheckButton inherits Button's styleboxes; clear them so only the switch
        // icon and its label show (otherwise the pressed state is a solid pill).
        var flat = new StyleBoxEmpty();
        foreach (string state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
        {
            theme.SetStylebox(state, "CheckButton", flat);
            theme.SetStylebox(state, "CheckBox", flat);
        }
        theme.SetColor("font_color", "OptionButton", Chrome);
        theme.SetColor("font_hover_color", "OptionButton", Chrome);
        theme.SetColor("font_pressed_color", "OptionButton", Void);
        theme.SetColor("font_color", "LineEdit", Chrome);
        theme.SetColor("caret_color", "LineEdit", Cyan);
        theme.SetColor("selection_color", "LineEdit", new Color(Magenta, 0.35f));
        theme.SetColor("font_color", "PopupMenu", Chrome);
        theme.SetColor("font_hover_color", "PopupMenu", Void);

        var button = ButtonStyle(new Color(Cyan, 0.4f), new Color(Panel, 0.9f));
        theme.SetStylebox("normal", "Button", button);
        theme.SetStylebox("hover", "Button", ButtonStyle(Cyan, new Color(Indigo, 0.92f)));
        theme.SetStylebox("pressed", "Button", ButtonStyle(Cyan, Cyan));
        theme.SetStylebox("focus", "Button", ButtonStyle(new Color(Cyan, 0.8f),
            new Color(Indigo, 0.45f), true));

        theme.SetStylebox("normal", "OptionButton", button);
        theme.SetStylebox("hover", "OptionButton", ButtonStyle(Cyan, new Color(Indigo, 0.92f)));
        theme.SetStylebox("pressed", "OptionButton", ButtonStyle(Cyan, Cyan));
        theme.SetStylebox("focus", "OptionButton", ButtonStyle(new Color(Cyan, 0.8f),
            new Color(Indigo, 0.45f), true));
        theme.SetIcon("arrow", "OptionButton", ChevronTexture());
        theme.SetColor("icon_normal_color", "OptionButton", Cyan);
        theme.SetColor("icon_hover_color", "OptionButton", Chrome);
        theme.SetColor("icon_pressed_color", "OptionButton", Void);
        theme.SetColor("icon_focus_color", "OptionButton", Chrome);

        var input = PanelStyle(new Color(Cyan, 0.35f), 0.72f, 1, 5);
        theme.SetStylebox("normal", "LineEdit", input);
        theme.SetStylebox("focus", "LineEdit", PanelStyle(Cyan, 0.8f, 1, 5));

        theme.SetStylebox("panel", "PanelContainer",
            PanelStyle(new Color(Cyan, 0.35f), 0.9f, 1, 8));
        theme.SetStylebox("panel", "PopupMenu", PanelStyle(new Color(Cyan, 0.55f), 0.97f, 1, 8));
        theme.SetStylebox("panel", "TooltipPanel", PanelStyle(new Color(Cyan, 0.55f), 0.96f, 1, 6));
        theme.SetStylebox("hover", "PopupMenu",
            new StyleBoxFlat { BgColor = new Color(Cyan, 0.18f) });

        theme.SetStylebox("slider", "HSlider", new StyleBoxFlat
        {
            BgColor = new Color(Cyan, 0.16f),
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        });
        theme.SetStylebox("grabber_area", "HSlider", new StyleBoxFlat
        {
            BgColor = new Color(Cyan, 0.75f),
        });
        theme.SetStylebox("grabber_area_highlight", "HSlider", new StyleBoxFlat
        {
            BgColor = Pink,
        });
        theme.SetIcon("grabber", "HSlider", GrabberTexture(false));
        theme.SetIcon("grabber_highlight", "HSlider", GrabberTexture(true));
        theme.SetIcon("grabber", "VSlider", GrabberTexture(false));
        theme.SetIcon("grabber_highlight", "VSlider", GrabberTexture(true));

        // ScrollContainer scrollbars (e.g. the controls list).
        var track = new StyleBoxFlat
        {
            BgColor = new Color(Panel, 0.72f),
            ContentMarginLeft = 3,
            ContentMarginRight = 3,
        };
        var thinTrack = new StyleBoxFlat
        {
            BgColor = new Color(Panel, 0.72f),
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        };
        var thumb = new StyleBoxFlat
        {
            BgColor = new Color(Cyan, 0.35f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        };
        var thumbHot = new StyleBoxFlat
        {
            BgColor = new Color(Cyan, 0.65f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        };
        var thumbPressed = new StyleBoxFlat
        {
            BgColor = new Color(Magenta, 0.75f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        };
        foreach (string type in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", type, type == "VScrollBar" ? track : thinTrack);
            theme.SetStylebox("grabber", type, thumb);
            theme.SetStylebox("grabber_highlight", type, thumbHot);
            theme.SetStylebox("grabber_pressed", type, thumbPressed);
        }

        return theme;
    }
}
