using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.RestSite;

namespace HBRGOSakiMod.Core.Nodes.RestSite;

public partial class NHBRGOSakiRestSiteCharacter : NRestSiteCharacter
{
    public override void _Ready()
    {
        // NRestSiteCharacter resolves %SelectionReticle during its own setup.
        var reticle = GetNodeOrNull<NSelectionReticle>("%SelectionReticle")
            ?? GetNodeOrNull<NSelectionReticle>("ControlRoot/SelectionReticle");
        if (reticle == null)
        {
            var template = GD.Load<PackedScene>("res://scenes/ui/selection_reticle.tscn");
            reticle = template.Instantiate<NSelectionReticle>();
            reticle.Name = "SelectionReticle";
            GetNode<Control>("ControlRoot").AddChild(reticle);
        }
        reticle.Owner = this;
        reticle.UniqueNameInOwner = true;
        reticle.SetOffset(Side.Left, -170);
        reticle.SetOffset(Side.Right, 170);
        reticle.SetOffset(Side.Top, -530);
        reticle.SetOffset(Side.Bottom, 20);
        base._Ready();
    }
}
