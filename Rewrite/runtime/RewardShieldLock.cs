using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Relics;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

[CustomID("SHIELD_LOCK")]
public sealed class ShieldLock() : RewardRelic(RelicRarity.Event, "powers/shield_lock_power.png")
{
    [SavedProperty] public int Counter { get; private set; } = 1;
    public override int DisplayAmount => Counter;
    public override bool ShowCounter => IsMutable;

    internal void Stack()
    {
        if (Counter == int.MaxValue) return;
        Counter = RewardRules.AddCharge(Counter, 1);
        InvokeDisplayAmountChanged();
        Flash();
    }

    public override async Task BeforeCombatStart()
    {
        if (Owner.Creature.CombatState is not { } board) return;
        foreach (var enemy in board.HittableEnemies)
            if (enemy.Monster?.Id.Entry.EndsWith("FLAT_HAND", StringComparison.Ordinal) == true)
                await ShieldLockPower.Initialize(new ThrowingPlayerChoiceContext(), enemy);
    }
}

[HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Obtain), typeof(RelicModel), typeof(Player), typeof(int))]
internal static class RewardShieldStack
{
    private static bool Prefix(RelicModel relic, Player player, ref Task<RelicModel> __result)
    {
        if (relic is not ShieldLock || player.GetRelic<ShieldLock>() is not { } existing) return true;
        var entry = player.RunState.CurrentMapPointHistoryEntry?.GetEntry(player.NetId);
        entry?.RelicChoices.Add(new ModelChoiceHistoryEntry(relic.Id, true));
        existing.Stack();
        __result = Task.FromResult<RelicModel>(existing);
        return false;
    }
}

[HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithRewardsFromRoom))]
internal static class RewardShieldOffer
{
    private static void Postfix(AbstractRoom room, RewardsSet __result)
    {
        if (room?.RoomType != RoomType.Elite || __result.Rewards.OfType<RelicReward>().Any(r => r.Relic is ShieldLock))
            return;
        var owner = __result.Player;
        if (owner.RunState.Acts.Any(a => a.Index == 3 &&
            a.BossEncounter?.Id.Entry.EndsWith("FLAT_HAND_BOSS", StringComparison.Ordinal) == true))
            __result.Rewards.Add(new RelicReward(ModelDb.Relic<ShieldLock>().ToMutable(), owner));
    }
}

[CustomID("SHIELD_LOCK_POWER")]
public sealed class ShieldLockPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.None;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override Godot.Color AmountLabelColor => new("A9D7F5");
    public string CustomPackedIconPath => "res://images/powers/shield_lock_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override bool ShouldPowerBeRemovedAfterOwnerDeath() => false;

    public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target,
        decimal amount, Creature? applier, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (canonicalPower is not ShieldLockPower || target != Owner) return false;
        modifiedAmount = RewardRules.ShieldChange(Amount, amount, applier == Owner);
        return modifiedAmount != amount;
    }

    internal static async Task Initialize(PlayerChoiceContext context, Creature boss)
    {
        if (boss.HasPower<ShieldLockPower>() || boss.CombatState is not { } board) return;
        int layers = board.Players.SelectMany(p => p.Relics.OfType<ShieldLock>())
            .Aggregate(0, (sum, relic) => RewardRules.AddCharge(sum, relic.Counter));
        if (layers <= 0) return;
        await PowerCmd.Apply<ShieldLockPower>(context, boss, layers, boss, null);
        await PowerCmd.Apply<StrengthPower>(context, boss, -layers, boss, null);
    }

    internal async Task<bool> LoseLayers(PlayerChoiceContext context, int count)
    {
        var boss = Owner;
        int layers = Math.Min(count, Amount);
        if (layers <= 0) return Amount <= 0;
        await PowerCmd.ModifyAmount(context, this, -layers, boss, null);
        if (!boss.IsAlive) return false;
        await PowerCmd.Apply<StrengthPower>(context, boss, layers, boss, null);
        return boss.GetPowerAmount<ShieldLockPower>() <= 0;
    }
}
