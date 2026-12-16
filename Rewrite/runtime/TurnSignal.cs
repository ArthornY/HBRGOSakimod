#if STS2_0115
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;

namespace HBRGOSakiMod.Runtime;

// Newer hosts consume a one-shot signal before awaiting the end-of-turn
// callback. Deferring the callback alone would leave the host waiting forever
// for the enemy turn. Route only the final ready signal into our turn gate.
[HarmonyPatch]
internal static class TurnSignal
{
    [ThreadStatic] private static Player? withdrawing;
    private static readonly FieldInfo State = AccessTools.Field(typeof(CombatManager), "_turnState");
    private static readonly PropertyInfo Guard = AccessTools.Property(State.FieldType, "ReadyLock");
    private static readonly PropertyInfo Forced = AccessTools.Property(State.FieldType, "PlayersThatCannotUnEndTurn");

    internal static void UndoReadyToEndTurn(this CombatManager manager, Player player)
    {
        if (!player.Creature.IsAlive || State.GetValue(manager) is not { } state) return;
        // DriveSeat saves the previous constraint. SetReadyToEndTurn reinstates
        // it with the original vote when the suspended hand is restored.
        var gate = (System.Threading.Lock)Guard.GetValue(state)!;
        using (gate.EnterScope()) ((HashSet<Player>)Forced.GetValue(state)!).Remove(player);
        var prior = withdrawing;
        withdrawing = player;
        try { manager.TryUndoReadyToEndTurn(player); }
        finally { withdrawing = prior; }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CombatManager), nameof(CombatManager.CanUnEndTurn))]
    private static void AllowTemporaryVote(Player player, ref bool __result)
    {
        if (player == withdrawing && player.Creature.IsAlive) __result = true;
    }

    private static bool Publish<T>(TaskCompletionSource<T> channel, T value)
    {
        var intercepted = DriveHost.EndFromNativeVotes();
        if (intercepted == null) return channel.TrySetResult(value);
        TaskHelper.RunSafely(intercepted);
        return false;
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetReadyToEndTurn))]
    private static IEnumerable<CodeInstruction> Ready(IEnumerable<CodeInstruction> instructions)
    {
        var source = AccessTools.Property(State.FieldType, "EndTurnSignalSource").PropertyType;
        var post = source.GetMethod("TrySetResult")!;
        var handler = AccessTools.Method(typeof(TurnSignal), nameof(Publish)).MakeGenericMethod(source.GenericTypeArguments);
        foreach (var op in instructions)
        {
            if (op.Calls(post))
            {
                op.opcode = OpCodes.Call;
                op.operand = handler;
            }
            yield return op;
        }
    }
}
#endif
