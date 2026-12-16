using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace HBRGOSakiMod.Core.Nodes.Combat;

public partial class NNararaShibaVisuals : NStaticHbrgoMonsterVisuals
{
    protected override Frame SelectFrame(Creature unit)
    {
        if (unit.Monster is not NararaShibaBossMonster dog) return default;
        string image = unit.HasPower<NararaSleepingPower>() ? "sleeping.png" : dog.NextMove?.Id switch
        {
            "DO_NOT_WANT_TO_WORK_MOVE" => "unwilling.jpg",
            "OFF_WORK_MOVE" => "off_work.jpg",
            "WORK_MOVE" => "work.jpg",
            _ => "awake.jpg"
        };
        return new("res://images/backgrounds/narara_shiba/" + image);
    }
}
