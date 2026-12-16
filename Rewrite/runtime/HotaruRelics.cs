using System.Globalization;
using System.Text.Json;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[CustomID("HOTARU_ELECTRONIC_SOLDIER_MANUAL")]
public sealed class HotaruElectronicSoldierManual : ElectronicSoldierManual31O
{
    [SavedProperty] public bool StartingHealthInitialized { get; private set; }
    [SavedProperty] public string LastHomeworkRoom { get; private set; } = "";

    public override Task AfterObtained()
    {
        if (!StartingHealthInitialized && Owner.Character is HbrgoHotaru)
        {
            Owner.Creature.SetCurrentHpInternal(1);
            StartingHealthInitialized = true;
        }
        return base.AfterObtained();
    }

    public override async Task AfterCombatVictory(CombatRoom room)
    {
        await base.AfterCombatVictory(room);
        if (room.RoomType is not (RoomType.Elite or RoomType.Boss) ||
            Owner.GetRelic<KanatasHomework>() is not { Available: true } relic) return;
        string key = HostSession.ForRoom(Owner, room).Identifier;
        if (key == LastHomeworkRoom) return;
        LastHomeworkRoom = key;
        MemoryGardenUpgradePoints++;
        relic.Pulse();
    }

    internal bool Spend(Battery run, Gun gun, int expected)
    {
        if (!run.Upgrade(gun, expected, MemoryGardenUpgradePoints)) return false;
        MemoryGardenUpgradePoints--;
        return true;
    }
}

public abstract class HotaruReward(RelicRarity rarity) : RewardRelic(rarity, "relics/millsage.webp")
{
    internal override bool Available => base.Available && Owner.Character is HbrgoHotaru;
    internal void Pulse() => Flash();
}

[CustomID("CHEERS_BY_THE_SEA")]
public sealed class CheersByTheSea() : HotaruReward(RelicRarity.Common);
[CustomID("KANATAS_HOMEWORK")]
public sealed class KanatasHomework() : HotaruReward(RelicRarity.Uncommon);
[CustomID("GIFT_FROM_ABOVE")]
public sealed class GiftFromAbove() : HotaruReward(RelicRarity.Rare);
[CustomID("THE_LAST_STAGE")]
public sealed class TheLastStage() : HotaruReward(RelicRarity.Uncommon);
[CustomID("SMILING_PAN_KEYCHAIN")]
public sealed class SmilingPanKeychain() : HotaruReward(RelicRarity.Rare);
[CustomID("STREET_PIANO")]
public sealed class StreetPiano() : HotaruReward(RelicRarity.Shop);

[CustomID("HOTARU_IRIDESCENCE")]
public sealed class HotaruIridescence() : StarterRelic("hotaru_iridescence.svg")
{
    [SavedProperty] public int Layers { get; private set; } = 1;
    public override bool ShowCounter => true;
    public override int DisplayAmount => Layers;
    public int RollBonus => Layers * 30;
    internal void SetLayers(int value)
    {
        Layers = Math.Clamp(value, 1, 6);
        InvokeDisplayAmountChanged();
    }

    internal void Describe(LocString text)
    {
        text.Add("RollBonus", RollBonus);
        text.Add("StartingStats", Math.Max(25, Layers * Layers));
        text.Add("hbrLayers",Layers);
        const string icon = "[img]res://images/packed/sprite_fonts/hbrgohotaru_energy_icon.png[/img]";
        text.Add("EnergyIcons",string.Concat(Enumerable.Repeat(icon,Math.Clamp(Layers - 2,2,4))));
    }
}

[CustomID("MILLSAGE")]
public sealed class Millsage() : StarterRelic("millsage.webp")
{
    internal Battery Run { get; private set; } = new();
    internal HotaruCombat? Live { get; private set; }
    private Wing wing = new();
    public override bool ShowCounter => true;
    public override int DisplayAmount => Layers;
    protected override void AfterCloned()
    {
        base.AfterCloned();
        Run = new Battery();
        Live = null;
        wing = new Wing();
    }

    [SavedProperty] public int Layers
    {
        get => Run.Millsage;
        private set => Run.Millsage = Math.Clamp(value, 1, 6);
    }
    [SavedProperty] public string CannonStateData
    {
        get => JsonSerializer.Serialize(wing);
        private set => wing = Wing.Load(value ?? "");
    }
    [SavedProperty] public int RetiredCannonsMask { get => Run.Retired; private set => Run.Retired = value & 31; }
    [SavedProperty] public int CannonRetirementChoices { get => Run.Decisions; private set => Run.Decisions = value; }
    [SavedProperty] public int EndgameOfferMask { get => Run.Offers; private set => Run.Offers = value; }
    [SavedProperty] public bool EndgameOffersDeclined { get => Run.Declined; private set => Run.Declined = value; }
    [SavedProperty] public int FirstRetiredCannon { get => Run.First; private set => Run.First = value; }
    [SavedProperty] public string LastCannonWearRoom { get => Run.LastRoom; private set => Run.LastRoom = value; }
    [SavedProperty] public string PermanentSacrificeDamagePercentData
    {
        get => Run.Permanent.ToString(CultureInfo.InvariantCulture);
        private set => Run.Permanent = decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture,
            out var old) ? Math.Max(0, old) : 0;
    }

    [SavedProperty] public int HappinessUpgradeLevel { get => Run.Levels[0]; private set => Run.Levels[0] = Math.Clamp(value, 0, 7); }
    [SavedProperty] public int CoffinUpgradeLevel { get => Run.Levels[1]; private set => Run.Levels[1] = Math.Clamp(value, 0, 7); }
    [SavedProperty] public int ContestUpgradeLevel { get => Run.Levels[2]; private set => Run.Levels[2] = Math.Clamp(value, 0, 7); }
    [SavedProperty] public int LongingUpgradeLevel { get => Run.Levels[3]; private set => Run.Levels[3] = Math.Clamp(value, 0, 7); }
    [SavedProperty] public int AbsolutionUpgradeLevel { get => Run.Levels[4]; private set => Run.Levels[4] = Math.Clamp(value, 0, 7); }
    [SavedProperty] public int HappinessDamagePercent { get => Run.Souls[0]; private set => Run.Souls[0] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int CoffinDamagePercent { get => Run.Souls[1]; private set => Run.Souls[1] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int ContestDamagePercent { get => Run.Souls[2]; private set => Run.Souls[2] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int LongingDamagePercent { get => Run.Souls[3]; private set => Run.Souls[3] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int AbsolutionDamagePercent { get => Run.Souls[4]; private set => Run.Souls[4] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int HappinessMaximumDamagePercentBonus { get => Run.Earned[0]; private set => Run.Earned[0] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int CoffinMaximumDamagePercentBonus { get => Run.Earned[1]; private set => Run.Earned[1] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int ContestMaximumDamagePercentBonus { get => Run.Earned[2]; private set => Run.Earned[2] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int LongingMaximumDamagePercentBonus { get => Run.Earned[3]; private set => Run.Earned[3] = Math.Clamp(value, 0, int.MaxValue); }
    [SavedProperty] public int AbsolutionMaximumDamagePercentBonus { get => Run.Earned[4]; private set => Run.Earned[4] = Math.Clamp(value, 0, int.MaxValue); }

    public override async Task BeforeCombatStart()
    {
        Run.Rainbow = Owner.GetRelic<HotaruIridescence>()?.Layers ?? 1;
        wing = new Wing();
        Live = new HotaruCombat(Owner, Run, wing);
        await Live.Begin();
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount) =>
        Live?.Replay(card) == true ? playCount + 1 : playCount;

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource)
#endif
    => dealer is { IsEnemy: true } && Live != null ? Live.Outgoing(dealer) : 1;

    public override decimal ModifyBlockMultiplicative(Creature target, decimal amount, ValueProp props,
        CardModel? cardSource, CardPlay? cardPlay) =>
        target == Owner.Creature && Live != null && Run.Sign > 0 && Run.Lost(Gun.Coffin) ? 1.5m : 1m;

    public override Task AfterBlockGained(Creature creature, decimal amount, ValueProp props, CardModel? cardSource) =>
        creature == Owner.Creature && Live != null ? Live.Blocked(amount, cardSource) : Task.CompletedTask;

    internal void Changed()
    {
        Owner.GetRelic<HotaruIridescence>()?.SetLayers(Run.Rainbow);
        InvokeDisplayAmountChanged();
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        int amount = room.RoomType switch { RoomType.Monster => 1, RoomType.Elite => 2, RoomType.Boss => 4, _ => 0 };
        if (Run.Wear(HostSession.ForRoom(Owner, room).Identifier, amount))
        {
            Owner.GetRelic<DeflectorProtection>()?.ChangeMaximum(Run.Rainbow >= 3 ? amount : -amount);
            if (Run.Level(Gun.Absolution) >= 5 && Owner.GetRelic<Overclock>() is { } clock)
                clock.Budget = clock.Budget.Restore(1);
        }
        Live = null;
        wing = new Wing();
        return Task.CompletedTask;
    }

    public override Task AfterRestSiteHeal(Player player, bool isMimicked)
    {
        if (Owner == player && !isMimicked) Run.Shift(10);
        return Task.CompletedTask;
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player) =>
        player == Owner && Live != null ? Live.Start(context) : Task.CompletedTask;

    public override Task BeforeSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        Live != null && side == Owner.Creature.Side && participants.Contains(Owner.Creature)
            ? Live.Finish(context) : Task.CompletedTask;

    public override bool TryModifyEnergyCostInCombatLate(CardModel card, decimal amount, out decimal modifiedAmount)
    {
        modifiedAmount = Live != null && card.Owner == Owner && amount > 0 && !card.EnergyCost.CostsX
            ? Live.Cost(card, amount) : amount;
        return amount != modifiedAmount;
    }

    public override Task AfterPowerAmountChanged(PlayerChoiceContext context, PowerModel power, decimal amount,
        Creature? applier, CardModel? source) => Live?.Changed(context, power, amount) ?? Task.CompletedTask;

    public override Task BeforeDamageReceived(PlayerChoiceContext context, Creature target, decimal amount,
        ValueProp props, Creature? dealer, CardModel? source) =>
        Live != null && target == Owner.Creature && props.IsPoweredAttack() && amount > 0
            ? Live.BeforeHit(context, dealer) : Task.CompletedTask;

    public override Task AfterDamageReceived(PlayerChoiceContext context, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? source) =>
        Live != null && target == Owner.Creature && props.IsPoweredAttack()
            ? Live.AfterHit(context, dealer, result) : Task.CompletedTask;
}
