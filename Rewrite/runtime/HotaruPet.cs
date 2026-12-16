using BaseLib.Utils.Attributes;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Hotaru;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using STS2RitsuLib.Scaffolding.MonsterMoves;

namespace HBRGOSakiMod.Runtime;

public abstract class HotaruPet(Gun kind) : MonsterModel
{
    public Gun Kind => kind;
    public override int MinInitialHp => 1;
    public override int MaxInitialHp => 1;
    public override bool HasDeathSfx => false;
    public override bool ShouldFadeAfterDeath => false;
    public override bool ShouldShowInCompendium => false;
    public override bool ShouldDie(Creature creature) => !IsMutable || creature != Creature;
    protected override string VisualsPath => SceneHelper.GetScenePath("creature_visuals/hotaru_cannon_" +
        Kind.ToString().ToLowerInvariant());

    internal static readonly Type[] Models =
    [
        typeof(HotaruHappinessCannon), typeof(HotaruCoffinCannon), typeof(HotaruContestCannon),
        typeof(HotaruLongingCannon), typeof(HotaruAbsolutionCannon), typeof(HotaruFinalCannon)
    ];

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var actions = new List<AbstractIntent>();
        decimal Preview(Phase phase)
        {
            var host = IsMutable ? Creature?.PetOwner?.GetRelic<Millsage>()?.Live : null;
            return host?.Preview(Kind, phase) ?? 0;
        }
        if (Kind == Gun.Absolution) actions.Add(new MultiAttackIntent(1, 3));
        if (Kind != Gun.Coffin) actions.Add(new SingleAttackIntent(() => Preview(Kind == Gun.Happiness ? Phase.Fire : Phase.End)));
        if (Kind is Gun.Coffin or Gun.Longing) actions.Add(new DefendIntent());
        var idle = new MoveState("HOTARU_CANNON_IDLE", (IReadOnlyList<Creature> _) => Task.CompletedTask, [.. actions]);
        return ModMonsterMoveStateMachines.SingleMoveLoop(idle);
    }
}

[CustomID("HOTARU_HAPPINESS_CANNON")]
public sealed class HotaruHappinessCannon() : HotaruPet(Gun.Happiness);
[CustomID("HOTARU_COFFIN_CANNON")]
public sealed class HotaruCoffinCannon() : HotaruPet(Gun.Coffin);
[CustomID("HOTARU_CONTEST_CANNON")]
public sealed class HotaruContestCannon() : HotaruPet(Gun.Contest);
[CustomID("HOTARU_LONGING_CANNON")]
public sealed class HotaruLongingCannon() : HotaruPet(Gun.Longing);
[CustomID("HOTARU_ABSOLUTION_CANNON")]
public sealed class HotaruAbsolutionCannon() : HotaruPet(Gun.Absolution);
[CustomID("HOTARU_FINAL_CANNON")]
public sealed class HotaruFinalCannon() : HotaruPet(Gun.Endgame);

[HarmonyPatch(typeof(AttackCommand), "GetPossibleTargets")]
internal static class HotaruTargetGuard
{
    private static void Postfix(ref IReadOnlyList<Creature> __result)
    {
        if (__result.Any(c => c.Monster is HotaruPet))
            __result = __result.Where(c => c.Monster is not HotaruPet).ToArray();
    }
}

[HarmonyPatch(typeof(NCombatRoom), nameof(NCombatRoom.AddCreature))]
internal static class HotaruFormation
{
    private static void Postfix(NCombatRoom __instance, Creature creature)
    {
        if (creature.Monster is not HotaruPet || creature.PetOwner is not { } player) return;
        var origin = __instance.CreatureNodes.FirstOrDefault(n => n.Entity == player.Creature);
        if (origin == null) return;
        foreach (var node in __instance.CreatureNodes)
        {
            if (node.Entity.PetOwner != player || node.Entity.Monster is not HotaruPet pet) continue;
            HotaruPetView.Postfix(node);
            int slot = pet.Kind == Gun.Endgame ? player.GetRelic<Millsage>()?.Run.First ?? 0 : (int)pet.Kind;
            var theta = Mathf.DegToRad(-160 + 35 * slot);
            node.GlobalPosition = origin.GlobalPosition + new Vector2(Mathf.Cos(theta) * 215, Mathf.Sin(theta) * 150 - 92);
        }
    }
}
