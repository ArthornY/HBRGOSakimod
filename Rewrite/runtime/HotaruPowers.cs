using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Hotaru;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[CustomID("DODGE_POWER")]
public sealed class DodgePower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/extreme_dodge_roll_penalty_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override int DisplayAmount => IsMutable ? Math.Clamp(Amount,0,40) : 0;

    public static Task Give(PlayerChoiceContext choices, Creature target, int gain, Creature? source = null, CardModel? card = null)
    {
        int room = 40 - target.GetPowerAmount<DodgePower>();
        return room > 0 && gain > 0 && target.IsAlive
            ? PowerCmd.Apply<DodgePower>(choices,target,Math.Min(room,gain),source,card)
            : Task.CompletedTask;
    }

    public static bool Absorb(Creature target, decimal damage, bool dryRun)
    {
        if (target.GetPower<DodgePower>() is not { } dodge || damage <= 0 || damage > dodge.DisplayAmount) return false;
        if (dryRun) return true;
        int left = dodge.DisplayAmount - (int)decimal.Ceiling(damage);
        dodge.SetAmount(left);
        if (left == 0) dodge.RemoveInternal();
        return true;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choices, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state) =>
        side == Owner.Side && participants.Contains(Owner) && Amount > 0
            ? PowerCmd.ModifyAmount(choices,this,DisplayAmount / 2 - Amount,null,null)
            : Task.CompletedTask;
}

public abstract class HotaruContest(Retirement fate) : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/packed/card_portraits/hbrgo_hotaru/default_hotaru.jpg";
    public string CustomBigIconPath => CustomPackedIconPath;
    public int Percent => fate == Retirement.Sacrifice ? 125 : 100;
    public override LocString Description
    {
        get
        {
            var text = base.Description;
            text.Add("DamagePercent",Percent * (IsMutable ? Amount : 1));
            return text;
        }
    }

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource)
#endif
    => dealer == Owner ? 1 + Amount * Percent / 100m : 1;
}

[CustomID("HOTARU_CONTEST_POWER")]
public sealed class HotaruContestPower() : HotaruContest(Retirement.None);
[CustomID("HOTARU_CONTEST_SACRIFICE_POWER")]
public sealed class HotaruContestSacrificePower() : HotaruContest(Retirement.Sacrifice);
[CustomID("HOTARU_CONTEST_REDEMPTION_POWER")]
public sealed class HotaruContestRedemptionPower() : HotaruContest(Retirement.Redemption);

// Intercept natural duration ticks only. Removing debuffs deliberately, for
// example with Count Scars, must still work while Unfading Scars is active.
[HarmonyPatch]
internal static class CombatDurations
{
    private static bool Tick(PowerModel power, ref Task task)
    {
        if (power.Owner?.CombatState?.Players.Any(p => p.GetRelic<Millsage>()?.Live?.Preserve(power) == true) != true)
            return true;
        task = Task.CompletedTask;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PowerCmd),nameof(PowerCmd.TickDownDuration))]
    private static bool Duration(PowerModel power, ref Task __result)
    {
        // An inserted turn must not consume an extra turn of player or pet buffs.
        var player = power.Owner?.Player ?? power.Owner?.PetOwner;
        if (player != null && DriveHost.CurrentToken(player) != null && power.TypeForCurrentAmount == PowerType.Buff)
        {
            __result = Task.CompletedTask;
            return false;
        }
        return Tick(power, ref __result);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FragilePower),nameof(FragilePower.AfterSideTurnEnd))]
    private static bool Fragile(FragilePower __instance, ref Task __result) => Tick(__instance,ref __result);
}

// The underlying rule owns the counters. Model instances expose those effects
// through the game's status strip and use the same localization as the cards.
public abstract class HotaruAbility : PowerModel, ICustomPower
{
    internal HotaruCard? Source { get; set; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/packed/card_portraits/hbrgo_hotaru/default_hotaru.jpg";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override LocString Description => Source?.StatusDescription() ?? base.Description;
}

[CustomID("HOTARU_OVERCHARGE_POWER")]
public sealed class HotaruOverchargePower : HotaruAbility;

[CustomID("HOTARU_MY_HAPPINESS_POWER")]
public sealed class HotaruMyHappinessPower : HotaruAbility;

[CustomID("HOTARU_MY_COFFIN_POWER")]
public sealed class HotaruMyCoffinPower : HotaruAbility;

[CustomID("HOTARU_MY_INDULGENCE_POWER")]
public sealed class HotaruMyIndulgencePower : HotaruAbility;

[CustomID("HOTARU_CONVERGING_FRAGMENTS_POWER")]
public sealed class HotaruConvergingFragmentsPower : HotaruAbility;

[CustomID("HOTARU_FINGERTIP_HABIT_POWER")]
public sealed class HotaruFingertipHabitPower : HotaruAbility;

[CustomID("HOTARU_LUCKY_FAVOR_POWER")]
public sealed class HotaruLuckyFavorPower : HotaruAbility;

[CustomID("HOTARU_STILL_COVERED_POWER")]
public sealed class HotaruStillCoveredPower : HotaruAbility;

[CustomID("HOTARU_THREE_BREATHS_POWER")]
public sealed class HotaruThreeBreathsPower : HotaruAbility;

[CustomID("HOTARU_INCOMPLETE_CHORD_POWER")]
public sealed class HotaruIncompleteChordPower : HotaruAbility;

[CustomID("HOTARU_TRIPLE_SILENCE_POWER")]
public sealed class HotaruTripleSilencePower : HotaruAbility;

[CustomID("HOTARU_UNFADING_SCARS_POWER")]
public sealed class HotaruUnfadingScarsPower : HotaruAbility;

[CustomID("HOTARU_BREATHING_SHELTER_POWER")]
public sealed class HotaruBreathingShelterPower : HotaruAbility;

[CustomID("HOTARU_SIX_SENSE_REMNANTS_POWER")]
public sealed class HotaruSixSenseRemnantsPower : HotaruAbility;

[CustomID("HOTARU_BREATH_AFTER_MISS_POWER")]
public sealed class HotaruBreathAfterMissPower : HotaruAbility;

[CustomID("HOTARU_INHERIT_ANSWER_POWER")]
public sealed class HotaruInheritAnswerPower : HotaruAbility;

[CustomID("HOTARU_FAREWELL_INERTIA_POWER")]
public sealed class HotaruFarewellInertiaPower : HotaruAbility;

[CustomID("HOTARU_THIRD_KNOCK_POWER")]
public sealed class HotaruThirdKnockPower : HotaruAbility;

[CustomID("HOTARU_CANNON_DAMAGE_MULTIPLIER")]
public sealed class HotaruSoul : HotaruAbility
{
    public override int DisplayAmount => IsMutable && Owner?.Monster is HotaruPet pet &&
        Owner.PetOwner?.GetRelic<Millsage>()?.Live is { } host ? host.Soul(pet.Kind).Now : 0;
    public override LocString Description
    {
        get
        {
            var text = base.Description;
            if (IsMutable && Owner?.Monster is HotaruPet pet && Owner.PetOwner?.GetRelic<Millsage>()?.Live is { } host)
            {
                var soul = host.Soul(pet.Kind);
                text.Add("Current",soul.Now);
                text.Add("Maximum",soul.Max);
                text.Add("Level",soul.Level);
            }
            return text;
        }
    }
}

[CustomID("HOTARU_FINAL_CANNON_SOUL")]
public sealed class HotaruFinalSoul : HotaruAbility
{
    public override int DisplayAmount => IsMutable && Owner?.PetOwner?.GetRelic<Millsage>()?.Live is { } host
        ? host.Soul(Gun.Endgame).Now : 0;
    public override LocString Description
    {
        get
        {
            var text = base.Description;
            text.Add("Current",DisplayAmount);
            return text;
        }
    }
}

[CustomID("CHARGE_POWER")]
public sealed class HotaruChargeDisplay : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/charge_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;

    public override LocString Description
    {
        get
        {
            var text = base.Description;
            text.Add("criticalThreshold",Math.Max(1,100 - (IsMutable ? Amount : 1)));
            return text;
        }
    }
}
