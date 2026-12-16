using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

// A combat generator can create a Garden card. Permanent copies have to come
// from the garden, a legitimate duplicate, or the return of a stolen card.
internal static class GardenAcquisition
{
    private static readonly ConditionalWeakTable<CardModel, Player> Grants = new();
    private static bool Denied(CardModel model) => model is GardenCard &&
        (!model.IsMutable || !Grants.TryGetValue(model, out var player) || player != model.Owner);

    internal static async Task Give(GardenCard card)
    {
        Grants.AddOrUpdate(card, card.Owner);
        try { await CardPileCmd.Add(card, PileType.Deck); }
        finally { Grants.Remove(card); }
    }

    [HarmonyPatch(typeof(RunState), nameof(RunState.CloneCard))]
    private static class Copies
    {
        private static void Postfix(CardModel mutableCard, CardModel __result)
        {
            if (__result is GardenCard copy && mutableCard is GardenCard original && original.IsMutable &&
                original.Owner == copy.Owner && (original.Pile != null || !Denied(original)))
                Grants.AddOrUpdate(copy, original.Owner);
        }
    }

    [HarmonyPatch(typeof(SpecialCardReward), nameof(SpecialCardReward.SetCustomDescriptionEncounterSource))]
    private static class Stolen
    {
        private static void Postfix(SpecialCardReward __instance, ModelId encounterId, CardModel ____card)
        {
            if (____card is not GardenCard { IsMutable: true, Pile: null, HasBeenRemovedFromState: false } card ||
                card.Owner != __instance.Player || !card.Owner.RunState.ContainsCard(card) ||
                encounterId != ModelDb.Encounter<ThievingHopperWeak>().Id) return;
            Grants.AddOrUpdate(card, card.Owner);
        }
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.ShouldAddToDeck))]
    private static class Add
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(CardModel card, ref bool __result, ref AbstractModel? preventer)
        {
            if (!__result || !Denied(card)) return;
            preventer = card;
            __result = false;
        }
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.ModifyCardBeingAddedToDeck))]
    private static class Replace
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(CardModel card, ref CardModel __result, List<AbstractModel>? modifyingModels)
        {
            if (__result == card || !Denied(__result)) return;
            modifyingModels?.Clear();
            __result = card;
        }
    }

    private static IEnumerable<CardModel> Ordinary(IEnumerable<CardModel> cards) =>
        cards.Where(card => card is not GardenCard);

    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.GetPossibleCards))]
    private static class Rewards
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref IEnumerable<CardModel> __result) => __result = Ordinary(__result);
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.ModifyMerchantCardPool))]
    private static class Merchant
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref IEnumerable<CardModel> __result) => __result = Ordinary(__result);
    }

    [HarmonyPatch(typeof(CardFactory), "GetFilteredTransformationOptions")]
    private static class Candidates
    {
        private static void Prefix(CardModel original, bool isInCombat, ref IEnumerable<CardModel> originalOptions)
        {
            if (isInCombat && original.Pile?.Type != PileType.Deck) return;
            var offered = originalOptions.ToArray();
            var filtered = Ordinary(offered).ToArray();
            originalOptions = filtered;
            if (filtered.Length > 0 || offered.Length == 0) return;
            var owner = original.Owner;
            originalOptions = Ordinary(owner.Character.CardPool.GetUnlockedCards(owner.UnlockState,
                owner.RunState.CardMultiplayerConstraint));
        }
    }

    [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.Transform), typeof(IEnumerable<CardTransformation>),
        typeof(Rng), typeof(CardPreviewStyle))]
    private static class Transform
    {
        private static void Prefix(ref IEnumerable<CardTransformation> transformations)
        {
            var valid = new List<CardTransformation>();
            foreach (var change in transformations)
            {
                if (change.Original.Pile?.Type != PileType.Deck) valid.Add(change);
                else if (change.Replacement is { } fixedCard)
                {
                    if (!Denied(fixedCard)) valid.Add(change);
                }
                else if (change.ReplacementOptions is { } pool)
                {
                    var filtered = Ordinary(pool).ToArray();
                    if (filtered.Length > 0) valid.Add(new(change.Original, filtered));
                }
                else valid.Add(change);
            }
            transformations = valid;
        }
    }
}
