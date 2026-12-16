using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

/// <summary>Show the manual once on leaving the terminal rewards screen.
/// Resume the original action only after the overlay stack has finished closing.</summary>
[HarmonyPatch(typeof(NRewardsScreen), "OnProceedButtonPressed")]
internal static class ManualProceed
{
    private sealed class Visit { public bool Shown; public bool Waiting; }
    private static readonly ConditionalWeakTable<NRewardsScreen, Visit> Visits = new();

    private static bool Prefix(NRewardsScreen __instance, NButton __0, bool ____isTerminal, IRunState ____runState)
    {
        if (!____isTerminal || ____runState == null || LocalContext.GetMe(____runState) is not { } player ||
            !ManualActions.Writable(player) || ManualActions.Find(player) == null) return true;
        var visit = Visits.GetOrCreateValue(__instance);
        if (visit.Shown) return !visit.Waiting;
        void Resume()
        {
            if (!visit.Waiting) return;
            visit.Waiting = false;
            if (!GodotObject.IsInstanceValid(__instance) || !__instance.IsInsideTree() ||
                __instance.IsQueuedForDeletion() || !GodotObject.IsInstanceValid(__0)) return;
            AccessTools.Method(typeof(NRewardsScreen), "OnProceedButtonPressed").Invoke(__instance, [__0]);
        }
        visit.Waiting = visit.Shown = ManualOverlay.ShowFor(player, ManualPage.Senses, Resume);
        return !visit.Waiting;
    }
}

/// <summary>Native linked choices send the button as the signal argument. Adapt only
/// fragment groups, whose completion must reach the reward screen exactly once.</summary>
[HarmonyPatch(typeof(NLinkedRewardSet), "Reload")]
internal static class ManualRewardButtons
{
    private static void Postfix(NLinkedRewardSet __instance, Control ____rewardContainer)
    {
        var choices = __instance.LinkedRewardSet.Rewards;
        if (choices.Count == 0 || choices.Any(r => r is not ManualFragmentReward)) return;
        bool finished = false;
        var signal = NRewardButton.SignalName.RewardClaimed;
        var onClaim = Callable.From<NRewardButton>(_ =>
        {
            if (finished || !GodotObject.IsInstanceValid(__instance) ||
                __instance.IsQueuedForDeletion() || !__instance.LinkedRewardSet.SuccessfullySelected) return;
            finished = true;
            __instance.EmitSignal(NLinkedRewardSet.SignalName.RewardClaimed, __instance);
            __instance.QueueFree();
        });
        foreach (var button in ____rewardContainer.GetChildren().OfType<NRewardButton>())
        {
            foreach (var connection in button.GetSignalConnectionList(signal))
            {
                var callable = connection["callable"].AsCallable();
                if (callable.Delegate is not { Target: NLinkedRewardSet target, Method.Name: "GetReward" }
                    || target != __instance) continue;
                button.Disconnect(signal, callable);
                button.Connect(signal, onClaim);
                break;
            }
        }
    }
}
