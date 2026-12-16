using HarmonyLib;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

// The play-count hook has no AutoPlayType. Scope the flag to the managed call so
// nested automatic plays cannot spend a charge set aside for the user's next card.
[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class ReplayOrigin
{
    private sealed record Source(CardModel Played, bool Auto, ICombatState? Combat, CardModel[] Penalties);
    private static readonly AsyncLocal<Source?> Current = new();

    private static void Prefix(CardModel __instance, bool isAutoPlay, out Source? __state)
    {
        __state = Current.Value;
        var hand = __instance.Pile;
        CardModel[] held = hand?.Type == PileType.Hand
            ? hand.Cards.Where(c => c is OverworkHbrgoSaki && c != __instance).ToArray() : [];
        Current.Value = new(__instance, isAutoPlay, __instance.Owner?.Creature.CombatState, held);
    }

    private static void Finalizer(Source? __state) => Current.Value = __state;
    internal static bool IsAutomatic(CardModel card) => Current.Value is { Auto: true } origin && origin.Played == card;

    internal static bool Held(CardModel penalty, CardModel played) =>
        Current.Value is { Combat: not null } origin && origin.Played == played &&
        origin.Combat == penalty.Owner?.Creature.CombatState && origin.Penalties.Contains(penalty);
}

internal sealed partial class PhantomBattle
{
    internal async Task<bool> ReduceShield(PlayerChoiceContext choices, int amount)
    {
        int loss = Math.Min(amount, MaximumDp);
        if (Main == null || loss <= 0) return false;
        book.PhantomLostMaxDp = (int)Math.Min(int.MaxValue, book.PhantomLostMaxDp + (long)loss);
        dp = Math.Min(dp, MaximumDp);
        changedDp = true;
        await SyncDp(choices);
        return true;
    }
}

public sealed partial class DeflectorProtection
{
    private bool resolvingUnfettered;

    private SharedState? Moonlight(CardModel card)
    {
        if (!IsMutable || !card.IsMutable || card.Owner != Owner || SharedPlay.For(Owner) is not { } state) return null;
        return Selections.Replay(state.Moonlight, ReplayOrigin.IsAutomatic(card)) ? state : null;
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount) =>
        Moonlight(card) == null ? playCount : playCount + 1;

    public override Task AfterModifyingCardPlayCount(CardModel card)
    {
        if (Moonlight(card) is { } state) state.Moonlight--;
        return Task.CompletedTask;
    }

    private async Task AfterFormPlay(PlayerChoiceContext choices, CardPlay play, SharedState state)
    {
        if (Owner.PlayerCombatState is not { } combat || Owner.Creature.CombatState is not { } battle ||
            !Owner.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding) return;
        bool copy = RewardCatalog.IsCopy(play.Card);
        var form = play.Card is SharedCard shared ? SharedRules.Mode(shared.Spec.Id) : Requirement.None;
        var preferred = state.Count(form, copy);
        if (preferred != Requirement.None && combat.DrawPile.Cards.OfType<SharedCard>()
            .FirstOrDefault(c => Selections.ForDraw(c.Spec, preferred)) is { } selected)
        {
            await CardPileCmd.Add(selected, combat.DrawPile, CardPilePosition.Top, play.Card, skipVisuals: true);
            await CardPileCmd.Draw(choices, Owner);
        }

        if (!state.Unfettered || !Owner.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding) return;
        var alternate = Selections.Opposite(StarterHost.CurrentForm(Owner), play.IsFirstInSeries,
            play.Card.Type == CardType.Attack, copy, resolvingUnfettered);
        if (alternate == Requirement.None) return;

        var eligible = Owner.Deck.Cards.OfType<SharedCard>().Where(c =>
            Selections.ForUnfettered(c.Spec, alternate, c.Keywords.Contains(CardKeyword.Exhaust))).ToArray();
        CardModel temporary;
        if (eligible.Length == 0)
        {
            temporary = battle.CreateCard<StrikeHbrgoSaki>(Owner);
            temporary.UpgradeInternal();
            temporary.FinalizeUpgradeInternal();
        }
        else
        {
            var original = eligible[battle.RunState.Rng.CombatCardGeneration.NextInt(eligible.Length)];
            temporary = battle.CloneCard(original);
            temporary.DeckVersion = original;
            while (temporary.IsUpgradable && temporary.CurrentUpgradeLevel < original.CurrentUpgradeLevel)
            {
                temporary.UpgradeInternal();
                temporary.FinalizeUpgradeInternal();
            }
        }

        resolvingUnfettered = true;
        try { await CardCmd.AutoPlay(choices, temporary, null); }
        finally
        {
            try { await TemporaryPlay.Remove(temporary); }
            finally { resolvingUnfettered = false; }
        }
    }
}
