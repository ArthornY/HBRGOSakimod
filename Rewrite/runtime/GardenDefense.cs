using HarmonyLib;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Saves.Runs;
using static HBRGOSakiMod.Runtime.GardenContent;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    public override Task BeforeCardAutoPlayed(CardModel card, Creature? target, AutoPlayType type)
    {
        if (card.Owner == Owner) GardenState.Automatic = true;
        return Task.CompletedTask;
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!card.IsMutable || card.Owner != Owner || originalCost < 1 || card.EnergyCost.CostsX) return false;
        if (card is SharedCard form && Owner.Character is not HbrgoSaki30A && Learned(Nanami, 6) &&
            BoostUp.Discount(form.Spec.Id, Techniques(Owner), GardenState.DiscountUsed, card.EnergyCost.CostsX, originalCost))
            modifiedCost = Math.Max(0, modifiedCost - 1);
        int cost = card.EnergyCost.Canonical;
        if (cost > 2 && Learned(Ichiko, 2)) modifiedCost = Math.Max(0, modifiedCost - cost + Math.Max(2, cost / 2));
        return modifiedCost != originalCost;
    }

    public override decimal ModifyGoldGained(Player player, decimal amount) =>
        player == Owner && Learned(Ichiko, 5) ? decimal.Floor(amount * 1.15m) : amount;

    public override decimal ModifyEnergyGain(Player player, decimal amount) =>
        player == Owner && GardenState.Current != null && amount > 0 && !GardenState.FirstEnergy &&
        Learned(Tsukasa, 4) ? amount * 2 : amount;

    public override Task AfterModifyingEnergyGain()
    {
        GardenState.FirstEnergy = true;
        return Task.CompletedTask;
    }

    public override decimal ModifyBlockMultiplicative(Creature target, decimal block, ValueProp props,
        CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner.Creature || target.CombatState == null) return 1;
        var state = GardenState;
        int bonus = (state.BlockBonus ? 25 : 0) + (props.IsPoweredCardOrMonsterMoveBlock() ? state.Morale * 5 : 0);
        if (cardSource != null)
            bonus += 20 * state.Fetched.GetValueOrDefault(cardSource) +
                Math.Min(state.StepBonus(cardSource), Learned(Vritika, 5) ? 30 : 10);
        return 1 + bonus / 100m;
    }

    public override decimal ModifyPowerAmountGivenAdditive(PowerModel power, Creature? giver, decimal amount,
        Creature? target, CardModel? cardSource)
    {
        if (giver == Owner.Creature && target?.IsEnemy == true && amount > 0 && power.Type == PowerType.Debuff &&
            GardenState.Debuffs > 0) return 1;
        return 0;
    }

    public override Task AfterModifyingPowerAmountGiven(PowerModel power)
    {
        if (power.Type == PowerType.Debuff && GardenState.Debuffs > 0) GardenState.AmplifyDebuff = true;
        return Task.CompletedTask;
    }

    public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target, decimal amount,
        Creature? applier, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (target != Owner.Creature || canonicalPower.Type != PowerType.Debuff || amount <= 0 ||
            GardenState.Amulets <= 0 || applier == Owner.Creature) return false;
        modifiedAmount = 0;
        GardenState.BlockAmulet = true;
        return true;
    }

    public override Task AfterModifyingPowerAmountReceived(PowerModel power)
    {
        var state = GardenState;
        if (state.BlockAmulet && state.Amulets > 0) state.Amulets--;
        state.BlockAmulet = false;
        return Task.CompletedTask;
    }

    public override async Task AfterDamageReceivedLate(PlayerChoiceContext choices, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (target != Owner.Creature || !target.IsAlive || target.CombatState is not { } combat ||
            !props.IsPoweredAttack() || dealer is not { IsEnemy: true }) return;
        var state = GardenState;
        state.HitsTaken++;
        int reflection = state.Reflections;
        state.Reflections = 0;
        if (state.CounterPending)
        {
            state.CounterPending = false;
            if (dealer.IsAlive) await Strike(choices, Owner, null, dealer, Hit.Skill(432));
        }
        if (reflection > 0 && dealer.IsAlive)
        {
            var settled = await WorldBattle.Hit(choices, Owner, null, dealer, new Hit(reflection) { Kind = HitKind.Fixed });
            if (Learned(Anon, 5)) Owner.GetRelic<DeflectorProtection>()?.Recover((settled.DpDamage + settled.HpDamage) / 4);
        }
        if (state.Active.Contains(Chiroru) && state.HitsTaken == 1)
        {
            if (Learned(Chiroru, 2)) state.Buff(35, 1);
            bool first = state.Used(Chiroru) == 0;
            if (first && Learned(Chiroru, 4)) Recover(Owner, 10);
            int defense = 30 + (Learned(Chiroru, 5) ? Math.Min(30, 5 * state.Used(Chiroru)) : 0);
            if (Learned(Chiroru, 3)) foreach (var ally in combat.Players) Protect(ally, defense, 1);
            else Protect(Owner, defense, 1);
            if (Learned(Chiroru, 6)) state.Combo++;
            state.Grow(Chiroru);
        }
        if (state.Active.Contains(Mua))
        {
            state.Faith++;
            if (Learned(Mua, 6) && !state.MuaSaved && Owner.GetRelic<DeflectorProtection>() is { Dp: 0 } dp)
            {
                state.Makeup = false;
                state.MuaSaved = true;
                dp.Revive(20);
                state.Faith += 3;
            }
            if (Learned(Mua, 4) && state.HitsTaken == 1)
                foreach (var e in combat.HittableEnemies.ToArray())
                    await Strike(choices, Owner, null, e, Hit.Skill(50) with { DestructionGainMultiplier = 1.6m });
        }
        if (state.Shield >= state.HitsTaken && state.EchoLayers > 0 && Learned(Anon, 6)) await Echo(choices, dealer);
        if (!state.SumomoRetaliated && dealer.IsAlive && Held(Owner, Sumomo) is { } counter && counter.U(0))
        {
            state.SumomoRetaliated = true;
            await CardCmd.AutoPlay(choices, counter, counter.U(4) ? null : dealer);
        }
    }

#if STS2_0115
    public override decimal ModifyHpLostAfterOstyLate(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
#else
    public override decimal ModifyHpLostAfterOstyLate(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource)
#endif
    {
        if (amount < target.CurrentHp || !props.IsPoweredAttack() || target.Player == null ||
            target.Side != Owner.Creature.Side || target.CombatState == null || !GardenState.Active.Contains(Maria) ||
            !Learned(Maria, 6) || GardenState.LeftAtOne) return amount;
#if STS2_0115
        if (timing != DamagePreviewTiming.None) return Math.Max(0, target.CurrentHp - 1);
#endif
        foreach (var p in target.CombatState.Players) State(p).LeftAtOne = true;
        return Math.Max(0, target.CurrentHp - 1);
    }

    private GardenCard? Savior() => GardenContent.Deck(Owner).FirstOrDefault(c =>
        c.Actor == Mutsumi && c.U(2) || c.Actor == Tama && c.U(0));

    public override bool ShouldDieLate(Creature creature) =>
        creature != Owner.Creature || creature.CombatState == null || GardenState.ReturnFromDeath ||
        !GardenState.Failsafe && Savior() == null;

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature != Owner.Creature || creature.CombatState == null) return;
        var state = GardenState;
        state.ReturnFromDeath = true;
        try
        {
            await CreatureCmd.SetCurrentHp(creature, 1);
            if (state.Failsafe) state.Failsafe = false;
            else if (Savior() is { } guard)
            {
                await CardPileCmd.RemoveFromDeck(guard);
                if (Owner.GetRelic<DeflectorProtection>() is { } dp)
                {
                    var resources = dp.Resources;
                    dp.Store(resources.WithResources(resources.Hp, dp.MaxDp, resources.Block));
                }
            }
        }
        finally { state.ReturnFromDeath = false; }
    }

#if STS2_0115
    public override Task AfterDeath(PlayerChoiceContext choices, Creature creature, MegaCrit.Sts2.Core.Models.CardModel? cause, bool wasRemovalPrevented, float deathAnimLength)
#else
    public override Task AfterDeath(PlayerChoiceContext choices, Creature creature, bool wasRemovalPrevented, float deathAnimLength)
#endif
    {
        if (!creature.IsEnemy || wasRemovalPrevented || creature.HasPower<MinionPower>()) return Task.CompletedTask;
        foreach (var item in GardenContent.Deck(Owner).Where(c => c.Actor == Misato && c.U(6))) item.LastingSkill++;
        if (Learned(Iroha, 6))
        {
            var painted = GardenState.Paint.Keys.Where(c => c.Pile?.Type is PileType.Hand or PileType.Draw or PileType.Discard).ToArray();
            if (painted.Length > 0) GardenState.Paint[painted[Sample(painted.Length)]]++;
        }
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Heal))]
internal static class GardenHealing
{
    private static bool Prefix(Creature creature, decimal amount, ref Task __result)
    {
        if (!creature.IsAlive && creature.HasPower<KozueSpiritPower>())
        {
            __result = Task.CompletedTask;
            return false;
        }
        if (!creature.IsEnemy || !creature.IsAlive || amount <= 0 || creature.CombatState is not { } combat) return true;
        var holder = combat.Players.FirstOrDefault(p => p.Creature.IsAlive && State(p).Active.Contains(Megumi) && Knows(p, Megumi, 4));
        if (holder != null)
            __result = WorldBattle.Hit(new BlockingPlayerChoiceContext(), holder, null, creature,
                new Hit(amount) { Kind = HitKind.Fixed, Route = HitRoute.HpOnly });
        else if (combat.Players.Any(p => State(p).HealLock)) __result = Task.CompletedTask;
        else return true;
        return false;
    }
}
