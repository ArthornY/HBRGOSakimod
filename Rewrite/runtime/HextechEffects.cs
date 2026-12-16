using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace HBRGOSakiMod.Runtime;

// Keep the effect implementations in the main assembly. This side has no
// compile-time dependency on a third-party mod, including in method signatures.
internal static class HextechEffects
{
    public static bool Is31OPlayer(Player? player) => player?.Character is Hero31O;
    public static int GetSwordheartMaximumBonus(Player player) => HextechLoader.GetSwordheartMaximumBonus(player.Creature);
    public static bool HasBowMode(Player player) => StarterHost.CurrentMode(player) == Requirement.Bow;
    public static bool IsBowFormCard(CardModel card) =>
        card is SharedCard shared && SharedRules.Mode(shared.Spec.Id) == Requirement.Bow || card.Id.Entry == "DRAGON_ARROW_HBRGO_SAKI";
    public static IHoverTip GetChargeHoverTip()
    {
        var text = new LocString("powers", "CHARGE_POWER.description");
        text.Add("criticalThreshold", 100);
        return new HoverTip(new LocString("powers", "CHARGE_POWER.title"), text);
    }
    public static Task ApplyCharge(Player player, decimal amount)
    {
        if (amount > 0 && player.Creature.IsAlive) StarterHost.AddForgeCharge(player, (int)Math.Min(amount, int.MaxValue));
        return Task.CompletedTask;
    }
    public static bool GainMaxDp(Player player, int amount)
    {
        if (amount <= 0 || player.GetRelic<DeflectorProtection>() is not { } protection) return false;
        int old = protection.MaxDp;
        protection.ChangeMaximum(Math.Min(amount, int.MaxValue - old));
        return protection.MaxDp > old;
    }
    public static bool CanOfferSixSenseReward(Player player) => ManualActions.Find(player) != null;
    public static Task OfferSixSenseReward(Player player)
    {
        if (ManualActions.Find(player) is { } book) book.Senses = book.Senses.Grant(1);
        return Task.CompletedTask;
    }
    public static async Task TransformChihayaToAnoko(Player player)
    {
        foreach (var original in player.Deck.Cards.OfType<ChihayaClassmateHbrgoSaki>().ToArray())
        {
            var next = player.RunState.CreateCard<AnokoHbrgoSaki>(player);
            while (next.IsUpgradable && next.CurrentUpgradeLevel < original.CurrentUpgradeLevel)
                CardCmd.Upgrade(next, CardPreviewStyle.None);
            await CardCmd.Transform(original, next);
        }
    }
    public static CardModel CreateEternalYo(Player player)
    {
        var card = player.RunState.CreateCard<YoHbrgoSaki>(player);
        card.AddKeyword(CardKeyword.Eternal);
        return card;
    }
    public static async Task TransformCurseAndStatusCardsToEternalYo(Player player)
    {
        var targets = player.Deck.Cards.Where(c => c.Type is CardType.Curse or CardType.Status).ToArray();
        var changes = new List<CardTransformation>();
        foreach (var curse in targets)
        {
            if (!curse.IsTransformable && curse.Keywords.Contains(CardKeyword.Eternal)) curse.RemoveKeyword(CardKeyword.Eternal);
            if (curse.IsTransformable) changes.Add(new(curse, CreateEternalYo(player)));
        }
        if (changes.Count > 0) await CardCmd.Transform(changes, null, CardPreviewStyle.GridLayout);
        foreach (var leftover in targets.Where(c => !c.HasBeenRemovedFromState && player.Deck.Cards.Contains(c)))
        {
            await CardPileCmd.RemoveFromDeck(leftover, showPreview: false);
            CardCmd.PreviewCardPileAdd(await CardPileCmd.Add(CreateEternalYo(player), PileType.Deck), 2, CardPreviewStyle.GridLayout);
        }
    }

    public static async Task SwapMaxHpAndDp(Player player)
    {
        if (player.GetRelic<DeflectorProtection>() is not { MaxDp: > 0 } shield || player.Creature.MaxHp <= 0) return;
        int next = shield.MaxDp;
        shield.Exchange(player.Creature.MaxHp);
        await CreatureCmd.SetMaxHp(player.Creature, next);
    }

    public static int CountFragile(Player owner, Creature target) =>
        HasBowMode(owner) && HextechLoader.HasChangingSkyAspectRune(owner.Creature) && owner.Creature.CombatState is { } state
            ? (int)Math.Min(int.MaxValue, state.HittableEnemies.Sum(unit => (long)FragilePower.Count(unit)))
            : FragilePower.Count(target);
}

public sealed partial class StarterHost
{
    public int ExtraHeartCapacity => fighter.BonusCapacity;
    internal static void AddForgeCharge(Player owner, int amount)
    {
        if (Sessions.TryGetValue(owner, out var host) && host.Active) host.fighter.AddCharge(amount);
    }
}

public sealed partial class DeflectorProtection
{
    internal void Exchange(int maxDp)
    {
        var old = Resources;
        CancerMaxDp = maxDp;
        Store(old.ChangeMaxDp(MaxDp - old.MaxDp));
        Flash();
    }

    private bool spreading;
    public override async Task BeforePowerAmountChanged(PowerModel power, decimal amount, Creature target,
        Creature? applier, CardModel? cardSource)
    {
        if (spreading || amount == 0 || applier != Owner.Creature || target.Side == applier.Side ||
            applier.CombatState is not { } battle || !HextechEffects.HasBowMode(Owner) ||
            !HextechLoader.HasChangingSkyAspectRune(applier) ||
            ModelDb.GetByIdOrNull<PowerModel>(power.Id) is not { } model) return;
        spreading = true;
        try
        {
            foreach (var enemy in battle.HittableEnemies.Where(c => c != target).ToArray())
                if (enemy.IsHittable)
                    await PowerCmd.Apply(new ThrowingPlayerChoiceContext(), model.ToMutable(), enemy, amount, applier, cardSource);
        }
        finally { spreading = false; }
    }
}
