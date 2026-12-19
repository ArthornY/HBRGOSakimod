using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Relics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    public override Task BeforeDamageReceived(PlayerChoiceContext context, Creature target, decimal amount,
        ValueProp props, Creature? dealer, CardModel? source)
    {
        if (target == Owner.Creature && props.IsPoweredAttack() && amount > 0)
            StarterHost.PrepareShield(Owner, dealer, source);
        return Task.CompletedTask;
    }
}

public sealed partial class StarterHost
{
    private readonly Stack<(Creature? Dealer, CardModel? Source)> shieldSources = new();
    private int pendingShieldHearts;

    internal static void PrepareShield(Player player, Creature? dealer, CardModel? source)
    {
        if (Sessions.TryGetValue(player, out var host) && host.shields > 0)
            host.shieldSources.Push((dealer, source));
    }

    private int RollShield(decimal amount, ValueProp props, bool dryRun)
    {
        shieldSources.TryPeek(out var origin);
        if (!dryRun) shieldSources.TryPop(out _);
        var run = owner.RunState;
        var action = RunManager.Instance.ActionExecutor.CurrentlyRunningAction?.Id ?? 0;
        var hit = new ShieldCheck(unchecked((uint)run.Rng.Seed), run.GetPlayerSlotIndex(owner), action,
            CombatManager.Instance.History.Entries.Count(), board.Battle.RoundNumber, (int)board.Battle.CurrentSide,
            Self.CombatId ?? 0, origin.Dealer?.CombatId ?? 0, Self.ModelId.Entry, origin.Dealer?.ModelId.Entry ?? "",
            origin.Source?.Id.Entry ?? "", amount, (int)props);
        var fate = new FateCombat(manual.Fate);
        var result = hit.Resolve(seed => new Rng(seed).NextInt(1, 101), fate, fighter.Charge,
            Self.CurrentHp * 2L < Self.MaxHp, owner.GetRelic<GuideLittleHand>() is { Available: true });
        if (dryRun) return result.Best.Score;
        owner.GetRelic<SoulOfAnchor>()?.Record("STRONGEST_SHIELD", result);
        RewardCatalog.Queue(owner, result);
        if (result.Best.Critical) Senses = Senses.Queue();
        if (!fighter.MagicMode)
            pendingShieldHearts += result.Best.Critical ? fate.CriticalSwordheart : fate.RegularSwordheart(result.Best.Raw);
        return result.Best.Score;
    }

    internal static async Task PayShield(Player player, PlayerChoiceContext context)
    {
        if (!Sessions.TryGetValue(player, out var host) || !host.Active || host.shields <= 0) return;
        int hearts = host.pendingShieldHearts;
        host.pendingShieldHearts = 0;
        await RewardCatalog.Settle(player, context);
        if (host.Active) host.fighter.GainHearts(hearts);
    }
}
