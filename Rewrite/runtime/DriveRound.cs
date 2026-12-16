using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

/// <summary>All seats switch together. The regular hands are parked, never
/// discarded, so their per-card state and pile order survive the interruption.</summary>
internal sealed class DriveRound
{
    public Transition Gate { get; } = new();
    public CombatState Battle { get; }
    private readonly Overclock? clock;
    public Overclock Clock => clock ?? throw new InvalidOperationException("OD requires Overclock.");
    public DriveSeat[] Seats { get; }
    private readonly Meter initial;
    private readonly PartyBudget originalBudget;
    private readonly Player source;
    private readonly ActionQueueSet queues = RunManager.Instance.ActionQueueSet;
    private bool paused, paid;
    private TurnBonus bonus;
    private static CombatManager Manager => CombatManager.Instance;
    internal bool IsCurrent => Manager.IsInProgress && Manager.DebugOnlyGetState() == Battle;
    internal bool Live => IsCurrent && !Manager.IsOverOrEnding && !Gate.Released;
    internal bool Contains(Player player) => !Gate.Released && player.Creature.CombatState == Battle
        && Seats.Any(s => s.Player == player && s.Live);

    public DriveRound(CombatState battle, Player actor, HashSet<CardModel> consumed)
    {
        Battle = battle;
        source = actor;
        clock = actor.GetRelic<Overclock>();
        initial = clock?.Drive ?? default;
        originalBudget = clock?.Budget ?? default;
        Seats = [.. battle.Players.Where(p => p.Creature.IsAlive && p.Creature.Side == actor.Creature.Side)
            .Select(p => new DriveSeat(battle, p, consumed))];
    }

    public void Pause()
    {
        if (paused) return;
        paused = true;
        queues.PauseAllPlayerQueues();
        queues.StartCancellingAllPlayerDrivenCombatActions();
        Manager.OnEndedTurnLocally();
    }

    public void Resume()
    {
        if (!paused) return;
        paused = false;
        if (!IsCurrent || queues != RunManager.Instance.ActionQueueSet || Manager.IsOverOrEnding
            || Manager.EndingPlayerTurnPhaseOne || Manager.EndingPlayerTurnPhaseTwo
            || Battle.CurrentSide != CombatSide.Player) return;
        queues.UnpauseAllPlayerQueues();
        var local = LocalContext.GetMe(Battle);
        if (local != null && local.Creature.IsAlive && !Manager.IsPlayerReadyToEndTurn(local))
            Manager.UndoReadyToEndTurn(local);
        else Manager.OnEndedTurnLocally();
    }

    public void Suspend(int level, bool free)
    {
        var proposals = new TurnSession<CardModel>(originalBudget,
            Seats.ToDictionary(s => s.Player.NetId, s => s.Saved));
        foreach (var seat in Seats) seat.Detach();
        foreach (var seat in Seats) seat.DealDeck();
        // The host owns the shuffle. The independent rule model decides the
        // energy and eligibility of the deal before any entry triggers fire.
        var decks = Seats.ToDictionary(s => s.Player.NetId, s => s.Deck);
        const long request = 1; // short-lived proposal, owned by this one round
        if (!proposals.Prepare(request, source.NetId, level, decks, Live, free) || !proposals.Accept(request))
            throw new InvalidOperationException("The inserted turn could not be dealt.");
        bonus = proposals.Bonus;
        paid = true;
        Clock.Budget = proposals.Budget;
        Clock.Drive = proposals.Players[source.NetId].Meter!.Value;
        foreach (var seat in Seats)
        {
            seat.State.Phase = PlayerTurnPhase.Start;
            if (seat.Saved.Ready) Manager.UndoReadyToEndTurn(seat.Player);
        }
        Manager.OnEndedTurnLocally();
    }

    public Task Deal(PlayerChoiceContext choices, DriveSeat seat) =>
        Live && seat.Live ? seat.Deal(choices, bonus) : Task.CompletedTask;

    public void Restore(bool refund, bool abandon)
    {
        bool restore = !abandon && IsCurrent && !Manager.IsOverOrEnding;
        List<Exception> errors = [];
        void Attempt(Action work)
        {
            try { work(); }
            catch (Exception e) { errors.Add(e); }
        }
        foreach (var seat in Seats)
        {
            if (!restore || !seat.Live) { Attempt(seat.Abandon); continue; }
            Attempt(() => seat.Restore(!refund && paid));
            seat.State.Phase = PlayerTurnPhase.Play;
        }
        if (paid)
        {
            Attempt(() => Clock.Drive = !restore ? Clock.Drive.Reset() : refund ? initial : Clock.Drive.Finish());
            if (refund && restore) Attempt(() => Clock.Budget = originalBudget);
        }
        if (restore)
        {
            foreach (var seat in Seats.Where(s => s.Live))
                if (Manager.IsPlayerReadyToEndTurn(seat.Player)) Manager.UndoReadyToEndTurn(seat.Player);
            // Replaying a last ready vote may advance the native turn if another
            // player died during OD. Gate.Released lets that vote pass through.
            foreach (var seat in Seats.Where(s => s.Live && s.Saved.Ready))
                Manager.SetReadyToEndTurn(seat.Player, !seat.Saved.ForcedReady);
        }
        if (errors.Count != 0) throw new AggregateException("OD cleanup failed.", errors);
    }
}
