using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public partial class NSkullFeatherVisuals : NStaticHbrgoMonsterVisuals
{
    protected override Frame SelectFrame(Creature unit)
    {
        if (unit.Monster is not SkullFeather boss) return default;
        int phase = Math.Clamp(boss.VisualPhase, 1, 2);
        string art = $"res://images/backgrounds/hbrgo_skull_feather/skull_feather_phase{phase}.png";
        return new(art, art, .48f, Focus: phase == 1 ? .75f : .6f);
    }
}
