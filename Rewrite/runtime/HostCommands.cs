using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

// Keep attribution explicit even on hosts where an unpowered hit has no CardPlay.
internal static class HostCommands
{
    public static Task Damage(PlayerChoiceContext context, Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play = null) =>
#if STS2_0115
        CreatureCmd.Damage(context, target, amount, props, dealer, source, play);
#else
        CreatureCmd.Damage(context, target, amount, props, dealer, source);
#endif

    public static Task LoseBlock(PlayerChoiceContext context, Creature target, decimal amount, Creature? remover = null) =>
#if STS2_0115
        CreatureCmd.LoseBlock(context, target, amount, remover);
#else
        CreatureCmd.LoseBlock(target, amount);
#endif

    public static Task LoseMaxHp(PlayerChoiceContext context, Creature target, decimal amount, CardModel? cause) =>
#if STS2_0115
        CreatureCmd.LoseMaxHp(context, target, amount, cause);
#else
        CreatureCmd.LoseMaxHp(context, target, amount, true);
#endif

#if STS2_0115
    // Formula previews can also run outside a play, such as a phantom's intent.
    public static decimal ModifyDamageMultiplicative(this AbstractModel model, Creature? target, decimal amount,
        ValueProp props, Creature? dealer, CardModel? source) =>
        model.ModifyDamageMultiplicative(target, amount, props, dealer, source, null);

    public static decimal ModifyDamageAdditive(this AbstractModel model, Creature? target, decimal amount,
        ValueProp props, Creature? dealer, CardModel? source) =>
        model.ModifyDamageAdditive(target, amount, props, dealer, source, null);
#endif
}
