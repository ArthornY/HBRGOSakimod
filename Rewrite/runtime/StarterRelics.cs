using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Relics.Visibility;

namespace HBRGOSakiMod.Runtime;

public abstract class StarterRelic(string image) : RelicModel
{
    public sealed override RelicRarity Rarity => RelicRarity.Starter;
    public sealed override string PackedIconPath => ImageHelper.GetImagePath("relics/" + image);
    protected sealed override string PackedIconOutlinePath => PackedIconPath;
    protected sealed override string BigIconPath => PackedIconPath;

    protected static Victory Outcome(CombatRoom room) => room.RoomType switch
    {
        RoomType.Boss => Victory.Boss,
        RoomType.Elite => Victory.Elite,
        _ => Victory.Normal
    };
}

[CustomID("ELECTRONIC_SOLDIER_MANUAL_31O")]
public partial class ElectronicSoldierManual31O() : StarterRelic("electronic_soldier_manual.png")
{
    private bool opening;

    // The save loader calls SetValue on the concrete type, including Ketsu.
    // Inherited private setters are invisible to that reflection lookup.
    [SavedProperty] public int LeadershipCharm { get; protected set; }
    [SavedProperty] public int Talent { get; protected set; }
    [SavedProperty] public int Gentleness { get; protected set; }
    [SavedProperty] public int MentalStrength { get; protected set; }
    [SavedProperty] public int Simplicity { get; protected set; }
    [SavedProperty] public int Madness { get; protected set; }
    [SavedProperty] public int SixSensePoints { get; protected set; }
    [SavedProperty] public int SixSenseAllocationRevision { get; protected set; }
    [SavedProperty] public bool StartingSixSenseGranted { get; protected set; }
    [SavedProperty] public bool CombatSixSensePointsGranted { get; protected set; }
    [SavedProperty] public int PendingSixSenseRewards { get; protected set; }
    [SavedProperty] public int PendingAllSenseIncreases { get; protected set; }
    [SavedProperty] public int MemoryGardenUpgradePoints { get; protected set; }
    [SavedProperty] public int MemoryGardenSixSenseUpgradeTier { get; protected set; }
    [SavedProperty] public string HbrFateDiceData { get; protected set; } = string.Empty;

    public FateRun Fate
    {
        get => FateRun.Load(HbrFateDiceData, Owner.RunState.CurrentActIndex);
        set => HbrFateDiceData = value.Save();
    }

    public SenseRun Senses
    {
        get => new(new(LeadershipCharm, Talent, Gentleness, MentalStrength, Simplicity, Madness),
            SixSensePoints, SixSenseAllocationRevision, StartingSixSenseGranted, CombatSixSensePointsGranted,
            PendingSixSenseRewards, PendingAllSenseIncreases);
        set
        {
            (LeadershipCharm, Talent, Gentleness, MentalStrength, Simplicity, Madness) = value.Levels;
            SixSensePoints = value.Points;
            SixSenseAllocationRevision = value.Revision;
            StartingSixSenseGranted = value.Started;
            CombatSixSensePointsGranted = value.Settled;
            PendingSixSenseRewards = value.Pending;
            PendingAllSenseIncreases = value.PendingAll;
            if (value.MemoryTier > MemoryGardenSixSenseUpgradeTier)
            {
                int earned = value.MemoryTier - MemoryGardenSixSenseUpgradeTier;
                MemoryGardenUpgradePoints = (int)Math.Min(int.MaxValue, MemoryGardenUpgradePoints + (long)earned);
                MemoryGardenSixSenseUpgradeTier = value.MemoryTier;
            }
        }
    }

    private int NextReward(int count) => Owner.PlayerRng.Rewards.NextInt(count);

    internal void SeedSenses() => Senses = Senses.Start(NextReward);

    public override Task BeforeCombatStart()
    {
        opening = true;
        Senses = Senses.Start(NextReward).BeginCombat();
        StarterHost.Begin(Owner);
        return WearEquipment();
    }

    public override Task BeforeHandDraw(Player player, PlayerChoiceContext choiceContext, ICombatState combatState)
    {
        if (!opening || player != Owner) return Task.CompletedTask;
        opening = false;
        return StarterHost.BeforeDraw(player);
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner) return;
        await StarterHost.TurnStart(player,choiceContext);
        decimal energy = EquippedBonuses[Equipment.AttributeId.EnergyPerTurn];
        if (energy > 0 && player.Creature.IsAlive)
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.GainEnergy(energy,player);
    }

    public override Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants) =>
        side == Owner.Creature.Side && participants.Contains(Owner.Creature)
            ? StarterHost.TurnEnd(Owner, choiceContext) : Task.CompletedTask;

    public override Creature ModifyUnblockedDamageTarget(Creature target, decimal amount, ValueProp props,
        Creature? dealer)
    {
        if (target == Owner.Creature && SharedPlay.For(Owner)?.Transfer == true &&
            target.CombatState?.Allies.FirstOrDefault(a => a.IsAlive && a.PetOwner == Owner && a.Monster is RedCrimson) is { } pet)
            return pet;
        return StarterHost.Redirect(Owner, target, amount);
    }

    public override Task BeforeAttack(AttackCommand command) => StarterHost.BeforeAttack(Owner, command);
    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command) =>
        StarterHost.AfterAttack(Owner, choiceContext, command);

    public override Task AfterCombatEnd(CombatRoom room)
    {
        opening = false;
        if (Owner.Creature.IsAlive && Owner.GetRelic<DeflectorProtection>() is { Dp: > 0 } dp)
            dp.Recover(EquippedBonuses.Native(Equipment.AttributeId.Spirit));
        StarterHost.End(Owner, Owner.Creature.IsAlive, room.RoomType == RoomType.Boss);
        return Task.CompletedTask;
    }

    public override Task AfterCombatVictory(CombatRoom room)
    {
        // The late reward hook settles the combat bonus once per encounter.
        CreditGarden(room);
        return Task.CompletedTask;
    }
}

// Starting relics are populated before the real run seed is assigned. Each
// character must consume its three reward draws from the assigned stream.
[HarmonyPatch(typeof(Player), nameof(Player.InitializeSeed))]
internal static class StarterSeed
{
    private static void Postfix(Player __instance) =>
        __instance.GetRelic<ElectronicSoldierManual31O>()?.SeedSenses();
}

[CustomID("SOUL_OF_ANCHOR")]
public partial class SoulOfAnchor() : StarterRelic("soul_of_anchor.png"), IModRelicVisibility
{
    public bool IsRelicVisible => false;
    public override bool ShowCounter => false;
    public override int DisplayAmount => LastRoll;
    [SavedProperty] public int LastRoll { get; protected set; }
    public RollHistory History { get; private set; } = new();

    public void Record(string key, RollResult result)
    {
        History.Record(key, result);
        if (Owner.Creature.CombatState is { } battle && SharedPlay.For(Owner) is { } shared &&
            !ReferenceEquals(shared.Plays.Latest?.Roll, result))
            shared.Plays.Add(new(battle.RoundNumber, key, result, default));
        LastRoll = History.Last;
        InvokeDisplayAmountChanged();
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        History = new();
    }

    public override Task BeforeCombatStart()
    {
        History = new();
        LastRoll = 0;
        return Task.CompletedTask;
    }
}

[CustomID("OVERCLOCK")]
public sealed partial class Overclock() : StarterRelic("overclock.svg"), IModRelicVisibility
{
    public bool IsRelicVisible => false;
    public override bool ShowCounter => false;
    public override int DisplayAmount => Charge;
    [SavedProperty] public int Charge { get; private set; }
    [SavedProperty] public int ChargeFractionHundredths { get; private set; }
    [SavedProperty] public int QuotaLevels { get; private set; }
    [SavedProperty] public int QuotaGrantedActs { get; private set; }
    private Meter? meter;

    public Meter Drive
    {
        get => meter ?? new Meter(Owner.RunState.Players.Count).Credit(Charge + ChargeFractionHundredths / 100m);
        set
        {
            meter = value;
            Charge = (int)value.Charge;
            ChargeFractionHundredths = (int)((value.Charge - Charge) * 100);
            InvokeDisplayAmountChanged();
        }
    }

    public PartyBudget Budget
    {
        get => new(QuotaLevels, QuotaGrantedActs);
        set
        {
            SetLocal(value);
            foreach (var player in Owner.RunState.Players)
                if (player != Owner) player.GetRelic<Overclock>()?.SetLocal(value);
        }
    }

    private void SetLocal(PartyBudget budget) =>
        (QuotaLevels, QuotaGrantedActs) = (budget.Remaining, budget.ActsCredited);

    private Task EnterAct()
    {
        SetLocal(Budget.EnterAct(Owner.RunState.CurrentActIndex + 1));
        return Task.CompletedTask;
    }

    public override Task AfterObtained() => EnterAct();
    public override Task AfterRoomEntered(AbstractRoom room) => EnterAct();

    public override Task BeforeCombatStart()
    {
        Drive = new Meter(Owner.RunState.Players.Count);
        return EnterAct();
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        DriveHost.Clear(Owner);
        Drive = Drive.Reset();
        return Task.CompletedTask;
    }

    public override Task AfterCombatVictory(CombatRoom room)
    {
        // Called once per player. Broadcasting from here would multiply rewards.
        SetLocal(Budget.Win(Outcome(room)));
        return Task.CompletedTask;
    }
}
