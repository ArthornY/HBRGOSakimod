using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens;

namespace HBRGOSakiMod.Runtime;

internal static class WorkshopTipsGeometry
{
    internal static bool Alive(Node? node) => GodotObject.IsInstanceValid(node) && node!.IsInsideTree()
        && !node.IsQueuedForDeletion();

    internal static Rect2 Bounds(Control control) =>
        control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero,control.Size);

    internal static IEnumerable<Node> Lineage(Node? node)
    {
        for (var current = node; GodotObject.IsInstanceValid(current); current = current!.GetParent())
            yield return current!;
    }

    internal static IEnumerable<Control> Containers(NHoverTipSet set)
    {
        foreach (string path in new[] { "textHoverTipContainer","cardHoverTipContainer" })
            if (set.GetNodeOrNull<Control>(path) is { } panel && Alive(panel)) yield return panel;
    }
}

/// <summary>Use the native alignment call as a seam. Only the tip set anchored
/// in an inspection screen acquires a scrollable sidebar.</summary>
[HarmonyPatch(typeof(NHoverTipSet),nameof(NHoverTipSet.SetAlignment),[typeof(Control),typeof(HoverTipAlignment)])]
internal static class WorkshopInspectAlignment
{
    private const string Name = "HbrInspectTips";
    private static readonly System.Reflection.FieldInfo? CurrentCard = AccessTools.Field(typeof(NInspectCardScreen),"_card");

    private static void Postfix(NHoverTipSet __instance,Control __0)
    {
        if (__instance.HasNode(Name) || WorkshopTipsGeometry.Lineage(__0).OfType<NInspectCardScreen>().FirstOrDefault()
            is not { } screen || CurrentCard?.GetValue(screen) is not NCard card) return;
        __instance.AddChild(new WorkshopTipsInspect { Name = Name, Host = screen, Anchor = __0, Card = card });
    }
}

public partial class WorkshopTipsInspect : Node
{
    internal NInspectCardScreen Host = null!;
    internal Control Anchor = null!;
    internal NCard Card = null!;
    private NHoverTipSet tips = null!;
    private ScrollContainer? scroll;
    private Control? previous,next;
    private float? previousStop,nextStop;
    private const float SidebarWidth = 380;

    public override void _Ready()
    {
        tips = GetParent<NHoverTipSet>();
        previous = Host.GetNodeOrNull<Control>("%LeftArrow");
        next = Host.GetNodeOrNull<Control>("%RightArrow");
        previousStop = AccessTools.Field(typeof(NInspectCardScreen),"_leftButtonX")?.GetValue(Host) as float?;
        nextStop = AccessTools.Field(typeof(NInspectCardScreen),"_rightButtonX")?.GetValue(Host) as float?;
    }

    private bool Collect()
    {
        var panels = WorkshopTipsGeometry.Containers(tips).ToList();
        var items = panels.SelectMany(node => node.GetChildren().OfType<Control>())
            .Where(child => child.Visible && WorkshopTipsGeometry.Alive(child)).ToList();
        if (items.Count == 0) return false;
        scroll = new ScrollContainer
        {
            Name = "InspectCardHoverTipScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseForcePassScrollEvents = false, FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        var stack = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(SidebarWidth-20,0),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        stack.AddThemeConstantOverride("separation",12);
        scroll.AddChild(stack);
        tips.AddChild(scroll);
        scroll.GetVScrollBar().FocusMode = Control.FocusModeEnum.None;
        foreach (var item in items)
        {
            if (item.GetNodeOrNull<Label>("%Title") is { } title)
            {
                title.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
                title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            }
            if (item.GetNodeOrNull<RichTextLabel>("%Description") is { } words)
                words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            item.Reparent(stack,false);
        }
        foreach (var panel in panels) panel.Hide();
        return true;
    }

    internal static Rect2 Region(Rect2 viewport,Rect2 occupied)
    {
        float top = Math.Max(viewport.Position.Y,occupied.Position.Y)+16;
        float height = viewport.End.Y-16-top;
        if (height <= 0 || viewport.Size.X <= 32) return default;
        float left = viewport.Position.X+16, right = viewport.End.X-16;
        float before = Math.Clamp(occupied.Position.X-12,left,right);
        float after = Math.Clamp(occupied.End.X+12,left,right);
        float a = Math.Min(SidebarWidth,before-left), b = Math.Min(SidebarWidth,right-after);
        return a >= b ? new(before-a,top,a,height) : new(after,top,b,height);
    }

    public override void _Process(double delta)
    {
        if (!WorkshopTipsGeometry.Alive(Host) || !WorkshopTipsGeometry.Alive(Card) ||
            !WorkshopTipsGeometry.Alive(tips) || !tips.IsVisibleInTree()) return;
        var frame = tips.GetParent() is CanvasItem parent
            ? parent.GetGlobalTransformWithCanvas().AffineInverse() : Transform2D.Identity;
        var occupied = frame * WorkshopTipsGeometry.Bounds(Card);
        if (!occupied.HasArea()) return;
        void Avoid(Control? node,float? finalX = null)
        {
            if (node == null || !WorkshopTipsGeometry.Alive(node) || !node.IsVisibleInTree()) return;
            var bounds = frame * WorkshopTipsGeometry.Bounds(node);
            if (!bounds.HasArea()) return;
            occupied = occupied.Merge(bounds);
            if (finalX.HasValue && node.GetParent() is CanvasItem owner)
            {
                var motion = (frame*owner.GetGlobalTransformWithCanvas()).BasisXform(
                    new Vector2(finalX.Value-node.Position.X,0));
                occupied = occupied.Merge(new Rect2(bounds.Position+motion,bounds.Size));
            }
        }
        Avoid(Anchor);
        Avoid(previous,previousStop);
        Avoid(next,nextStop);
        Avoid(Host.GetNodeOrNull<Control>("%Upgrade"));
        Avoid(Host.GetNodeOrNull<Control>("GardenSkills"));
        var region = Region(frame*tips.GetViewportRect(),occupied);
        float scale = region.Size.X/SidebarWidth;
        var native = frame*tips.GetGlobalTransformWithCanvas();
        if (scale <= 0 || !float.IsFinite(scale) || Mathf.IsZeroApprox(native.Determinant())) return;
        if (scroll == null && !Collect()) return;
        var pose = native.AffineInverse() * new Transform2D(0,Vector2.One*scale,0,region.Position);
        scroll!.Position = pose.Origin;
        scroll.Rotation = pose.Rotation;
        scroll.Scale = pose.Scale;
        scroll.Size = region.Size/scale;
    }
}
