using HBRGOSakiMod.Story;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

public sealed partial class DeflectorProtection
{
    internal void ExtendBy(int amount)
    {
        if (amount <= 0) return;
        var before = Resources;
        int credit = Math.Min(amount, LostMaxDp);
        LostMaxDp -= credit;
        if (CancerMaxDp > 0) CancerMaxDp = (int)Math.Min(int.MaxValue, (long)CancerMaxDp + amount - credit);
        else BonusMaxDp = (int)Math.Min(int.MaxValue, (long)BonusMaxDp + amount - credit);
        Resize(before);
    }
}

internal static partial class GardenContent
{
    internal static bool OfferRevisit(Player owner, StoryEvent story, IEnumerable<string> met)
    {
        if (!story.Book.IsMemory) return false;
        var seen = met.ToHashSet(StringComparer.Ordinal);
        if (seen.Count == 0) return false;
        bool Pending(Player member)
        {
            if (ManualActions.Find(member) is not { } manual) return false;
            var entries = manual.VisitEntries;
            string visit = VisitKey(member, story), prefix = visit + "@start=";
            if (entries.FirstOrDefault(e => e.StartsWith(prefix, StringComparison.Ordinal)) is not { } snapshot)
                return false;
            return Album.Encounters(snapshot[prefix.Length..]).Any(m =>
                seen.Contains(m.Actor) && !entries.Contains(visit + m.Actor));
        }
        return story.IsShared ? owner.RunState.Players.Any(Pending) : Pending(owner);
    }
}

internal static class StoryRewards
{
    internal static async Task Pay(Player owner, Award reward, bool fight)
    {
        if (ManualActions.Find(owner) is { } manual && reward.SenseAmount > 0)
            manual.Senses = reward.Apply(manual.Senses);
        var offers = new List<Reward>();
        if (reward.CardChoices > 0)
        {
            bool Accept(CardModel card) => HBRGOSakiCardPool.CanUnlock(card.Id.Entry) &&
                (reward.CardRarity != "rare" || card.Rarity == CardRarity.Rare);
            CardPoolModel[] pool = [owner.Character.CardPool];
            var options = reward.CardRarity == "rare"
                ? CardCreationOptions.ForNonCombatWithUniformOdds(pool, Accept).WithFlags(CardCreationFlags.NoRarityModification)
                : CardCreationOptions.ForNonCombatWithDefaultOdds(pool, Accept);
            offers.Add(new CardReward(options, reward.CardChoices, owner));
        }
        for (int i = 0; i < reward.Potions; i++) offers.Add(new PotionReward(owner));
        for (int i = 0; i < reward.CardRemovals; i++) offers.Add(new CardRemovalReward(owner));
        if (offers.Count > 0) await RewardsCmd.OfferCustom(owner, offers);

        for (int i = 0; i < reward.CardUpgrades && owner.Deck.Cards.Any(c => c.IsUpgradable); i++)
        {
            var options = new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, fight ? 0 : 1, 1)
                { Cancelable = fight, RequireManualConfirmation = fight };
            var upgrades = await CardSelectCmd.FromDeckForUpgrade(owner, options);
            foreach (var card in upgrades.Take(1)) CardCmd.Upgrade(card);
        }
        if (reward.HealFull) await CreatureCmd.Heal(owner.Creature, owner.Creature.MaxHp);
        if (reward.MaxDp > 0) owner.GetRelic<DeflectorProtection>()?.ExtendBy(reward.MaxDp);
        if (!fight) return;
        var prompt = new LocString("events", "HBRGO_NARARA_PREPARATION.copySelectionPrompt");
        var picked = await CardSelectCmd.FromDeckGeneric(owner,
            new CardSelectorPrefs(prompt, 0, 1) { Cancelable = true, RequireManualConfirmation = true });
        if (picked.FirstOrDefault() is { } original && original.Owner == owner && owner.Deck.Cards.Contains(original))
        {
            var receipt = await CardPileCmd.Add(owner.RunState.CloneCard(original), PileType.Deck);
            CardCmd.PreviewCardPileAdd(receipt);
        }
        await ChapterNarara.Prepare(owner);
    }
}
