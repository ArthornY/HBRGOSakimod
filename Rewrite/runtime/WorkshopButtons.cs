using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HBRGOSakiMod.Runtime;

// The vanilla buttons own their hit targets, navigation, shortcuts and events.
// The child controls render the same state, including controller presses.
[HarmonyPatch]
internal static class WorkshopButtons
{
    [HarmonyPostfix, HarmonyPatch(typeof(NCombatCardPile), "Initialize")]
    private static void Pile(NCombatCardPile __instance, Player __0)
    {
        if (!WorldBattle.IsHero(__0) || __instance.HasNode("SakiStack")) return;
        __instance.AddChild(new StackSkin { Name = "SakiStack" });
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NCombatCardPile), "AnimIn")]
    private static void ShowPile(NCombatCardPile __instance) =>
        __instance.GetNodeOrNull<StackSkin>("SakiStack")?.Fade(true);

    [HarmonyPostfix, HarmonyPatch(typeof(NCombatCardPile), "AnimOut")]
    private static void HidePile(NCombatCardPile __instance) =>
        __instance.GetNodeOrNull<StackSkin>("SakiStack")?.Fade(false);

    [HarmonyPostfix, HarmonyPatch(typeof(NCombatCardPile), "OnPress")]
    private static void HoldPile(NCombatCardPile __instance) =>
        __instance.GetNodeOrNull<StackSkin>("SakiStack")?.Press(true);

    [HarmonyPostfix, HarmonyPatch(typeof(NCombatCardPile), "OnRelease")]
    private static void ReleasePile(NCombatCardPile __instance) =>
        __instance.GetNodeOrNull<StackSkin>("SakiStack")?.Press(false);

    [HarmonyPostfix, HarmonyPatch(typeof(NExhaustPileButton), "SetAnimInOutPositions")]
    private static void Exhaust(NExhaustPileButton __instance) =>
        __instance.GetNodeOrNull<StackSkin>("SakiStack")?.UpdateSlots();

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "Initialize")]
    private static void Command(NEndTurnButton __instance, CombatState __0)
    {
        if (LocalContext.GetMe(__0) is not { } player || !WorldBattle.IsHero(player)) return;
        if (__instance.GetNodeOrNull<CommandSkin>("SakiEnd") is { } current) current.Viewer = player;
        else __instance.AddChild(new CommandSkin { Name = "SakiEnd", Viewer = player });
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "ShowPos", MethodType.Getter)]
    private static void Position(NEndTurnButton __instance, ref Vector2 __result)
    {
        if (__instance.HasNode("SakiEnd")) __result = CommandSkin.Origin(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "HidePos", MethodType.Getter)]
    private static void Retreat(NEndTurnButton __instance, ref Vector2 __result)
    {
        if (__instance.HasNode("SakiEnd")) __result = CommandSkin.Origin(__instance) + new Vector2(0, 70);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "AnimIn")]
    private static void Enter(NEndTurnButton __instance) => __instance.GetNodeOrNull<CommandSkin>("SakiEnd")?.Appear(true);

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "AnimOut")]
    private static void Leave(NEndTurnButton __instance) => __instance.GetNodeOrNull<CommandSkin>("SakiEnd")?.Appear(false);

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "OnPress")]
    private static void Push(NEndTurnButton __instance) => __instance.GetNodeOrNull<CommandSkin>("SakiEnd")?.Press(true);

    [HarmonyPostfix, HarmonyPatch(typeof(NEndTurnButton), "OnRelease")]
    private static void Release(NEndTurnButton __instance) => __instance.GetNodeOrNull<CommandSkin>("SakiEnd")?.Press(false);
}

public sealed partial class StackSkin : Control
{
    private static readonly System.Reflection.FieldInfo Shown = AccessTools.Field(typeof(NCombatCardPile), "_showPosition");
    private static readonly System.Reflection.FieldInfo HiddenSlot = AccessTools.Field(typeof(NCombatCardPile), "_hidePosition");
    private static readonly System.Reflection.FieldInfo Exhaust = AccessTools.Field(typeof(NExhaustPileButton), "_posOffset");
    private NCombatCardPile host = null!;
    private PileFace face;
    private TextureRect glow = null!, disc = null!, ring = null!, icon = null!, badge = null!;
    private Label? native;
    private Label count = null!;
    private bool hover, press, dirty = true;
    private float bump;
    private Tween? fade;
    private MouseFilterEnum normalInput;

    internal void Fade(bool visible)
    {
        fade?.Kill();
        fade = CreateTween();
        host.MouseFilter = visible ? normalInput : MouseFilterEnum.Ignore;
        if (visible) host.Modulate = new Color(host.Modulate, 0);
        else { hover = false; Press(false); }
        fade.TweenProperty(host, "modulate:a", visible ? 1f : 0f, .3);
    }

    internal void Press(bool value)
    {
        press = value;
        dirty = true;
    }

    public override void _Ready()
    {
        host = GetParent<NCombatCardPile>();
        normalInput = host.MouseFilter;
        face = host switch
        {
            NDiscardPileButton => PileFace.Discard,
            NExhaustPileButton => PileFace.Exhaust,
            _ => PileFace.Draw
        };
        MouseFilter = MouseFilterEnum.Ignore;
        HudArt.HideParts(host, "Icon", "CountContainer");
        native = AccessTools.Field(typeof(NCombatCardPile), "_countLabel")?.GetValue(host) as Label;
        var slot = WorkshopHud.Slot(face);
        host.AnchorLeft = host.AnchorRight = face == PileFace.Draw ? 0 : 1;
        host.AnchorTop = host.AnchorBottom = 1;
        host.OffsetLeft = slot.X;
        host.OffsetTop = slot.Y;
        host.OffsetRight = slot.X + 80;
        host.OffsetBottom = slot.Y + 80;
        Size = new(80, 80);
        PivotOffset = Size / 2;
        UpdateSlots();
        GetViewport().SizeChanged += UpdateSlots;
        glow = HudArt.Sprite(this, "StatusEffect", new(-22, -22, 124, 124), "ff6fd8bf");
        disc = HudArt.Sprite(this, "circle1", new(11, 11, 58, 58));
        ring = HudArt.Sprite(this, "gaugeCircleOff01", new(10, 10, 60, 60));
        float inset = 40 - slot.Icon / 2f;
        icon = HudArt.Sprite(this, WorkshopHud.Icon(face, false, false), new(inset, inset, slot.Icon, slot.Icon));
        HudArt.Sprite(this, "circle1", new(50, -6, 34, 34), "dbddde");
        badge = HudArt.Sprite(this, "circle1", new(51, -5, 32, 32));
        count = HudArt.Text(this, "", new(42, -14, 50, 50), 19);
        host.MouseEntered += () => hover = dirty = true;
        host.MouseExited += () => { hover = press = false; dirty = true; };
        host.FocusEntered += () => dirty = true;
        host.FocusExited += () => { press = false; dirty = true; };
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= UpdateSlots;

    internal void UpdateSlots()
    {
        if (host == null) return;
        var slot = WorkshopHud.Slot(face);
        Vector2 location = new(slot.X, slot.Y);
        if (face == PileFace.Exhaust) Exhaust?.SetValue(host, -location);
        var viewport = GetViewportRect().Size;
        location += new Vector2(face == PileFace.Draw ? 0 : viewport.X, viewport.Y);
        Shown?.SetValue(host, location);
        HiddenSlot?.SetValue(host, location + new Vector2(slot.Dx, slot.Dy));
    }

    public override void _Process(double delta)
    {
        var value = native?.Text ?? "0";
        bool hot = hover || host.HasFocus();
        if (value != count.Text)
        {
            if (count.Text.Length > 0) bump = .2f;
            count.Text = value;
            dirty = true;
        }
        if (dirty)
        {
            bool empty = value is "0" or "";
            glow.Visible = hot;
            disc.SelfModulate = new Color(press ? "c94aa6" : "221830e6");
            ring.SelfModulate = new Color(hot ? "ffd0f0" : "d8d8da");
            icon.Texture = GD.Load<Texture2D>(WorkshopHud.Picture(WorkshopHud.Icon(face, empty, hot)));
            icon.SelfModulate = new Color(1, 1, 1, empty && !hot ? .55f : 1);
            badge.SelfModulate = new Color(empty ? "57525c" : face == PileFace.Exhaust ? "cd4096" : "a546d6");
            dirty = false;
        }
        bump = Mathf.Max(0, bump - (float)delta);
        Scale = Scale.Lerp(Vector2.One * ((press ? .94f : hot ? 1.08f : 1) + bump), Mathf.Min(1, (float)delta * 24));
    }
}

public sealed partial class CommandSkin : Control
{
    private static readonly System.Reflection.FieldInfo Shiny = AccessTools.Field(typeof(NEndTurnButton), "_isShiny");
    internal Player Viewer = null!;
    private NEndTurnButton host = null!;
    private TextureRect wave = null!, active = null!, disabled = null!;
    private Label title = null!, subtitle = null!;
    private Control? bar;
    private HoldProgress progress = null!;
    private bool hover, pressed;
    private float pulse, interval;
    private Tween? entrance;
    private MouseFilterEnum normalInput;

    internal static Vector2 Origin(Control button) => button.GetViewportRect().Size - new Vector2(305, 280);

    public override void _Ready()
    {
        host = GetParent<NEndTurnButton>();
        normalInput = host.MouseFilter;
        MouseFilter = MouseFilterEnum.Ignore;
        HudArt.HideParts(host, "Visuals/Image", "Visuals/Glow", "Visuals/GlowVfx", "Visuals/Label", "Bar");
        bar = host.GetNodeOrNull<Control>("Bar");
        Size = host.Size = new Vector2(230, 230);
        PivotOffset = host.PivotOffset = Size / 2;
        if (host.GetNodeOrNull<Control>("PlayerIconContainer") is { } votes)
            votes.Position = new((Size.X - votes.Size.X) / 2, -24);
        wave = HudArt.Sprite(this, "auraCircle", new(-6, -6, 242, 242));
        var rect = new Rect2(-29.5f, -29.5f, 289, 289);
        HudArt.Sprite(this, WorkshopHud.Command(true, false), rect);
        active = HudArt.Sprite(this, WorkshopHud.Command(true, true), rect, "ffffff00");
        disabled = HudArt.Sprite(this, WorkshopHud.Command(false, false), rect, "ffffff00");
        progress = HudArt.Put(this, new HoldProgress(), new(8, 8, 214, 214));
        title = HudArt.Text(this, "结束回合", new(0, 79, 230, 50), 31);
        title.AddThemeColorOverride("font_outline_color", new Color("3a0d3ad9"));
        subtitle = HudArt.Text(this, "END TURN", new(0, 120, 230, 30), 15);
        host.MouseEntered += () => { hover = true; interval = 0; };
        host.MouseExited += () => { hover = pressed = false; interval = 0; };
        bool hidden = Convert.ToInt32(AccessTools.Field(typeof(NEndTurnButton), "_state")?.GetValue(host)) == 2;
        host.Position = Origin(host) + new Vector2(0, hidden ? 70 : 0);
        if (hidden)
        {
            host.Modulate = new Color(host.Modulate, 0);
            host.MouseFilter = MouseFilterEnum.Ignore;
        }
        GetViewport().SizeChanged += Reposition;
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Reposition;
    private void Reposition() => host.Position = Origin(host) + new Vector2(0, host.Modulate.A < .01f ? 70 : 0);

    internal void Appear(bool visible)
    {
        host.MouseFilter = visible ? normalInput : MouseFilterEnum.Ignore;
        entrance?.Kill();
        entrance = CreateTween().SetParallel();
        entrance.TweenProperty(host, "modulate:a", visible ? 1f : 0f, .3);
        entrance.TweenProperty(host, "scale", Vector2.One * (visible ? 1 : .9f), .5).SetEase(Tween.EaseType.Out);
        if (!visible) pressed = false;
    }

    internal void Press(bool down) => pressed = down && host.IsEnabled;

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || CombatManager.Instance is not { } combat) return;
        float dt = (float)delta;
        bool enabled = host.IsEnabled, hot = hover || host.HasFocus();
        if (!enabled) pressed = false;
        interval -= dt;
        if (interval <= 0)
        {
            interval = .06f;
            bool waiting = enabled && combat.IsPlayerReadyToEndTurn(Viewer);
            bool warning = enabled && hot && !waiting && Viewer.PlayerCombatState?.HasCardsToPlay() == true;
            bool glow = enabled && !waiting && Shiny?.GetValue(host) is true;
            if (!glow) pulse = 0;
            wave.Visible = glow;
            title.Text = waiting ? "取消" : "结束回合";
            subtitle.Text = warning ? "仍有可打出的牌" : "END TURN";
            if (waiting && Viewer.Creature.CombatState is { } state)
            {
                int votes = 0, eligible = 0;
                foreach (var member in state.Players)
                {
                    if (!member.Creature.IsAlive || (combat.PlayersTakingExtraTurn.Any() &&
                        !combat.PlayersTakingExtraTurn.Contains(member))) continue;
                    eligible++;
                    if (combat.IsPlayerReadyToEndTurn(member)) votes++;
                }
                subtitle.Text = $"等待队友 {votes}/{eligible}";
            }
            title.SelfModulate = enabled ? Colors.White : new Color("b6b2be");
            subtitle.SelfModulate = new Color(warning ? "ffc24a" : "fff0faeb");
            subtitle.AddThemeFontSizeOverride("font_size", warning ? 16 : 15);
        }
        if (wave.Visible)
        {
            pulse = (pulse + dt / 1.6f) % 1;
            wave.Scale = Vector2.One * (1.34f - .44f * Mathf.Pow(1 - pulse, 4));
            wave.SelfModulate = new Color(1, 1, 1, .9f * (1 - pulse));
        }
        active.SelfModulate = new Color(1, 1, 1, Mathf.MoveToward(active.SelfModulate.A,
            enabled && (hot || wave.Visible) ? 1 : 0, dt * 7));
        disabled.SelfModulate = new Color(1, 1, 1, Mathf.MoveToward(disabled.SelfModulate.A, enabled ? 0 : 1, dt * 7));
        Scale = Scale.Lerp(Vector2.One * (!enabled ? 1 : pressed ? .95f : hot ? 1.04f : 1), Mathf.Min(1, dt * 20));
        float opacity = enabled && bar != null ? bar.Modulate.A : 0;
        progress.SelfModulate = new Color(1, 1, 1, opacity);
        progress.SetAmount(opacity > .001f ? Mathf.Clamp(bar!.Size.X / 204, 0, 1) : 0);
    }
}

public sealed partial class HoldProgress : Control
{
    private float ratio;
    internal void SetAmount(float value)
    {
        if (Mathf.IsEqualApprox(ratio, value)) return;
        ratio = value;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (ratio <= 0) return;
        var center = Size / 2;
        float start = -Mathf.Pi / 2, end = start + ratio * Mathf.Tau;
        DrawArc(center, 104, 0, Mathf.Tau, 96, new Color("200f2abb"), 5, true);
        DrawArc(center, 104, start, end, 96, new Color("ff6fd859"), 13, true);
        DrawArc(center, 104, start, end, 96, Colors.White, 5, true);
    }
}
