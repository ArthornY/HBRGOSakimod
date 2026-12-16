using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Activate))]
internal static class ShowHandPortrait
{
    private static void Postfix(NCombatUi __instance, CombatState state)
    {
        const string name = "SakiCardSelectionPortrait";
        var portrait = __instance.GetNodeOrNull<HandPainting>(name);
        if (LocalContext.GetMe(state) is not { Character: Hero31O or HbrgoSaki30A } player)
        {
            portrait?.Bind(null, null);
            return;
        }
        if (portrait == null) __instance.AddChild(portrait = new HandPainting { Name = name });
        portrait.Bind(player, __instance.Hand);
    }
}

public sealed partial class HandPainting : Control
{
    private readonly HandMotion motion = new();
    private readonly Dictionary<string, Texture2D> cache = [];
    private Player? viewer;
    private NPlayerHand? hand;
    private NCardPlay? selecting;
    private TextureRect body = null!, outgoing = null!, tip = null!;
    private HandPortrait? current;
    private double cross;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZAsRelative = false;
        ZIndex = -1;
        TextureRect Part()
        {
            var rect = new TextureRect { MouseFilter = MouseFilterEnum.Ignore, Visible = false,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize };
            AddChild(rect);
            return rect;
        }
        tip = Part();
        outgoing = Part();
        body = Part();
        Clear();
    }

    private void Clear()
    {
        motion.Clear();
        Hide();
        SetProcess(false);
    }

    internal void Bind(Player? owner, NPlayerHand? source)
    {
        if (viewer == owner && hand == source) return;
        Release(false);
        Clear();
        if (GodotObject.IsInstanceValid(hand))
        {
            hand!.ChildEnteredTree -= Watch;
            hand.TreeExiting -= DisconnectHand;
        }
        (viewer, hand) = (owner, source);
        current = null;
        if (source == null) return;
        source.ChildEnteredTree += Watch;
        source.TreeExiting += DisconnectHand;
        foreach (var node in source.GetChildren()) Watch(node);
    }

    private void DisconnectHand() => Bind(null, null);
    public override void _ExitTree() => DisconnectHand();

    private void Watch(Node child)
    {
        if (child is not NCardPlay play || viewer == null || selecting == play) return;
        Release(false);
        selecting = play;
        play.Finished += Release;
        play.TreeExiting += Cancel;
        SetProcess(true);
    }

    private void Cancel() => Release(false);
    private void Release(bool played)
    {
        if (GodotObject.IsInstanceValid(selecting))
        {
            selecting!.Finished -= Release;
            selecting.TreeExiting -= Cancel;
        }
        selecting = null;
        motion.Release(played);
    }

    private Texture2D? Texture(string key)
    {
        if (cache.TryGetValue(key, out var known)) return known;
        if (ResourceLoader.Exists(key) && GD.Load<Texture2D>(key) is { } image) return cache[key] = image;
        return null;
    }

    private bool Change(HandPortrait art)
    {
        if (art == current) return body.Texture != null;
        var texture = Texture(art.Path);
        if (texture == null) return false;
        if (Visible && body.Texture != null)
        {
            outgoing.Texture = body.Texture;
            outgoing.Size = body.Size;
            outgoing.Position = body.Position;
            cross = 0;
        }
        else cross = 1;
        current = art;
        body.Texture = new AtlasTexture { Atlas = texture, Region = new Rect2(art.X, art.Y, art.Width, art.Height) };
        body.Show();
        tip.Texture = viewer?.Character is HbrgoSaki30A ? Texture(HandPortrait.Extension) : null;
        tip.Visible = tip.Texture != null;
        return true;
    }

    public override void _Process(double delta)
    {
        if (viewer == null || !HBRGOSakiConfig.ModUI || !GodotObject.IsInstanceValid(hand) ||
            hand!.CurrentMode != NPlayerHand.Mode.Play || NCombatRoom.Instance is not { Mode: CombatRoomMode.ActiveCombat } room ||
            room.Ui != GetParent() || !room.Ui.IsVisibleInTree() || !CombatManager.Instance.IsInProgress ||
            CombatManager.Instance.IsOverOrEnding || !ActiveScreenContext.Instance.IsCurrent(room))
        {
            motion.Clear();
            Hide();
            if (selecting == null) SetProcess(false);
            return;
        }
        if (selecting != null)
        {
            if (!GodotObject.IsInstanceValid(selecting) || selecting.IsQueuedForDeletion() ||
                selecting.GetParent() != hand || selecting.Player != viewer) Cancel();
            else motion.Start();
        }
        motion.Advance(delta);
        if (motion.Idle) { Clear(); return; }
        var look = CombatPortrait.Choose(StarterHost.CurrentMode(viewer), viewer.Character is HbrgoSaki30A,
            StarterHost.DriveEnergy(viewer) > 0, SharedPlay.For(viewer)?.Crimson > 0, false);
        var spec = HandPortrait.Choose(look);
        if (!Change(spec)) { Hide(); return; }
        float magnification = spec.Scale(Size.X, Size.Y);
        float alpha = motion.Opacity;
        body.Size = new Vector2(spec.Width, spec.Height) * magnification;
        body.Position = new(HandPortrait.Slide(Size.Y, alpha), Size.Y - body.Size.Y);
        if (tip.Visible)
        {
            tip.Position = body.Position - new Vector2(spec.X, spec.Y + 176) * magnification;
            tip.Size = tip.Texture.GetSize() * magnification;
        }
        cross = Math.Min(1, cross + delta * 4);
        body.Modulate = tip.Modulate = new(1, 1, 1, (float)cross);
        outgoing.Modulate = new(1, 1, 1, 1 - (float)cross);
        outgoing.Visible = cross < 1;
        Modulate = new(1, 1, 1, alpha);
        Show();
    }
}
