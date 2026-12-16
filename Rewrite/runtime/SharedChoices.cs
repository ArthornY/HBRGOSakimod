using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace HBRGOSakiMod.Runtime;

public abstract partial class SharedCard
{
    private Task<bool> OfferArrows(PlayerChoiceContext choices, ICombatState battle)
    {
        var unlocked = Owner.Character.CardPool.GetUnlockedCards(Owner.UnlockState, Owner.RunState.CardMultiplayerConstraint);
        var options = unlocked.OfType<SharedCard>().Where(card => Selections.ArrowOption(card.Spec.Id));
        var candidates = CardFactory.GetDistinctForCombat(Owner, options, 3, Owner.RunState.Rng.CombatCardGeneration);
        return ChooseOne(choices, battle, candidates, IsUpgraded);
    }

    private async Task ChooseSong(PlayerChoiceContext choices, ICombatState battle)
    {
        if (Pile?.IsCombatPile != true) return;
        IEnumerable<CardModel> Offers()
        {
            yield return battle.CreateCard<ShadowDanceSongHbrgoSaki>(Owner);
            yield return battle.CreateCard<BlueSkySongHbrgoSaki>(Owner);
            yield return battle.CreateCard<LostDaysSongHbrgoSaki>(Owner);
        }
        if (await ChooseOne(choices, battle, Offers(), false) && !HasBeenRemovedFromState && Pile?.IsCombatPile == true)
            await CardPileCmd.RemoveFromCombat(this);
    }

    private async Task<bool> ChooseOne(PlayerChoiceContext choices, ICombatState battle,
        IEnumerable<CardModel> candidates, bool upgrade)
    {
        var previews = new List<CardModel>();
        try
        {
            foreach (var card in candidates) previews.Add(card);
            if (previews.Count == 0) return false;
            if (upgrade) CardCmd.Upgrade(previews, CardPreviewStyle.None);
            var picked = await CardSelectCmd.FromChooseACardScreen(choices, previews, Owner);
            if (picked == null || !previews.Contains(picked) || picked.HasBeenRemovedFromState ||
                Owner.Creature.CombatState != battle || CombatManager.Instance.IsOverOrEnding) return false;
            var result = await CardPileCmd.AddGeneratedCardToCombat(picked, PileType.Hand, Owner);
            return result.success;
        }
        finally
        {
            foreach (var preview in previews)
                if (!preview.HasBeenRemovedFromState && preview.Pile == null) preview.RemoveFromState();
        }
    }

    private async Task RecoverDiscards(PlayerChoiceContext context)
    {
        if (Owner.PlayerCombatState?.DiscardPile is not { } source) return;
        int count = Selections.ReturnCount(IsUpgraded, source.Cards.Count);
        var selected = new List<CardModel>();
        while (selected.Count < count)
        {
            var prompt = new LocString("cards", Spec.Key + ".selectionPrompt");
            prompt.Add("Index", selected.Count + 1);
            prompt.Add("Total", count);
            bool Eligible(CardModel card) => card.Pile == source && !selected.Contains(card);
            var remaining = await CardSelectCmd.FromCombatPile(context, source, Owner,
                new CardSelectorPrefs(prompt, 1), Eligible);
            var next = remaining.FirstOrDefault(Eligible);
            if (next == null) break;
            selected.Add(next);
        }
        if (selected.Count > 0 && Owner.PlayerCombatState?.DiscardPile == source)
            await CardPileCmd.Add(Selections.PushOrder(selected.Where(c => c.Pile == source)), PileType.Draw,
                CardPilePosition.Top, this);
    }

    private bool MayImitate() => Owner?.Creature.CombatState is { } combat &&
        !CombatManager.Instance.History.CardPlaysStarted.Any(entry => entry.HappenedThisTurn(combat) &&
            entry.CardPlay is { IsFirstInSeries: true, IsAutoPlay: false } play && play.Card.Owner == Owner);

    private async Task ImitateTurn(PlayerChoiceContext choices, ICombatState battle, Player ally)
    {
        // Capture the list before auto-play can append entries to the combat history.
        var history = CombatManager.Instance.History.CardPlaysFinished
            .Where(entry => Selections.Imitable(entry.HappenedThisTurn(battle), entry.CardPlay.IsFirstInSeries,
                entry.CardPlay.Card.Owner == ally, entry.CardPlay.Card is ImitateHbrgoSaki))
            .Select(entry => entry.CardPlay).ToArray();
        bool Active() => Owner.Creature.CombatState == battle && Owner.Creature.IsAlive && !CombatManager.Instance.IsOverOrEnding;
        foreach (var play in history)
        {
            if (!Active()) return;
            // Preserve upgrade order, saved variables and enchantments. The new owner
            // supplies the automatic play context and any X value, without a manual payment.
            var card = CardModel.FromSerializable(play.Card.ToSerializable());
            battle.AddCard(card, Owner);
            try
            {
                RewardCatalog.RecordCopy(card);
                card.AfterCreated();
                Creature? aim = play.Target;
                if (!Selections.ReuseTarget(aim?.IsAlive == true, aim?.Side == Owner.Creature.Side,
                    play.Card.TargetType == TargetType.AnyEnemy, play.Card.TargetType == TargetType.AnyAlly)) aim = null;
                await CardCmd.AutoPlay(choices, card, aim);
            }
            finally { await TemporaryPlay.Remove(card); }
        }
        if (Active()) PlayerCmd.EndTurn(Owner, canBackOut: false);
    }
}

internal static class TemporaryPlay
{
    internal static async Task Remove(CardModel card)
    {
        if (card.HasBeenRemovedFromState) return;
        if (card.Pile?.IsCombatPile == true) await CardPileCmd.RemoveFromCombat(card, skipVisuals: true);
        else if (card.Pile == null) card.RemoveFromState();
    }
}
