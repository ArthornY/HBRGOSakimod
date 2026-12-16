using Godot;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Localization;

namespace HBRGOSakiMod.Runtime;

// Keep one attachment for the combat UI lifetime. Each control has an
// independent hit area, drag position and visibility.
public partial class BattlePanel : Control
{
    private OverclockGauge gauge = null!;
    private BattleAction sword = null!, cavalry = null!;
    private BattleHistoryTile rolls = null!, damage = null!;
    private PlayHistory? history;
    private double delay;
    private Control? firstCard;
    private NodePath? previous, assigned;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(gauge = new OverclockGauge { Name = "OverclockGauge" });
        AddChild(sword = new BattleAction { Name = "MagicSword" });
        AddChild(cavalry = new BattleAction { Name = "Machina", Cavalry = true });
        AddChild(rolls = new BattleHistoryTile { Name = "RollHistory" });
        AddChild(damage = new BattleHistoryTile { Name = "CardDamageHistory", Damage = true });
    }

    public override void _Process(double delta)
    {
        delay -= delta;
        if (delay > 0) return;
        delay = .075;
        var player = BattleControls.LocalPlayer();
        if (player == null || CombatManager.Instance?.IsInProgress != true || !player.Creature.IsAlive)
        {
            Visible = false;
            history = null;
            Unlink();
            return;
        }
        gauge.Refresh(player, BattleControls.ClockOwner(player));
        if (StarterHost.Readout(player, out var plays) is not { } view || plays == null)
        {
            // Party members without a mod character can still use allied OD.
            Visible = gauge.Visible;
            sword.Visible = cavalry.Visible = rolls.Visible = damage.Visible = false;
            history = null;
            Unlink();
            return;
        }
        Visible = rolls.Visible = true;
        bool fresh = history != plays;
        history = plays;
        sword.Refresh(player, view);
        cavalry.Refresh(player, view);
        rolls.Refresh(player, plays, fresh);
        damage.Refresh(player, plays, fresh);
        if (!damage.HasPosition) damage.Place(rolls.Position + new Vector2(-108, 74));
        LinkHand();
    }

    // Avoid leaving controller focus on a freed card after the hand changes.
    private void LinkHand()
    {
        var holders = NCombatRoom.Instance?.Ui?.Hand?.ActiveHolders;
        Control? first = (sword.Visible || cavalry.Visible) && holders is { Count: > 0 } ? holders[0] : null;
        if (first != firstCard) Unlink();
        if (first == null || !first.IsInsideTree()) return;
        firstCard = first;
        if (assigned == null || first.FocusNeighborLeft != assigned) previous = first.FocusNeighborLeft;
        first.FocusNeighborLeft = assigned = (cavalry.Visible ? cavalry : sword).GetPath();
        var last = holders![^1].GetPath();
        sword.FocusNeighborLeft = last;
        sword.FocusNeighborRight = cavalry.Visible ? cavalry.GetPath() : first.GetPath();
        cavalry.FocusNeighborLeft = sword.Visible ? sword.GetPath() : last;
        cavalry.FocusNeighborRight = first.GetPath();
    }

    private void Unlink()
    {
        if (IsInstanceValid(firstCard) && firstCard!.FocusNeighborLeft == assigned)
            firstCard.FocusNeighborLeft = previous ?? new NodePath("");
        firstCard = null;
        previous = assigned = null;
    }

    public override void _ExitTree() => Unlink();
}

internal static class BattleArt
{
    internal const string Root = "res://images/ui/";
    internal static Texture2D Image(string path)
    {
        if (path.StartsWith("res://", StringComparison.Ordinal)) return GD.Load<Texture2D>(path + ".png");
        // Earlier artwork is also shipped in the workshop pack. A missing
        // level-specific texture should leave the meter legible.
        if (path.StartsWith(OverclockGauge.Directory, StringComparison.Ordinal) && !ResourceLoader.Exists(Root + path + ".png"))
        {
            string part = path[OverclockGauge.Directory.Length..];
            path = part switch
            {
                "GaugeOverdriveBase" => "overclock/hbr_od_gauge_empty",
                "GaugeOverdrive1" or "GaugeOverdrive2" or "GaugeOverdrive3" => "overclock/hbr_od_gauge_full",
                _ when part.StartsWith("EffectOverdrive", StringComparison.Ordinal) => "overclock/hbr_od_level_up",
                _ when part.StartsWith("ButtonOverdrive", StringComparison.Ordinal) =>
                    part.EndsWith("Active", StringComparison.Ordinal) ? "overclock/hbr_od_emblem_active" : "overclock/hbr_od_emblem_inactive",
                _ when part.StartsWith("MarkerOverdrive", StringComparison.Ordinal) => "overclock/menu/" + part,
                _ => path
            };
        }
        return GD.Load<Texture2D>(Root + path + ".png");
    }

    internal static T Add<T>(Node parent, T child, float x, float y, float w, float h) where T : Control
    {
        child.Position = new(x, y);
        child.Size = new(w, h);
        child.MouseFilter = Control.MouseFilterEnum.Ignore;
        parent.AddChild(child);
        return child;
    }

    internal static TextureRect Picture(Node node, string path, float x, float y, float w, float h)
    {
        var sprite = Add(node, new TextureRect { Texture = Image(path), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear }, x, y, w, h);
        sprite.PivotOffset = sprite.Size / 2;
        return sprite;
    }

    internal static Label Print(Node node, string text, float x, float y, float w, float h, int size,
        string color = "ffffff", HorizontalAlignment align = HorizontalAlignment.Center, int outline = 3, Font? font = null)
    {
        var label = Add(node, new Label { Text = text, ClipText = true,
            HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center }, x, y, w, h);
        HudStyle.Text(label, size, new Color(color));
        if (font != null) label.AddThemeFontOverride("font", font);
        label.AddThemeConstantOverride("outline_size", outline);
        label.AddThemeColorOverride("font_outline_color", new Color("241325"));
        return label;
    }

    internal static ShaderMaterial Grey() => new() { Shader = new Shader { Code = """
        shader_type canvas_item;
        void fragment() { COLOR.rgb = vec3(dot(COLOR.rgb, vec3(.299, .587, .114))); }
        """ } };
}

public abstract partial class BattleTile : Control
{
    private static readonly Dictionary<string, Vector2> Locations = [];
    private Vector2 origin, grab;
    private bool held, dragging, right, over;
    protected bool Hover => over || HasFocus() && !pointerFocus;
    private bool pointerFocus;
    protected bool Pushed => right || held && !dragging;
    protected virtual bool Movable => true;
    internal bool HasPosition => Locations.ContainsKey(Name.ToString());
    private Vector2 Travel => (GetParent<Control>().Size - Size).Max(Vector2.Zero);

    protected void Setup(float x, float y, int w, int h)
    {
        Size = new(w, h);
        ZIndex = 30;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseFilter = MouseFilterEnum.Stop;
        void Layout() => Place(Locations.TryGetValue(Name.ToString(), out var ratio) ? ratio * Travel :
            new Vector2(x < 0 ? Travel.X + w + x : x, y < 0 ? Travel.Y + h + y : y));
        GetParent<Control>().Resized += Layout;
        Layout();
        MouseEntered += () => { over = true; Highlight(); };
        MouseExited += () => { over = right = false; Highlight(); };
        FocusEntered += () => { pointerFocus = over; Highlight(); };
        FocusExited += Highlight;
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree()) { over = held = right = dragging = false; Highlight(); }
        };
    }

    internal void Place(Vector2 point) => Position = point.Clamp(Vector2.Zero, Travel);
    protected virtual void Highlight() => QueueRedraw();
    protected abstract void Click(bool secondary);

    private string? tipKey;
    protected void Tip(string key, Func<HoverTip> create)
    {
        if (!Hover || held || right || !IsVisibleInTree() || !BattleControls.Free || NHoverTipSet.shouldBlockHoverTips)
        {
            ClearTip();
            return;
        }
        if (tipKey == key) return;
        ClearTip();
        NHoverTipSet.CreateAndShow(this, create(), HoverTip.GetHoverTipAlignment(this));
        tipKey = key;
    }

    private void ClearTip()
    {
        if (tipKey != null) NHoverTipSet.Remove(this);
        tipKey = null;
    }

    protected static LocString Literal(string key, string text)
    {
        var line = new LocString("card_keywords", "HBRGO_COMPACT_HOVER." + key);
        line.Add(key, text);
        return line;
    }

    public override void _ExitTree() => ClearTip();

    public override void _GuiInput(InputEvent input)
    {
        if (!BattleControls.Free) return;
        if (input is InputEventKey or InputEventJoypadButton or InputEventJoypadMotion) pointerFocus = false;
        if (HasFocus() && (input.IsActionPressed("ui_accept") || input.IsActionPressed("ui_select")))
        {
            AcceptEvent();
            Click(false);
            return;
        }
        var mouse = GetGlobalMousePosition();
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right } r)
        {
            bool invoke = right && !r.Pressed && !held;
            right = r.Pressed && !held;
            if (invoke) Click(true);
        }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } l)
        {
            if (l.Pressed)
            {
                held = true;
                right = dragging = false;
                origin = mouse;
                grab = mouse - GlobalPosition;
            }
            else if (held)
            {
                held = false;
                if (dragging) Locations[Name.ToString()] = Position / Travel.Max(Vector2.One);
                else if (GetGlobalRect().HasPoint(mouse)) Click(false);
                dragging = false;
                MouseDefaultCursorShape = CursorShape.PointingHand;
            }
        }
        else if (Movable && held && input is InputEventMouseMotion && (dragging || mouse.DistanceTo(origin) >= 5))
        {
            dragging = true;
            MouseDefaultCursorShape = CursorShape.Move;
            Place(mouse - grab - GetParent<Control>().GlobalPosition);
        }
        else return;
        AcceptEvent();
        Highlight();
    }
}
