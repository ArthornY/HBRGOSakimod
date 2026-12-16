using Godot;

namespace HBRGOSakiMod.Runtime;

internal static class StoryChrome
{
    internal const int TextSize = 44;
    private const string Face = "res://fonts/story/DFPKingGothicSC-Regular-novel.ttf";
    private static Font? novel;
    internal static Font Font => novel ??= new FontVariation
    {
        BaseFont = GD.Load<Font>(Face), Fallbacks = [HudArt.Lettering]
    };

    internal static (Control Plate, Label Speaker, Label Body) Dialogue(Control parent)
    {
        HudArt.Put(parent, new ColorRect { Color = new Color("000000ad") }, new(0, 625, 1600, 275));
        var plate = HudArt.Put(parent, new Control(), new(114, 540, 225, 74));
        HudArt.Put(plate, new ColorRect { Color = Colors.Black }, new(-22.5f, 9, 3, 56));
        foreach (int y in new[] { -2, 76 })
        {
            var end = HudArt.Put(plate, new Panel(), new(-28, y - 7, 14, 14));
            var style = new StyleBoxFlat { BgColor = Colors.Black };
            style.SetCornerRadiusAll(7);
            end.AddThemeStyleboxOverride("panel", style);
        }
        HudArt.Put(plate, new ColorRect { Color = new Color("00000099") }, default)
            .SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var speaker = StoryText(plate, new(29, 0, 169, 74), 36);
        speaker.ClipText = true;
        speaker.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var body = StoryText(parent, new(230, 680, 1240, 174), TextSize);
        body.VerticalAlignment = VerticalAlignment.Top;
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddThemeConstantOverride("line_spacing", Mathf.RoundToInt(60 - Font.GetHeight(TextSize)));
        return (plate, speaker, body);
    }

    private static Label StoryText(Control parent, Rect2 bounds, int pixels)
    {
        var item = HudArt.Text(parent, "", bounds, pixels, outline: 1);
        item.HorizontalAlignment = HorizontalAlignment.Left;
        item.AddThemeFontOverride("font", Font);
        item.AddThemeColorOverride("font_shadow_color", new Color("292929e6"));
        item.AddThemeColorOverride("font_outline_color", new Color("8c8c8ca6"));
        item.AddThemeConstantOverride("shadow_offset_x", 2);
        item.AddThemeConstantOverride("shadow_offset_y", 2);
        return item;
    }

    internal static void Nameplate(Control plate, Label speaker, string name)
    {
        plate.Visible = !string.IsNullOrWhiteSpace(name);
        if (!plate.Visible) return;
        speaker.Text = speaker.TooltipText = name;
        float width = Math.Clamp(Font.GetStringSize(name, fontSize: 36).X + 56, 225, 700);
        plate.Size = new(width, 74);
        speaker.Size = new(width - 56, 74);
    }

    internal static ShaderMaterial Defocus() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                uniform float radius = 0.0;
                void fragment() {
                    vec4 color = vec4(0.);
                    for (int y = -1; y <= 1; y++) {
                        for (int x = -1; x <= 1; x++) {
                            vec2 dir = vec2(float(x), float(y));
                            vec2 sample_uv = UV + dir * TEXTURE_PIXEL_SIZE * radius;
                            color += texture(TEXTURE, sample_uv) * (2. - abs(dir.x)) * (2. - abs(dir.y));
                        }
                    }
                    COLOR = color * 0.0625;
                }
                """
        }
    };
}
