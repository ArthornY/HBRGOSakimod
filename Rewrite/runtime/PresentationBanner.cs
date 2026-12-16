using Godot;
using static HBRGOSakiMod.Runtime.ManualStyle;

namespace HBRGOSakiMod.Runtime;

// Attached to the combat room. A transition frees the player and outstanding cues together.
public partial class PresentationBanner : Control
{
    private readonly Queue<Caption> messages = [];
    private PanelContainer? strip;
    private double age, duration;
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 120;
        SetProcess(false);
    }

    internal void Post(Caption message)
    {
        messages.Enqueue(message);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (strip == null)
        {
            if (!messages.TryDequeue(out var message)) { SetProcess(false); return; }
            strip = Panel(this, new Color("102238f0"), 14);
            var line = Row(strip);
            if (message.Image is { } source && ResourceLoader.Exists(source) && GD.Load<Texture2D>(source) is { } texture)
                line.AddChild(new TextureRect { Texture = texture, CustomMinimumSize = new(220, 125),
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize });
            var prose = Column(line, 8);
            Text(prose, message.Speaker, 21, Gold);
            var text = Text(prose, message.Text, 23, White, true, true);
            text.CustomMinimumSize = new(420, 45);
            IgnoreInput(strip);
            var voice = PresentationCue.Play(strip, message.Sound);
            duration = Math.Clamp(voice?.Stream.GetLength() + .2 ?? message.Duration, 1.2, 9);
            age = 0;
        }
        age += delta;
        var viewport = GetViewportRect().Size;
        float scale = Math.Clamp(viewport.X / 1820f, .55f, 1.3f);
        float opacity = (float)Math.Clamp(Math.Min(age / .17, (duration - age) / .22), 0, 1);
        strip.Modulate = new Color(1, 1, 1, opacity);
        strip.Scale = Vector2.One * scale;
        strip.Position = new Vector2((viewport.X - strip.Size.X * scale) * .5f - 36 * (1 - opacity), viewport.Y * .085f);
        if (age < duration) return;
        strip.QueueFree();
        strip = null;
    }

    private static void IgnoreInput(Control element)
    {
        element.MouseFilter = MouseFilterEnum.Ignore;
        foreach (var child in element.GetChildren().OfType<Control>()) IgnoreInput(child);
    }
}
