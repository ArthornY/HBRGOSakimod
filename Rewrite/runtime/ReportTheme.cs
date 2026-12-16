using Godot;

namespace HBRGOSakiMod.Runtime;

internal static class ReportTheme
{
    internal static void Style(Button button)
    {
        HudStyle.Text(button, 19, new Color("f0d8e9"));
        button.AddThemeStyleboxOverride("normal", HudStyle.Box("3b2d42", "8d6f94"));
        button.AddThemeStyleboxOverride("hover", HudStyle.Box("51405a", "ddb4d4"));
        button.AddThemeStyleboxOverride("pressed", HudStyle.Box("2f2335", "ddb4d4"));
        button.AddThemeStyleboxOverride("focus", HudStyle.Box("00000000", "f0d8e9"));
        button.CustomMinimumSize = new(108, 40);
    }

    internal static void Style(ConfirmationDialog dialog)
    {
        var panel = HudStyle.Box("171922", "776081", 10);
        panel.ContentMarginLeft = panel.ContentMarginRight = 24;
        panel.ContentMarginTop = panel.ContentMarginBottom = 18;
        dialog.AddThemeStyleboxOverride("panel", panel);
        Style(dialog.GetOkButton());
        Style(dialog.GetCancelButton());
        HudStyle.Text(dialog.GetLabel(), 18, new Color("cbc0d0"));
    }
}
