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

    /// <summary>Default control theme for menu/loadout roots.</summary>
    public static Theme CreateControlTheme()
    {
        var theme = new Theme();
        theme.SetColor("font_color", "Label", Chrome);
        theme.SetColor("font_color", "Button", Cyan);
        theme.SetColor("font_hover_color", "Button", Chrome);
        theme.SetColor("font_pressed_color", "Button", Void);
        theme.SetColor("font_focus_color", "Button", Chrome);
        theme.SetColor("font_color", "CheckButton", Chrome);
        theme.SetColor("font_color", "CheckBox", Chrome);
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

        var input = PanelStyle(new Color(Cyan, 0.35f), 0.72f, 1, 5);
        theme.SetStylebox("normal", "LineEdit", input);
        theme.SetStylebox("focus", "LineEdit", PanelStyle(Cyan, 0.8f, 1, 5));

        theme.SetStylebox("panel", "PanelContainer",
            PanelStyle(new Color(Cyan, 0.35f), 0.9f, 1, 8));
        theme.SetStylebox("panel", "PopupMenu", PanelStyle(new Color(Cyan, 0.55f), 0.97f, 1, 8));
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

        return theme;
    }
}
