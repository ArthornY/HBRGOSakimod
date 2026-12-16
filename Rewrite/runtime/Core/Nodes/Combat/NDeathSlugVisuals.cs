using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public partial class NDeathSlugVisuals : NStaticHbrgoMonsterVisuals
{
    protected override Frame SelectFrame(Creature unit)
    {
        if (unit.Monster is not DeathSlug boss) return default;
        int phase = Math.Clamp(boss.VisualPhase, 1, 2);
        string art = $"res://images/backgrounds/hbrgo_death_slug/death_slug_phase{phase}.png";
        return new(art, art, .34f, Focus: .5f);
    }
}
