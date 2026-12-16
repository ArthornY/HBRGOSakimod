using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Actions;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

internal static class DriveVotes
{
    private sealed record Vote(int Turn, ICombatState? Combat);
    private static readonly ConditionalWeakTable<Player, Vote> Locked = new();
    private static readonly FieldInfo? Queues = AccessTools.Field(typeof(ActionQueueSet), "_actionQueues");
    private static readonly FieldInfo? Items = Queues?.FieldType.GenericTypeArguments.FirstOrDefault() is { } queue
        ? AccessTools.Field(queue, "actions") : null;

    // IsEmpty cannot distinguish a suspended choice from the action requesting OD.
    internal static bool HasOpenChoice()
    {
        if (Queues?.GetValue(RunManager.Instance.ActionQueueSet) is not IEnumerable queues) return true;
        foreach (var queue in queues)
        {
            if (Items?.GetValue(queue) is not IEnumerable<GameAction> actions) return true;
            foreach (var action in actions)
            {
                if (action.State is GameActionState.GatheringPlayerChoice or GameActionState.ReadyToResumeExecuting)
                    return true;
                if (action is GenericHookGameAction &&
                    action.State is not (GameActionState.Finished or GameActionState.Canceled)) return true;
            }
        }
        return false;
    }

    internal static bool Forced(Player player) => Locked.TryGetValue(player, out var vote)
        && vote.Combat == player.Creature.CombatState && vote.Turn == player.PlayerCombatState?.TurnNumber;

    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetReadyToEndTurn))]
    private static class VoteCast
    {
        private static bool Prefix(CombatManager __instance, Player player, bool canBackOut)
        {
            if (PersonalTurns.Vote(player)) return false;
            if (__instance.IsPlayerReadyToEndTurn(player)) return true;
            Locked.Remove(player);
            if (!canBackOut && player.PlayerCombatState != null)
                Locked.Add(player, new(player.PlayerCombatState.TurnNumber, player.Creature.CombatState));
            return true;
        }
    }

#if STS2_0115
    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.TryUndoReadyToEndTurn))]
#else
    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.UndoReadyToEndTurn))]
#endif
    private static class VoteWithdrawn
    {
        private static void Postfix(Player player) => Locked.Remove(player);
    }

    [HarmonyPatch(typeof(CombatManager), "AfterAllPlayersReadyToEndTurn")]
    private static class EndGate
    {
        private static bool Prefix(ref Task __result)
        {
            if (DriveHost.EndFromNativeVotes() is not { } completion) return true;
            __result = completion;
            return false;
        }
    }

    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.HandlePlayerDeath))]
    private static class Death
    {
        private static void Prefix(Player player)
        {
            PersonalTurns.Died(player);
            DriveHost.PlayerDied(player);
        }
    }

    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.Reset))]
    private static class Reset
    {
        private static void Prefix()
        {
            PersonalTurns.Reset();
            DriveHost.Reset();
            Locked.Clear();
        }
    }
}
