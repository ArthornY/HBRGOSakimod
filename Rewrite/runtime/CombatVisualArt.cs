using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
internal static class CombatFlashes
{
    private static bool Owned(AbstractModel value) => value.GetType().Assembly == typeof(CombatFlashes).Assembly;

    [HarmonyPatch(typeof(NPowerFlashVfx), nameof(NPowerFlashVfx.Create)), HarmonyPostfix]
    private static void Flash(PowerModel power, NPowerFlashVfx? __result)
    {
        if (__result != null && Owned(power)) __result.Scale *= .5f;
    }

    [HarmonyPatch(typeof(NPowerAppliedVfx), nameof(NPowerAppliedVfx.Create)), HarmonyPostfix]
    private static void Apply(PowerModel power, NPowerAppliedVfx? __result)
    {
        if (__result != null && Owned(power)) __result.Scale *= .5f;
    }

    [HarmonyPatch(typeof(NRelicFlashVfx), nameof(NRelicFlashVfx.Create), new[] { typeof(RelicModel) }), HarmonyPostfix]
    private static void Relic(RelicModel relic, NRelicFlashVfx? __result)
    {
        if (__result != null && Owned(relic)) __result.Scale *= .5f;
    }

    private sealed record Icon(ShaderMaterial Plain, ShaderMaterial Spectrum);
    private static readonly ConditionalWeakTable<TextureRect, Icon> Icons = new();

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.UpdateTexture)), HarmonyPostfix]
    private static void Rainbow(RelicModel __instance, TextureRect __0)
    {
        // Inventory cells are recycled. Keep the per-icon pulse and usage
        // flags that the native UpdateTexture wrote before replacing a shader.
        if (__0.Material is not ShaderMaterial from) return;
        ShaderMaterial? to = null;
        if (Icons.TryGetValue(__0, out var old))
        {
            if (from == old.Spectrum && __instance is HotaruIridescence) return;
            Icons.Remove(__0);
            if (from == old.Spectrum) to = old.Plain;
        }
        if (__instance is HotaruIridescence && ResourceLoader.Exists(CombatArt.Rainbow) &&
            GD.Load<ShaderMaterial>(CombatArt.Rainbow)?.Duplicate() is ShaderMaterial { Shader: not null } copy)
        {
            to = copy;
            Icons.Add(__0, new Icon(from, copy));
        }
        if (to == null || !GodotObject.IsInstanceValid(to)) return;
        foreach (string flag in new[] { "pulse", "is_used", "is_wax" })
            to.SetShaderParameter(flag, from.GetShaderParameter(flag));
        __0.Material = to;
    }

#if STS2_0115
    // Beta also repopulates both textures for target previews without Reload.
    [HarmonyPatch(typeof(NCard), "UpdatePortrait"), HarmonyPostfix]
    private static void Repaint(NCard __instance)
    {
        ThemedCard.Of(__instance)?.Repaint();
        __instance.GetNodeOrNull<CombatCardArt>("HbrgoCardArt")?.Repaint();
    }
#endif

    [HarmonyPatch(typeof(NCard), "Reload"), HarmonyPostfix]
    private static void Refresh(NCard __instance)
    {
        if (!__instance.IsNodeReady()) return;
        ThemedCard.Set(__instance);
        ProposalDecoration.Bind(__instance);
        var style = __instance.GetNodeOrNull<CombatCardArt>("HbrgoCardArt");
        var card = __instance.Model;
        bool paper = card is GardenCard { Actor: >= Member.Mutsumi } || card is YingxiaFormationChoiceHbrgoSaki;
        if (!paper && card is not (StrikeHbrgoSaki or DefendHbrgoSaki or CommunicationMeetingHbrgoSaki))
        {
            style?.Restore();
            return;
        }
        if (style == null) __instance.AddChild(style = new CombatCardArt { Name = "HbrgoCardArt" });
        style.Update(__instance, paper);
    }
}

public sealed partial class CombatCardArt : Node
{
    private sealed record Face(TextureRect Portrait, bool H, bool V, TextureRect.StretchModeEnum Fit)
    {
        internal ColorRect? Ground;
    }
    private readonly List<Face> faces = [];
    private NCard? view;
    private string? last;
    private bool white;

    internal void Update(NCard card, bool paper)
    {
        view = card;
        white = paper;
        last = null;
        if (faces.Count == 0)
            foreach (string path in new[] { "%Portrait", "%AncientPortrait" })
                if (card.GetNodeOrNull<TextureRect>(path) is { } face)
                    faces.Add(new(face, face.FlipH, face.FlipV, face.StretchMode));
        SetProcess(card.Model is StrikeHbrgoSaki);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (view?.IsVisibleInTree() == true) Refresh();
    }

    internal void Repaint()
    {
        if (view == null) return;
        last = null;
        Refresh();
    }

    private void Refresh()
    {
        if (view?.Model is not { } model) return;
        var owner = model.IsMutable ? model.Owner : null;
        var look = owner == null ? CombatLook.Normal :
            CombatPortrait.Choose(StarterHost.CurrentMode(owner), owner.Character is HbrgoSaki30A,
                StarterHost.DriveEnergy(owner) > 0, SharedPlay.For(owner)?.Crimson > 0, false);
        bool other = owner != null && owner.Character is not (Hero31O or HbrgoSaki30A);
        var image = model switch
        {
            StrikeHbrgoSaki => CombatArt.Strike(look, other),
            DefendHbrgoSaki when other => CombatArt.Defend,
            YingxiaFormationChoiceHbrgoSaki => CombatArt.Formation,
            _ => model.PortraitPath
        };
        if (image == last || !ResourceLoader.Exists(image) || GD.Load<Texture2D>(image) is not { } asset) return;
        last = image;
        foreach (var face in faces)
        {
            var panel = face.Portrait;
            panel.Texture = asset;
            panel.FlipH = model is StrikeHbrgoSaki && !other && look is CombatLook.Bow or CombatLook.Twin or CombatLook.Magic;
            panel.FlipV = panel.FlipH && look == CombatLook.Bow;
            panel.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
            if (white && face.Ground == null)
            {
                face.Ground = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore, ShowBehindParent = true, Color = Colors.White };
                panel.AddChild(face.Ground);
                face.Ground.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            }
            if (face.Ground != null) face.Ground.Visible = white;
        }
    }

    internal void Restore()
    {
        if (view == null) return;
        SetProcess(false);
        view = null;
        foreach (var face in faces)
        {
            if (!GodotObject.IsInstanceValid(face.Portrait)) continue;
            face.Portrait.FlipH = face.H;
            face.Portrait.FlipV = face.V;
            face.Portrait.StretchMode = face.Fit;
            face.Ground?.Hide();
        }
    }
}
