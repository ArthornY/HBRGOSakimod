using Godot;
using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Logging;

namespace HBRGOSakiMod.Core.Nodes.RestSite;

public sealed partial class NHBRGOSaki31ORestSiteCharacter : NHBRGOSakiRestSiteCharacter
{
    private Node2D? artwork;
    private Control? controls;
    private bool? mirrored;

    public override void _Ready()
    {
        base._Ready();
        artwork = GetNodeOrNull<Node2D>("Art");
        controls = GetNodeOrNull<Control>("ControlRoot");
        if (GetNodeOrNull<Control>("%Hitbox") is { } hit && GetNodeOrNull<Control>("%SelectionReticle") is { } outline)
            foreach (var edge in new[] { Side.Top, Side.Bottom, Side.Left, Side.Right })
                outline.SetOffset(edge, hit.GetOffset(edge));
        if (GetNodeOrNull<Sprite2D>("Art/Visuals") is { } body) body.Modulate = Firelight();
        Callable.From(AlignFigure).CallDeferred();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        AlignFigure();
    }

    private void AlignFigure()
    {
        // The host may flip the controls after assigning multiplayer seats.
        if (artwork == null || controls == null) return;
        bool faceLeft = controls.Scale.X < 0;
        if (mirrored == faceLeft) return;
        mirrored = faceLeft;
        var scale = artwork.Scale;
        artwork.Scale = new Vector2(MathF.CopySign(scale.X, controls.Scale.X), scale.Y);
    }

    private Color Firelight()
    {
        try
        {
            if (Player?.RunState?.Act is not { } act) return Colors.White;
            var background = act is HbrgoActFour ? "glory_rest_site"
                : Path.GetFileNameWithoutExtension(act.RestSiteBackgroundPath);
            return background switch
            {
                "overgrowth_rest_site" => new Color(.92f, 1, .86f),
                "underdocks_rest_site" => new Color(.89f, 1, .96f),
                "hive_rest_site" => new Color(1, .9f, .8f),
                "glory_rest_site" => new Color(.84f, .92f, 1),
                _ => Colors.White
            };
        }
        catch (Exception error)
        {
            Log.Warn($"[HBRGOSakiMod] Rest site lighting unavailable ({error.Message})");
            return Colors.White;
        }
    }
}
