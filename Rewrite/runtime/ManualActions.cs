using System.Runtime.CompilerServices;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Combat.Rewards;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Networking.ManagedActions;

namespace HBRGOSakiMod.Runtime;

/// <summary>Network messages never name an owner or supply gold, prices or rewards.
/// Only the player assigned by the action queue can change their own manual.</summary>
internal static class ManualActions
{
    private const string Module = "HBRGOSakiMod";
    private static readonly RitsuLibManagedNetActionDescriptor<Allocation> Allocate = new(
        Module, AllocationMessage.Key, AllocationMessage.Encode,
        data => AllocationMessage.Decode(data) ?? throw new InvalidDataException("Bad six-sense allocation."),
        ctx => Execute(ctx.Player, ctx.Message), GameActionType.Any);
    private static readonly RitsuLibManagedNetActionDescriptor<FateRequest> Fragments = new(
        Module, FateRequest.ActionId, message => message.Encode(),
        data => FateRequest.Decode(data) ?? throw new InvalidDataException("Bad fragment action."),
        ctx => Execute(ctx.Player, ctx.Message), GameActionType.Any);

    private sealed class ShowManual : IModRightClickHandler
    {
        public int Priority => 100;
        public bool TryHandle(ModRightClickContext context)
        {
            if (context.Model is not (ElectronicSoldierManual31O or SoulOfAnchor)) return false;
            return ManualOverlay.ShowFor(context.Player, context.Model is SoulOfAnchor
                ? ManualPage.Rolls : ManualPage.Senses);
        }
    }

    internal static void Register()
    {
        RitsuLibManagedNetActions.Register(Allocate);
        RitsuLibManagedNetActions.Register(Fragments);
        ModRewardRegistry.Register(ManualFragmentReward.HbrFateFragment, ManualFragmentReward.Restore);
        ModRightClickRegistry.Register(new ShowManual());
    }

    internal static void Open(Player owner) => ManualOverlay.ShowFor(owner, ManualPage.Senses);

    internal static ElectronicSoldierManual31O? Find(Player? player) =>
        player?.Relics.OfType<ElectronicSoldierManual31O>().FirstOrDefault(m => m.IsMutable && !m.IsMelted);

    internal static bool Writable(Player player) => LocalContext.IsMe(player)
        && RunManager.Instance?.NetService?.Type != NetGameType.Replay;

    // A queued change disables local repeat clicks. A lost connection must not
    // permanently lock the menu. Revision and receipt checks remain authoritative.
    private sealed record Pending(object Message, long Submitted);
    private static readonly ConditionalWeakTable<Player, Pending> Queue = new();
    internal static bool Waiting(Player owner)
    {
        if (!Queue.TryGetValue(owner, out var pending)) return false;
        if (Environment.TickCount64 - pending.Submitted < 10_000) return true;
        Queue.Remove(owner);
        return false;
    }

    internal static bool Submit<T>(Player owner, RitsuLibManagedNetActionDescriptor<T> command, T message)
        where T : notnull
    {
        if (!Writable(owner) || Waiting(owner)) return false;
        Queue.Add(owner, new(message, Environment.TickCount64));
        bool queued = false;
        try
        {
            var manager = RunManager.Instance;
            if (RitsuLibManagedNetActions.Request(manager, command, message, owner.NetId))
                return queued = true;
            // Executing a local fallback on a network client would diverge from the rest of the team.
            if (manager?.NetService?.Type is NetGameType.Host or NetGameType.Client || owner.RunState.Players.Count != 1)
                return false;
            TaskHelper.RunSafely(Execute(owner, message));
            return queued = true;
        }
        finally
        {
            if (!queued) Queue.Remove(owner);
        }
    }

    internal static bool Assign(Player owner, Allocation draft) =>
        Find(owner)?.Senses.TryAllocate(draft.Revision, draft.Delta) != null && Submit(owner, Allocate, draft);

    internal static bool Change(Player owner, FateRequest request)
    {
        if (Find(owner) is not { } manual) return false;
        var current = manual.Fate;
        return !ReferenceEquals(HostSession.PreviewRequest(owner, current, request).State, current)
            && Submit(owner, Fragments, request);
    }

    internal static bool Claim(Player owner, FateRequest choice) => !Writable(owner) || Change(owner, choice);

    internal static async Task Execute(Player player, object message)
    {
        try
        {
            if (Find(player) is not { } manual) return;
            switch (message)
            {
                case Allocation edit when manual.Senses.TryAllocate(edit.Revision, edit.Delta) is { } next:
                    manual.Senses = next;
                    manual.Flash();
                    break;
                case Equipment.GearRequest change:
                    await manual.Trade(change);
                    break;
                case FateRequest request:
                    if (await HostSession.ApplyRequest(manual, request)) manual.Flash();
                    break;
            }
        }
        finally
        {
            if (Queue.TryGetValue(player, out var pending) && pending.Message.Equals(message))
                Queue.Remove(player);
        }
    }
}
