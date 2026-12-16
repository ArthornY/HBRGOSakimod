using BaseLib.Patches.Content;
using HBRGOSakiMod.Fate;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Combat.Rewards;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    public override bool TryModifyRewardsLate(Player player, List<Reward> rewards, AbstractRoom? room)
    {
        if (player != Owner || room is not CombatRoom combat) return false;
        bool gear = EquipmentReward.Add(player,combat,rewards,Inventory);
        if (!Senses.Settled) Senses = Senses.Win(Outcome(combat), NextReward, this is Ketsu);
        if (room.RoomType is not (RoomType.Elite or RoomType.Boss) ||
            rewards.Any(item => item is ManualFragmentReward ||
                item is LinkedRewardSet linked && linked.Rewards.Any(child => child is ManualFragmentReward)))
            return gear;

        var inventory = Fate;
        var offer = HostSession.ForRoom(player, room).Rewards(inventory, room.RoomType == RoomType.Boss);
        if (offer.State != inventory) Fate = offer.State;
        if (offer.Choices.IsEmpty) return gear;
        var group = offer.Choices.Select(id => (Reward)new ManualFragmentReward(player,
            new FragmentTicket(offer.Receipt, id.Info().Key))).ToList();
        rewards.Add(group.Count == 1 ? group[0] : new LinkedRewardSet(group, player));
        return true;
    }
}

public sealed class ManualFragmentReward(Player owner, FragmentTicket? ticket) : ModCustomReward(owner)
{
    [CustomEnum(null)] public static RewardType HbrFateFragment;
    public override RewardType ModRewardType => HbrFateFragment;
    public override int RewardsSetIndex => 6;
    internal const string FragmentIconPath = "res://images/ui/hbr_fate_dice/fate_fragment.png";
    protected override string RewardIconPath => FragmentIconPath;
    public override bool IsPopulated => ticket?.Request() != null && ManualActions.Find(Player) != null;
    public override LocString Description
    {
        get
        {
            var words = new LocString("relics", "HBR_FATE_FRAGMENT_REWARD.description");
            var entry = Fragments.Parse(ticket?.Fragment)?.Info();
            words.Add("Name", entry?.Name ?? "");
            words.Add("Category", entry?.Badge.Label ?? "");
            words.Add("Effect", entry?.Effect ?? "");
            return words;
        }
    }

    public override void Populate() { }
    public override void MarkContentAsSeen() { }

    protected override Task<bool> OnSelect() => Task.FromResult(ticket?.Request() is { } request
        && ManualActions.Claim(Player, request));
    public override string ToModRewardJson() => ticket?.Save() ?? "";
    internal static Reward Restore(SerializableReward save, Player owner, string? json) =>
        new ManualFragmentReward(owner, FragmentTicket.Load(json));
}
