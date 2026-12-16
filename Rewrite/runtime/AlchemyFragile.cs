using System.Globalization;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

[CustomID("FRAGILE_POWER")]
public sealed class FragilePower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    public string CustomPackedIconPath => "res://images/powers/fragile_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;

    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int HbrModifierCount { get; private set; }

    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public bool HbrUnlimitedInstances { get; private set; }

    private int duration = 1;
    // During the host's entry animation Amount still contains the applied strength.
    private int Modifiers => HbrModifierCount > 0 ? HbrModifierCount : Math.Max(0, Amount);
    private decimal Percent => Strength(Modifiers);

    public static decimal Strength(int modifiers)
    {
        if (modifiers < 1) return 0;
        decimal percent = 30;
        for (int n = 1; n < modifiers; n++)
        {
            if (percent >= decimal.MaxValue / 1.25m) return decimal.MaxValue;
            percent *= 1.25m;
        }
        return percent;
    }

    public override LocString Description
    {
        get
        {
            if (!IsMutable || Owner is null) return new("powers", Id.Entry + ".referenceDescription");
            var text = base.Description;
            text.Add("FragilePercent", Percent.ToString("0.#", CultureInfo.InvariantCulture));
            int remaining = HbrModifierCount > 0 ? Amount : duration;
            text.Add("ModifierCount", Modifiers);
            text.Add("Duration", $"{remaining}回合");
            text.Add("LifetimeRule", $"剩余{remaining}回合，每个敌方回合结束时减少1回合。");
            text.Add("SlotRule", HbrUnlimitedInstances
                ? "此效果不占用脆弱名额。"
                : "最多同时保留2份。新效果的强度达到较弱的一份时替换它，同强度优先替换剩余时间较短的一份。");
            return text;
        }
    }

    private static IEnumerable<FragilePower> Active(Creature target) =>
        target.Powers.OfType<FragilePower>().Where(p => p.Amount > 0);

    public static int Count(Creature target) =>
        (int)Math.Min(int.MaxValue, Active(target).Sum(p => (long)p.Modifiers));

    public static Hit ModifyHit(Creature target, Hit hit, bool broken)
    {
        if (!broken) return hit;
        decimal defense = hit.DefenseDownPercent;
        foreach (var instance in Active(target))
            defense = Numbers.Add(defense, instance.Percent);
        return hit with { DefenseDownPercent = defense };
    }

    public static Task Apply(PlayerChoiceContext choices, Creature target, int modifiers, Creature source,
        CardModel? card = null, int turns = 1, bool unlimited = false)
    {
        if (modifiers <= 0 || turns <= 0 || !target.IsAlive || !target.CanReceivePowers)
            return Task.CompletedTask;
        var pending = (FragilePower)ModelDb.Power<FragilePower>().ToMutable();
        pending.duration = turns;
        pending.HbrUnlimitedInstances = unlimited;
        return PowerCmd.Apply(choices, pending, target, modifiers, source, card);
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        // Let the host handle artifact and other debuff hooks before deciding
        // which (if any) existing slot to replace. Amount then tracks duration.
        if (HbrModifierCount == 0)
        {
            HbrModifierCount = Amount;
            SetAmount(duration, silent: true);
        }
        if (HbrUnlimitedInstances) return Task.CompletedTask;
        var others = Active(Owner).Where(p => p != this && !p.HbrUnlimitedInstances).ToArray();
        if (others.Length < 2) return Task.CompletedTask;
        var weakest = others.MinBy(p => (p.Percent, p.Amount))!;
        return PowerCmd.Remove(Percent < weakest.Percent ? this : weakest);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choices, CombatSide side,
        IEnumerable<Creature> participants) =>
        side == CombatSide.Enemy && Amount > 0 ? PowerCmd.Decrement(this) : Task.CompletedTask;
}
