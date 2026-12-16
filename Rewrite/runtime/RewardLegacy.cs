using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Relics;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

[CustomID("KETSU")]
public sealed class Ketsu : HBRGOSakiMod.Core.Models.Relics.Ketsu
{
    private SwitchTracker switches = new();
    [SavedProperty] public int SwitchEnergyTurn { get; private set; }
    [SavedProperty] public int SwitchEnergySides { get; private set; }
    [SavedProperty] public int ConvertedSixSenseRewards { get; private set; }

    // Use the replacement instance: removing the starter detaches it from the run.
    internal void UpgradeFrom(ElectronicSoldierManual31O prior)
    {
        CopyFrom(prior);
        Senses = RewardRules.ConvertManual(prior.Senses);
        ConvertedSixSenseRewards = 0;
    }

    public override Task BeforeCombatStart()
    {
        (SwitchEnergyTurn, SwitchEnergySides) = (0, 0);
        switches = new();
        return base.BeforeCombatStart();
    }

    public override bool TryModifyRewardsLate(Player player, List<Reward> rewards, AbstractRoom? room)
    {
        var changed = base.TryModifyRewardsLate(player, rewards, room);
        if (player == Owner && room is CombatRoom && ConvertedSixSenseRewards > 0)
        {
            Senses = Senses.Grant(ConvertedSixSenseRewards);
            ConvertedSixSenseRewards = 0;
        }
        return changed;
    }

    internal async Task Switch()
    {
        var ordinary = new SwitchCount(SwitchEnergyTurn, SwitchEnergySides);
        if (!RewardCatalog.ClaimSwitch(Owner, switches, ref ordinary)) return;
        (SwitchEnergyTurn, SwitchEnergySides) = ordinary;
        Flash();
        await PlayerCmd.GainEnergy(1, Owner);
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        switches = new();
    }
}

[HarmonyPatch(typeof(TouchOfOrobas), nameof(TouchOfOrobas.GetUpgradedStarterRelic))]
internal static class RewardStarterUpgrade
{
    private static void Postfix(RelicModel starterRelic, ref RelicModel __result)
    {
        if (starterRelic is ElectronicSoldierManual31O and not Ketsu)
            __result = ModelDb.Relic<Ketsu>();
    }
}

[HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Replace))]
internal static class RewardManualTransfer
{
    private static void Prefix(RelicModel original, RelicModel replace)
    {
        if (original is ElectronicSoldierManual31O prior and not Ketsu && replace is Ketsu next && next.IsMutable)
            next.UpgradeFrom(prior);
    }
}

[CustomID("GUIDE_LITTLE_HAND")]
public sealed class GuideLittleHand() : RewardRelic(RelicRarity.Ancient, "relics/guide_little_hand.png")
{
    internal void Pulse() => Flash();
}

[CustomID("FEINT_LIKE_WIND")]
public sealed class FeintLikeWind() : RewardRelic(RelicRarity.Ancient, "relics/feint_like_wind.png")
{
    [SavedProperty] public int PendingExtraTurns { get; private set; }

    private void SetQueue(int value)
    {
        PendingExtraTurns = Math.Max(0, value);
        Status = PendingExtraTurns > 0 ? RelicStatus.Active : RelicStatus.Normal;
    }

    internal void Evaded()
    {
        if (!Available || Owner.Creature is not { IsAlive: true, CombatState: not null }) return;
        SetQueue(RewardRules.AddCharge(PendingExtraTurns, 1));
        Flash();
    }

    public override bool ShouldTakeExtraTurn(Player player) => Available && player == Owner && PendingExtraTurns > 0;

    public override Task AfterTakingExtraTurn(Player player)
    {
        if (player == Owner && PendingExtraTurns > 0) SetQueue(PendingExtraTurns - 1);
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        SetQueue(0);
        return Task.CompletedTask;
    }
}

public sealed partial class StarterHost
{
    private MegaCrit.Sts2.Core.Commands.Builders.AttackCommand? rewardedAttack;
    private void RewardFeint()
    {
        // A multi-hit command may be negated repeatedly. Grant one extra turn for the whole command.
        if (countering == null || ReferenceEquals(rewardedAttack, countering)) return;
        rewardedAttack = countering;
        owner.GetRelic<FeintLikeWind>()?.Evaded();
    }

    internal static void RewardCharge(Player player, int amount)
    {
        if (amount > 0) SharedPlay.For(player)?.Reserve.Change(amount);
    }
}
