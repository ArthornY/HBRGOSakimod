using Godot;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class DriveSeat
{
    private readonly CombatState battle;
    private readonly HashSet<CardModel> consumed;
    private readonly (CardPile pile, CardModel[] items)[] ordinary;
    private readonly HashSet<CardModel> parked;
    private bool detached, abandoned;
    public Player Player { get; }
    public PlayerCombatState State { get; }
    public TurnSeat<CardModel> Saved { get; }
    public CardModel[] NewDeck { get; private set; } = [];
    public TurnDeck<CardModel> Deck { get; private set; } = new([]);
    private bool Attached => Player.Creature.CombatState == battle && Player.PlayerCombatState == State;
    public bool Live => !abandoned && Attached && Player.Creature.IsAlive;

    public DriveSeat(CombatState battle, Player player, HashSet<CardModel> consumed)
    {
        this.battle = battle;
        this.consumed = consumed;
        Player = player;
        State = player.PlayerCombatState!;
        ordinary = [.. State.AllPiles.Select(p => (p, p.Cards.ToArray()))];
        parked = new(ordinary.SelectMany(p => p.items), ReferenceEqualityComparer.Instance);
        var excluded = new HashSet<CardModel>(consumed, ReferenceEqualityComparer.Instance);
        foreach (var card in State.ExhaustPile.Cards)
            if (card.DeckVersion != null) excluded.Add(card.DeckVersion);
        var manager = CombatManager.Instance;
        foreach (var item in manager.History.CardPlaysFinished)
        {
            var card = item.CardPlay.Card;
            if (card.Owner == player && card.Type == CardType.Power && card.DeckVersion != null)
                excluded.Add(card.DeckVersion);
        }
        Saved = new(State.Energy, [.. State.Hand.Cards], player.GetRelic<Overclock>()?.Drive)
        {
            Ready = manager.IsPlayerReadyToEndTurn(player), ForcedReady = DriveVotes.Forced(player),
            Draw = [.. State.DrawPile.Cards], Discard = [.. State.DiscardPile.Cards],
            Exhaust = [.. State.ExhaustPile.Cards], Unavailable = [.. excluded]
        };
    }

    public void Detach()
    {
        detached = true;
        foreach (var (pile, items) in ordinary)
            foreach (var item in items) pile.RemoveInternal(item);
        RefreshHand(Saved.Hand, add: false);
    }

    public void DealDeck()
    {
        if (!Live || State.AllPiles.Any(p => !p.IsEmpty))
            throw new InvalidOperationException("Cannot replace a changed combat deck.");
        Player.PopulateCombatState(Player.RunState.Rng.Shuffle, battle);
        foreach (var copy in State.AllCards.ToArray())
        {
            if (copy is ThirtyOneOModel { Rule.Finisher: true } ||
                copy.DeckVersion is { } origin && Saved.Unavailable.Contains(origin) &&
                !GardenContent.AllowedAgain(origin))
                copy.RemoveFromState();
            else copy.Pile?.InvokeCardAddFinished();
        }
        NewDeck = [.. State.AllCards];
        Deck = new([.. State.DrawPile.Cards.Select(card => card.DeckVersion ?? card)],
            StarterHost.DriveEnergy(Player));
    }

    public async Task Flush(PlayerChoiceContext choices)
    {
        await StarterHost.EndDrive(Player, choices);
        if (InTurn && Player.GetRelic<Millsage>()?.Live is { } guns) await guns.Finish(choices);
        if (InTurn && ManualActions.Find(Player) is { } garden)
            await garden.BeforeSideTurnEndEarly(choices, CombatSide.Player, Participants());
        foreach (var card in State.Hand.Cards.ToArray())
        {
            if (!Live || !detached || CombatManager.Instance.IsOverOrEnding) return;
            if (card.Pile != State.Hand) continue;
            if (card.HasTurnEndInHandEffect) await card.OnTurnEndInHandWrapper(choices);
            else if (card.Keywords.Contains(CardKeyword.Ethereal) && Hook.ShouldEtherealTrigger(battle, card))
                await CardCmd.Exhaust(choices, card, causedByEthereal: true);
        }
        if (Live && detached && !State.Hand.IsEmpty && !CombatManager.Instance.IsOverOrEnding)
            await CardPileCmd.Add(State.Hand.Cards.ToArray(), PileType.Discard);
        if (InTurn && ManualActions.Find(Player) is { } manual)
            await manual.AfterSideTurnEndLate(choices, CombatSide.Player, Participants());
        if (InTurn && PersonalTurns.Token(Player) == this) await Debuffs(choices, false);
    }

    private void RemoveExtras()
    {
        var inHand = State.Hand.Cards.ToArray();
        var transient = new HashSet<CardModel>(NewDeck, ReferenceEqualityComparer.Instance);
        transient.UnionWith(State.AllCards);
        transient.ExceptWith(parked);
        foreach (var item in transient)
            if (Owns(item)) item.RemoveFromState();
        RefreshHand(inHand, add: false);
    }

    private bool Owns(CardModel item) => !item.HasBeenRemovedFromState && battle.ContainsCard(item)
        && item.Owner == Player && item.Pile is not { IsCombatPile: false };

    public void Restore(bool rememberExhaustion)
    {
        if (!detached || !Live) return;
        if (ManualActions.Find(Player) != null) GardenContent.State(Player).LeaveInserted();
        if (rememberExhaustion)
            foreach (var item in State.ExhaustPile.Cards)
                if (item.DeckVersion != null) consumed.Add(item.DeckVersion);
        RemoveExtras();
        foreach (var item in parked)
            if (Owns(item) && item.Pile != null) item.RemoveFromCurrentPile();
        foreach (var (pile, items) in ordinary)
        {
            foreach (var item in items)
            {
                if (!Owns(item)) continue;
                if (item.DeckVersion is { } origin && (origin.HasBeenRemovedFromState || origin.Pile != Player.Deck))
                {
                    item.RemoveFromState();
                    continue;
                }
                pile.AddInternal(item);
                pile.InvokeCardAddFinished();
            }
        }
        State.Energy = Saved.Energy;
        detached = false;
        RefreshHand(State.Hand.Cards, add: true);
    }

    public void Abandon()
    {
        abandoned = true;
        if (!detached || !Attached) return;
        detached = false;
        RemoveExtras();
        foreach (var card in parked)
            if (Owns(card) && card.Pile == null) card.RemoveFromState();
    }

    private void RefreshHand(IEnumerable<CardModel> cards, bool add)
    {
        if (TestMode.IsOn || !LocalContext.IsMe(Player)) return;
        try
        {
            var room = NCombatRoom.Instance;
            if (!GodotObject.IsInstanceValid(room) || !room!.IsInsideTree()) return;
            var hand = room.Ui?.Hand;
            if (!GodotObject.IsInstanceValid(hand) || !hand!.IsInsideTree()) return;
            foreach (var card in cards)
            {
                var holder = hand.GetCardHolder(card);
                if (!add && holder != null)
                {
                    var node = holder.CardNode;
                    hand.Remove(card);
                    if (GodotObject.IsInstanceValid(node)) node!.QueueFreeSafely();
                }
                else if (add && holder == null && NCard.Create(card) is { } replacement)
                {
                    room.Ui!.AddChildSafely(replacement);
                    replacement.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
                    hand.Add(replacement);
                }
            }
        }
        catch (Exception e)
        {
            // A visual error on one client must not change any player's simulation.
            MegaCrit.Sts2.Core.Logging.Log.Warn($"Cannot refresh OD hand: {e.Message}");
        }
    }
}

public sealed partial class StarterHost
{
    internal static int DriveEnergy(Player player) =>
        Sessions.TryGetValue(player, out var host) && host.fighter.MagicMode ? 1 : 0;

    internal static async Task EndDrive(Player player, PlayerChoiceContext choices)
    {
        if (!Sessions.TryGetValue(player, out var host) || !host.Active) return;
        var state = host.fighter;
        if (!state.MagicMode || state.Power(Card.SakuraRain) == 0 || state.Hearts < state.HeartFactor) return;
        if (!host.board.Battle.HittableEnemies.Any(c => c.Monster?.NextMove?.Intents.Any(i =>
            i.IntentType is IntentType.Attack or IntentType.DeathBlow) == true)) return;
        state.SpendHearts(state.HeartFactor);
        host.rain = true;
        if (state.NeedsFinisher) await host.Finish(choices, ending: true);
    }
}
