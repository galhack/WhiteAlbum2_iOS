// SPDX-License-Identifier: Apache-2.0
using Godot;

// Typography and colors shared by the three Mac surfaces. Use the packaged
// font as fallback so translated menus don't depend on optional macOS fonts.
public static class Wa2MacStyle
{
    public static bool Enabled => OS.GetName() == "macOS" && !Wa2UiMetrics.Embedded;
    public static Color Ink => new("12243b");
    public static Color Snow => new("f5f9ff");
    public static Color Ice => new("aeddf7");
    public static Color Muted => new("adc2d6");
    public static string Language => Wa2GameData.Current?.Language ?? "zh-Hans";

    public static string Text(string zh, string ja, string en, string hant = null) =>
        Localize(Language, zh, ja, en, hant);

    public static string Localize(string language, string zh, string ja, string en, string hant = null) =>
        language switch { "ja" => ja, "en" => en, "zh-Hant" => hant ?? zh, _ => zh };

    public static Font Sans() => ResourceLoader.Load<Font>("res://assets/ui_fonts/NotoSansCJKsc-Regular.otf");

    public static Font Serif() => new SystemFont
    {
        FontNames = new[] { "Songti SC", "Hiragino Mincho ProN", "STSong", "Times New Roman" },
        Fallbacks = new Godot.Collections.Array<Font> { Sans() }
    };

    public static Font Tracked(Font font, int spacing) =>
        spacing == 0 ? font : new FontVariation { BaseFont = font, SpacingGlyph = spacing };

    public static StyleBoxFlat Box(Color fill, int radius = 0, Color? edge = null, int width = 1)
    {
        var box = new StyleBoxFlat { BgColor = fill };
        box.SetCornerRadiusAll(radius);
        if (edge.HasValue)
        {
            box.BorderColor = edge.Value;
            box.SetBorderWidthAll(width);
        }
        box.SetContentMarginAll(0);
        return box;
    }

    public static Label Caption(Control parent, string text, Rect2 rect, int size, Color color,
        Font font = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label
        {
            Text = text, Position = rect.Position, Size = rect.Size, MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center
        };
        label.AddThemeFontOverride("font", font ?? Sans());
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    public static void StyleAction(Button button, int size = 18, bool primary = false)
    {
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.AddThemeFontSizeOverride("font_size", size);
        var text = primary ? Ink : Snow;
        foreach (var state in new[] { "font_color", "font_focus_color", "font_hover_color", "font_pressed_color" })
            button.AddThemeColorOverride(state, text);
        button.AddThemeStyleboxOverride("normal", primary ? Box(Snow, 6) : Box(new Color(Ice, 0.045f), 6, new Color(Ice, 0.25f)));
        button.AddThemeStyleboxOverride("hover", primary ? Box(Ice, 6) : Box(new Color(Ice, 0.15f), 6, new Color(Ice, 0.56f)));
        button.AddThemeStyleboxOverride("pressed", primary ? Box(new Color("95cbe9"), 6) : Box(new Color(Ice, 0.22f), 6));
        var focus = Box(Colors.Transparent, 8, Ice, 2);
        focus.SetExpandMarginAll(3);
        button.AddThemeStyleboxOverride("focus", focus);
    }
}
