using Godot;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace HBRGOSakiMod.Runtime;

internal static partial class CombatVisual
{
    internal static bool ShowDrive(Player player, string dialogue, float? voice)
    {
        if (NCombatRoom.Instance is not { } room || !room.IsInsideTree() || room.IsQueuedForDeletion()) return false;
        DriveCurtain? screen = null;
        try
        {
            if (!ResourceLoader.Exists(DriveFrame.Art) || GD.Load<Texture2D>(DriveFrame.Art) is not { } cut) return false;
            screen = new DriveCurtain { Artwork = cut, Quote = dialogue, Duration = DriveFrame.Duration(voice),
                Token = DriveHost.CurrentToken(player), Viewer = player };
            room.AddChild(screen);
            return screen.IsInsideTree();
        }
        catch (Exception error)
        {
            if (GodotObject.IsInstanceValid(screen)) screen!.QueueFree();
            GD.PushWarning("[HBRGOSakiMod] OD cut-in unavailable. " + error.Message);
            return false;
        }
    }
}

// The voice is owned by PresentationCue. This canvas belongs to a single
// activation and follows its token even during the initial hand swap.
public sealed partial class DriveCurtain : CanvasLayer
{
    internal Texture2D Artwork { get; init; } = null!;
    internal string Quote { get; init; } = "";
    internal float Duration { get; init; }
    internal object? Token { get; init; }
    internal Player Viewer { get; init; } = null!;
    private float time, leaving;
    private Control plane = null!;
    private TextureRect face = null!;
    private Label speech = null!;
    private Polygon2D bubble = null!;
    private ShaderMaterial zoom = null!, ink = null!;
    private readonly Line2D[] traces = new Line2D[4];
    private readonly (ColorRect Light, float Speed, float Height)[] lights = new (ColorRect, float, float)[42];
    private static readonly Vector2[] Edges = [new(-.35f,-.5f), new(.2f,-.5f), new(.4f,.5f), new(-.13f,.5f)];

    private const string Grade = """
        shader_type canvas_item;
        uniform sampler2D behind : hint_screen_texture, filter_linear, repeat_disable;
        uniform float pulse;
        uniform float tint;
        uniform float strength;
        void fragment() {
            vec2 v = SCREEN_UV - vec2(0.5);
            vec2 mid = SCREEN_UV - v * (0.038 * pulse);
            vec3 rgb = vec3(0.0);
            for (int i = -2; i <= 2; ++i) {
                rgb += 0.2 * texture(behind, mid + float(i) * v * (0.0275 * pulse)).rgb;
            }
            vec3 violet = vec3(0.055, 0.0, 0.075) + rgb * vec3(1.08, 0.72, 1.16);
            COLOR = vec4(mix(rgb, violet, tint) + pulse * vec3(0.11, 0.046, 0.1), strength);
        }
        """;
    private const string Glint = """
        shader_type canvas_item;
        uniform float shine;
        void fragment() {
            COLOR.rgb += (vec3(1.0) - COLOR.rgb) * shine;
        }
        """;

    private static ShaderMaterial Paint(string code) => new() { Shader = new Shader { Code = code } };
    private static T Put<T>(Node parent, T control) where T : Control
    {
        control.MouseFilter = Control.MouseFilterEnum.Ignore;
        parent.AddChild(control);
        return control;
    }

    public override void _Ready()
    {
        Layer = 100;
        ProcessMode = ProcessModeEnum.Always;
        plane = Put(this, new Control());
        plane.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        zoom = Paint(Grade);
        ink = Paint(Glint);
        Put(plane, new ColorRect { Material = zoom }).SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        using var random = new RandomNumberGenerator { Seed = 310350335812 };
        using var positions = new RandomNumberGenerator { Seed = 91539901075268 };
        for (int i = 0; i < lights.Length; ++i)
        {
            float gain = random.RandfRange(.65f, 1);
            Vector2 extent = new(random.RandfRange(7, 34), random.RandfRange(1, 3.2f));
            var glint = Put(plane, new ColorRect
            {
                Position = new(positions.RandfRange(-extent.X, plane.Size.X), 0), Size = extent,
                Color = new(1, gain * random.RandfRange(.42f, .78f), random.RandfRange(.86f, 1), random.RandfRange(.28f, .78f))
            });
            float altitude = random.Randf();
            lights[i] = (glint, random.RandfRange(95, 285), altitude);
        }
        for (int i = 0; i < traces.Length; i++)
            plane.AddChild(traces[i] = new Line2D { Antialiased = true });
        face = Put(plane, new TextureRect { Texture = Artwork, Material = ink, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize });
        bubble = new Polygon2D { Color = new Color("fffdf8") };
        face.AddChild(bubble);
        speech = Put(face, new Label
        {
            Text = Quote, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        });
        speech.AddThemeColorOverride("font_color", Colors.Black);
        Render(0);
    }

    public override void _Process(double delta)
    {
        if (Token == null || DriveHost.CurrentToken(Viewer) != Token || !HBRGOSakiConfig.ModUI) leaving += (float)delta;
        else time += (float)delta;
        if (leaving >= DriveFrame.Exit) { QueueFree(); return; }
        Render((float)delta);
    }

    private void Render(float step)
    {
        // Prevent the release of the activation click from selecting cards
        // during the cut-in. The background tint alone never blocks input.
        plane.MouseFilter = time < Duration && leaving == 0 ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
        var size = plane.Size;
        if (size.X < 1 || size.Y < 1) return;
        var frame = DriveFrame.At(time, Duration);
        float visible = 1 - leaving / DriveFrame.Exit;
        zoom.SetShaderParameter("strength", visible);
        zoom.SetShaderParameter("pulse", frame.Rush);
        zoom.SetShaderParameter("tint", frame.Tint);
        foreach (var (light, speed, fraction) in lights)
        {
            float x = light.Position.X + step * speed * (1 + 2.8f * Math.Max(0, 1 - time / Duration));
            light.Position = new(x > size.X + light.Size.X ? -light.Size.X : x, fraction * size.Y);
            light.Modulate = new(1, 1, 1, frame.Lights * visible);
        }
        face.Visible = frame.Alpha > 0;
        if (!face.Visible)
        {
            foreach (var trace in traces) trace.Hide();
            return;
        }
        float span = Math.Min(size.Y * 1.16f, size.X * .68f);
        var center = size * new Vector2(frame.X, frame.Y);
        if (face.Size.X != span) Layout(span);
        face.Position = center - face.PivotOffset;
        face.Scale = Vector2.One * frame.Zoom;
        face.Rotation = frame.Angle;
        face.Modulate = new(1, 1, 1, frame.Alpha * visible);
        speech.Modulate = bubble.Modulate = new(1, 1, 1, frame.Bubble);
        ink.SetShaderParameter("shine", frame.White);
        float fade = Math.Abs(frame.Trails) * frame.Alpha * visible;
        float t = time / Duration;
        var tail = frame.Trails > 0
            ? (size * new Vector2(.33f, -.16f)).Normalized() * (.12f * size.X * (1 - t * 3))
            : (size * new Vector2(-.27f, -.26f)).Normalized() * (.14f * size.X * (60 * t - 43) / 17);
        for (int i = 0; i < traces.Length; ++i)
        {
            var trace = traces[i];
            trace.Visible = fade > .01f;
            if (!trace.Visible) continue;
            var corner = center + Edges[i].Rotated(frame.Angle) * span * frame.Zoom;
            trace.Width = Math.Max(2, size.Y * .003f);
            trace.DefaultColor = new(1, .94f, 1, fade);
            trace.Points = [corner, corner + tail];
        }
    }

    private void Layout(float span)
    {
        face.Size = Vector2.One * span;
        face.PivotOffset = face.Size / 2;
        var extent = new Vector2(.58f, .22f) * span;
        var origin = new Vector2(.20f, .10f) * span;
        // Percentage points around the speech balloon, clockwise from its left edge.
        (int X, int Y)[] corners =
        [
            (0,18), (7,13), (9,2), (20,9), (31,3), (43,8), (55,0), (66,8), (78,3), (90,10), (98,7),
            (96,22), (100,34), (96,47), (100,62), (92,68), (96,82), (82,78), (73,90), (59,84),
            (53,114), (47,87), (34,94), (23,84), (10,90), (8,75), (0,68), (4,52), (0,40), (5,29)
        ];
        bubble.Polygon = corners.Select(pt => origin + extent * new Vector2(pt.X, pt.Y) / 100).ToArray();
        speech.Size = extent * new Vector2(.82f, .64f);
        speech.Position = origin + extent * new Vector2(.09f, .13f);
        float ratio = Quote.Length switch { <= 10 => .048f, <= 18 => .04f, <= 28 => .033f, _ => .027f };
        HudStyle.Text(speech, Math.Max(18, (int)(span * ratio)), Colors.Black);
    }
}
