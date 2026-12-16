using System.Text.Json;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Networking.ManagedActions;
using STS2RitsuLib.Scaffolding.Godot.NodeAttachments;

namespace HBRGOSakiMod.Runtime;

// Resolve the sender at execution time. GUI state is local and must never decide
// whether a peer applies a requested change.
internal static class BattleControls
{
    private const string Module = "HBRGOSakiMod";
    private static readonly RitsuLibManagedNetActionDescriptor<SwordOrder> Sword = new(
        Module, "hbr_magic_sword_switch", msg => JsonSerializer.SerializeToUtf8Bytes(msg), SwordOrder.Read,
        context => StarterHost.SwitchTo(context.Player, context.PlayerChoiceContext, context.Message),
        GameActionType.CombatPlayPhaseOnly);
    private static readonly RitsuLibManagedNetActionDescriptor<DriveOrder> Drive =
        DriveDescriptor("hbr_overclock_activate_combat", GameActionType.CombatPlayPhaseOnly);
    private static readonly RitsuLibManagedNetActionDescriptor<DriveOrder> Outside =
        DriveDescriptor("hbr_overclock_activate_any", GameActionType.Any);

    private static RitsuLibManagedNetActionDescriptor<DriveOrder> DriveDescriptor(string key, GameActionType phase) =>
        new(Module, key, msg => JsonSerializer.SerializeToUtf8Bytes(msg), DriveOrder.Read, Execute, phase);

    private static Task Execute(RitsuLibManagedNetActionContext<DriveOrder> context)
    {
        Player sender = context.Player;
        var owner = context.Message.FindOwner(sender.RunState.Players, p => p.NetId,
            p => p.Creature.Side == sender.Creature.Side && p.GetRelic<Overclock>() != null);
        if (owner == null) return Task.CompletedTask;
        return DriveHost.Start(owner, context.PlayerChoiceContext, context.Message.Level);
    }

    internal static void Register()
    {
        PersonalTurns.Register();
        RitsuLibManagedNetActions.Register(Sword);
        RitsuLibManagedNetActions.Register(Drive);
        RitsuLibManagedNetActions.Register(Outside);
        var nodes = ModNodeAttachmentRegistry.For(Module);
        nodes.RegisterReadyChild("overclock_gauge", (NCombatUi _) => new BattlePanel(),
            new NodeAttachmentOptions
            {
                Name = "HbrBattleControls", DuplicatePolicy = NodeAttachmentDuplicatePolicy.ReuseExistingByName,
                AddMode = NodeAttachmentAddMode.AddChildSafely
            });
    }

    internal static Player? LocalPlayer() => RunManager.Instance?.DebugOnlyGetState() is { } run
        ? LocalContext.GetMe(run.Players) : null;

    internal static bool Free => !MapStatus.Showing && NModalContainer.Instance?.OpenModal == null &&
        (NOverlayStack.Instance?.ScreenCount ?? 0) == 0;

    internal static bool RequestSword(Player player, bool open) =>
        Free && LocalContext.IsMe(player) && StarterHost.MaySwitch(player, new(open)) &&
        RitsuLibManagedNetActions.Request(RunManager.Instance, Sword, new SwordOrder(open), player.NetId);

    // The clock belongs to the first living ally carrying the relic. Keep
    // the input sender local while resolving its owner by NetId on each peer.
    internal static Player? ClockOwner(Player player) => player.Creature.CombatState?.Players
        .FirstOrDefault(ally => ally.Creature.Side == player.Creature.Side && ally.Creature.IsAlive &&
            ally.GetRelic<Overclock>() != null);

    internal static bool RequestDrive(Player player, Player owner, int level)
    {
        if (!Free || !LocalContext.IsMe(player) || ClockOwner(player) != owner ||
            !DriveHost.CanStart(owner, level)) return false;
        return RitsuLibManagedNetActions.Request(RunManager.Instance, Drive,
            new DriveOrder { Level = level, OwnerNetId = owner.NetId });
    }
}

public sealed partial class StarterHost
{
    private bool switching;

    internal static bool MaySwitch(Player player, SwordOrder request, bool local = true) =>
        Sessions.TryGetValue(player, out var host) && !host.switching && host.HasTargets &&
        CombatManager.Instance.IsInProgress && player.PlayerCombatState?.Phase == PlayerTurnPhase.Play &&
        request.Accepts(!local || !CombatManager.Instance.PlayerActionsDisabled, host.fighter.MagicMode, host.fighter.Hearts);

    internal static async Task SwitchTo(Player player, PlayerChoiceContext context, SwordOrder request)
    {
        if (!MaySwitch(player, request, local: false) || !Sessions.TryGetValue(player, out var host)) return;
        host.switching = true;
        try
        {
            if (request.Open) await host.Open();
            else await host.Finish(context);
        }
        finally { host.switching = false; }
    }

    internal static CombatReadout? Readout(Player? player, out PlayHistory? history)
    {
        history = null;
        if (player == null || !WorldBattle.IsHero(player) || !player.Creature.IsAlive ||
            SharedPlay.For(player) is not { } shared) return null;
        history = shared.Plays;
        var clock = player.GetRelic<Overclock>();
        return Sessions.TryGetValue(player, out var host) && host.Active
            ? CombatReadout.Read(host.fighter, clock?.Drive ?? default, clock?.Budget ?? default)
                with { Scythe = shared.Mode == HBRGOSakiMod.Shared.Requirement.Scythe }
            : new(default, 0, 0, 0, false, false, shared.Charge, clock?.Drive ?? default, clock?.Budget ?? default);
    }

    internal static ProtectionReadout? Protection(Creature? unit)
    {
        if (unit is not { IsAlive: true, CombatState: { } battle }) return null;
        if (unit.Player?.GetRelic<DeflectorProtection>() is { } dp && unit == dp.Owner.Creature)
            return ProtectionReadout.Read(dp.Resources);
        if (unit.IsEnemy && WorldBattle.Enemies(unit) is { } board)
            return ProtectionReadout.Read(board.Read(unit));
        return null;
    }
}

// SetCreature is called again when the host reuses a health bar. Keep the
// overlay under the health bar, so hiding or freeing the bar handles both.
[HarmonyPatch(typeof(NHealthBar), nameof(NHealthBar.SetCreature))]
internal static class ProtectionBarBinding
{
    private static void Postfix(NHealthBar __instance, Creature creature)
    {
        const string name = "HbrProtection";
        var bar = __instance.GetNodeOrNull<ProtectionBar>(name);
        if (creature.CombatState is { } battle && !battle.Players.Any(WorldBattle.IsHero)
            && creature.Player?.GetRelic<DeflectorProtection>() == null)
        {
            bar?.Unbind();
            return;
        }
        if (bar == null)
        {
            bar = new ProtectionBar { Name = name };
            __instance.AddChild(bar);
        }
        bar.Bind(__instance, creature);
    }
}
