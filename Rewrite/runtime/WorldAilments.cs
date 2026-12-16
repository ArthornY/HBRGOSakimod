using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Context = MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext;

namespace HBRGOSakiMod.Runtime;

public abstract class WorldAilment(string icon) : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    public string CustomPackedIconPath => "res://images/powers/" + icon + ".png";
    public string CustomBigIconPath => CustomPackedIconPath;
    public int Strength { get; internal set; } = 1;
    public override LocString Description
    {
        get
        {
            var words = base.Description;
            int count = IsMutable ? Amount : 1;
            words.Add("EffectPercent",Strength);
            words.Add("RemainingTurns",count);
            words.Add("Duration",$"{count}回合");
            words.Add("LifetimeRule",$"剩余{count}回合。");
            words.Add("SlotRule","每份独立计时。");
            words.Add("energyPrefix",IsMutable ? Owner?.Player?.Character.CardPool.EnergyColorName ?? "regent" : "regent");
            return words;
        }
    }

    public override Task AfterSideTurnEnd(Context choices, CombatSide side, IEnumerable<Creature> participants) =>
        Amount > 0 && (this is Illusion or Virus or Confusion
            ? side == Owner.Side && participants.Contains(Owner)
            : side == CombatSide.Enemy) ? PowerCmd.Decrement(this) : Task.CompletedTask;

    protected int Count<T>() where T : WorldAilment
    {
        var active = Owner.Powers.OfType<T>().Where(p => p.Amount > 0).ToArray();
        return active.FirstOrDefault() == this ? active.Length : 0;
    }

    internal static bool Miss(Creature dealer, CardModel? source) =>
        source?.Type == CardType.Attack && (dealer.Powers.OfType<Illusion>().Any(p => p.Amount > 0 && p.Strength > 0) ||
            dealer.Powers.OfType<Confusion>().Any(p => p.SelfHit == source));
}

[CustomID("HBR_IMPRISON_POWER")]
public sealed class Imprison() : WorldAilment("hbr_imprison_power")
{
    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType) =>
        Amount <= 0 || autoPlayType != AutoPlayType.None || card.Owner?.Creature != Owner ||
        !card.EnergyCost.CostsX && card.EnergyCost.GetWithModifiers(CostModifiers.All) < 2;
}

public abstract class EnergyLock(string icon) : WorldAilment(icon)
{
    private bool spent;

    public override async Task AfterEnergyReset(Player player)
    {
        if (player != Owner.Player || spent || Amount <= 0) return;
        bool manual = ManualActions.Find(player) != null;
        if (manual)
            foreach (var status in Owner.Powers.OfType<EnergyLock>()) status.spent = true;
        else spent = true;
        await PlayerCmd.LoseEnergy(manual ? 2 : 1,player);
        if (!manual && Owner.Powers.Contains(this)) await PowerCmd.Remove(this);
    }

    public override Task AfterSideTurnEnd(Context choices, CombatSide side, IEnumerable<Creature> participants) =>
        this is Stun ? Task.CompletedTask : base.AfterSideTurnEnd(choices,side,participants);

    public override Task BeforeSideTurnStart(Context context, CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combat) => this is Stun && side == CombatSide.Enemy && spent
            ? PowerCmd.Remove(this) : Task.CompletedTask;
}

[CustomID("HBR_BIND_POWER")]
public sealed class Bind() : EnergyLock("hbr_bind_power");
[CustomID("HBR_STUN_POWER")]
public sealed class Stun() : EnergyLock("hbr_stun_power");

[CustomID("HBR_SPIRIT_DOWN_POWER")]
public sealed class SpiritLoss() : WorldAilment("hbr_spirit_down_power")
{
#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        target == Owner && dealer != Owner && props.IsPoweredAttack()
            ? 1 + .25m * Count<SpiritLoss>() / Math.Max(1,Owner.GetPower<VulnerablePower>()?
                .ModifyDamageMultiplicative(target,amount,props,dealer,source) ?? 1)
            : 1;
}

[CustomID("HBR_WISDOM_DOWN_POWER")]
public sealed class WisdomLoss() : WorldAilment("hbr_wisdom_down_power")
{
    public override decimal ModifyBlockMultiplicative(Creature target, decimal amount, ValueProp props,
        CardModel? source, CardPlay? play)
    {
        if (target != Owner || amount <= 0 || !props.IsPoweredCardOrMonsterMoveBlock()) return 1;
        var frail = Owner.GetPower<FrailPower>()?.ModifyBlockMultiplicative(target,amount,props,source,play) ?? 1;
        return frail <= 0 ? 0 : Math.Max(0,frail - .25m * Count<WisdomLoss>()) / frail;
    }
}

[CustomID("HBR_VIRUS_POWER")]
public sealed class Virus : WorldAilment
{
    public Virus() : base("hbr_virus_power") => Strength = 30;
    internal static int Maximum(Creature body, int raw)
    {
        int reduction = body.Powers.OfType<Virus>().Where(p => p.Amount > 0).Sum(p => p.Strength);
        return (int)decimal.Floor(raw * Math.Max(0,100 - reduction) / 100m);
    }

    private static void Sync(Creature body)
    {
        if (body.Player?.GetRelic<DeflectorProtection>() is { } shield)
            shield.Store(shield.Resources.WithResources(body.CurrentHp,Math.Min(shield.MaxDp,shield.Dp),body.Block));
    }

    public override Task AfterApplied(Creature? applier, CardModel? source)
    {
        Sync(Owner);
        return Task.CompletedTask;
    }
    public override Task AfterRemoved(Creature oldOwner)
    {
        Sync(oldOwner);
        return Task.CompletedTask;
    }
}

public abstract class TurnDamage(string icon) : WorldAilment(icon)
{
    public override Task AfterSideTurnEnd(Context context, CombatSide side, IEnumerable<Creature> participants) =>
        Task.CompletedTask;

    public override async Task BeforeSideTurnStart(Context context, CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combat)
    {
        if (!Owner.IsAlive || side != Owner.Side || Amount <= 0 || !participants.Contains(Owner)) return;
        if (this is ShieldErosion) await WorldStatus.Drain(context,Owner,Applier,Strength / 100m);
        else
        {
            decimal loss = decimal.Floor(Owner.MaxHp * (Strength / 100m));
            if (Owner.Player?.GetRelic<DeflectorProtection>() is { Dp: > 0 } shield)
            {
                decimal dpDamage = Math.Min(loss,shield.Dp);
                await WorldStatus.DrainAmount(context,Owner,Applier,dpDamage);
                loss -= dpDamage;
            }
            if (loss > 0 && Owner.IsAlive)
                await HostCommands.Damage(context,Owner,loss,ValueProp.Unpowered | ValueProp.Unblockable,Applier,null);
        }
        if (Owner.Powers.Contains(this)) await PowerCmd.Decrement(this);
    }
}

[CustomID("HBR_CONTINUOUS_DP_DAMAGE_POWER")]
public sealed class ShieldErosion : TurnDamage
{
    public ShieldErosion() : base("hbr_continuous_dp_damage_power") => Strength = 5;
}
[CustomID("HBR_CONTINUOUS_DAMAGE_POWER")]
public sealed class ContinuousDamage() : TurnDamage("hbr_continuous_damage_power");

[CustomID("HBR_ILLUSION_POWER")]
public sealed class Illusion() : WorldAilment("hbr_illusion_power")
{
    private static readonly ConditionalWeakTable<CardPlay,Illusion> Paid = new();

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        dealer == Owner && props.IsPoweredAttack() && source?.Type == CardType.Attack ? 0 : 1;

    public override Task AfterCardPlayed(Context choices, CardPlay play)
    {
        if (play.Card.Owner?.Creature != Owner || play.Card.Type != CardType.Attack || Paid.TryGetValue(play,out _))
            return Task.CompletedTask;
        var oldest = Owner.Powers.OfType<Illusion>().Where(p => p.Amount > 0 && p.Strength > 0).MinBy(p => p.Amount);
        if (oldest != this) return Task.CompletedTask;
        Paid.Add(play,this);
        if (--Strength <= 0) return PowerCmd.Remove(this);
        Owner.InvokePowerModified(this,0,silent:true);
        return Task.CompletedTask;
    }
}

[CustomID("HBR_CONFUSION_POWER")]
public sealed class Confusion() : WorldAilment("hbr_confusion_power")
{
    private bool used;
    internal CardModel? SelfHit { get; private set; }

    internal Creature Choose(CardModel card, Creature target)
    {
        if (used || Amount <= 0 || Owner.CombatState is not { } battle || Owner.Player is not { } player) return target;
        foreach (var effect in Owner.Powers.OfType<Confusion>()) effect.used = true;
        var candidates = battle.HittableEnemies;
        int index = player.RunState.Rng.CombatTargets.NextInt(candidates.Count + 1);
        if (index < candidates.Count) return candidates[index];
        SelfHit = card;
        return target;
    }

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        dealer == Owner && source != null && source == SelfHit && props.IsPoweredAttack() ? 0 : 1;

    public override async Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Card != SelfHit || !play.IsFirstInSeries || !play.Card.DynamicVars.TryGetValue("Damage",out var value)) return;
        var source = Applier is { IsAlive:true } ? Applier : Owner.CombatState?.HittableEnemies.FirstOrDefault();
        if (source != null && value.BaseValue > 0)
            await HostCommands.Damage(new ThrowingPlayerChoiceContext(),Owner,value.BaseValue,ValueProp.Move,source,null);
    }

    public override Task AfterCardPlayed(Context context, CardPlay play)
    {
        if (SelfHit == play.Card) SelfHit = null;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(Context context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side == Owner.Side) { used = false; SelfHit = null; }
        return base.AfterSideTurnEnd(context,side,participants);
    }
}

[HarmonyPatch(typeof(CardModel),"OnPlayWrapper")]
internal static class ConfusedTarget
{
    private static void Prefix(CardModel __instance, ref Creature? target)
    {
        if (__instance.Type == CardType.Attack && __instance.TargetType == TargetType.AnyEnemy &&
            target?.IsEnemy == true && __instance.Owner?.Creature.Powers.OfType<Confusion>().FirstOrDefault() is { } effect)
            target = effect.Choose(__instance,target);
    }
}

[CustomID("SKULL_FEATHER_TURN_PENALTY_POWER")]
public sealed class SkullFeatherTurnPenalty : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/hbr_stun_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override async Task AfterEnergyReset(Player player)
    {
        if (Owner.Player == player && Amount > 0) await PlayerCmd.LoseEnergy(1,player);
    }
    public override decimal ModifyHandDraw(Player player, decimal count) =>
        Owner.Player == player && Amount > 0 ? Math.Max(0,count - 2) : count;
    public override Task AfterModifyingHandDraw() => Amount > 0 ? PowerCmd.Decrement(this) : Task.CompletedTask;
}

[CustomID("HBR_DEFENSE_UP_POWER")]
public sealed class StormGuard() : WorldAilment("hbr_defense_up_power")
{
    public override PowerType Type => PowerType.Buff;

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        target == Owner && dealer != Owner && props.IsPoweredAttack() ? Math.Max(0,1 - .5m * Count<StormGuard>()) : 1;

    internal static Hit Adjust(Creature target, Hit hit)
    {
        if (hit.Kind != HitKind.Attack) return hit;
        int copies = target.Powers.OfType<StormGuard>().Count(p => p.Amount > 0);
        return copies == 0 ? hit : hit with { FinalMultiplier = hit.FinalMultiplier * Math.Max(0,1 - copies * .5m) };
    }
}

[CustomID("FAINTNESS_STORM_COUNTDOWN_POWER")]
public sealed class StormTimer : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/faintness_storm_countdown_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override LocString Description
    {
        get
        {
            var description = base.Description;
            description.Add("Remaining",IsMutable ? Amount : 4);
            description.Add("energyPrefix","regent");
            return description;
        }
    }

    internal void Advance()
    {
        SetAmount(Amount <= 1 ? 4 : Amount - 1);
        InvokeDisplayAmountChanged();
        Owner.InvokePowerModified(this,0,silent:true);
    }
}

public sealed partial class BigotryGate
{
    public override async Task AfterAddedToRoom()
    {
        await base.AfterAddedToRoom();
        if (Creature.IsEnemy && WorldBattle.Enemies(Creature) != null && !Creature.HasPower<StormTimer>())
            await PowerCmd.Apply<StormTimer>(new ThrowingPlayerChoiceContext(),Creature,4,Creature,null);
    }
}
