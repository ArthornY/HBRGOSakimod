using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.TestSupport;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(CardModel), nameof(CardModel.Portrait), MethodType.Getter)]
internal static class PhantomArt
{
    private static PhantomStudio? studio;

    private static void Postfix(CardModel __instance, ref Texture2D __result)
    {
        if (__instance is PhantomChoiceHbrgoSaki { Entry: { } entry } && Portrait(entry.Monster) is { } image)
            __result = image;
    }

    internal static void Thumbnail(Control row, string key)
    {
        if (Portrait(key, true) is not { } texture) return;
        row.AddChild(new TextureRect { Texture = texture, MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new(100,75), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
    }

    private static Texture2D? Portrait(string key, bool cutout = false)
    {
        if (TestMode.IsOn || Engine.GetMainLoop() is not SceneTree tree) return null;
        try
        {
            if (!GodotObject.IsInstanceValid(studio))
            {
                studio = new PhantomStudio { Name = "HbrgoPhantomStudio" };
                tree.Root.CallDeferred(Node.MethodName.AddChild, studio);
            }
            return studio!.Photo(key, cutout);
        }
        catch (Exception error)
        {
            GD.PushWarning($"[HBRGOSakiMod] Cannot prepare {key}. {error.Message}");
            return null;
        }
    }
}

// Capture one creature at a time. The texture object stays bound to every
// existing card while the off-screen renderer fills it on the main thread.
public sealed partial class PhantomStudio : Node
{
    private sealed class Job(string key, bool transparent)
    {
        internal readonly string Key = key;
        internal readonly bool Cutout = transparent;
        internal readonly ImageTexture Output = Blank(transparent);
        internal int Attempts;
        internal long Retry;
    }

    private readonly Queue<Job> waiting = [];
    private readonly Dictionary<(string, bool), Job> photos = [];
    private bool busy;

    private static ImageTexture Blank(bool cutout)
    {
        using var image = Sheet(cutout);
        return ImageTexture.CreateFromImage(image);
    }

    private static Image Sheet(bool transparent)
    {
        var image = Image.CreateEmpty(PhotoBounds.CardWidth, PhotoBounds.CardHeight, false, Image.Format.Rgba8);
        image.Fill(transparent ? Colors.Transparent : Colors.White);
        return image;
    }

    internal Texture2D Photo(string key, bool cutout)
    {
        if (!photos.TryGetValue((key, cutout), out var job))
        {
            if (photos.Count >= 128) photos.Remove(photos.Keys.First());
            photos.Add((key, cutout), job = new(key, cutout));
        }
        if (job.Attempts < 3 && job.Retry <= System.Environment.TickCount64)
        {
            job.Retry = long.MaxValue;
            job.Attempts++;
            waiting.Enqueue(job);
            SetProcess(true);
        }
        return job.Output;
    }

    public override void _Process(double delta)
    {
        if (busy) return;
        if (waiting.TryDequeue(out var job)) _ = Capture(job);
        else SetProcess(false);
    }

    private static void Pose(Node root)
    {
        if (root is GpuParticles2D or CpuParticles2D)
        {
            ((CanvasItem)root).Hide();
            root.ProcessMode = ProcessModeEnum.Disabled;
            return;
        }
        if (root is AnimatedSprite2D { SpriteFrames: { } frames } sprite)
        {
            sprite.Pause();
            foreach (string key in new[] { "idle_loop", "idle", "Idle", sprite.Animation.ToString(), "default" })
            {
                if (!frames.HasAnimation(key) || frames.GetFrameCount(key) == 0) continue;
                sprite.Animation = key;
                sprite.Frame = 0;
                break;
            }
        }
        foreach (var child in root.GetChildren()) Pose(child);
    }

    private async Task Capture(Job job)
    {
        busy = true;
        SubViewport? stage = null;
        try
        {
            var model = ThirtyABridge.Find(job.Key);
            if (model == null) return;
            string type = model.GetType().Name;
            if (PhotoBounds.FixedArt(type) is { } path && ResourceLoader.Exists(path) &&
                GD.Load<Texture2D>(path) is { } art)
            {
                using var source = art.GetImage();
                Develop(source, job);
                return;
            }
            stage = new SubViewport { TransparentBg = true, Size = new(1024,768), Disable3D = true, GuiDisableInput = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(stage);
            var camera = new Node2D();
            stage.AddChild(camera);
            var unit = model.CreateVisuals();
            camera.AddChild(unit);
            unit.UpdatePhobiaMode(model);
            Pose(unit);
            if (unit.HasSpineAnimation && !unit.IsUsingPhobiaModeBody && unit.SpineBody is { } spine)
            {
                var skeleton = spine.GetSkeleton() ?? throw new InvalidDataException("No skeleton");
                if (type == "PhantasmalGardener")
                {
                    skeleton.SetSkinByName("short");
                    skeleton.SetSlotsToSetupPose();
                }
                else unit.SetUpSkin(model);
                var state = spine.GetAnimationState();
                string? animation = spine.HasAnimation("idle_loop") ? "idle_loop" : spine.HasAnimation("idle") ? "idle" : null;
                if (animation != null) state.SetAnimation(animation, true, 0);
                state.SetTimeScale(0);
                state.GetCurrent(0)?.SetTrackTime(.1f);
                state.Update(0);
                state.Apply(skeleton);
                skeleton.FindBone("shadow")?.Hide();
            }

            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!GodotObject.IsInstanceValid(stage)) return;
            Rect2 bounds = unit.Bounds.GetGlobalRect();
            if (unit.HasSpineAnimation && !unit.IsUsingPhobiaModeBody && unit.SpineBody?.GetSkeleton() is { } pose)
            {
                var live = unit.GetCurrentBody().GlobalTransform * pose.GetBounds();
                if (live.HasArea() && live.IsFinite()) bounds = live;
            }
            else if (unit.GetCurrentBody() is Sprite2D { Texture: not null } sprite)
                bounds = sprite.GlobalTransform * sprite.GetRect();
            if (!bounds.HasArea() || !bounds.IsFinite()) throw new InvalidDataException("No creature bounds");
            float fit = Math.Min(900 / bounds.Size.X, 660 / bounds.Size.Y);
            camera.Scale = Vector2.One * fit;
            camera.Position = new Vector2(512,384) - bounds.GetCenter() * fit;
            camera.ProcessMode = ProcessModeEnum.Disabled;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!GodotObject.IsInstanceValid(stage)) return;
            using var raster = stage.GetTexture().GetImage();
            Develop(raster, job);
        }
        catch (Exception error)
        {
            job.Retry = System.Environment.TickCount64 + 2000;
            GD.PushWarning($"[HBRGOSakiMod] Phantom {job.Key} could not be drawn. {error.Message}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(stage)) stage!.QueueFree();
            busy = false;
        }
    }

    private static void Develop(Image source, Job job)
    {
        if (source.IsCompressed()) source.Decompress();
        source.Convert(Image.Format.Rgba8);
        if (source.HasMipmaps()) source.ClearMipmaps();
        var crop = PhotoBounds.Subject(source.GetData(), source.GetWidth(), source.GetHeight());
        var fit = crop.Fit();
        if (fit.Width == 0) throw new InvalidDataException("Empty portrait");
        using var region = source.GetRegion(new Rect2I(crop.X, crop.Y, crop.Width, crop.Height));
        region.FixAlphaEdges();
        region.Resize(fit.Width, fit.Height, Image.Interpolation.Bilinear);
        using var card = Sheet(job.Cutout);
        card.BlendRect(region, new Rect2I(0, 0, fit.Width, fit.Height), new Vector2I(fit.X,fit.Y));
        if (job.Cutout) card.FixAlphaEdges();
        job.Output.Update(card);
    }
}
