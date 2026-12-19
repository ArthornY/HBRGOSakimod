using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[CustomID("DEFLECTOR_PROTECTION")]
public sealed partial class DeflectorProtection() : StarterRelic("deflector_protection.png")
{
    [SavedProperty] public int Dp { get; private set; }
    [SavedProperty] public bool HasInitializedDp { get; private set; }
    [SavedProperty] public int BonusMaxDp { get; private set; }
    [SavedProperty] public int CancerMaxDp { get; private set; }
    [SavedProperty] public int LostMaxDp { get; private set; }
    [SavedProperty] public bool HasOvercapDp { get; private set; }
    [SavedProperty] public int DpRecoveryOverflowPercent { get; private set; }
    public override bool ShowCounter => IsMutable;
    public override int DisplayAmount => Dp;
    private bool broken;

    public int MaxDp => Virus.Maximum(Owner.Creature,(int)Math.Clamp((CancerMaxDp > 0 ? CancerMaxDp :
        Math.Min(int.MaxValue, 2L * Owner.Creature.MaxHp + BonusMaxDp)) - LostMaxDp +
        EquipmentContent.Stats(Owner).Native(Equipment.AttributeId.Dp), 0L, int.MaxValue));

    public Combatant Resources
    {
        get
        {
            var body = Owner.Creature;
            int maximum = MaxDp;
            return Combatant.Player(Math.Max(1, body.MaxHp), maximum).WithResources(body.CurrentHp,
                HasInitializedDp ? Dp : maximum, body.Block,
                HasOvercapDp ? Math.Max(120, DpRecoveryOverflowPercent) : 100);
        }
    }

    // HP and block belong to the host. Write only the DP portion of a settled hit.
    public void Store(Combatant state)
    {
        if (state.Kind != CombatantKind.Player) throw new ArgumentException("Expected a player.", nameof(state));
        HasInitializedDp = true;
        HasOvercapDp = state.Dp > state.MaxDp;
        DpRecoveryOverflowPercent = HasOvercapDp ? (int)state.DpCeilingPercent : 0;
        int next = (int)Math.Min(state.Dp, int.MaxValue);
        if (Dp == next) return;
        Dp = next;
        InvokeDisplayAmountChanged();
    }

    public DpRecovery Recover(decimal amount, decimal? ceilingPercent = null)
    {
        if (SharedPlay.For(Owner)?.LastStandDraw > 0) return new(Resources, 0, 0);
        var result = Resources.RecoverDp(amount, ceilingPercent: ceilingPercent);
        Store(result.After);
        return result;
    }

    public decimal Revive(decimal percent = 30)
    {
        if (SharedPlay.For(Owner)?.LastStandDraw > 0) return 0;
        var old = Resources;
        var next = old.ReviveDp(percent);
        Store(next);
        return next.Dp - old.Dp;
    }

    internal void ChangeMaximum(decimal signedAmount)
    {
        var old = Resources;
        var changed = old.ChangeMaxHp(signedAmount);
        int delta = (int)(changed.MaxDp - old.MaxDp);
        if (delta < 0) LostMaxDp -= delta;
        else
        {
            int repay = Math.Min(LostMaxDp, delta);
            LostMaxDp -= repay;
            if (CancerMaxDp > 0) CancerMaxDp += delta - repay;
            else BonusMaxDp += delta - repay;
        }
        Store(changed);
    }

    internal void Resize(Combatant prior)
    {
        int maximum = MaxDp;
        if (maximum != prior.MaxDp) Store(prior.ChangeMaxDp(maximum - prior.MaxDp));
    }

    public override Task AfterObtained()
    {
        Store(Resources);
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnEnd(PlayerChoiceContext choices, MegaCrit.Sts2.Core.Combat.CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == MegaCrit.Sts2.Core.Combat.CombatSide.Player && participants.Contains(Owner.Creature))
        {
            WorldBattle.Enemies(Owner.Creature)?.TickRound();
            return SharedPlay.End(Owner, choices);
        }
        return Task.CompletedTask;
    }

    public override Task BeforeCombatStart()
    {
        borrowedHp = returnedShield = 0;
        openingDraw = broken = false;
        Store(Resources);
        return Task.CompletedTask;
    }

    public override Task AfterRestSiteHeal(Player player, bool isMimicked)
    {
        if (player == Owner && !isMimicked) Store(Resources.Rest(HealRestSiteOption.GetHealAmount(player)));
        return Task.CompletedTask;
    }

    internal bool Absorb(decimal remainder, bool dryRun)
    {
        if (remainder < 1 || Owner.Creature.HasPower<BufferPower>()) return false;
        var hit = Resources.TakeHit(new Hit(remainder) { Kind = HitKind.Fixed, Route = HitRoute.DpOnly });
        if (hit.DpDamage == 0) return false;
        if (dryRun) return true;
        Store(hit.After);
        if (hit.BrokeDp)
        {
            broken = true;
            StarterHost.ClearCharge(Owner);
        }
        return true;
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (target == Owner.Creature && result.WasFullyBlocked && dealer is { IsHittable: true, IsEnemy: true }
            && props.IsPoweredAttack() && SharedPlay.For(Owner) is { BlueSkyBonus: > 0 } music)
            await WorldBattle.Hit(choiceContext, Owner, null, dealer, new(6 + music.BlueSkyBonus));
        if (!broken || target != Owner.Creature) return;
        broken = false;
        if (!target.IsAlive || target.CombatState == null) return;
        await PowerCmd.Apply<VulnerablePower>(choiceContext, target, 1, null, null);
        await PowerCmd.Apply<WeakPower>(choiceContext, target, 1, null, null);
    }
}

// Permanent gain/loss commands are exchanged one for one. Direct changes to
// the underlying HP maximum (such as setting HP for a special encounter)
// instead resize the existing shield using its normal two-to-one ratio.
[HarmonyPatch]
internal static class StarterMaximum
{
    [HarmonyPrefix, HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.GainMaxHp))]
    private static bool Gain(Creature creature, decimal amount, ref Task __result) =>
        Convert(creature, amount, 1, ref __result);

    [HarmonyPrefix, HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.LoseMaxHp))]
    private static bool Lose(Creature creature, decimal amount, ref Task __result) =>
        Convert(creature, amount, -1, ref __result);

    private static bool Convert(Creature body, decimal amount, int sign, ref Task result)
    {
        if (amount > 0 && ThirtyABridge.ChangeMaximum(body, sign * amount))
        {
            result = Task.CompletedTask;
            return false;
        }
        if (amount <= 0 || body.Player is not { } player || body != player.Creature ||
            player.GetRelic<DeflectorProtection>() is not { } shield) return true;
        shield.ChangeMaximum(sign * amount);
        result = Task.CompletedTask;
        return false;
    }
}

[HarmonyPatch(typeof(Creature), nameof(Creature.SetMaxHpInternal))]
internal static class StarterResize
{
    private static void Prefix(Creature __instance, out Combatant? __state) =>
        __state = __instance.Player?.GetRelic<DeflectorProtection>()?.Resources;

    private static void Postfix(Creature __instance, Combatant? __state)
    {
        if (__state != null && __instance.MaxHp > 0)
            __instance.Player?.GetRelic<DeflectorProtection>()?.Resize(__state);
    }
}

// Ancient rooms normally heal HP. A player entering with broken DP spends
// that recovery on a revival instead. Reopening a finished event grants nothing.
[HarmonyPatch(typeof(AncientEventModel), "BeforeEventStarted")]
internal static class StarterAncient
{
    private static bool Prefix(AncientEventModel __instance, bool isPreFinished, ref Task __result)
    {
        if (isPreFinished || __instance.Owner?.GetRelic<DeflectorProtection>() is not { } shield)
            return true;
        var initial = shield.Resources;
        bool weary = AscensionHelper.HasAscension(AscensionLevel.WearyTraveler);
        shield.Store(initial.AncientRecovery(weary));
        if (!initial.IsDpBroken) return true;
        __result = Task.CompletedTask;
        return false;
    }
}

// DamageBlockInternal returns the amount intercepted. Include pre-block prevention
// in that result so avoided damage consumes neither block nor HP.
[HarmonyPatch(typeof(Creature), nameof(Creature.DamageBlockInternal))]
internal static class StarterDpPatch
{
    // 0.115 probes each hit twice before spending block. Both probes must
    // predict the same absorption without consuming DP or defensive effects.
    private readonly record struct Prevention(decimal Amount, bool DryRun);

    private static void Prefix(Creature __instance, ref decimal amount, ValueProp props, out Prevention __state
#if STS2_0115
        , bool dryRun
#endif
        )
    {
#if !STS2_0115
        const bool dryRun = false;
#endif
        __state = new(0, dryRun);
        if (__instance.Player is not { } owner) return;
        decimal incoming = amount;
#if STS2_0115
        if (!dryRun) incoming = BlockCommit.Incoming(__instance, amount);
#endif
        if (incoming <= 0) return;
        decimal reduced = Math.Clamp(StarterHost.ReduceHit(owner, incoming, props, dryRun), 0, incoming);
        if (DodgePower.Absorb(__instance, reduced, dryRun)) reduced = 0;
        decimal prevented = Math.Min(amount, incoming - reduced);
        __state = new(prevented, dryRun);
        amount -= prevented;
    }

    private static void Postfix(Creature __instance, decimal amount, Prevention __state, ref decimal __result)
    {
        if (__instance.Player?.GetRelic<DeflectorProtection>() is { } shield &&
            shield.Absorb(amount - __result, __state.DryRun))
            __result = amount;
        __result += __state.Amount;
    }
}

#if STS2_0115
// ApplyDamageResults passes only BlockedDamage to DamageBlockInternal. For
// partial blocks, defensive thresholds and rolls still need the original hit.
// Both block calls run synchronously before ApplyDamageResults' first await.
[HarmonyPatch(typeof(CreatureCmd), "ApplyDamageResults")]
internal static class BlockCommit
{
    [ThreadStatic] private static DamageResults? current;

    private static void Prefix(DamageResults results, out DamageResults? __state)
    {
        __state = current;
        current = results;
    }

    private static void Finalizer(DamageResults? __state) => current = __state;

    internal static decimal Incoming(Creature receiver, decimal blocked)
    {
        if (current is not { } hit) return blocked;
        var target = hit.blockRedirect ?? hit.original;
        if (target.Receiver != receiver || target.BlockedDamage != blocked) return blocked;
        current = null;
        return blocked + (hit.unblockedRedirect ?? hit.original).IntendedHpLoss;
    }
}
#endif
