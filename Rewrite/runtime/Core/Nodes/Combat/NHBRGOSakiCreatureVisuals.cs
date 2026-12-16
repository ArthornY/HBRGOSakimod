using Godot;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public sealed partial class NHBRGOSakiCreatureVisuals : NCreatureVisuals
{
    private Sprite2D? portrait;
    private Texture2D? normal;
    private Vector2 origin, scale;
    private CombatLook? shown;
    private bool defeated;

    internal void ShowDefeat()
    {
        defeated = true;
        Refresh();
    }

    public override void _Ready()
    {
        base._Ready();
        portrait = GetNodeOrNull<Sprite2D>("%Visuals");
        if (portrait == null) return;
        origin = portrait.Position;
        scale = portrait.Scale;
        // The scene starts with the full 5504px portrait. Fit it before looking up
        // the player's stance so a missing alternate image leaves a usable sprite.
        normal = portrait.Texture;
        if (normal != null)
        {
            Fit(portrait, CombatLook.Normal, normal);
            shown = CombatLook.Normal;
        }
        Refresh();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        Refresh();
    }

    private void Refresh()
    {
        if (portrait == null) return;
        var player = (GetParent() as NCreature)?.Entity?.Player;
        var look = player == null ? CombatLook.Normal :
            CombatPortrait.Choose(StarterHost.CurrentMode(player), player.Character is HbrgoSaki30A,
                StarterHost.DriveEnergy(player) > 0, SharedPlay.For(player)?.Crimson > 0, false);
        if (defeated) look = CombatLook.Narby;
        if (shown == look) return;
        var requested = look;
        var texture = look == CombatLook.Normal ? normal : null;
        if (texture == null)
        {
            if (look == CombatLook.Magic && !ResourceLoader.Exists(CombatPortrait.Image(look)))
                look = CombatLook.Twin;
            string path = CombatPortrait.Image(look);
            if (!ResourceLoader.Exists(path) || GD.Load<Texture2D>(path) is not { } loaded) return;
            texture = loaded;
        }
        portrait.Texture = texture;
        Fit(portrait, look, texture);
        shown = requested;
    }

    private void Fit(Sprite2D sprite, CombatLook look, Texture2D texture)
    {
        var placement = CombatPortrait.Place(look, texture.GetWidth(), texture.GetHeight(), scale.X, origin.X);
        sprite.Scale = scale * placement.Zoom;
        sprite.Position = new(placement.X, origin.Y);
    }
}
