using Godot;
using HarmonyLib;
using HBRGOSakiMod.Settings;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace HBRGOSakiMod.Runtime;

// Draw on the monitor already present in the player's portrait. The source
// texture remains untouched, including when a card node changes its model.
[HarmonyPatch(typeof(NCard), "Reload")]
public partial class SettingsMonitor : Control
{
    private static void Postfix(NCard __instance)
    {
        if (!__instance.IsNodeReady()) return;
        const string key = "HbrOverworkMonitor";
        foreach (string path in new[] { "%Portrait", "%AncientPortrait" })
        {
            if (__instance.GetNodeOrNull<TextureRect>(path) is not { } face) continue;
            var display = face.GetNodeOrNull<SettingsMonitor>(key);
            if (__instance.Model is not OverworkHbrgoSaki || BulletinEntry.Last is not { } page ||
                face.Texture is not { } image || image.GetWidth() != 1448 || image.GetHeight() != 1086)
            {
                display?.Hide();
                continue;
            }
            if (display == null)
            {
                display = new SettingsMonitor { Name = key, MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
                face.AddChild(display);
                display.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            }
            display.Show();
            display.Refresh(page);
        }
    }

    private SubViewport render = null!;
    private Polygon2D monitor = null!;
    private Label heading = null!;
    private Label[] entries = [];
    private PublicPage? current;

    private Label Line(Rect2 bounds, int size, Color ink)
    {
        var line = new Label
        {
            Position = bounds.Position, Size = bounds.Size, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore
        };
        HudStyle.Text(line, size, ink);
        render.AddChild(line);
        return line;
    }

    public override void _Ready()
    {
        render = new SubViewport
        {
            Size = new(1024, 720), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        AddChild(render);
        render.AddChild(new ColorRect { Color = new("eee7d0"), Size = new(1024, 720) });
        render.AddChild(new ColorRect { Color = new("57422e"), Size = new(1024, 80) });
        heading = Line(new(26, 14, 970, 60), 36, new("ffefbd"));
        entries = Enumerable.Range(0, 4).Select(index =>
        {
            var line = Line(new(26, 98 + 154 * index, 970, 144), 25, new("33271d"));
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            line.MaxLinesVisible = 4;
            return line;
        }).ToArray();
        monitor = new Polygon2D
        {
            Texture = render.GetTexture(), UV = [new(0, 0), new(1024, 0), new(1024, 720), new(0, 720)]
        };
        AddChild(monitor);
        Resized += Place;
        Place();
    }

    private void Place()
    {
        if (GetParent() is not TextureRect face || Size.X <= 0 || Size.Y <= 0) return;
        var scale = Size / new Vector2(1448, 1086);
        if (face.StretchMode == TextureRect.StretchModeEnum.KeepAspectCovered)
            scale = Vector2.One * Math.Max(scale.X, scale.Y);
        else if (face.StretchMode is TextureRect.StretchModeEnum.KeepAspect or TextureRect.StretchModeEnum.KeepAspectCentered)
            scale = Vector2.One * Math.Min(scale.X, scale.Y);
        monitor.Scale = scale;
        monitor.Position = (Size - new Vector2(1448, 1086) * scale) / 2;
        monitor.Polygon = [new(106, 65), new(513, 108), new(529, 352), new(122, 348)];
    }

    private void Refresh(PublicPage page)
    {
        if (page == current) return;
        current = page;
        heading.Text = $"NGA   ·   {page.Author}   ·   {page.Subject}";
        for (int i = 0; i < entries.Length; i++) entries[i].Text = page.Excerpts.ElementAtOrDefault(i) ?? "";
        render.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
