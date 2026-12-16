using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
public sealed partial class CursorEffects : Node2D
{
    private static readonly Image?[] frames = new Image[CursorPress.Steps + 1];
    private static readonly System.Reflection.MethodInfo Update = AccessTools.Method(typeof(NCursorManager), "UpdateCursor");
    private static int frame;
    private static Vector2 Hotspot => new Vector2(12, 10) * CursorPress.Scale(frame);
    private readonly Queue<(Vector2 Point, double Start)> rings = new();
    private readonly CursorPress press = new();
    private static double Now => Time.GetTicksUsec() / 1_000_000d;

    // Workshop initialization can finish after the cursor manager enters the
    // tree. Both paths defer to the same game-owned layer, including on reload.
    [HarmonyPostfix, HarmonyPatch(typeof(NCursorManager), "_EnterTree")]
    internal static void EnsureInstalled() => Callable.From(Install).CallDeferred();

    private static void Install()
    {
        if (NGame.Instance is not { } game || !IsInstanceValid(game) ||
            !game.IsInsideTree() || game.IsQueuedForDeletion()) return;
        if (!game.HasNode("SakiPointer"))
        {
            var layer = new CanvasLayer { Name = "SakiPointer", Layer = 120, ProcessMode = ProcessModeEnum.Always };
            layer.AddChild(new CursorEffects());
            game.AddChild(layer);
        }
        Refresh();
    }

    private static void Refresh()
    {
        if (NGame.Instance?.CursorManager is { } manager && IsInstanceValid(manager) &&
            manager.IsInsideTree() && !manager.IsQueuedForDeletion()) Update.Invoke(manager, null);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NCursorManager), "RefreshCursorShown")]
    private static void Restore(NCursorManager __instance)
    {
        if (Input.MouseMode != Input.MouseModeEnum.Hidden) Update.Invoke(__instance, null);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NCursorManager), "UpdateCursor")]
    private static void Apply(ref Image ____cursorTilted, ref Image ____cursorNotTilted)
    {
        if (frames[0] == null)
        {
            var artwork = GD.Load<Texture2D>(WorkshopHud.Cursor)?.GetImage();
            if (artwork == null || artwork.IsEmpty() || artwork.IsCompressed() && artwork.Decompress() != Error.Ok) return;
            artwork.Convert(Image.Format.Rgba8);
            frames[0] = artwork;
        }
        if (frames[frame] == null)
        {
            var scaled = (Image)frames[0]!.Duplicate();
            float scale = CursorPress.Scale(frame);
            scaled.Resize(Mathf.RoundToInt(scaled.GetWidth() * scale), Mathf.RoundToInt(scaled.GetHeight() * scale),
                Image.Interpolation.Lanczos);
            frames[frame] = scaled;
        }
        var current = frames[frame]!;
        if (____cursorNotTilted == current && ____cursorTilted == current) return;
        ____cursorTilted = ____cursorNotTilted = current;
        Input.SetCustomMouseCursor(current, Input.CursorShape.PointingHand, Hotspot);
        Input.SetCustomMouseCursor(current, Input.CursorShape.Help, Hotspot);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NCursorManager), "HotSpot", MethodType.Getter)]
    private static void Anchor(Image ____cursorNotTilted, Vector2? ____overriddenHotSpot, ref Vector2 __result)
    {
        if (____overriddenHotSpot == null && frames[frame] != null && ____cursorNotTilted == frames[frame])
            __result = Hotspot;
    }

    public override void _Ready() => SetProcess(false);

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) return;
        double now = Now;
        press.Set(mouse.Pressed, now);
        if (mouse.Pressed)
        {
            if (rings.Count == 24) rings.Dequeue();
            rings.Enqueue((GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position, now));
        }
        Animate(now);
    }

    public override void _Process(double delta) => Animate(Now);

    private void Animate(double now)
    {
        while (rings.TryPeek(out var ring) && now - ring.Start >= CursorPress.Lifetime) rings.Dequeue();
        int next = press.Frame(now);
        if (frame != next)
        {
            frame = next;
            Refresh();
        }
        QueueRedraw();
        SetProcess(rings.Count != 0 || frame != (press.Down ? CursorPress.Steps : 0));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut || what == NotificationApplicationFocusOut) ResetAnimation();
    }

    public override void _ExitTree() => ResetAnimation();

    private void ResetAnimation()
    {
        press.Reset();
        rings.Clear();
        Animate(Now);
    }

    public override void _Draw()
    {
        double now = Now;
        foreach (var (p, started) in rings)
        {
            float age = (float)Math.Max(0, now - started);
            if (age >= CursorPress.Lifetime) continue;
            float remaining = 1 - age / (float)CursorPress.Lifetime;
            float travel = 1 - remaining * remaining * remaining;
            float fade = MathF.Pow(remaining, 1.6f);
            Ring(p, 7 + 48 * travel, fade);
            float echo = 1 - (age - .055f) / .38f;
            if (echo is > 0 and <= 1) Ring(p, 41 - 36 * echo * echo, .45f * echo);
            if (age < .12f)
            {
                float flash = age / .12f;
                DrawCircle(p, 4 + 8 * flash, new Color(1, .86f, .98f, .35f * (1 - flash)), true, -1, true);
            }
            for (int i = 0; i < 6; i++)
            {
                float size = (i % 2 == 0 ? 3.2f : 2.2f) * fade;
                if (size < .05f) continue;
                Vector2 at = p + Vector2.FromAngle(Mathf.Tau * i / 6 - Mathf.Pi / 2) * (10 + 42 * travel);
                Vector2 dx = Vector2.Right * size, dy = Vector2.Down * (1.5f * size);
                DrawPrimitive([at - dy, at + dx, at + dy, at - dx], [new Color(1, .78f, .96f, .9f * fade)], []);
            }
        }
    }

    private void Ring(Vector2 p, float radius, float alpha)
    {
        DrawArc(p, radius, 0, Mathf.Tau, 64, new Color(1, .34f, .8f, alpha * .1f), 8, true);
        DrawArc(p, radius, 0, Mathf.Tau, 64, new Color(1, .52f, .88f, alpha * .38f), 3.4f, true);
        DrawArc(p, radius, 0, Mathf.Tau, 64, new Color(1, .91f, .99f, alpha * .95f), 1.2f, true);
    }
}
