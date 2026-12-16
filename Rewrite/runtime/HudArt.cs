using Godot;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace HBRGOSakiMod.Runtime;

internal static class HudArt
{
    private static FontVariation? lettering;
    private static string? language;
    internal static Font Lettering
    {
        get
        {
            var locale = LocManager.Instance.Language;
            if (lettering != null && language == locale) return lettering;
            language = locale;
            lettering = new FontVariation { BaseFont = GD.Load<Font>(WorkshopHud.Font) };
            if (FontManager.GetSubstituteFont(locale, FontType.Regular) is { } fallback)
                lettering.Fallbacks.Add(fallback);
            lettering.Fallbacks.Add(GD.Load<Font>("res://themes/kreon_bold_glyph_space_one.tres"));
            return lettering;
        }
    }

    internal static T Put<T>(Node parent, T item, Rect2 box) where T : Control
    {
        item.MouseFilter = Control.MouseFilterEnum.Ignore;
        item.Position = box.Position;
        item.Size = box.Size;
        item.PivotOffset = box.Size * .5f;
        parent.AddChild(item);
        return item;
    }

    internal static TextureRect Image(Node parent, string path, Rect2 box, string color = "ffffff") =>
        Put(parent, new TextureRect
        {
            Texture = GD.Load<Texture2D>(path), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale, SelfModulate = new Color(color),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
        }, box);

    internal static TextureRect Sprite(Node parent, string key, Rect2 box, string color = "ffffff") =>
        Image(parent, WorkshopHud.Picture(key), box, color);

    internal static Label Text(Node parent, string text, Rect2 box, int pixels, string color = "ffffff", int outline = 4)
    {
        var label = Put(parent, new Label
        {
            Text = text, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        }, box);
        label.AddThemeFontOverride("font", Lettering);
        label.AddThemeFontSizeOverride("font_size", pixels);
        label.AddThemeColorOverride("font_color", new Color(color));
        label.AddThemeColorOverride("font_outline_color", new Color("160e20df"));
        label.AddThemeConstantOverride("outline_size", outline);
        return label;
    }

    internal static void HideParts(Node root, params string[] names)
    {
        foreach (var name in names) root.GetNodeOrNull<CanvasItem>(name)?.Hide();
    }
}
