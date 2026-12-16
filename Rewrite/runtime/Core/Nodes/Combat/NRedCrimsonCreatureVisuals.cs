using Godot;
using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public partial class NRedCrimsonCreatureVisuals : NCreatureVisuals
{
    private int rank = -1;
    private Sprite2D? sprite;

    public override void _Ready()
    {
        base._Ready();
        sprite = GetNodeOrNull<Sprite2D>("%Visuals");
        rank = -1;
        Refresh();
    }

    public override void _Process(double delta) => Refresh();

    private void Refresh()
    {
        if (sprite?.Texture == null || GetParent() is not NCreature { Entity.Monster: RedCrimson pet }) return;
        int current = Math.Clamp(pet.Level, 0, 6);
        if (rank == current) return;
        rank = current;
        float ratio = .18f * (rank == 6 ? 2.5f : 1 + .2f * rank);
        NStaticHbrgoMonsterVisuals.Place(this, sprite, new(140, -60), new(-ratio, ratio), 0, 20);
    }
}
