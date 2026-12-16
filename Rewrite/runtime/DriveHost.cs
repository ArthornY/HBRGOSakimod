using System.Runtime.CompilerServices;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

/// <summary>Receives a validated, synchronized activation on the game thread.
/// Normal end-turn votes close the inserted turn instead of advancing enemies.</summary>
public static class DriveHost
{
    private static DriveRound? current;
    private static readonly ConditionalWeakTable<ICombatState, HashSet<CardModel>> Consumed = new();

    internal static bool Busy => current != null;
    public static object? CurrentToken(Player player) => current?.Contains(player) == true ? current : PersonalTurns.Token(player);
    public static bool IsPlaying(Player player) => current?.Gate.Playing == true && current.Contains(player);
    public static decimal DamageFactor(Player player) =>
        current?.Contains(player) == true ? current.Clock.Drive.Bonus.DamageFactor : 1;

    public static void Credit(Player player, decimal amount)
    {
        if (amount <= 0 || player.Creature.CombatState is not { } battle) return;
        foreach (var ally in battle.Players)
            if (ally.Creature.Side == player.Creature.Side && ally.GetRelic<Overclock>() is { } relic)
                relic.Drive = relic.Drive.Credit(amount);
    }

    public static bool CanStart(Player owner, int level)
    {
        if (!Eligible(owner, level, false)) return false;
        var manager = CombatManager.Instance;
        return !manager.PlayerActionsDisabled ||
            LocalContext.GetMe(owner.RunState.Players) is { } local && manager.IsPlayerReadyToEndTurn(local);
    }

    // Local input suppression must never affect whether remote clients execute a valid message.
    private static bool Eligible(Player owner, int level, bool free)
    {
        if (current != null || PersonalTurns.Busy || owner.Creature.CombatState is not CombatState battle || !owner.Creature.IsAlive
            || battle.CurrentSide != CombatSide.Player || !battle.Players.Contains(owner))
            return false;
        if (owner.GetRelic<Overclock>() is not { } clock || clock.Drive.Begin(clock.Budget, level, free) == null)
            return false;
        var manager = CombatManager.Instance;
        if (!manager.IsInProgress || manager.IsOverOrEnding || manager.DebugOnlyGetState() != battle
            || manager.EndingPlayerTurnPhaseOne || manager.EndingPlayerTurnPhaseTwo
            || manager.PlayersTakingExtraTurn.Count != 0 || DriveVotes.HasOpenChoice())
            return false;
        bool unready = false;
        foreach (var player in battle.Players)
        {
            if (manager.IsExecutingCardOrPotionEffect(player)) return false;
            if (!player.Creature.IsAlive) continue;
            if (player.PlayerCombatState?.Phase != PlayerTurnPhase.Play || player.Creature.CombatState != battle
                || RunManager.Instance.ActionQueueSet.ActionQueueIsPaused(player.NetId))
                return false;
            unready |= !manager.IsPlayerReadyToEndTurn(player);
        }
        return unready;
    }

    public static Task Start(Player owner, PlayerChoiceContext choices, int level) => Begin(owner, level, false);

    public static Task Reward(Player owner, int level)
    {
        if (level is < 1 or > 3) return Task.CompletedTask;
        if (current == null) return Begin(owner, level, true);
        if (current.Contains(owner) && current.Gate.Playing)
            current.Clock.Drive = current.Clock.Drive.Promote(level);
        return Task.CompletedTask;
    }

    private static Task Begin(Player owner, int level, bool free)
    {
        if (!Eligible(owner, level, free)) return Task.CompletedTask;
        var battle = (CombatState)owner.Creature.CombatState!;
        var used = Consumed.GetValue(battle, _ => new(ReferenceEqualityComparer.Instance));
        var round = new DriveRound(battle, owner, used);
        current = round;
        try
        {
            round.Pause();
            round.Suspend(level, free);
            PresentationCue.DriveStart(owner);
            // Never wait on a command whose own callback is Start. A hook may
            // need to enqueue a separate synchronized player choice to draw.
            var activating = RunManager.Instance.ActionExecutor.CurrentlyRunningAction;
            var transition = Open(round, activating?.CompletionTask);
            if (activating == null) return transition;
            _ = TaskHelper.RunSafely(transition);
            return Task.CompletedTask;
        }
        catch
        {
            Finish(round, refund: true);
            throw;
        }
    }

    private static async Task Open(DriveRound round, Task? activating)
    {
        try
        {
            if (activating != null) await activating;
            await Task.Yield();
            if (!await Continue(round)) return;
            foreach (var seat in round.Seats)
            {
                foreach (var card in seat.NewDeck)
                {
                    if (!await Continue(round)) return;
                    if (seat.Live && !card.HasBeenRemovedFromState)
                        await Hook.AfterCardEnteredCombat(round.Battle, card);
                }
            }
            foreach (var seat in round.Seats)
            {
                if (!await Continue(round)) return;
                if (seat.Live) await WithChoices(seat.Player, context => round.Deal(context, seat));
            }
            if (!await Continue(round)) return;
            foreach (var seat in round.Seats)
                if (seat.Live) seat.State.Phase = PlayerTurnPhase.Play;
            if (round.Gate.DrawComplete()) await Close(round);
            else round.Resume();
        }
        catch
        {
            Finish(round, refund: true);
            throw;
        }
    }

    private static async Task WithChoices(Player player, Func<PlayerChoiceContext, Task> body)
    {
        var choices = new HookPlayerChoiceContext(player, LocalContext.NetId ?? player.NetId, GameActionType.Combat);
        await choices.AssignTaskAndWaitForPauseOrCompletion(body(choices));
        await choices.WaitForCompletion();
    }

    internal static Task? EndFromNativeVotes()
    {
        if (current is not { IsCurrent: true } round || round.Gate.Released)
            return PersonalTurns.DeferEnd() ? Task.CompletedTask : null;
        return round.Gate.AllReady()
            ? Close(round, RunManager.Instance.ActionExecutor.CurrentlyRunningAction?.CompletionTask)
            : Task.CompletedTask;
    }

    private static async Task Close(DriveRound round, Task? votingAction = null)
    {
        try
        {
            round.Pause();
            // A forced final vote can be cast by an unfinished choice hook.
            // Release its action before another hook needs that player's queue.
            if (votingAction != null) await votingAction;
            await Task.Yield();
            foreach (var seat in round.Seats)
            {
                if (!await Continue(round)) return;
                if (!seat.Live) continue;
                seat.State.Phase = PlayerTurnPhase.End;
                await WithChoices(seat.Player, seat.Flush);
            }
            await Continue(round);
        }
        finally { Finish(round, refund: false); }
    }

    private static async Task<bool> Continue(DriveRound round)
    {
        if (round.Gate.Released) return false;
        if (round.IsCurrent && CombatManager.Instance.IsOverOrEnding)
            await CombatManager.Instance.CheckWinCondition();
        if (round.Live) return true;
        Finish(round, refund: false);
        return false;
    }

    private static void Finish(DriveRound round, bool refund, bool abandon = false)
    {
        if (current != round || !round.Gate.Release()) return;
        try { round.Restore(refund, abandon); }
        finally
        {
            current = null;
            round.Resume();
            PersonalTurns.Resume();
            PresentationCue.DriveEnd();
        }
    }

    public static void Clear(Player owner)
    {
        if (current is { } round && round.Seats.Any(s => s.Player == owner))
            Finish(round, refund: false, abandon: true);
        if (owner.Creature.CombatState is { } battle) Consumed.Remove(battle);
    }

    internal static void Reset()
    {
        if (current != null) Finish(current, refund: false, abandon: true);
        Consumed.Clear();
    }

    internal static void PlayerDied(Player player) =>
        current?.Seats.FirstOrDefault(s => s.Player == player)?.Abandon();
}
