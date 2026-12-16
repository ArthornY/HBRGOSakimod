using HBRGOSakiMod.Cards;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

internal static class CardCounters
{
    internal static Situation? Read(CardModel model, bool countBroken = false)
    {
        if (model is not ThirtyOneOModel card || ThirtyOneOBinding.Resolve(card) is not { } live ||
            live.Session.Owner.PlayerCombatState == null) return null;
        var state = live.Host.Read(card);
        // Only one line of one card depends on the number of broken opponents.
        return countBroken ? live.Session.Capture(card, null, state)
            : state with { Block = live.Session.Owner.Creature.Block };
    }
}

internal sealed class CounterDamage(string key, decimal amount, Form face) : DamageVar(key, amount, ValueProp.Move)
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        if (CardCounters.Read(card) is not { } state || card is not ThirtyOneOModel model)
        {
            PreviewValue = BaseValue;
            return;
        }
        decimal damage = BaseValue + CardScaling.Bonus(model.Rule.Id, face, card.IsUpgraded, state);
        PreviewValue = runGlobalHooks && CardScaling.Applies(face, state)
            ? Hook.ModifyDamage(card.Owner.RunState, card.CombatState, target, card.Owner.Creature,
                damage, Props, card,
#if STS2_0115
                null,
#endif
                ModifyDamageHookType.All, previewMode, out _)
            : damage;
    }
}

internal sealed class StanceBlock(string key, decimal amount, Form face) : BlockVar(key, amount, ValueProp.Move)
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        if (CardCounters.Read(card) is { } state && CardScaling.Applies(face, state))
            base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        else PreviewValue = BaseValue;
    }
}

internal sealed class PriorHits(string key, int hits, Form face) : DynamicVar(key, hits)
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        PreviewValue = BaseValue + (CardCounters.Read(card, face == Form.Bow) is { } state
            ? CardScaling.ExtraHits(face, state) : 0);
    }
}
