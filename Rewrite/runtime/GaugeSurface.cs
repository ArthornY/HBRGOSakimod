using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.addons.mega_text;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HBRGOSakiMod.Runtime;

// Native HP and the extra pools use the same capsule geometry. The host still
// drives HP changes and its forecast, poison, doom, block and infinity layers.
[HarmonyPatch(typeof(NHealthBar), nameof(NHealthBar.RefreshValues))]
internal static class GaugeSurface
{
    private static readonly Color HpDigits = new("68bcd8");
    private static readonly Color Infinite = new("c5bbed");

    // RefreshForeground reapplies the vanilla red tint every time HP changes.
    // The Workshop gradient already contains its own colors.
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(NHealthBar __instance, Creature? ____creature)
    {
        if (____creature != null && __instance.GetNodeOrNull<ProtectionBar>("HbrProtection") is { Bound: true })
            RefreshColors(__instance, ____creature);
    }

    private static void RefreshColors(NHealthBar health, Creature creature)
    {
        if (health.GetNodeOrNull<Control>("%HpForeground") is { } fill)
            fill.SelfModulate = creature.HpDisplay.IsInfinite() ? Infinite : Colors.White;
        if (health.GetNodeOrNull<Control>("%HpLabel") is not { } text) return;
        text.AddThemeColorOverride("font_color", HpDigits);
        text.AddThemeColorOverride("font_outline_color", HpDigits);
    }

    private static FontFile? numbers;

    internal static void Digits(Control label, int size, string color)
    {
        if (numbers == null)
        {
            numbers = GD.Load<FontFile>(WorkshopHud.Numbers(false));
            numbers.FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled;
            numbers.ModulateColorGlyphs = true;
            numbers.Fallbacks = [HudArt.Lettering];
        }
        if (label is MegaLabel native)
        {
            native.AutoSizeEnabled = true;
            native.MinFontSize = 10;
            native.MaxFontSize = size;
        }
        label.AddThemeFontOverride("font", numbers);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(color));
        label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        label.AddThemeConstantOverride("shadow_outline_size", 0);
        label.AddThemeConstantOverride("outline_size", 0);
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 0);
    }

    internal static ShaderMaterial Paint(Control item, string effect, bool border = false, float pad = 0)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(WorkshopHud.Battle + "gauge_" + effect + ".gdshader") };
        item.Material = material;
        if (effect == "fill") return material;
        if (effect == "mask") item.ClipChildren = CanvasItem.ClipChildrenMode.Only;
        else material.SetShaderParameter("draw_frame", border);
        void Geometry() => material.SetShaderParameter("gauge_size", (item.Size + new Vector2(pad, 0)).Max(Vector2.One));
        item.Resized += Geometry;
        Geometry();
        return material;
    }

    internal static TextureRect Frame(Control parent)
    {
        var frame = HudArt.Image(parent, WorkshopHud.Gauge("HPDPFlameBattle"), default);
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Paint(frame, "shape", true);
        return frame;
    }

    internal static void Overlap(Control frame, Control? adjacent)
    {
        if (frame.Material is not ShaderMaterial paint) return;
        if (adjacent == null || !adjacent.Visible || adjacent.Size.X <= 0 ||
            Mathf.IsZeroApprox(adjacent.GetGlobalTransform().Determinant()))
        {
            paint.SetShaderParameter("frame_overlap_count", 0);
            return;
        }
        var t = adjacent.GetGlobalTransform().AffineInverse() * frame.GetGlobalTransform();
        paint.SetShaderParameter("frame_overlap_count", 1);
        paint.SetShaderParameter("frame_overlap_transform_0", new Vector4(t.X.X, t.Y.X, t.X.Y, t.Y.Y));
        paint.SetShaderParameter("frame_overlap_geometry_0",
            new Vector4(t.Origin.X, t.Origin.Y, adjacent.Size.X, adjacent.Size.Y));
    }

    internal static TextureRect Plate(Control parent)
    {
        var texture = HudArt.Image(parent, WorkshopHud.Gauge("BaseFront"), default);
        texture.Texture = new AtlasTexture { Atlas = texture.Texture, Region = new Rect2(0, 0, 236, 22.301f) };
        texture.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        texture.AnchorLeft = -4.4f / 225;
        texture.AnchorRight = 1 + 6.6f / 225;
        texture.OffsetLeft = texture.OffsetRight = 0;
        texture.OffsetTop = -31;
        texture.OffsetBottom = -8.699f;
        return texture;
    }

    internal static void ReadValue(Label tag, Label number, decimal hp, decimal dp, float width)
    {
        bool shield = dp > 0;
        tag.Text = shield ? "DP" : "HP";
        number.Text = (shield ? dp : hp).ToString("0");
        number.SelfModulate = shield ? Colors.White : HpDigits;
        float ratio = width / 225;
        tag.Size = new(30 * ratio, 26);
        tag.Position = new(110.6f * ratio, -9 - tag.Size.Y / 2);
        number.Size = new(90 * ratio, 37);
        number.Position = new(142 * ratio, -14.5f - number.Size.Y / 2);
    }

    private static void Texture(NinePatchRect rect, string key)
    {
        rect.Texture = GD.Load<Texture2D>(WorkshopHud.Gauge(key));
        rect.PatchMarginTop = rect.PatchMarginBottom = rect.PatchMarginLeft = rect.PatchMarginRight = 0;
        rect.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
    }

    internal static Action<Control?>? Skin(NHealthBar health, Creature creature)
    {
        var hp = health.HpBarContainer;
        if (hp.GetNodeOrNull<NinePatchRect>("HpBackground") is not { } bg ||
            health.GetNodeOrNull<NinePatchRect>("%Mask") is not { } mask ||
            health.GetNodeOrNull<NinePatchRect>("%HpForeground") is not { } live ||
            health.GetNodeOrNull<Control>("%HpForegroundContainer") is not { } content) return null;
        Texture(bg, "HPDPBaseBattle");
        Paint(bg, "shape");
        bg.Modulate = new Color(creature.IsEnemy ? "2d2d2d" : "464646");
        bg.SelfModulate = Colors.Transparent;
        bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Texture(mask, "HPDPBaseBattle");
        Paint(mask, "mask", pad: 10);
        content.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;
        content.OffsetTop = content.OffsetBottom = 0;
        foreach (string part in new[] { "%HpForeground", "%HpMiddleground", "%DoomForeground", "%PoisonForeground" })
        {
            if (health.GetNodeOrNull<NinePatchRect>(part) is not { } bar) continue;
            bar.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;
            bar.OffsetTop = bar.OffsetBottom = 0;
            if (part == "%PoisonForeground") continue;
            Texture(bar, part == "%HpForeground" ? "HPBattleLarge" : "DamageBattle");
            if (part == "%HpMiddleground") bar.Modulate = Colors.White;
        }
        var fill = Paint(live, "fill");
        var outline = health.GetNodeOrNull<NinePatchRect>("%BlockOutline");
        if (outline != null)
        {
            Texture(outline, "HPDPFlameBattle");
            Paint(outline, "shape", true);
            outline.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        var frame = Frame(hp);
        if (health.GetNodeOrNull<Control>("%HpLabel") is { } healthText)
        {
            Digits(healthText, 18, "68bcd8");
            healthText.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            healthText.OffsetTop = -5;
            healthText.OffsetBottom = 5;
            healthText.ZIndex = 2;
        }
        RefreshColors(health, creature);
        foreach (var item in new[] { "%InfinityTex", "%BlockContainer" })
            if (health.GetNodeOrNull<Control>(item) is { } control) control.ZIndex = 2;
        void Resize()
        {
            float width = Math.Max(1, hp.Size.X - 10);
            content.PivotOffset = new(width / 2, 0);
            content.Scale = new(hp.Size.X / width, 1);
            fill.SetShaderParameter("fill_span", Mathf.Clamp(live.Size.X / width, 0, 1));
        }
        hp.Resized += Resize;
        live.Resized += Resize;
        Resize();
        return adjacent =>
        {
            frame.Visible = outline?.Visible != true;
            Overlap(frame, adjacent);
            if (outline != null) Overlap(outline, adjacent);
        };
    }
}

public sealed partial class GaugePool : Control
{
    private TextureRect fill = null!, damage = null!;
    private ShaderMaterial span = null!;
    private Tween? transition;
    private float value = -1;
    internal TextureRect Rim = null!;

    internal static GaugePool Add(Control parent, bool dp)
    {
        var bar = HudArt.Put(parent, new GaugePool(), default);
        var mask = HudArt.Image(bar, WorkshopHud.Gauge("HPDPBaseBattle"), default);
        mask.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        GaugeSurface.Paint(mask, "mask");
        HudArt.Put(mask, new ColorRect { Color = new Color("2d2d2d") }, default)
            .SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bar.damage = HudArt.Image(mask, WorkshopHud.Gauge("DamageBattle"), default);
        bar.fill = HudArt.Image(mask, WorkshopHud.Gauge(dp ? "DPBattleLarge" : "HPBattleLarge"), default);
        bar.span = GaugeSurface.Paint(bar.fill, "fill");
        bar.Rim = GaugeSurface.Frame(bar);
        return bar;
    }

    internal void SetPool(Vector2 position, Vector2 size, float fraction)
    {
        bool resize = !Size.IsEqualApprox(size);
        Position = position;
        Size = size;
        float next = Mathf.Clamp(fraction, 0, 1);
        if (!resize && Mathf.IsEqualApprox(next, value)) return;
        transition?.Kill();
        void ShowFill(float part)
        {
            fill.Size = new(Size.X * part, Size.Y);
            span.SetShaderParameter("fill_span", part);
        }
        var target = new Vector2(Size.X * next, Size.Y);
        if (resize || value < 0 || !IsInsideTree())
        {
            damage.Size = target;
            ShowFill(next);
        }
        else
        {
            transition = CreateTween().SetParallel();
            transition.TweenMethod(Callable.From<float>(ShowFill), value, next, .15);
            if (next < value) transition.TweenProperty(damage, "size", target, .22).SetDelay(.18);
            else damage.Size = target;
        }
        value = next;
    }
}
