using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace HBRGOSakiMod.Runtime;

internal static class HudStyle
{
    internal static readonly Color Ice = new("76e8ee"), Gold = new("ffd076"), White = new("f2f6ff");
    internal static string Tr(string zh, string en) => LocManager.Instance?.Language == "zhs" ? zh : en;

    internal static void Text(Control item, int size, Color? color = null)
    {
        if (FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Regular) is { } font)
            item.AddThemeFontOverride("font", font);
        item.AddThemeFontSizeOverride("font_size", size);
        item.AddThemeColorOverride("font_color", color ?? White);
    }

    internal static StyleBoxFlat Box(string background, string edge, int corner = 7)
    {
        var box = new StyleBoxFlat { BgColor = new Color(background), BorderColor = new Color(edge) };
        box.SetCornerRadiusAll(corner);
        box.SetBorderWidthAll(1);
        return box;
    }

    internal static Button Action(string label, Action handler, Color? color = null)
    {
        var button = new Button
        {
            Text = label, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            FocusMode = Control.FocusModeEnum.All, ClipText = true
        };
        Text(button, 17, color);
        button.AddThemeStyleboxOverride("normal", Box("1a3150", "395377"));
        button.AddThemeStyleboxOverride("hover", Box("294d69", "73ccd8"));
        button.AddThemeStyleboxOverride("pressed", Box("183851", "ffd076"));
        button.AddThemeStyleboxOverride("disabled", Box("19253a", "2c3d53"));
        button.AddThemeStyleboxOverride("focus", Box("00000000", "ffd076"));
        button.AddThemeColorOverride("font_disabled_color", new Color("91a0b6"));
        button.Pressed += handler;
        return button;
    }
}
