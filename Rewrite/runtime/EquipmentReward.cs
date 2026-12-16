using System.Text.Json;
using BaseLib.Patches.Content;
using HBRGOSakiMod.Equipment;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Combat.Rewards;

namespace HBRGOSakiMod.Runtime;

public sealed class EquipmentReward(Player player, GearRequest? ticket) : ModCustomReward(player)
{
    [CustomEnum(null)] public static RewardType HbrEquipment;
    public override RewardType ModRewardType => HbrEquipment;
    public override int RewardsSetIndex => 7;

    private Parcel? Prize()
    {
        if (ticket is not { Action: GearAction.Claim } || Player.RunState.CurrentRoom is not CombatRoom combat)
            return null;
        var drop = EquipmentContent.Battle(Player,combat);
        if (drop.Receipt(ticket.Index) != ticket.Key || ticket.Index is < 0 or > 4) return null;
        var parcels = GearRequest.Rewards(drop);
        return ticket.Index < parcels.Length ? parcels[ticket.Index] : null;
    }
    public override bool IsPopulated => Prize() != null;
    protected override string RewardIconPath => "res://images/ui/hbr_equipment/icons/" +
        (Prize()?.Item?.Gear.Icon ?? "ThumbnailPlusReleaseMaterial.png");
    public override LocString Description
    {
        get
        {
            var title = new LocString("relics","HBR_EQUIPMENT_REWARD.description");
            var parcel = Prize();
            string text = parcel?.Item is { } item ? $"★{item.Gear.Stars} {item.Gear.Name} +{item.Grade}" :
                $"青绿琥珀之露 ×{parcel?.Openers ?? 0}" + (parcel?.Stones > 0 ? $"    阳石之露 ×{parcel?.Stones}" : "");
            title.Add("Name",text);
            return title;
        }
    }

    internal static bool Add(Player player, CombatRoom combat, List<Reward> rewards, Loadout bag)
    {
        if (rewards.Any(r => r is EquipmentReward)) return false;
        var drop = EquipmentContent.Battle(player,combat);
        int count = GearRequest.Rewards(drop).Length;
        bool added = false;
        for (int index = 0; index < count; index++)
        {
            string receipt = drop.Receipt(index);
            if (bag.Receipts.Contains(receipt)) continue;
            rewards.Add(new EquipmentReward(player,new(GearAction.Claim,bag.Revision,Index:index,Key:receipt)));
            added = true;
        }
        return added;
    }
    public override void Populate() { }
    public override void MarkContentAsSeen() { }
    protected override Task<bool> OnSelect() => Task.FromResult(ticket != null &&
        (!ManualActions.Writable(Player) || EquipmentContent.Send(Player,ticket)));
    public override string ToModRewardJson() => JsonSerializer.Serialize(ticket);
    internal static Reward Restore(SerializableReward save, Player owner, string? json) =>
        new EquipmentReward(owner,GearRequest.Decode(System.Text.Encoding.UTF8.GetBytes(json ?? "")));
}
