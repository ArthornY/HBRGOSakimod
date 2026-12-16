using System.Diagnostics.CodeAnalysis;
using HextechRunes;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using static HBRGOSakiMod.HextechCompat.HextechCompatEntry;

namespace HBRGOSakiMod.HextechCompat;

public abstract class SquadRune : HextechRelicBase
{
    public sealed override bool IsAvailableForPlayer(Player player) => player != null && Effects.Is31OPlayer(player);

    protected Task OnPickup(Func<Player, Task> apply)
    {
        if (Owner is not { } hero) return Task.CompletedTask;
        Flash();
        return apply(hero);
    }
}

// The main mod checks this marker when resolving Twin Sword effects.
public sealed class DoubleSwordsDoubleRune : SquadRune;

public sealed class ChangingSkyAspectRune : SquadRune
{
    [SavedProperty] public int FreeBowCardUsedRound { get; private set; } = int.MinValue;

    private bool Eligible(CardModel? card, out int round)
    {
        round = Owner?.Creature?.CombatState?.RoundNumber ?? int.MinValue;
        return round != int.MinValue && round != FreeBowCardUsedRound && Owner != null &&
            card?.Owner == Owner && Effects.HasBowMode(Owner) && Effects.IsBowFormCard(card);
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        bool free = card?.Pile?.Type is PileType.Hand or PileType.Play &&
            !card.EnergyCost.CostsX && Eligible(card, out _);
        modifiedCost = free ? 0 : originalCost;
        return free;
    }

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay is { IsFirstInSeries: true, IsAutoPlay: false } && Eligible(cardPlay.Card, out int turn))
        {
            AssertMutable();
            FreeBowCardUsedRound = turn;
            Flash();
        }
        return Task.CompletedTask;
    }
}

public sealed class AnokoRune : SquadRune
{
    public override bool HasUponPickupEffect => true;
    public override Task AfterObtained() => OnPickup(Effects.TransformChihayaToAnoko);
}

public sealed class SuperTropicalHellRune : SquadRune
{
    public override bool HasUponPickupEffect => true;
    public override Task AfterObtained() => OnPickup(Effects.TransformCurseAndStatusCardsToEternalYo);

    public override bool TryModifyCardBeingAddedToDeck(CardModel card, [NotNullWhen(true)] out CardModel? newCard)
    {
        newCard = null;
        if (Owner == null || card?.Owner != Owner || card.Type is not (CardType.Status or CardType.Curse)) return false;
        newCard = Effects.CreateEternalYo(Owner);
        if (newCard == null) return false;
        Flash();
        return true;
    }
}

public sealed class ActuallyCancerRune : SquadRune
{
    public override bool HasUponPickupEffect => true;
    public override Task AfterObtained() => OnPickup(Effects.SwapMaxHpAndDp);
}
