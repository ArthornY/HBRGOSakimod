using Godot;
using HBRGOSakiMod.Hotaru;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace HBRGOSakiMod.Runtime;

// Follow the character node through positioning, attack and retreat animations.
// The real soul power supplies its own percentage and hover details.
public partial class HotaruOrbit : Node
{
    private Label? level;
    private float seconds;
    public override void _Process(double delta)
    {
        if (GetParent() is not NCreature { Entity.Monster: HotaruPet pet } cannon ||
            cannon.Entity.PetOwner is not { } owner || owner.GetRelic<Millsage>() is not { } relic ||
            NCombatRoom.Instance is not { } room || room.GetCreatureNode(owner.Creature) is not { } leader ||
            leader.Visuals?.Bounds == null || cannon.Visuals == null) return;
        float scale = owner.RunState.Players.Count > 1 ? .7f : 1;
        var size = leader.Visuals.Bounds.Size;
        float x = Math.Max(69.36f,size.X/2)+54*scale;
        float h = Math.Max(144.5f,size.Y);
        var slot = pet.Kind == Gun.Endgame ? (Gun)relic.Run.First : pet.Kind;
        bool recalled = pet.Kind != Gun.Endgame && relic.Run.Lost(pet.Kind) && relic.Run.First == (int)pet.Kind &&
            room.CreatureNodes.Any(n => n.Entity.PetOwner == owner && n.Entity.Monster is HotaruPet { Kind:Gun.Endgame });
        Vector2 offset = recalled ? new(x+190*scale,-.52f*h) : slot switch
        {
            Gun.Happiness => new(-x,-.28f*h), Gun.Absolution => new(-x,-.76f*h),
            Gun.Coffin => new(x,-.76f*h), Gun.Contest => new(x,-.28f*h), _ => new(0,-h-24*scale)
        };
        seconds = (seconds+(float)delta)%3.4f;
        offset.Y += 3*scale*Mathf.Sin(Mathf.Tau*(seconds/3.4f+(int)slot/5f));
        cannon.Scale = leader.Scale*scale;
        cannon.GlobalPosition = leader.GetGlobalTransform()*offset;
        cannon.ZIndex = leader.ZIndex+1;
        cannon.Visuals.Modulate = leader.Visuals.Modulate;
        if (pet.Kind == Gun.Endgame || relic.Live == null) return;
        if (!GodotObject.IsInstanceValid(level) && cannon.GetNodeOrNull<Control>("HealthBar/PowerContainer") is { } powers)
        {
            level = GardenArt.Line(powers,"",new(-54,0,53,30),15,GardenArt.Blush,true,true);
            level.AddThemeConstantOverride("outline_size",3);
            level.AddThemeColorOverride("font_outline_color",GardenArt.Dusk);
        }
        if (GodotObject.IsInstanceValid(level)) level!.Text = "Lv."+relic.Live.Soul(pet.Kind).Level;
    }
}
