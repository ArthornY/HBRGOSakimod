using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Powers;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public partial class NRedCrimsonBossVisuals : NStaticHbrgoMonsterVisuals
{
    protected override Frame SelectFrame(Creature unit)
    {
        if (unit.Monster is not RedCrimsonBossMonster) return default;
        bool intangible = unit.HasPower<IntangiblePower>();
        string form = intangible ? "intangible" : "exposed";
        string portrait = intangible ? "slippery" : "exposed";
        string suffix = HasShield(unit) ? "" : "_shell_broken";
        return new($"res://images/monsters/hbrgo_act3/red_crimson_{portrait}.png",
            $"res://images/backgrounds/hbrgo_red_crimson/red_crimson_{form}{suffix}.png",
            .46f, .3101f, Focus: .75f, Floor: intangible ? .99f : .93f, Shift: intangible ? 150f / 1920 : 0);
    }
}
