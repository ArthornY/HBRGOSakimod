using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    [SavedProperty] public int MemoryGardenInitialDeckSize { get; protected set; }
    [SavedProperty] public int MemoryGardenDeckHighWater { get; protected set; }
    [SavedProperty] public int MemoryGardenDeckUpgradeTier { get; protected set; }
    [SavedProperty] public string MemoryGardenUpgradeRewardedRooms { get; protected set; } = "";
    [SavedProperty] public string MemoryGardenMetCharacters { get; protected set; } = "";
    [SavedProperty] public string MemoryGardenRepeatRewardClaims { get; protected set; } = "";
    [SavedProperty] public int MemoryGardenObtainedCardMask { get; protected set; }
    [SavedProperty] public string MemoryGardenRestStoryReadyAt { get; protected set; } = "";
    [SavedProperty] public bool MemoryGardenRestStorySeen { get; protected set; }
    [SavedProperty] public string MemoryGardenSharedUpgrades { get; protected set; } = "";
    [SavedProperty] public string MemoryGardenDampenRestores { get; protected set; } = "";

    internal void CopyFrom(ElectronicSoldierManual31O source)
    {
        ThirtyACollectionUpgradeClaims = source.ThirtyACollectionUpgradeClaims;
        ThirtyACollectionUpgradeTier = source.ThirtyACollectionUpgradeTier;
        MemoryGardenUpgradePoints = source.MemoryGardenUpgradePoints;
        MemoryGardenSixSenseUpgradeTier = source.MemoryGardenSixSenseUpgradeTier;
        MemoryGardenInitialDeckSize = source.MemoryGardenInitialDeckSize;
        MemoryGardenDeckUpgradeTier = source.MemoryGardenDeckUpgradeTier;
        MemoryGardenDeckHighWater = source.MemoryGardenDeckHighWater;
        MemoryGardenUpgradeRewardedRooms = source.MemoryGardenUpgradeRewardedRooms;
        GardenRemovedCards = source.GardenRemovedCards;
        StoryHistory = source.StoryHistory;
        StoryPoints = source.StoryPoints;
        MemoryGardenMetCharacters = source.MemoryGardenMetCharacters;
        MemoryGardenRepeatRewardClaims = source.MemoryGardenRepeatRewardClaims;
        MemoryGardenObtainedCardMask = source.MemoryGardenObtainedCardMask;
        MemoryGardenRestStoryReadyAt = source.MemoryGardenRestStoryReadyAt;
        MemoryGardenRestStorySeen = source.MemoryGardenRestStorySeen;
        MemoryGardenSharedUpgrades = source.MemoryGardenSharedUpgrades;
        MemoryGardenDampenRestores = source.MemoryGardenDampenRestores;
        HbrFateDiceData = source.HbrFateDiceData;
        // Ketsu.UpgradeFrom converts the sense pool and advances the allocation revision once.
    }

    private void CreditGarden(AbstractRoom? room = null)
    {
        if (MemoryGardenInitialDeckSize == 0)
        {
            MemoryGardenInitialDeckSize = Owner.Character.StartingDeck.Count();
        }
        var balance = new GardenProgress(MemoryGardenUpgradePoints, MemoryGardenInitialDeckSize,
            MemoryGardenDeckHighWater, MemoryGardenDeckUpgradeTier, MemoryGardenUpgradeRewardedRooms)
            .ObserveDeck(Owner.Deck.Cards.Count);
        if (room != null)
        {
            int points = room.RoomType switch { RoomType.RestSite or RoomType.Elite => 1, RoomType.Boss => 2, _ => 0 };
            balance = balance.Visit(HostSession.ForRoom(Owner, room).Identifier, points);
        }
        MemoryGardenUpgradePoints = balance.Balance;
        MemoryGardenDeckHighWater = balance.HighWater;
        MemoryGardenDeckUpgradeTier = balance.PaidTier;
        MemoryGardenUpgradeRewardedRooms = balance.Rooms;
    }

    public override Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (card.IsMutable && card.Owner == Owner && (oldPileType == PileType.Deck || card.Pile?.Type == PileType.Deck))
        {
            CreditGarden();
            return GardenContent.DeckChanged(this, card);
        }
        return Task.CompletedTask;
    }

    public override Task AfterRoomEntered(AbstractRoom room)
    {
        CreditGarden(room is RestSiteRoom ? room : null);
        if (room is MerchantRoom && Owner.GetRelic<LordsParasol>() != null)
        {
            var previous = Fate;
            var next = HostSession.ForRoom(Owner, room).Steal(previous, true);
            if (next != previous)
            {
                Fate = next;
                Flash();
            }
        }
        return Task.CompletedTask;
    }
}
