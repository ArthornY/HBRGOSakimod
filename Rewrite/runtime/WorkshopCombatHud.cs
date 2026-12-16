using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
public sealed partial class WorkshopCombatHud : Control
{
    private static WorkshopCombatHud? active;
    private readonly TurnDisplay turns = new();
    private CombatState state = null!;
    private Player viewer = null!;
    private Label normal = null!, bonus = null!;
    private Tween? fade;
    private int inserted;
    private int insertedRound;
    private NPlayerTurnBanner? localBonus;

    internal static bool Personal()
    {
        if (active is not { } current || NCombatRoom.Instance is not { } room ||
            current.viewer.PlayerCombatState is not { } player ||
            NPlayerTurnBanner.Create(player.TurnNumber) is not { } banner) return false;
        if (current.insertedRound != current.state.RoundNumber) current.inserted = 0;
        current.insertedRound = current.state.RoundNumber;
        current.inserted++;
        current.localBonus = banner;
        room.AddChild(banner);
        current.localBonus = null;
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Activate))]
    private static void Begin(NCombatUi __instance, CombatState state)
    {
        if (LocalContext.GetMe(state) is not { } me || !WorldBattle.IsHero(me)) return;
        var counter = __instance.EnergyCounterContainer;
        counter.AnchorLeft = counter.AnchorRight = 0;
        counter.AnchorTop = counter.AnchorBottom = 1;
        counter.OffsetLeft = 25;
        counter.OffsetTop = -327;
        counter.OffsetRight = 175;
        counter.OffsetBottom = -177;
        if (__instance.GetNodeOrNull<WorkshopCombatHud>("SakiTurnMeter") is { } prior)
        {
            if (prior.state == state) { active = prior; prior.Fade(1); return; }
            __instance.RemoveChild(prior);
            prior.QueueFree();
        }
        __instance.AddChild(new WorkshopCombatHud { Name = "SakiTurnMeter", state = state, viewer = me });
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NCombatUi), "AnimOut")]
    private static void End(NCombatUi __instance)
    {
        if (active?.GetParent() != __instance) return;
        active.Fade(0);
        active = null;
    }

    private void Fade(float opacity)
    {
        fade?.Kill();
        fade = CreateTween();
        fade.TweenProperty(this, "modulate:a", opacity, .3);
    }

    public override void _Ready()
    {
        active = this;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shade = new Color("08050e");
        var bottom = new GradientTexture2D
        {
            Width = 2, Height = 300, FillTo = Vector2.Down,
            Gradient = new Gradient
            {
                Offsets = [0, .45f, 1], Colors = [new(shade, 0), new(shade, .36f), new(shade, .72f)]
            }
        };
        var background = HudArt.Put(this, new TextureRect
        {
            Texture = bottom, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            ZAsRelative = false, ZIndex = -1
        }, default);
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        background.OffsetTop = -300;
        var indicator = HudArt.Put(this, new Control { ZAsRelative = false, ZIndex = -1 }, default);
        indicator.SetAnchorsPreset(LayoutPreset.BottomLeft);
        indicator.Position = new(70, Size.Y - 470);
        indicator.Size = new(260, 124);
        normal = Row(indicator, "TURN", 64, "ffffff");
        bonus = Row(indicator, "EXTRA", 0, "ffdc86");
        Refresh();
        Modulate = new Color(1, 1, 1, 0);
        Fade(1);
        CombatManager.Instance.TurnStarted += OnTurn;
    }

    public override void _ExitTree()
    {
        if (active == this) active = null;
        if (CombatManager.Instance != null) CombatManager.Instance.TurnStarted -= OnTurn;
    }

    private static Label Row(Control root, string title, float y, string tint)
    {
        var row = HudArt.Put(root, new Control(), new(0, y, 260, 60));
        var word = HudArt.Text(row, title, new(25, 10, 0, 35), 25, tint);
        var number = HudArt.Text(row, "", new(31 + word.GetMinimumSize().X, -2, 48, 49), 40, tint);
        foreach (int offset in new[] { 1, 0 })
            HudArt.Put(row, new NinePatchRect
            {
                Texture = GD.Load<Texture2D>(WorkshopHud.Picture("MordaTitleLineEdge")),
                PatchMarginLeft = 2, PatchMarginRight = 55,
                SelfModulate = new Color(offset == 1 ? "0a061099" : "d4d4d4")
            }, new(0, 44 + offset, 220, 10));
        HudArt.Sprite(row, "dot10", new(-10, 44, 10, 10), "d4d4d4e3");
        return number;
    }

    private void OnTurn(CombatState next)
    {
        if (next == state && next.CurrentSide == CombatSide.Player) Refresh();
    }

    private void Refresh()
    {
        turns.Update(state.RoundNumber, viewer.PlayerCombatState?.TurnNumber ?? 0,
            CombatManager.Instance.PlayersTakingExtraTurn.Contains(viewer));
        bonus.GetParent<Control>().Visible = turns.Extra > 0;
        UpdateNumber(normal, turns.Round);
        UpdateNumber(bonus, turns.Extra);
    }

    private static void UpdateNumber(Label label, int value)
    {
        if (label.Text == value.ToString()) return;
        if (label.Text.Length > 0 && value > 0)
            label.CreateTween().TweenProperty(label, "scale", Vector2.One, .5)
                .From(Vector2.One * 1.35f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        label.Text = value.ToString();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NPlayerTurnBanner), "_Ready")]
    private static void PlayerBanner(NPlayerTurnBanner __instance)
    {
        if (active == null) return;
        active.Refresh();
        if (__instance == active.localBonus)
        {
            active.bonus.GetParent<Control>().Show();
            UpdateNumber(active.bonus, active.inserted);
            Announce(__instance, TurnFace.Extra, active.inserted);
            return;
        }
        var view = active.turns;
        if (view.Extra > 0) Announce(__instance, TurnFace.Extra, view.Extra);
        else Announce(__instance, TurnFace.Player, view.Round);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NEnemyTurnBanner), "_Ready")]
    private static void EnemyBanner(NEnemyTurnBanner __instance)
    {
        if (active != null) Announce(__instance, TurnFace.Enemy, 0);
    }

    // Keep the host node in charge of banner lifetime, including fast mode.
    private static void Announce(Control host, TurnFace face, int turn)
    {
        if (host.HasNode("SakiAnnouncement")) return;
        foreach (var native in host.GetChildren().OfType<Label>()) native.Hide();
        var size = host.GetViewportRect().Size;
        float w = size.X, mid = w / 2;
        string Art(string stem) => WorkshopHud.Banner(stem, face);
        var root = HudArt.Put(host, new Control { Name = "SakiAnnouncement" }, new(0, size.Y * .46f - 150, w, 300));
        var animation = root.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        var clip = HudArt.Put(root, new Control { ClipContents = true }, new(0, 41, w, 218));
        var band = HudArt.Put(clip, new ColorRect { Color = new Color("090812df") }, new(0, 0, w, 218));
        HudArt.Sprite(band, Art("DuelModalBG"), new(mid - 386, -10, 304, 238));
        HudArt.Sprite(band, "HalftoneBase", new(mid - 142, 0, 574, 218), "ffffffb8");
        void Wipe(float progress)
        {
            clip.Size = new(w * progress, 218);
            clip.Position = new(mid * (1 - progress), 41);
            band.Position = new(-clip.Position.X, 0);
        }
        Wipe(0);
        animation.TweenMethod(Callable.From<float>(Wipe), 0f, 1f, .5);
        foreach (int y in new[] { 27, 245 })
        {
            var line = HudArt.Put(root, new Control(), new(mid - 468, y, 935, 28));
            HudArt.Put(line, new NinePatchRect
            {
                Texture = GD.Load<Texture2D>(WorkshopHud.Picture(Art("vsFaceBaseLinePlayer01"))),
                PatchMarginLeft = 5, PatchMarginRight = 5
            }, new(0, 0, 935, 28));
            HudArt.Sprite(line, Art("vsFaceBaseLinePlayer02"), new(-150, 0, 150, 28));
            HudArt.Sprite(line, Art("vsFaceBaseLinePlayer02"), new(935, 0, 150, 28)).FlipH = true;
            animation.TweenProperty(line, "scale:x", 1f, .6).From(0f);
        }
        bool enemy = face == TurnFace.Enemy, extra = face == TurnFace.Extra;
        var title = HudArt.Text(root, enemy ? "敌方回合" : extra ? "额外回合" : "玩家回合",
            new(mid - 310, 98, 620, 90), 74, extra ? "ffe08a" : "ffffff", 7);
        var sub = HudArt.Text(root, enemy ? "ENEMY TURN" : $"{(extra ? "EXTRA" : "TURN")}   {turn}",
            new(mid - 210, 190, 420, 40), 22);
        animation.TweenProperty(title, "modulate:a", 1f, enemy ? .75 : 1).From(0f);
        animation.TweenProperty(sub, "modulate:a", 1f, enemy ? .75 : 1.5).From(0f);
        if (enemy)
        {
            animation.TweenProperty(title, "scale", Vector2.One, .75).From(Vector2.One * 1.6f);
            animation.TweenProperty(title, "self_modulate", new Color("ff4e68"), 1).SetDelay(1.3);
        }
        else
        {
            animation.TweenProperty(title, "position:x", title.Position.X, 1).From(title.Position.X + 60);
            animation.TweenProperty(sub, "position:y", 190f, 1.5).From(176f);
        }
    }
}
