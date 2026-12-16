using BaseLib.Utils.Attributes;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using STS2RitsuLib.Scaffolding.Content;

namespace HBRGOSakiMod.Runtime;

public abstract class CombatPotion(string image) : ModPotionTemplate
{
    public sealed override PotionRarity Rarity => PotionRarity.Common;
    public sealed override PotionUsage Usage => PotionUsage.CombatOnly;
    public sealed override PotionAssetProfile AssetProfile { get; } = new(ImageHelper.GetImagePath(image));
}

[CustomID("DP_POTION_HBRGO_SAKI")]
public sealed class DpPotionHbrgoSaki() : CombatPotion("relics/deflector_protection.png")
{
    private const string Recovery = "ResourceDp";
    public override TargetType TargetType => TargetType.Self;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar(Recovery, 20)];

    protected override Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        Owner.GetRelic<DeflectorProtection>()?.Recover(DynamicVars[Recovery].BaseValue);
        return Task.CompletedTask;
    }
}

[CustomID("FRAGILE_POTION_HBRGO_SAKI")]
public sealed class FragilePotionHbrgoSaki() : CombatPotion("powers/fragile_power.png")
{
    public override TargetType TargetType => TargetType.AnyEnemy;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<FragilePower>(2)];
    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<FragilePower>()];

    protected override Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        AssertValidForTargetedPotion(target);
        int strength = (int)Math.Clamp(DynamicVars[nameof(FragilePower)].BaseValue, 0, int.MaxValue);
        return FragilePower.Apply(choiceContext, target!, strength, Owner.Creature);
    }
}
