using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Rooms;

namespace HBRGOSakiMod.Runtime;

internal static partial class GardenContent
{
    private static string VisitKey(Player owner, StoryEvent story) => Location(owner) + ":" + story.Id.Entry + ":";

    internal static void OpenMemory(Player owner, StoryEvent story)
    {
        if (!story.Book.IsMemory || ManualActions.Find(owner) is not { } manual) return;
        var run = owner.RunState;
        bool repeat = run.MapPointHistory.SelectMany(act => act).Any(point =>
            point != run.CurrentMapPointHistoryEntry && point.Rooms.Any(room =>
                room.RoomType == RoomType.Event && room.ModelId == story.Id));
        if (!repeat) return;
        string snapshot = VisitKey(owner, story) + "@start=";
        if (!manual.VisitEntries.Any(s => s.StartsWith(snapshot, StringComparison.Ordinal)))
            manual.RecordVisit(snapshot + manual.MemoryGardenMetCharacters);
    }

    internal static async Task Revisit(Player owner, StoryEvent story, IEnumerable<string> met)
    {
        if (!story.Book.IsMemory || ManualActions.Find(owner) is not { } manual) return;
        string visit = VisitKey(owner, story), key = visit + "@start=";
        if (manual.VisitEntries.FirstOrDefault(s => s.StartsWith(key, StringComparison.Ordinal)) is not { } snapshot) return;
        var previous = Album.Encounters(snapshot[key.Length..]);
        foreach (var member in previous.Where(m => met.Contains(m.Actor)))
        {
            string receipt = visit + member.Actor;
            if (manual.VisitEntries.Contains(receipt)) continue;
            if (Owned(owner, member.Id) is { } existing)
            {
                if (existing.CanAdvance && !await Upgrade(manual, existing, false)) continue;
            }
            else
            {
                var added = (GardenCard)owner.RunState.CreateCard(Model(member.Id), owner);
                added.ApplyOrder(new Album(manual.MemoryGardenSharedUpgrades).Effects(member.Id));
                await GardenAcquisition.Give(added);
                if (added.Pile?.Type != PileType.Deck)
                {
                    if (added.Pile == null && !added.HasBeenRemovedFromState) added.RemoveFromState();
                    continue;
                }
            }
            manual.RecordVisit(receipt);
        }
    }
}

public partial class ElectronicSoldierManual31O
{
    internal string[] VisitEntries => MemoryGardenRepeatRewardClaims.Split('|', StringSplitOptions.RemoveEmptyEntries);
    internal void RecordVisit(string value) => MemoryGardenRepeatRewardClaims =
        string.Join('|', VisitEntries.Append(value).Distinct(StringComparer.Ordinal));
}
