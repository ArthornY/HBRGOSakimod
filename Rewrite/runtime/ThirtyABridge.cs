using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

internal static class ThirtyABridge
{
    internal static MomentOfReign? Relic(Player owner) =>
        owner.Relics.OfType<MomentOfReign>().FirstOrDefault(r => !r.IsMelted);

    internal static PhantomBattle? Battle(Player player) =>
        player.Character is HbrgoSaki30A && Relic(player)?.Live is { } current &&
        current.Battle == player.Creature.CombatState ? current : null;

    internal static bool IsActive(CardModel card) => card.IsMutable && card.Owner is { } owner && Battle(owner) != null;

    internal static Creature? Phantom(Player owner) => Battle(owner)?.Main;

    internal static bool ChangeMaximum(Creature body, decimal amount)
    {
        if (body.Player is not { Character: HbrgoSaki30A } owner || owner.Creature != body ||
            Relic(owner) is not { } book) return false;
        book.Resize(amount);
        return true;
    }

    internal static MonsterModel? Find(string key) => ModelDb.Monsters.FirstOrDefault(monster =>
        monster.Id.Entry == key || monster.Id.ToString() == key || monster.GetType().Name == key);

    internal static bool Add(Player owner, string monster, int level = 1, int rank = 1) =>
        Relic(owner) is { } book && Find(monster) is { } kind && book.Add(kind, level, rank);

    internal static Task Action(PlayerChoiceContext choices, Player owner, Creature? target = null) =>
        Battle(owner)?.Act(choices, target) ?? Task.CompletedTask;

    internal static Task Play(PlayerChoiceContext choices, CardPlay play) =>
        Battle(play.Card.Owner)?.Play(choices, play) ?? Task.CompletedTask;
}

[CustomID("PHANTOM_POWER")]
public sealed class PhantomPower : PowerModel, ICustomPower
{
#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource)
#endif
    =>
        target == Owner && target != null && props.IsPoweredAttack() && GardenContent.Aid(target).Guard > 0 ? .7m : 1m;
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    public string CustomPackedIconPath => "res://images/atlases/power_atlas.sprites/phantom_power.tres";
    public string CustomBigIconPath => CustomPackedIconPath;
}

[CustomID("PHANTOM_HIGH_DIMENSIONAL_SHELL_POWER")]
public sealed class PhantomHighDimensionalShellPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/phantom_high_dimensional_shell_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
}

[CustomID("FALLING_CONTINUALLY_POWER")]
public sealed class FallingContinuallyPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/atlases/power_atlas.sprites/falling_continually_power.tres";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override Task AfterDamageReceived(PlayerChoiceContext context, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource) =>
        target == Owner && dealer?.HasPower<PhantomPower>() == true && result.TotalDamage > 0 &&
        props.IsPoweredAttack() ? PowerCmd.Apply<DoomPower>(context, target, Amount, dealer, null) : Task.CompletedTask;
}

// Change the recipient before the host computes block. Redirecting the
// remainder afterwards would wrongly consume the summoner's shield.
[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.GainBlock), typeof(Creature), typeof(decimal),
    typeof(ValueProp), typeof(CardPlay), typeof(bool))]
internal static class ThirtyABlock
{
    private static void Prefix(ref Creature creature)
    {
        if (creature.Player is { } owner && creature == owner.Creature && ThirtyABridge.Phantom(owner) is { } pet)
            creature = pet;
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Damage), typeof(PlayerChoiceContext),
    typeof(IEnumerable<Creature>), typeof(decimal), typeof(ValueProp), typeof(Creature), typeof(CardModel)
#if STS2_0115
        , typeof(MegaCrit.Sts2.Core.Entities.Cards.CardPlay), typeof(MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType)
#endif
        )]
internal static class ThirtyADefender
{
    private static void Prefix(ref IEnumerable<Creature> targets)
    {
        var list = targets.ToArray();
        bool changed = false;
        for (int index = 0; index < list.Length; index++)
            if (list[index].Player is { } owner && list[index] == owner.Creature &&
                ThirtyABridge.Phantom(owner) is { IsHittable: true } pet)
            {
                list[index] = pet;
                changed = true;
            }
        targets = changed ? list.Distinct().ToArray() : list;
    }
}

[HarmonyPatch(typeof(Creature), nameof(Creature.DamageBlockInternal))]
internal static class ThirtyAShell
{
    private static void Postfix(Creature __instance, decimal amount, ValueProp props, ref decimal __result
#if STS2_0115
        , bool dryRun
#endif
        )
    {
#if !STS2_0115
        const bool dryRun = false;
#endif
        if (amount <= __result || props.HasFlag(ValueProp.Unblockable) || __instance.PetOwner is not { } owner ||
            ThirtyABridge.Battle(owner) is not { } battle || __instance != battle.Main) return;
        if (battle.Absorb(amount - __result, dryRun)) __result = amount;
    }
}

[CustomID("PHANTOM_POLLUTION_POWER")]
public sealed class PhantomPollutionPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/atlases/power_atlas.sprites/phantom_power.tres";
    public string CustomBigIconPath => CustomPackedIconPath;
#if STS2_0115
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? source)
#endif
    => target == Owner && props.IsPoweredAttack() ? Amount : 0;
    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, MegaCrit.Sts2.Core.Combat.CombatSide side,
        IReadOnlyList<Creature> participants, MegaCrit.Sts2.Core.Combat.ICombatState state) =>
        participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

[CustomID("PHANTOM_NEXT_TURN_STRENGTH_LOSS_POWER")]
public sealed class PhantomNextTurnStrengthLossPower : PowerModel, ICustomPower
{
    private int active;
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/atlases/power_atlas.sprites/phantom_power.tres";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override async Task BeforeSideTurnStart(PlayerChoiceContext ctx, MegaCrit.Sts2.Core.Combat.CombatSide side,
        IReadOnlyList<Creature> participants, MegaCrit.Sts2.Core.Combat.ICombatState state)
    {
        if (active > 0 || !participants.Contains(Owner)) return;
        active = Amount;
        await PowerCmd.Apply<StrengthPower>(ctx, Owner, -active, Applier, null, true);
    }
    public override async Task AfterSideTurnEnd(PlayerChoiceContext ctx, MegaCrit.Sts2.Core.Combat.CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (active == 0 || !participants.Contains(Owner)) return;
        int restore = active;
        active = 0;
        await PowerCmd.Apply<StrengthPower>(ctx, Owner, restore, Owner, null, true);
        await PowerCmd.ModifyAmount(ctx,this,-restore,Owner,null);
    }
}
