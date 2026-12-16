using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Actions;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

// The public pause API applies to the whole party. Isolate the active seat,
// leaving synchronized hooks and phase-independent acknowledgements available.
internal sealed class PersonalInput : IDisposable
{
    private static readonly MethodInfo Lookup = AccessTools.Method(typeof(ActionQueueSet), "GetQueue", [typeof(ulong)]);
    private static readonly FieldInfo Pause = AccessTools.Field(Lookup.ReturnType, "isPaused");
    private static readonly FieldInfo Ignore = AccessTools.Field(Lookup.ReturnType, "isCancellingPlayerDrivenCombatActions");
    private static readonly FieldInfo Items = AccessTools.Field(Lookup.ReturnType, "actions");
    private readonly object lane;
    private readonly bool held, blocked;
    internal ulong Owner { get; }

    internal PersonalInput(ulong id)
    {
        Owner = id;
        lane = Lookup.Invoke(RunManager.Instance.ActionQueueSet, [id])!;
        held = (bool)Pause.GetValue(lane)!;
        blocked = (bool)Ignore.GetValue(lane)!;
    }

    internal void Block(bool pause)
    {
        if (pause) Pause.SetValue(lane, true);
        Ignore.SetValue(lane, true);
        var actions = (List<GameAction>)Items.GetValue(lane)!;
        foreach (var action in actions.ToArray())
        {
            if (action.State != GameActionState.WaitingForExecution ||
                action.ActionType is GameActionType.Any or GameActionType.NonCombat ||
                !ActionQueueSet.IsGameActionPlayerDriven(action)) continue;
            action.Cancel();
            actions.Remove(action);
        }
    }

    internal void Play() => Set(false, false);
    public void Dispose() => Set(held, blocked);
    private void Set(bool paused, bool cancelling)
    {
        Pause.SetValue(lane, paused);
        Ignore.SetValue(lane, cancelling);
    }
}

[HarmonyPatch]
internal static class PersonalParticipation
{
    [HarmonyPostfix, HarmonyPatch(typeof(CombatManager), "IsPartOfPlayerTurn")]
    private static void Include(Player player, ref bool __result) => __result |= PersonalTurns.Token(player) != null;

    private static bool HasPlayer(IEnumerable<Player> list, Player player) =>
        list.Contains(player) || PersonalTurns.Token(player) != null;

    // These three widgets inspect the native extra-turn list directly. Keep
    // their checks for death, paused actions, hand peeking, etc. intact.
    private static IEnumerable<CodeInstruction> IncludeActive(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo wrapper = AccessTools.Method(typeof(PersonalParticipation), nameof(HasPlayer));
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo method &&
                method.DeclaringType == typeof(Enumerable) && method.Name == nameof(Enumerable.Contains) &&
                method.GetParameters().Length == 2 && method.GetGenericArguments().SingleOrDefault() == typeof(Player))
                instruction.operand = wrapper;
            yield return instruction;
        }
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(NPlayerHand), "AreCardActionsAllowed")]
    private static IEnumerable<CodeInstruction> Actions(IEnumerable<CodeInstruction> instructions) => IncludeActive(instructions);
    [HarmonyTranspiler, HarmonyPatch(typeof(NPlayerHand), "UpdateHandDisabledState")]
    private static IEnumerable<CodeInstruction> Hand(IEnumerable<CodeInstruction> instructions) => IncludeActive(instructions);
    [HarmonyTranspiler, HarmonyPatch(typeof(NEndTurnButton), "PlayerCanTakeAction")]
    private static IEnumerable<CodeInstruction> End(IEnumerable<CodeInstruction> instructions) => IncludeActive(instructions);
}
