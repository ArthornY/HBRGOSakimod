using System.Runtime.CompilerServices;
using Godot;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace HBRGOSakiMod.Runtime;

public sealed partial class ProposalCurtain : CanvasLayer
{
    private static readonly ConditionalWeakTable<object, object> Played = new();
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private SceneTreeTimer? timeout;
    private ICombatState battle = null!;
    private Player viewer = null!;
    private ProposalClock cue = null!;
    private Control stage = null!, pivot = null!;
    private TextureRect speaker = null!, target = null!, dash = null!, blast = null!, sound = null!, ding = null!, glow = null!;
    private ColorRect curtain = null!, white = null!;
    private Label line = null!, san = null!, broken = null!;
    private readonly TextureRect[] smoke = new TextureRect[3];
    private NCard? preview;
    private ProposalDecoration? seal;
    private int before, after, roll, first, current = -1;
    private bool shock, finished;

    internal static async Task<bool> Present(Player player, GardenCard card, int san, int next, int reaction, int loss)
    {
        if (TestMode.IsOn || CombatManager.Instance.IsOverOrEnding || player.Creature.CombatState is not { } state)
            return true;
        if (NCombatRoom.Instance?.Ui is not { } ui || !ui.IsInsideTree() || ui.IsQueuedForDeletion()) return false;
        bool quick = Played.TryGetValue(player.RunState, out _);
        var overlay = new ProposalCurtain
        {
            Name = "HbrgoProposalCurtain", Layer = 95, ProcessMode = ProcessModeEnum.Always,
            viewer = player, battle = state, cue = new ProposalClock(quick),
            before = san, after = next, roll = loss, shock = reaction == 2
        };
        try
        {
            ui.AddChild(overlay);
            overlay.Build(card);
            overlay.Render();
            overlay.timeout = overlay.GetTree().CreateTimer(quick ? 8 : 15, true, false, true);
            overlay.timeout.Timeout += overlay.Finish;
            Played.GetValue(player.RunState, static _ => new object());
            await overlay.closed.Task;
            return true;
        }
        catch (Exception error)
        {
            GD.PushWarning("[HBRGOSakiMod] Proposal scene unavailable. " + error.Message);
            if (GodotObject.IsInstanceValid(overlay)) overlay.Finish();
            return false;
        }
    }

    public override void _ExitTree() => Close(true);
    private void Finish() => Close(false);
    private void Close(bool exiting)
    {
        if (finished) return;
        finished = true;
        try
        {
            SetProcessInput(false);
            SetProcess(false);
            Hide();
            if (GodotObject.IsInstanceValid(timeout)) timeout!.Timeout -= Finish;
            if (GodotObject.IsInstanceValid(preview) && !preview!.IsQueuedForDeletion()) preview.QueueFreeSafely();
            if (!exiting && !IsQueuedForDeletion()) QueueFree();
        }
        catch (Exception error)
        {
            GD.PushWarning("[HBRGOSakiMod] Proposal cleanup. " + error.Message);
            if (!exiting && !IsQueuedForDeletion()) QueueFree();
        }
        finally { closed.TrySetResult(); }
    }

    public override void _Input(InputEvent input)
    {
        if (finished || input is not (InputEventMouseButton or InputEventScreenTouch or InputEventKey or InputEventJoypadButton))
            return;
        GetViewport().SetInputAsHandled();
        if (input.IsPressed() && !input.IsEcho()) cue.Skip();
    }

    public override void _Process(double delta)
    {
        if (finished) return;
        try
        {
            cue.Advance(delta);
            if (cue.Done || !HBRGOSakiConfig.ThirtyGProposalPresentation || NCombatRoom.Instance?.Ui != GetParent()
                || !CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding ||
                viewer.Creature.CombatState != battle || !viewer.Creature.IsAlive || !GodotObject.IsInstanceValid(preview)
                || preview!.IsQueuedForDeletion() || !preview.IsInsideTree())
                Finish();
            else Render();
        }
        catch (Exception error)
        {
            GD.PushWarning("[HBRGOSakiMod] Closing proposal animation. " + error.Message);
            Finish();
        }
    }

    private static T Add<T>(Node parent, T control) where T : Control
    {
        control.MouseFilter = Control.MouseFilterEnum.Ignore;
        parent.AddChild(control);
        return control;
    }
    private static Texture2D? Image(string path) => ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
    private static TextureRect Panel(Node parent, string? path, Vector2 size = default)
    {
        var texture = path == null ? null : Image(path);
        if (size == default) size = (texture?.GetSize() ?? Vector2.One) / 1.5f;
        return Add(parent, new TextureRect { Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Size = size, PivotOffset = size / 2, Position = -size / 2 });
    }
    private Label Caption(string text, int size, Vector2 position)
    {
        var label = Add(stage, new Label { Text = text, Position = position, VerticalAlignment = VerticalAlignment.Center });
        HudStyle.Text(label, size);
        label.AddThemeColorOverride("font_outline_color", new Color("361529"));
        label.AddThemeConstantOverride("outline_size", size / 4);
        return label;
    }

    private void Build(GardenCard card)
    {
        curtain = new ColorRect { MouseFilter = Control.MouseFilterEnum.Stop, Color = new Color("0a0610") };
        AddChild(curtain);
        curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        stage = Add(this, new Control());
        pivot = Add(stage, new Control());
        glow = Panel(pivot, ProposalSeal.Picture("glow"), new(385,512));
        preview = NCard.Create(card) ?? throw new InvalidOperationException("No card preview");
        // NCard comes from the game's shared pool. Do not change its input
        // flags or those changes would survive the next hand or library view.
        pivot.AddChild(preview);
        preview.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
        seal = preview.Body.GetNodeOrNull<ProposalDecoration>("HbrgoProposal");
        for (int i = 0; i < smoke.Length; i++) smoke[i] = Panel(pivot, ProposalSeal.Picture($"puff_{i}"), new(120,120));
        var face = ProposalFace.For(card.Actor);
        speaker = Panel(stage, ProposalFace.For(Member.Yuina).Path, new(563,752));
        target = Panel(stage, face.Path, new(563,752));
        if (speaker.Texture == null || target.Texture == null) throw new InvalidOperationException("Missing proposal portraits");
        string name = HudStyle.Tr(face.ShortName + "……", face.English + "...");
        first = name.Length;
        line = Caption(name + HudStyle.Tr("和我、结婚吧。", " Marry me."), 46, new(106,586));
        dash = Panel(stage, ProposalSeal.Picture("dash"));
        blast = Panel(stage, null, new(1280,720));
        sound = Panel(stage, ProposalSeal.Picture(HudStyle.Tr("rumble", "rumble_en")));
        white = Add(this, new ColorRect { Color = Colors.White });
        white.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        ding = Panel(pivot, ProposalSeal.Picture(HudStyle.Tr("ding", "ding_en")));
        ding.RotationDegrees = 12;
        san = Caption("", 22, new(64,609));
        san.Size = new(370,62);
        san.HorizontalAlignment = HorizontalAlignment.Center;
        san.AddThemeStyleboxOverride("normal", HudStyle.Box("1b1429dd","ff9ac8",30));
        broken = Caption(HudStyle.Tr("破防！", "Broken!"), 26, new(450,621));
        broken.AddThemeColorOverride("font_color", new Color("ff536b"));
        Caption(HudStyle.Tr("轻触或按任意键跳过", "Tap or press any key to skip"), 16, new(1030,669));
    }

    private static void Draw(TextureRect image, Vector2 center, float scale, float alpha)
    {
        image.Visible = alpha > 0;
        if (!image.Visible) return;
        image.Position = center - image.PivotOffset;
        image.Scale = Vector2.One * scale;
        image.Modulate = new(1,1,1,Math.Clamp(alpha,0,1));
    }
    private void Render()
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        if (size.X <= 0 || size.Y <= 0) return;
        float unit = Math.Min(size.X / 1280, size.Y / 720);
        Vector2 margin = (size - new Vector2(1280,720) * unit) / 2;
        var pile = new Vector2(54,668);
        if (NCombatRoom.Instance?.Ui?.DrawPile is { } view && view.IsVisibleInTree())
        {
            var point = view.GetGlobalRect().GetCenter();
            if (new Rect2(Vector2.Zero, size).HasPoint(point)) pile = (point - margin) / unit;
        }
        float time = cue.Time, fly = cue.Approach, back = cue.Return;
        float shake = time >= cue.Boom ? (1 - cue.Ramp(cue.Boom,.36f)) * 12 : 0;
        if (time >= cue.Stamp) shake += 4 * (1 - cue.Ramp(cue.Stamp,.15f));
        stage.Scale = Vector2.One * unit;
        stage.Position = margin + unit * shake * new Vector2(MathF.Sin(89*time),MathF.Cos(113*time));
        curtain.Modulate = new(1,1,1,.62f * cue.Fade);
        pivot.Position = pile.Lerp(new(640,322),fly).Lerp(pile,back);
        pivot.RotationDegrees = -24 * (1-fly) + 30 * back;
        pivot.Scale = Vector2.One * Mathf.Lerp(.28f + .54f * fly, .22f, back);
        seal?.Stage(cue, shock);
        Draw(glow, Vector2.Zero,1,time < cue.Boom ? .75f * fly : 0);
        for (int i = 0; i < smoke.Length; i++)
        {
            float p = (time * .9f + i / 3f) % 1;
            Draw(smoke[i], new(80*(i-1), -191-90*p), .4f+.6f*p,
                cue.Burned ? (1-p)*.6f*(1-cue.Ramp(cue.Boom+.36f,1.1f)) : 0);
        }
        float exit = cue.Exit;
        Draw(speaker,new(-420+670*cue.Left-700*exit,350),1,exit < 1 ? cue.Left * 4 : 0);
        Draw(target,new(1700-668*cue.Right+700*exit,350),1,exit < 1 ? cue.Right * 4 : 0);
        line.VisibleCharacters = cue.Letters(first, line.Text.Length-first);
        line.Position = new(106-exit*700,586);
        line.Visible = exit < 1;
        Draw(dash,new(902+700*exit,598),1.5f-.5f*cue.Ramp(cue.Surprise,.12f),time >= cue.Surprise ? 1-exit : 0);
        if (cue.Fire > 0 && current != cue.Index)
        {
            current = cue.Index;
            blast.Texture = Image(ProposalFace.Explosion(current));
        }
        Draw(blast,new(640,322),Math.Max(size.X/1280,size.Y/720)/unit,cue.Fire);
        Draw(sound,new(640,612),1.45f-.45f*cue.Ramp(cue.Boom,.15f),cue.Fire*cue.Ramp(cue.Boom+.05f,.08f));
        float flash = time >= cue.Boom ? .85f*(1-cue.Ramp(cue.Boom,.12f)) :
            time >= cue.Surprise ? .4f*(1-cue.Ramp(cue.Surprise,.12f)) : 0;
        white.Modulate = new(1,1,1,flash);
        Draw(ding,new(160,-201),1.4f-.78f*cue.Ramp(cue.Ding,.12f),
            time >= cue.Ding && !cue.Returned ? 1-cue.Ramp(cue.Ding+.6f,.25f) : 0);
        san.Visible = cue.San > 0;
        broken.Visible = san.Visible && after == 0 && time >= 4.27f;
        if (san.Visible)
        {
            int value = Mathf.RoundToInt(Mathf.Lerp(before,after,cue.Ramp(3.94f,.33f)));
            san.Text = HudStyle.Tr("白河", "Yuina") + $" SAN  {before} → {value}    |    1d100 = {roll}";
            san.Modulate = new(1,1,1,cue.San);
        }
    }
}
