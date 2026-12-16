using Godot;
using HarmonyLib;
using HBRGOSakiMod.Runtime;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public sealed partial class NHBRGOSakiEnergyCounter : NEnergyCounter
{
    // The host binds the player after instantiating the packed scene. Read that
    // binding instead of assuming this counter belongs to the local player.
    private static readonly System.Reflection.FieldInfo? BoundPlayer = AccessTools.Field(typeof(NEnergyCounter), "_player");
    private enum Face { Default, Bow, Dual, Spirit, Hotaru }
    private readonly Dictionary<Face, ShaderMaterial> materials = [];
    private TextureRect? badge;
    private TextureRect? light;
    private Texture2D? original;
    private Face? displayed;

    public override void _Ready()
    {
        base._Ready();
        badge = GetNodeOrNull<TextureRect>("%Layers/Layer1");
        if (badge == null) return;
        original ??= badge.Texture;
        displayed = null;
        light = GetNodeOrNull<TextureRect>("%Glow") ?? GetNodeOrNull<TextureRect>("Layers/Glow");
        if (light == null)
        {
            // The earlier editor scene contains the energy icon but no glow layer.
            light = new TextureRect
            {
                Name = "Glow", MouseFilter = MouseFilterEnum.Ignore,
                StretchMode = badge.StretchMode, ExpandMode = badge.ExpandMode
            };
            var layers = badge.GetParent();
            layers.AddChild(light);
            layers.MoveChild(light, badge.GetIndex());
            light.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        UpdateCounter();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        UpdateCounter();
    }

    private static Face SelectFace(Player? player)
    {
        if (player == null) return Face.Default;
        if (player.Character is HbrgoHotaru) return Face.Hotaru;
        if (player.Character is HbrgoSaki30A) return Face.Spirit;
        return StarterHost.CurrentMode(player) switch
        {
            Requirement.Scythe => Face.Spirit,
            Requirement.Bow => Face.Bow,
            Requirement.Dual => Face.Dual,
            _ when StarterHost.DriveEnergy(player) > 0 || SharedPlay.For(player)?.Crimson > 0 => Face.Dual,
            _ => Face.Default
        };
    }

    private void UpdateCounter()
    {
        if (badge == null || light == null) return;
        var player = BoundPlayer?.GetValue(this) as Player;
        var face = SelectFace(player);
        if (displayed != face)
        {
            displayed = face;
            string image = face switch
            {
                Face.Hotaru => "hbrgohotaru_energy_counter",
                Face.Spirit => "hbrgosaki30a_energy_counter",
                Face.Bow => "hbrgosaki_energy_counter_bow",
                Face.Dual => "hbrgosaki_energy_counter_dual_swords",
                _ => "hbrgosaki_energy_counter"
            };
            var stem = "res://images/ui/energys/" + image;
            badge.Texture = LoadTexture(stem + ".png") ?? original;
            light.Texture = LoadTexture(stem + "_glow.png");
            light.Material = Glow(face);
        }
        light.Visible = light.Texture != null && player?.PlayerCombatState?.Energy > 0;
    }

    private static Texture2D? LoadTexture(string path) => ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    private ShaderMaterial? Glow(Face face)
    {
        var style = face is Face.Bow or Face.Dual ? Face.Default : face;
        if (materials.TryGetValue(style, out var existing)) return existing;
        var path = style == Face.Hotaru ? "res://shaders/hotaru_energy_glow.gdshader"
            : "res://shaders/hbrgo_saki_energy_glow.gdshader";
        if (!ResourceLoader.Exists(path) || GD.Load<Shader>(path) is not { } shader) return null;
        var material = new ShaderMaterial { Shader = shader };
        if (style == Face.Spirit)
        {
            material.SetShaderParameter("intensity", 1.05f);
            material.SetShaderParameter("flicker_amount", .45f);
        }
        else if (style == Face.Default) material.SetShaderParameter("pulse_amount", .18f);
        materials.Add(style, material);
        return material;
    }
}
