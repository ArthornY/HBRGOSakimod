using System.Runtime.CompilerServices;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

internal static class WorldBattle
{
    private static readonly ConditionalWeakTable<ICombatState, EnemyBoard> Boards = new();

    internal static EnemyBoard For(ICombatState battle) =>
        Boards.GetValue(battle, state => new EnemyBoard(state, HBRGOSakiConfig.Scaling));

    internal static EnemyBoard? Enemies(Creature unit) =>
        unit.CombatState is { } battle && battle.Players.Any(p => IsHero(p)) ? For(battle) : null;

    internal static bool IsHero(Player player) => player.Character.Id.Entry is
        "HBRGO_SAKI_31O" or "HBRGO_SAKI_30A" or "HBRGO_HOTARU" or
        "HBRGO_SAKI_MOD_CHARACTER_HBRGO_SAKI_31O" or "HBRGO_SAKI_MOD_CHARACTER_HBRGO_SAKI_30A" or
        "HBRGO_SAKI_MOD_CHARACTER_HBRGO_HOTARU";

    internal static async Task<HitResult> Hit(PlayerChoiceContext choices, Player source, CardModel? card,
        Creature target, Hit raw)
    {
        if (source.Creature.CombatState is not { } battle || target.CombatState != battle || !target.IsEnemy)
            throw new InvalidOperationException("Expected a target in the source encounter.");
        var board = For(battle);
        var prior = board.Read(target);
        if (!source.Creature.IsAlive || !target.IsAlive) return new(prior, 0, 0, 0, 0);
        if (raw.Kind == HitKind.Attack && WorldAilment.Miss(source.Creature,card)) return new(prior,0,0,0,0);
        var gear = EquipmentContent.Stats(source);
        int hits = EquipmentContent.Hits(card);
        var hit = FragilePower.ModifyHit(target,gear.Boost(raw,hits),prior.BreakTurns > 0);
        hit = StormGuard.Adjust(target,hit);
        hit = Cards.GhostPhase.Incoming(hit, board.PermanentBreak(target));
        hit = GardenContent.Amplify(source, target, card, SharedPlay.Boost(source, hit));
        if (prior.Dp > 0 && hit.Kind == HitKind.Attack && hit.Route == HitRoute.Normal &&
            card is SharedCard or GardenCard && StarterHost.CurrentMode(source) == Shared.Requirement.Bow)
            hit = hit with { ExtraDpDamage = (hit with { Units = 1 }).Preview(prior) };
        var result = prior.TakeHit(hit);
        result = WorldMonster.Filter(board, target, source, result);
        result = ChapterNarara.Filter(target, card, result);
        await Settle(choices, source, card, target, board, result);
        // Native AfterDamageGiven accounts for HP on non-31O sources.
        DriveHost.Credit(source, (result.DpDamage + result.BlockSpent) * gear.Drive(hits));
        return result;
    }

    internal static async Task Settle(PlayerChoiceContext choices, Player source, CardModel? card,
        Creature target, EnemyBoard board, HitResult result)
    {
        board.Impact(target, result);
        CombatVisual.Settled(source, target, result);
        RunDamage.Hit(target, result.BlockSpent + result.DpDamage);
        RunSurvey.Shield(target, source.Creature, card, result.BlockSpent, result.DpDamage);
        if (result.BrokeDp) StarterHost.BrokeShell(source);
        if (result.DpDamage > 0 && SharedPlay.For(source)?.Draining == true)
            source.GetRelic<DeflectorProtection>()?.Recover(result.DpDamage / 4m);
        if (result.BlockSpent > 0) await HostCommands.LoseBlock(choices, target, result.BlockSpent, source.Creature);
        if (result.HpDamage > 0 && target.IsAlive)
            await HostCommands.Damage(choices, target, result.HpDamage, ValueProp.Unpowered | ValueProp.Unblockable,
                source.Creature, card);
        if (result.BrokeDp && target.IsAlive)
            await PowerCmd.Apply<WeakPower>(choices, target, result.WeakApplied, source.Creature, card);
        if (result.BrokeDp && target.Monster is DiamondEyeball eye) eye.CancelCheck();
        await ChapterNarara.After(choices, target, card, result);
    }
}
