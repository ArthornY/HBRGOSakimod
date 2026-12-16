using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.addons.mega_text;
using static HBRGOSakiMod.Runtime.WorkshopTipsGeometry;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NHoverTipSet),nameof(NHoverTipSet.CreateAndShow),
    [typeof(Control),typeof(IEnumerable<IHoverTip>),typeof(HoverTipAlignment)])]
internal static class WorkshopTipCreation
{
    private static readonly System.Reflection.FieldInfo? Source = AccessTools.Field(typeof(NPotionPopup),"_holder");

    private static void Postfix(NHoverTipSet? __result,Control __0,HoverTipAlignment __2)
    {
        const string key = "HbrTipPlacement";
        if (TestMode.IsOn || __result == null || !Alive(__0) || __result.HasNode(key)) return;
        var bar = NRun.Instance?.GlobalUi?.TopBar;
        var tray = bar?.PotionContainer;
        bool docked = tray != null && (tray == __0 || tray.IsAncestorOf(__0));
        PotionModel? model = null;
        foreach (var node in Lineage(__0))
        {
            if (node is NPotionHolder holder) model = holder.Potion?.Model;
            if (node is NPotionPopup popup) model = (Source?.GetValue(popup) as NPotionHolder)?.Potion?.Model;
            if (model != null) break;
        }
        if (model is not { IsMutable:true, Owner:not null } || !LocalContext.IsMe(model.Owner) ||
            !WorkshopPotionDamage.Damaging(model)) model = null;
        if (model == null && (!HBRGOSakiConfig.ModUI || bar == null)) return;
        __result.AddChild(new WorkshopTipsPotion
        {
            Name = key, Source = __0, Alignment = __2, Subject = model, Docked = docked
        });
    }
}

/// <summary>Keep the game's native hover content. The vertical potion bar is in a different
/// canvas than the tooltips, so all collision tests take place in viewport coordinates.</summary>
public partial class WorkshopTipsPotion : Node
{
    internal Control Source = null!;
    internal HoverTipAlignment Alignment;
    internal PotionModel? Subject;
    internal bool Docked;
    private NHoverTipSet tips = null!;
    private Vector2 scale,offset;
    private int depth;
    private bool relative,raised,placed,initialized;
    private MegaRichTextLabel? description;
    private Control? first,textStack;
    private double refresh;
    private Creature? hovered;

    public override void _Ready()
    {
        tips = GetParent<NHoverTipSet>();
        depth = tips.ZIndex;
        relative = tips.ZAsRelative;
        if (Subject != null)
        {
            textStack = tips.GetNodeOrNull<Control>("textHoverTipContainer");
            first = textStack?.GetChildren().OfType<Control>().FirstOrDefault();
            description = first?.GetNodeOrNull<MegaRichTextLabel>("%Description");
        }
        if (Docked) RenderingServer.FramePreDraw += Place;
    }

    public override void _ExitTree()
    {
        if (Docked) RenderingServer.FramePreDraw -= Place;
        if (!IsInstanceValid(tips)) return;
        if (raised) RestoreDepth();
        if (placed) tips.Scale = scale;
    }

    private void RestoreDepth()
    {
        raised = false;
        tips.ZAsRelative = relative;
        tips.ZIndex = depth;
    }

    public override void _Process(double delta)
    {
        if (!Alive(tips) || !tips.IsVisibleInTree()) return;
        var top = NRun.Instance?.GlobalUi?.TopBar;
        bool front = HBRGOSakiConfig.ModUI && Alive(top) && NGame.Instance?.Transition?.InTransition != true &&
            NModalContainer.Instance?.OpenModal == null;
        if (raised != front)
        {
            if (!front) RestoreDepth();
            else
            {
                raised = true;
                tips.ZAsRelative = false;
                tips.ZIndex = Math.Clamp(Math.Max(depth,top!.ZIndex+10),-4096,4096);
            }
        }
        if (Subject == null || !Alive(Source) || !Alive(description) || !Alive(first) || !Alive(textStack) ||
            Subject.HasBeenRemovedFromState) return;
        var target = WorkshopPotionDamage.Target(Subject);
        if (hovered == target && (refresh -= delta) > 0) return;
        hovered = target;
        refresh = .1;
        string body = Subject.HoverTip.Description + WorkshopPotionDamage.Detail(Subject);
        if (description!.Text == body) return;
        description.Text = body;
        float h = first!.Size.Y;
        first.ResetSize();
        textStack!.Size = new(textStack.Size.X,Math.Max(0,textStack.Size.Y+first.Size.Y-h));
        if (Source is WorkshopTipsAim aim) aim.Align(tips);
        else if (!placed) tips.SetAlignment(Source,Alignment);
    }

    private Rect2 Content()
    {
        Rect2 bounds = default;
        void Add(Node container)
        {
            foreach (var child in container.GetChildren())
            {
                if (!Alive(child) || child is CanvasItem { Visible:false }) continue;
                if (child is Control control)
                {
                    var rect = Bounds(control);
                    if (rect.HasArea() && rect.Position.IsFinite() && rect.Size.IsFinite())
                        bounds = bounds.HasArea() ? bounds.Merge(rect) : rect;
                }
                Add(child);
            }
        }
        foreach (var panel in Containers(tips)) Add(panel);
        return bounds;
    }

    internal static (float Zoom,Vector2 Origin) Fit(Rect2 screen,Rect2 avoid,Vector2 size,Vector2 anchor)
    {
        float zoom = 0, distance = float.PositiveInfinity;
        Vector2 position = anchor;
        void Try(Rect2 area)
        {
            if (!area.HasArea()) return;
            float ratio = Math.Min(1,Math.Min(area.Size.X/size.X,area.Size.Y/size.Y));
            if (ratio < zoom) return;
            var location = anchor.Clamp(area.Position,(area.End-size*ratio).Max(area.Position));
            float travel = anchor.DistanceSquaredTo(location);
            if (ratio == zoom && travel >= distance) return;
            (zoom,distance,position) = (ratio,travel,location);
        }
        var blocked = avoid.Intersection(screen);
        if (!blocked.HasArea()) Try(screen);
        else
        {
            Try(new(blocked.End.X,screen.Position.Y,screen.End.X-blocked.End.X,screen.Size.Y));
            Try(new(screen.Position.X,screen.Position.Y,blocked.Position.X-screen.Position.X,screen.Size.Y));
            Try(new(screen.Position.X,blocked.End.Y,screen.Size.X,screen.End.Y-blocked.End.Y));
            Try(new(screen.Position.X,screen.Position.Y,screen.Size.X,blocked.Position.Y-screen.Position.Y));
        }
        return (zoom > 0 ? zoom : 1,position);
    }

    private void Place()
    {
        if (!Alive(tips) || !Alive(Source) || !tips.IsVisibleInTree()) return;
        var tray = NRun.Instance?.GlobalUi?.TopBar?.PotionContainer;
        var background = tray?.GetNodeOrNull<Control>("PotionBg");
        if (!HBRGOSakiConfig.ModUI || background == null || !Alive(background) || !tray!.IsVisibleInTree() ||
            background.Size.Y <= background.Size.X*.7f || tray.GetParent() is not Control { TopLevel:true })
        {
            if (!placed) return;
            tips.Scale = scale;
            tips.GlobalPosition = Source.GlobalPosition+offset;
            tips.SetAlignment(Source,Alignment);
            placed = initialized = false;
            return;
        }
        if (!initialized)
        {
            initialized = true;
            scale = tips.Scale;
            offset = tips.GlobalPosition-Source.GlobalPosition;
        }
        var hud = Bounds(background);
        var owner = Bounds(Source);
        tips.Scale = scale;
        var content = Content();
        if (!hud.HasArea() || !content.HasArea()) return;
        float unit = Math.Abs(tips.GetGlobalTransformWithCanvas().Scale.X);
        float gap = 12*unit;
        var screen = tips.GetViewportRect().Grow(-8*unit);
        var anchor = new Vector2(Math.Max(hud.End.X,owner.End.X)+gap,owner.Position.Y);
        var (zoom,origin) = Fit(screen,hud.Grow(gap),content.Size,anchor);
        tips.Scale = scale*zoom;
        var adjusted = zoom == 1 ? content : Content();
        if (!adjusted.HasArea()) return;
        var basis = tips.GetGlobalTransformWithCanvas()*tips.GetTransform().AffineInverse();
        if (Mathf.IsZeroApprox(basis.Determinant())) return;
        tips.Position += basis.AffineInverse().BasisXform(origin-adjusted.Position);
        placed = true;
    }
}
