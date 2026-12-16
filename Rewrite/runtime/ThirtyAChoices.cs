using HBRGOSakiMod.Combat;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.ThirtyA.Song;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class PhantomBattle
{
    private async Task<PhantomOption?> Grid(PlayerChoiceContext ctx, PhantomOption[] previews, LocString prompt)
    {
        try
        {
            if (previews.Length < 2) return previews.FirstOrDefault();
            var selected = (await CardSelectCmd.FromSimpleGrid(ctx, previews, owner, new CardSelectorPrefs(prompt, 1)))
                .FirstOrDefault();
            return previews.FirstOrDefault(p => p == selected);
        }
        finally
        {
            foreach (var preview in previews)
                if (!preview.HasBeenRemovedFromState && preview.Pile == null) preview.RemoveFromState();
        }
    }

    private async Task<PhantomEntry?> Pick(PlayerChoiceContext ctx, PhantomEntry[] entries, Score? source = null)
    {
        if (entries.Length < 2) return entries.FirstOrDefault();
        var previews = entries.Select(e =>
        {
            PhantomOption card;
            if (source?.Id == PuzzlePiece)
            {
                var known = Battle.CreateCard<PhantomKnowledgeChoiceHbrgoSaki>(owner);
                known.Serial = e.Serial;
                card = known;
            }
            else
            {
                var current = Battle.CreateCard<PhantomChoiceHbrgoSaki>(owner);
                current.Entry = e;
                card = current;
            }
            card.Heading = ThirtyAInventory.Title(e);
            card.Summary = ThirtyAInventory.Stats(e, book);
            return card;
        }).ToArray();
        LocString prompt = source == null ? new("relics", book.Id.Entry + ".selectionScreenPrompt")
            : new("cards", source.Key + ".selectionScreenPrompt");
        return await Grid(ctx, previews, prompt) switch
        {
            PhantomChoiceHbrgoSaki choice => choice.Entry,
            PhantomKnowledgeChoiceHbrgoSaki known => entries.FirstOrDefault(e => e.Serial == known.Serial),
            _ => null
        };
    }

    private async Task Merge(PlayerChoiceContext ctx, PhantomEntry material, int copies, int multiplier = 1)
    {
        var result = active;
        string kind = ThirtyABridge.Find(material.Monster)?.GetType().Name ?? material.Monster;
        bool full = !book.HasUsedFullUpgradeInheritance && Training.Trained(material);
        for (int i = 0; i < copies; ++i) result = result.Fuse(material, kind, full && i == 0);
        book.HasUsedFullUpgradeInheritance |= full;
        while (result.Effects.Count > result.Slots)
        {
            var candidates = result.Effects.Values.Select(effect =>
            {
                var card = Battle.CreateCard<PhantomFusionEffectChoiceHbrgoSaki>(owner);
                card.Effect = effect.Id;
                card.Heading = ThirtyAInventory.Effect(effect);
                card.Summary = "移除此强化效果";
                return card;
            }).ToArray();
            var drop = await Grid(ctx, candidates, new LocString("relics", "MOMENT_OF_REIGN.fusionEffectReplacementPrompt"))
                as PhantomFusionEffectChoiceHbrgoSaki;
            int key = drop?.Effect ?? result.Effects.Keys.First(n => !active.Effects.ContainsKey(n));
            result = result with { Effects = result.Effects.Remove(key) };
        }
        Update(result);
        book.PendingCombatExperience += Xp(material.Value * copies * multiplier);
    }

    private async Task Consume(PlayerChoiceContext ctx, Score score, bool plus)
    {
        int needed = Math.Max(1, score.Value("RequiredLevels", plus));
        var selected = new List<PhantomEntry>();
        while (needed > 0)
        {
            var choice = await Pick(ctx, Materials.Except(selected).ToArray(), score);
            if (choice == null) return;
            selected.Add(choice);
            needed -= choice.Level;
        }
        book.Save(book.Entries.Except(selected));
        if (!consumed && Power(MemoryReflux) > 0)
        {
            Charge(2);
            await CardPileCmd.Draw(ctx, Power(MemoryReflux), owner);
        }
        consumed = true;
        switch (score.Id)
        {
            case AlreadyWeightless:
                book.PendingCombatExperience += Xp(selected[0].Value * score.Value("ExperienceMultiplier", plus));
                bonusDamage += score.Value("DamageBonusPercent", plus);
                break;
            case Gluttony:
                await Merge(ctx, selected[0], score.Value("FusionCount", plus), score.Value("ExperienceMultiplier", plus));
                break;
            case OpenDestiny: book.PendingCardRemovalRewards++; break;
            case DistantPrayer:
                await Fetch(ctx);
                await Accelerate(ctx, 100000);
                break;
        }
    }

    private async Task SkillChoice(PlayerChoiceContext ctx, bool plus)
    {
        var eligible = owner.Character.CardPool.AllCards.Where(c => c.Type == CardType.Skill && c.CanBeGeneratedInCombat
            && c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare);
        var cards = MegaCrit.Sts2.Core.Factories.CardFactory.GetDistinctForCombat(owner, eligible, 3,
            owner.RunState.Rng.CombatCardGeneration).ToArray();
        try
        {
            if (cards.Length == 0) return;
            if (plus) foreach (var candidate in cards.Where(c => c.IsUpgradable)) CardCmd.Upgrade(candidate);
            var chosen = await CardSelectCmd.FromChooseACardScreen(ctx, cards, owner);
            if (chosen != null) await CardPileCmd.AddGeneratedCardToCombat(chosen, PileType.Hand, owner);
        }
        finally
        {
            foreach (var card in cards)
                if (card.IsMutable && !card.HasBeenRemovedFromState && card.Pile == null) card.RemoveFromState();
        }
    }

    private async Task Fetch(PlayerChoiceContext ctx, int count = 1)
    {
        var deck = owner.PlayerCombatState!.DrawPile;
        if (deck.Cards.Count == 0 || count < 1) return;
        var prefs = new CardSelectorPrefs(new LocString("relics","MOMENT_OF_REIGN.aeonglassSelectionScreenPrompt"),
            Math.Min(count, deck.Cards.Count));
        foreach (var card in (await CardSelectCmd.FromCombatPile(ctx, deck, owner, prefs)).ToArray())
            if (card.Pile == deck) await CardPileCmd.Add(card, PileType.Hand);
    }

    private async Task Replace(PlayerChoiceContext ctx)
    {
        if (Main is not { } before) return;
        var transferable = before.Powers.Where(p => p is not (PhantomPower or PhantomHighDimensionalShellPower)
            && p.Amount >= 2 && p.GetType().Name is "StrengthPower" or "DexterityPower" or "VigorPower"
                or "ArtifactPower" or "PlatingPower" or "ThornsPower" or "RitualPower" or "IntangiblePower")
            .Select(p => (p.Id, Count:p.Amount / 2)).ToArray();
        pet = null;
        shadow = true;
        await CreatureCmd.Kill(before, force:true);
        await Summon(ctx, false, 1);
        if (Main is not { } after) return;
        foreach (var item in transferable)
            await PowerCmd.Apply(ctx, ModelDb.GetById<PowerModel>(item.Id).ToMutable(), after, item.Count, Self, null);
    }
}
