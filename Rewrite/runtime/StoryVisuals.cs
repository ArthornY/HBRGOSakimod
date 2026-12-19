using System.Text;
using Godot;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Story;
using static HBRGOSakiMod.Runtime.ManualStyle;
using SceneFrame = HBRGOSakiMod.Story.Frame;

namespace HBRGOSakiMod.Runtime;

public partial class StoryStage
{
    private const int BodySize = StoryChrome.TextSize;
    private Control nameplate = null!;
    private ShaderMaterial blur = null!;
    private readonly Dictionary<string, Texture2D?> textures = [];
    private Control stage = null!, cast = null!, options = null!, dialogue = null!, thumbnail = null!;
    private Label speech = null!, speaker = null!;
    private TextureRect scene = null!, oldScene = null!;
    private Button advance = null!, previous = null!;
    private SceneFrame? last;
    private float fade;

    private static T Place<T>(T item, float x, float y, float width, float height) where T : Control
    {
        item.Position = new(x, y);
        item.Size = new(width, height);
        return item;
    }

    private static T Layer<T>(Control parent, T item, float x = 0, float y = 0, float width = 1600, float height = 900)
        where T : Control
    {
        item.MouseFilter = MouseFilterEnum.Ignore;
        parent.AddChild(item);
        return Place(item, x, y, width, height);
    }

    private static TextureRect Image(Control parent, Texture2D? texture, float x = 0, float y = 0,
        float width = 1600, float height = 900) => Layer(parent, new TextureRect
        {
            Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale
        }, x, y, width, height);

    private Texture2D? Artwork(string? path)
    {
        if (!SoundCue.SafeResource(path, "res://images/")) return null;
        if (!textures.TryGetValue(path!, out var item))
            textures[path!] = item = ResourceLoader.Exists(path!) ? GD.Load<Texture2D>(path!) : null;
        return item;
    }

    private static Label Words(Control parent, string value, int size, float x, float y, float width, float height,
        bool centered = false, bool wrap = false)
    {
        // Wrapping a populated zero-width label gives it a tall minimum size.
        // Establish the final text box before the first layout pass with text.
        var label = Layer(parent, new Label
        {
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, MaxLinesVisible = wrap ? 2 : 1
        }, x, y, width, height);
        var font = StoryChrome.Font;
        label.AddThemeFontOverride("font", font);
        label.AddThemeColorOverride("font_color", Colors.White);
        label.AddThemeColorOverride("font_outline_color", new Color("101120d0"));
        label.AddThemeConstantOverride("outline_size", 5);
        if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        while (size > 16 && value.Length > 0)
        {
            if (wrap ? Fits(label, value, size) : font.GetStringSize(value, fontSize: size).X <= width &&
                font.GetHeight(size) <= height) break;
            size--;
        }
        label.AddThemeFontSizeOverride("font_size", size);
        label.Text = value;
        return label;
    }

    private static void Transparent(Button button)
    {
        foreach (string style in new[] { "normal", "hover", "focus", "pressed", "disabled" })
            button.AddThemeStyleboxOverride(style, new StyleBoxEmpty());
    }

    private void Build()
    {
        var baseColor = Layer(this, new ColorRect { Color = new("0c0e20") });
        baseColor.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stage = Layer(this, new Control { ClipContents = true });
        oldScene = Image(stage, null);
        scene = Image(stage, null);
        scene.StretchMode = oldScene.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        scene.Material = blur = StoryChrome.Defocus();
        cast = Layer(stage, new Control());
        dialogue = Layer(stage, new Control());
        (nameplate, speaker, speech) = StoryChrome.Dialogue(dialogue);
        thumbnail = Layer(dialogue, new Control());
        advance = Place(ActionButton(dialogue, "", Advance), 0, 625, 1600, 275);
        Transparent(advance);
        advance.TooltipText = HudStyle.Tr("继续", "Continue");
        options = Layer(stage, new Control());
        previous = Place(ActionButton(stage, HudStyle.Tr("上一句", "Back"), Back), 34, 110, 118, 52);
    }

    private void Fit()
    {
        float scale = Math.Max(.01f, Math.Min(Size.X / 1600, Size.Y / 900));
        stage.Scale = new(scale, scale);
        stage.Position = new((Size.X - 1600 * scale) / 2, Size.Y - 900 * scale);
    }

    private bool Fits(string text) => Fits(speech,text);

    internal static bool Fits(Label box, string text, int pixels = BodySize)
    {
        using var measurement = new TextParagraph
        {
            Width = box.Size.X,
            BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound |
                TextServer.LineBreakFlag.Adaptive,
            LineSpacing = box.GetThemeConstant("line_spacing")
        };
        measurement.AddString(text, box.GetThemeFont("font"), pixels);
        return measurement.GetLineCount() <= 2 && measurement.GetSize().Y <= box.Size.Y;
    }

    private void DrawFrame()
    {
        var frame = view.Current;
        if (frame.Background != last?.Background)
        {
            var image = Artwork(frame.Background) ?? Artwork(Model.Book.Presentation.Background);
            oldScene.Texture = scene.Texture;
            scene.Texture = image;
            fade = oldScene.Texture == null || scene.Texture == null ? 1 : 0;
            Fade(0);
        }
        if (last?.Cast != frame.Cast)
        {
            Clear(cast);
            foreach (var actor in frame.Cast)
            {
                if (Artwork(actor.Image) is not { } art || actor.Height <= 0) continue;
                var box = actor.Place(art.GetWidth(), art.GetHeight());
                var sprite = Image(cast, art, box.X, box.Y, box.Width, box.Height);
                sprite.FlipH = actor.FlipX;
                sprite.Modulate = new(1, 1, 1, Math.Clamp(actor.Opacity, 0, 1));
            }
        }
        last = frame;
        focused = false;
        Target = null;
        previous.Visible = view.Position > 0 && !view.Submitted;
        blur.SetShaderParameter("radius", view.AtOptions ? 8f : 0f);
        dialogue.Visible = !view.AtOptions;
        options.Visible = view.AtOptions;
        Clear(options);
        Clear(thumbnail);
        voteLabels.Clear();
        if (view.AtOptions)
        {
            Offer();
            return;
        }
        Target = advance;
        StoryChrome.Nameplate(nameplate, speaker, frame.Speaker);
        speech.Text = frame.Text;
        speech.AddThemeColorOverride("font_color", frame.Thought ? new Color("e0ecff") : Colors.White);
        if (Artwork(frame.Portrait) is { } portrait) Portrait(thumbnail, portrait, frame.Layout);
        Reveal();
    }

    private void Fade(double delta)
    {
        fade = Math.Min(1, fade + (float)delta * 6);
        scene.Modulate = new(1, 1, 1, fade);
        if (fade == 1) oldScene.Texture = null;
    }

    private void Reveal()
    {
        speech.VisibleCharacters = view.Complete ? -1 : view.Revealed.EnumerateRunes().Count();
    }

    private static Panel Mask(Control parent, float x, float y, float width, float height, int radius)
    {
        var mask = Layer(parent, new Panel { ClipChildren = ClipChildrenMode.Only }, x, y, width, height);
        var round = ManualStyle.Box(Colors.White);
        round.SetCornerRadiusAll(radius);
        mask.AddThemeStyleboxOverride("panel", round);
        return mask;
    }

    internal static void Portrait(Control thumbnail, Texture2D texture, PortraitLayout layout)
    {
        float diameter = Math.Clamp(layout.Size, 1, 900);
        var mask = Mask(thumbnail, layout.X, layout.Y, diameter, diameter, (int)(diameter / 2));
        float scaled = diameter * Math.Clamp(layout.ImageScale, .1f, 20) /
            Math.Max(1, Math.Min(texture.GetWidth(), texture.GetHeight()));
        float width = texture.GetWidth() * scaled, height = texture.GetHeight() * scaled;
        Image(mask, texture, (diameter - width) / 2 + layout.ImageOffsetX,
            (diameter - height) / 2 + layout.ImageOffsetY, width, height);
        var rim = Layer(thumbnail, new Panel(), layout.X, layout.Y, diameter, diameter);
        var frame = ManualStyle.Box(Colors.Transparent);
        frame.BorderColor = Colors.White;
        frame.SetBorderWidthAll(4);
        frame.SetCornerRadiusAll((int)(diameter / 2));
        rim.AddThemeStyleboxOverride("panel", frame);
    }
}
