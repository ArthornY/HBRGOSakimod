using System.Runtime.CompilerServices;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public sealed partial class Overclock
{
    // Repeated callbacks for the same hit or play must credit each copy of
    // the relic once. A replay has its own CardPlay, even on the same card.
    private static readonly ConditionalWeakTable<object, HashSet<Overclock>> Receipts = new();
    private bool Claim(object receipt) =>
        Receipts.GetValue(receipt, _ => new(ReferenceEqualityComparer.Instance)).Add(this);

    // Custom 31O cards already issue one aggregate receipt including DP damage.
    // Other allied card plays and native hits produce their normal callbacks.
    private bool Ally(Creature? source) => source?.CombatState != null &&
        source.CombatState == Owner.Creature.CombatState && source.Side == Owner.Creature.Side;

    public override Task AfterCardPlayed(PlayerChoiceContext choices, CardPlay play)
    {
        if ((play.Card is not ThirtyOneOModel || ThirtyABridge.IsActive(play.Card)) && Ally(play.Card.Owner?.Creature) && Claim(play))
            Drive = Drive.Credit(Meter.CardCharge(play.Card.Type switch
            {
                CardType.Attack => CardKind.Attack,
                CardType.Skill => CardKind.Skill,
                CardType.Power => CardKind.Power,
                _ => CardKind.Other
            }));
        return Task.CompletedTask;
    }

    public override Task AfterDamageGiven(PlayerChoiceContext choices, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? source)
    {
        if ((source is not ThirtyOneOModel || ThirtyABridge.IsActive(source)) && Ally(dealer) && target.Side != Owner.Creature.Side
            && result.TotalDamage > 0 && Claim(result))
            Drive = Drive.Credit(result.TotalDamage * EquipmentContent.Stats(dealer?.Player ?? dealer?.PetOwner)
                .Drive(EquipmentContent.Hits(source)));
        return Task.CompletedTask;
    }

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        Drive.Active > 0 && amount > 0 && source is not ThirtyOneOModel && Ally(dealer)
        && target != null && target.Side != Owner.Creature.Side && props.IsPoweredAttack()
            ? Drive.Bonus.DamageFactor : 1;
}
