using HarmonyLib;
using HBRGOSakiMod.Cards;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

/// <summary>Limit payment substitution to the native affordability check and
/// spend operation. Card text, effects that inspect costs, and X remain intact.
/// Stars, payment hooks and energy history are all handled by the game.</summary>
internal static class PaymentHost
{
    private sealed record Query(StarterHost Payer, CardModel Card, bool Spend);

    // Both native operations calculate the amount synchronously before their
    // first await. Take only the outer cost read, ignoring any nested preview.
    [ThreadStatic] private static Query? active;

    private static void Begin(CardModel card, bool spend, out Query? previous)
    {
        previous = active;
        active = StarterHost.Payer(card) is { } payer ? new Query(payer, card, spend) : null;
    }

    [HarmonyPatch(typeof(PlayerCombatState), nameof(PlayerCombatState.HasEnoughResourcesFor))]
    private static class Check
    {
        private static void Prefix(CardModel card, out Query? __state) => Begin(card, false, out __state);
        private static void Finalizer(Query? __state) => active = __state;
    }

    [HarmonyPatch(typeof(CardModel), nameof(CardModel.SpendResources))]
    private static class Spend
    {
        private static void Prefix(CardModel __instance, out Query? __state) => Begin(__instance, true, out __state);
        private static void Finalizer(Query? __state) => active = __state;
    }

    [HarmonyPatch(typeof(CardEnergyCost), nameof(CardEnergyCost.GetWithModifiers))]
    private static class Energy
    {
        private static void Prefix(CardEnergyCost __instance, CostModifiers modifiers, out Query? __state)
        {
            __state = null;
            if (active == null || modifiers != CostModifiers.All || active.Card.EnergyCost != __instance) return;
            __state = active;
            active = null;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Query? __state, ref int __result)
        {
            if (__state is { } query)
                __result = query.Payer.EnergyDue(query.Card, __result, query.Spend);
        }
    }
}

public sealed partial class StarterHost
{
    private readonly HeartPayments<CardModel> heartPayments = new();

    internal static StarterHost? Payer(CardModel card)
    {
        if (!card.IsMutable || card.Owner is not { } player || !Sessions.TryGetValue(player, out var host) ||
            !host.Active || card.CombatState != host.board.Battle || card.EnergyCost.CostsX) return null;
        return host;
    }

    internal int EnergyDue(CardModel card, int price, bool spend)
    {
        if (!Active) return price;
        int available = owner.PlayerCombatState!.Energy;
        if (!spend && price <= available) return price;
        return heartPayments.EnergyDue(card, price, fighter.Snapshot(available), spend);
    }

    internal void PayHearts(CardPlay play)
    {
        int amount = heartPayments.Take(play.Card, play.IsAutoPlay, play.IsFirstInSeries);
        if (amount > 0) fighter.SpendHearts(amount);
    }

    internal Task CheckSword(PlayerChoiceContext choices) =>
        Active && fighter.NeedsFinisher ? Finish(choices) : Task.CompletedTask;
}

public partial class ElectronicSoldierManual31O
{
    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Card.Owner == Owner)
        {
            PrepareGardenPlay(play);
            StarterHost.Payer(play.Card)?.PayHearts(play);
        }
        return Task.CompletedTask;
    }

    // The character's own cards already resolve this in StarterHost.AfterPlay.
    // Other cards held by the same player can also spend their last heart.
    public override Task AfterCardPlayed(PlayerChoiceContext choices, CardPlay play) =>
        !play.IsAutoPlay && play.IsFirstInSeries && play.Card is not ThirtyOneOModel &&
        play.Card.Owner == Owner && StarterHost.Payer(play.Card) is { } payer
            ? payer.CheckSword(choices) : Task.CompletedTask;
}
