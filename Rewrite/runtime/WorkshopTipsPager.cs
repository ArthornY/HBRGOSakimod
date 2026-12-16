using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace HBRGOSakiMod.Runtime;

/// <summary>Only changes the presentation of the game's reward holders. The original
/// models, selection listeners and skip controls stay on the native screen.</summary>
[HarmonyPatch(typeof(NCardRewardSelectionScreen),"RefreshOptions")]
internal static class WorkshopRewardPages
{
    private static void Postfix(NCardRewardSelectionScreen __instance,IReadOnlyList<CardCreationResult> __0)
    {
        const string key = "HbrgoRewardPager";
        if (__instance.GetNodeOrNull<Control>("UI") is not { } ui ||
            ui.GetNodeOrNull<Control>("CardRow") is not { } row) return;
        var pager = ui.GetNodeOrNull<WorkshopTipsPager>(key);
        bool enabled = __0.Any(result => result.Card.Owner?.Character is Hero31O or HbrgoSaki30A);
        if (pager == null)
        {
            if (!enabled) return;
            pager = new WorkshopTipsPager { Name = key, Host = __instance, Cards = row };
            ui.AddChild(pager);
        }
        pager.Populate(enabled ? __0 : []);
    }
}

public partial class WorkshopTipsPager : Control
{
    internal NCardRewardSelectionScreen Host = null!;
    internal Control Cards = null!;
    private Control ui = null!;
    private Button left = null!, right = null!;
    private Label counter = null!;
    private readonly List<NGridCardHolder> ordered = [];
    private int start;
    private bool arranged;

    private static readonly System.Reflection.FieldInfo? Motion =
        AccessTools.Field(typeof(NCardRewardSelectionScreen),"_cardTween");
    private static readonly System.Reflection.FieldInfo? LastFocus =
        AccessTools.Field(typeof(NCardRewardSelectionScreen),"_lastFocusedControl");

    // Each card needs a 300-unit hover footprint. Leave 64 units on both edges.
    internal static int Capacity(float width) => Math.Clamp(1 + Mathf.FloorToInt((width-428)/350),1,5);

    public override void _Ready()
    {
        ui = GetParent<Control>();
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new(260,44);
        Button Arrow(bool forward)
        {
            var button = new Button
            {
                Text = forward ? ">" : "<", TooltipText = forward ? "下一页" : "上一页",
                FocusMode = FocusModeEnum.All, Position = new(forward ? 208 : 0,0), Size = new(52,44),
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            button.AddThemeFontSizeOverride("font_size",26);
            button.Pressed += () => Turn(forward ? 1 : -1);
            AddChild(button);
            return button;
        }
        left = Arrow(false);
        right = Arrow(true);
        counter = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Position = new(52,0), Size = new(156,44), MouseFilter = MouseFilterEnum.Ignore
        };
        counter.AddThemeFontSizeOverride("font_size",24);
        AddChild(counter);
        Cards.ChildExitingTree += Leaving;
        ui.Resized += Resize;
        Hide();
    }

    internal void Populate(IReadOnlyList<CardCreationResult> offers)
    {
        ResetCards();
        start = 0;
        var pool = Cards.GetChildren().OfType<NGridCardHolder>()
            .Where(holder => !holder.IsQueuedForDeletion()).ToList();
        foreach (var option in offers)
        {
            int index = pool.FindIndex(h => ReferenceEquals(h.CardModel,option.Card));
            if (index < 0) continue;
            ordered.Add(pool[index]);
            pool.RemoveAt(index);
        }
        Refresh();
    }

    private static void Release(NGridCardHolder card)
    {
        card.Visible = true;
        card.FocusMode = FocusModeEnum.All;
        card.FocusNeighborLeft = card.FocusNeighborRight = new NodePath();
        card.FocusNeighborTop = card.FocusNeighborBottom = new NodePath();
        card.FocusPrevious = card.FocusNext = new NodePath();
    }

    private void Leaving(Node node)
    {
        if (node is NGridCardHolder holder && ordered.Remove(holder) && arranged) Release(holder);
    }

    private void ResetCards()
    {
        if (arranged)
            foreach (var card in ordered)
                if (IsInstanceValid(card) && card.GetParent() == Cards) Release(card);
        arranged = false;
        ordered.Clear();
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(ui)) ui.Resized -= Resize;
        if (IsInstanceValid(Cards)) Cards.ChildExitingTree -= Leaving;
        ResetCards();
    }

    private void Resize() => Callable.From(Refresh).CallDeferred();

    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsVisibleInTree() || !ActiveScreenContext.Instance.IsCurrent(Host)) return;
        int step = input switch
        {
            InputEventKey { Pressed:true, Echo:false, Keycode:Key.Pageup } or
                InputEventMouseButton { Pressed:true, ButtonIndex:MouseButton.WheelUp } => -1,
            InputEventKey { Pressed:true, Echo:false, Keycode:Key.Pagedown } or
                InputEventMouseButton { Pressed:true, ButtonIndex:MouseButton.WheelDown } => 1,
            _ => 0
        };
        if (step == 0) return;
        Turn(step);
        GetViewport().SetInputAsHandled();
    }

    private void Turn(int step)
    {
        int target = start + Capacity(ui.Size.X)*step;
        if (target < 0 || target >= ordered.Count) return;
        start = target;
        Refresh();
    }

    private void Refresh()
    {
        if (!IsInsideTree() || IsQueuedForDeletion()) return;
        int width = Capacity(ui.Size.X);
        int pages = (ordered.Count+width-1)/width;
        Visible = pages > 1;
        if (ordered.Count == 0 || (!Visible && !arranged)) return;
        if (!arranged && Motion?.GetValue(Host) is Tween tween && IsInstanceValid(tween) && tween.IsValid())
            tween.Kill();
        arranged = true;
        int current = Math.Min(start/width,pages-1);
        start = current*width;
        Position = Cards.Position + new Vector2(-Size.X/2,220);
        counter.Text = $"{current+1} / {pages}";
        var focused = GetViewport().GuiGetFocusOwner();
        left.Disabled = current == 0;
        right.Disabled = current+1 == pages;
        int count = Math.Min(width,ordered.Count-start);
        var middle = ordered[start+count/2];
        var center = middle.GetPath();
        for (int i = 0; i < ordered.Count; i++)
        {
            var holder = ordered[i];
            int local = i-start;
            holder.Visible = local >= 0 && local < count;
            holder.FocusMode = holder.Visible ? FocusModeEnum.All : FocusModeEnum.None;
            if (!holder.Visible) continue;
            holder.Position = new((local-(count-1)*.5f)*350,0);
            holder.Modulate = Colors.White;
            NodePath At(int shift) => ordered[start+(local+count+shift)%count].GetPath();
            holder.FocusPrevious = holder.FocusNeighborLeft = At(-1);
            holder.FocusNext = holder.FocusNeighborRight = At(1);
            holder.FocusNeighborTop = holder.GetPath();
            holder.FocusNeighborBottom = !Visible ? holder.GetPath() : (right.Disabled ? left : right).GetPath();
        }
        LastFocus?.SetValue(Host,middle);
        void Route(Button button,Button other)
        {
            button.FocusNext = button.FocusPrevious = center;
            button.FocusNeighborTop = button.FocusNeighborBottom = center;
            button.FocusNeighborLeft = button.FocusNeighborRight = other.Disabled ? center : other.GetPath();
        }
        Route(left,right);
        Route(right,left);
        if (focused != null && (!focused.IsVisibleInTree() || focused is BaseButton { Disabled:true }))
            middle.GrabFocus();
    }
}
