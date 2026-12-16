using System.Text.Json;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Networking.ManagedActions;

namespace HBRGOSakiMod.Runtime;

// Personal turns use the combat action stream, but never spend OD or suspend
// another player's cards. A request is only an acknowledgement of an award
// already calculated on every peer.
internal sealed class PersonalTurns
{
    private static PersonalTurns? live;
    private static readonly RitsuLibManagedNetActionDescriptor<PersonalOrder> Enter = Descriptor(true);
    private static readonly RitsuLibManagedNetActionDescriptor<PersonalOrder> Leave = Descriptor(false);
    private readonly CombatState combat;
    private readonly PersonalQueue queue;
    private readonly ActionExecutor executor;
    private PersonalOrder? sent;
    private PersonalInput? input;
    private DriveSeat? seat;
    private PlayerTurnPhase originalPhase;
    private bool deferred, restoring;
    private static CombatManager Manager => CombatManager.Instance;
    internal static bool Busy => live?.queue.Busy == true;
    private bool Current => live == this && Manager.IsInProgress && !Manager.IsOverOrEnding &&
        Manager.DebugOnlyGetState() == combat && combat.CurrentSide == CombatSide.Player;

    private PersonalTurns(CombatState battle, string room)
    {
        combat = battle;
        queue = new(room);
        executor = RunManager.Instance.ActionExecutor;
        executor.AfterActionExecuted += AfterAction;
        Manager.TurnStarted += TurnStarted;
        Manager.CombatEnded += CombatEnded;
    }

    internal static void Register()
    {
        RitsuLibManagedNetActions.Register(Enter);
        RitsuLibManagedNetActions.Register(Leave);
    }

    private static RitsuLibManagedNetActionDescriptor<PersonalOrder> Descriptor(bool opening) =>
        new("HBRGOSakiMod", opening ? "hbr_personal_turn_begin" : "hbr_personal_turn_finish",
            message => JsonSerializer.SerializeToUtf8Bytes(message),
            bytes => JsonSerializer.Deserialize<PersonalOrder>(bytes) ?? throw new JsonException(),
            ctx => live != null && ctx.Message != null
                ? live.Apply(ctx.Player, ctx.Message, opening, ctx.PlayerChoiceContext)
                : Task.CompletedTask, GameActionType.Any);

    internal static void Grant(Player owner, int count = 1)
    {
        if (count < 1 || !owner.Creature.IsAlive || owner.Creature.CombatState is not CombatState battle ||
            !Manager.IsInProgress || Manager.IsOverOrEnding || Manager.DebugOnlyGetState() != battle ||
            HostSession.CurrentRoom(owner) is not { } room) return;
        if (live?.combat != battle)
        {
            Reset();
            live = new(battle, room.Identifier);
        }
        live.queue.Grant(owner.NetId, count);
        live.Pump();
    }

    internal static object? Token(Player player) =>
        live is { Current: true, seat: { Live: true } s, restoring: false } && s.Player == player ? s : null;
    internal static bool Vote(Player player)
    {
        if (live is not { } turn || Token(player) == null || !turn.queue.EndVote(player.NetId)) return false;
        turn.input?.Block(true);
        turn.Pump();
        return true;
    }

    internal static bool DeferEnd()
    {
        if (live is not { Current: true } turn || !turn.queue.Busy) return false;
        turn.deferred = true;
        return true;
    }

    internal static void Resume() => live?.Pump(true);
    private void TurnStarted(CombatState _) => Pump();
    private void AfterAction(GameAction _) => Pump(true);
    private void CombatEnded(CombatRoom _) => Reset();

    private Player? Find(ulong id) => combat.Players.FirstOrDefault(p => p.NetId == id &&
        p.Creature.CombatState == combat && p.Creature.IsAlive && p.PlayerCombatState != null);

    // Only the selected player's client sends. Replays consume recorded actions.
    private void Pump(bool afterAction = false)
    {
        if (!Current || restoring || DriveHost.Busy) return;
        bool opening = queue.Active == null;
        if (opening)
        {
            queue.SkipUnavailable(id => Find(id) != null);
            if (input?.Owner != queue.Next?.Owner)
            {
                input?.Dispose();
                input = null;
                sent = null;
            }
            if (queue.Next == null)
            {
                ReleaseEnd();
                return;
            }
            input ??= new PersonalInput(queue.Next.Owner);
            input.Block(false);
            if (!afterAction && executor.CurrentlyRunningAction is { CompletionTask.IsCompleted: false }) return;
        }
        else if (!queue.Ending || queue.Phase != PersonalPhase.Playing) return;
        var message = opening ? queue.Next : queue.Active;
        if (message == null || message == sent || Find(message.Owner) is not { } player ||
            !LocalContext.IsMe(player) || RunManager.Instance.NetService?.Type == NetGameType.Replay) return;
        sent = message;
        if (!RitsuLibManagedNetActions.Request(RunManager.Instance, opening ? Enter : Leave, message, player.NetId))
            sent = null;
    }

    private async Task Apply(Player owner, PersonalOrder order, bool opening, PlayerChoiceContext choices)
    {
        if (!Current || DriveHost.Busy || Find(order.Owner) != owner || restoring) return;
        if (!opening)
        {
            if (seat is not { Live: true } active || !queue.StartFlush(owner.NetId, order)) return;
            try
            {
                input!.Block(true);
                active.State.Phase = PlayerTurnPhase.End;
                await active.Flush(choices);
            }
            finally { Restore(order); }
            return;
        }
        if (!queue.Begin(owner.NetId, order)) return;
        sent = null;
        bool ready = false;
        try
        {
            input ??= new PersonalInput(owner.NetId);
            input.Block(true);
            var current = seat = new DriveSeat(combat, owner, new(ReferenceEqualityComparer.Instance));
            originalPhase = current.State.Phase;
            current.Detach();
            current.State.Phase = PlayerTurnPhase.Start;
            Manager.UndoReadyToEndTurn(owner);
            current.DealDeck();
            foreach (CardModel card in current.NewDeck)
            {
                if (!Current || !current.Live || seat != current) return;
                if (!card.HasBeenRemovedFromState) await Hook.AfterCardEnteredCombat(combat, card);
            }
            if (!Current || !current.Live || seat != current) return;
            await current.Deal(choices, TurnBonus.ShadowDance);
            if (!Current || !current.Live || seat != current || !queue.Drawn(order)) return;
            current.State.Phase = PlayerTurnPhase.Play;
            if (!queue.Ending) input.Play();
            if (LocalContext.IsMe(owner))
            {
                Manager.UndoReadyToEndTurn(owner);
                PresentationCue.PersonalTurn();
            }
            ready = true;
            Pump();
        }
        finally { if (!ready) Restore(order); }
    }

    private void Restore(PersonalOrder order, bool died = false)
    {
        if (queue.Active != order || restoring) return;
        var previous = seat;
        restoring = true;
        try
        {
            if (previous == null) return;
            if (died || !Current || !previous.Live) { previous.Abandon(); return; }
            previous.Restore(false);
            previous.State.Phase = originalPhase;
            Manager.UndoReadyToEndTurn(previous.Player);
            if (previous.Saved.Ready)
            {
                // Restoring this vote can cause a new end callback itself.
                deferred = false;
                Manager.SetReadyToEndTurn(previous.Player, !previous.Saved.ForcedReady);
            }
            if ((previous.Saved.Ready || originalPhase != PlayerTurnPhase.Play) && LocalContext.IsMe(previous.Player))
                Manager.OnEndedTurnLocally();
        }
        finally
        {
            input?.Dispose();
            input = null;
            seat = null;
            sent = null;
            queue.Release(order);
            restoring = false;
            Pump();
        }
    }

    private void ReleaseEnd()
    {
        if (!deferred) return;
        deferred = false;
        if (!combat.Players.All(Manager.IsPlayerReadyToEndTurn) ||
            combat.Players.FirstOrDefault(p => p.Creature.IsAlive) is not { } voter) return;
        bool forced = DriveVotes.Forced(voter);
        Manager.UndoReadyToEndTurn(voter);
        Manager.SetReadyToEndTurn(voter, !forced);
    }

    internal static void Died(Player player)
    {
        if (live is not { } turn) return;
        if (turn.queue.Active is { } order && order.Owner == player.NetId)
            turn.Restore(order, true);
        else turn.Pump();
    }

    internal static void Reset()
    {
        if (live is not { } turn) return;
        live = null;
        turn.executor.AfterActionExecuted -= turn.AfterAction;
        Manager.TurnStarted -= turn.TurnStarted;
        Manager.CombatEnded -= turn.CombatEnded;
        turn.input?.Dispose();
        turn.seat?.Abandon();
    }
}
