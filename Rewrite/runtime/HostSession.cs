using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Runs;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;

namespace HBRGOSakiMod.Runtime;

public sealed record HostCard(string Key, int Upgrade, bool Copy, Definition? Rule)
{
    public static HostCard Read(CardModel card)
    {
        string key = card.Id.Entry;
        return new(key, card.CurrentUpgradeLevel, card.IsDupe,
            Deck.ByKey.TryGetValue(key, out var rule) ? rule : null);
    }
}

public sealed record HostSession(ulong Owner, string Character, int Act, int Floor, int Gold, int Health, int MaxHealth,
    int Block, int Energy, int Round, ImmutableArray<string> Relics,
    ImmutableDictionary<PileType, ImmutableArray<HostCard>> Piles)
{
    public Loadout? Loadout => Roster.All.FirstOrDefault(entry => entry.Id == Character
        || "HBRGO_SAKI_MOD_CHARACTER_" + entry.Id == Character);

    // Preserve draw order and duplicate cards. Snapshots do not keep a mutable model or a combat alive.
    public static HostSession Read(Player player)
    {
        var combat = player.PlayerCombatState;
        var piles = ImmutableDictionary.CreateBuilder<PileType, ImmutableArray<HostCard>>();
        piles[PileType.Deck] = [.. player.Deck.Cards.Select(HostCard.Read)];
        if (combat != null)
            foreach (var pile in combat.AllPiles)
                piles[pile.Type] = [.. pile.Cards.Select(HostCard.Read)];

        var body = player.Creature;
        return new(player.NetId, player.Character.Id.Entry, player.RunState.CurrentActIndex + 1,
            player.RunState.TotalFloor, player.Gold, body.CurrentHp, body.MaxHp, body.Block,
            combat?.Energy ?? 0, body.CombatState?.RoundNumber ?? 0,
            [.. player.Relics.Select(relic => relic.Id.Entry)], piles.ToImmutable());
    }

    // A physical room's visit number can change between entering and taking a reward.
    // Cache only its key. The seed always belongs to the player viewing the room.
    private static readonly ConditionalWeakTable<AbstractRoom, string> Keys = new();

    internal static FateRoom ForRoom(Player owner, AbstractRoom room)
    {
        var run = owner.RunState;
        var key = Keys.GetValue(room, current => FateRoom.Key(run.CurrentActIndex,
            run.CurrentMapCoord is { } tile ? (tile.col, tile.row) : null,
            run.CurrentMapPointHistoryEntry?.Rooms.Count ?? 1, current.RoomType.ToString(), current.ModelId?.ToString()));
        return new FateRoom(owner.PlayerRng.Seed, key);
    }

    public static FateRoom? CurrentRoom(Player owner) =>
        owner.RunState.CurrentRoom is { } room ? ForRoom(owner, room) : null;

    internal static FateChange PreviewRequest(Player owner, FateRun state, FateRequest request)
    {
        var room = owner.RunState.CurrentRoom;
        if (room == null || CombatManager.Instance?.IsInProgress == true) return new(state);
        var current = ForRoom(owner, room);
        FragmentReward? reward = null;
        if (request.Operation == FateOperation.Claim && room is CombatRoom { RoomType: RoomType.Boss or RoomType.Elite })
            reward = current.Rewards(state, room.RoomType == RoomType.Boss);
        return request.Apply(state, false, reward, room is MerchantRoom ? current : null, owner.Gold);
    }

    // A validated request updates the save before gold hooks can enqueue another purchase.
    internal static async Task<bool> ApplyRequest(ElectronicSoldierManual31O manual, FateRequest request)
    {
        var state = manual.Fate;
        var change = PreviewRequest(manual.Owner, state, request);
        if (ReferenceEquals(change.State, state)) return false;
        manual.Fate = change.State;
        if (change.GoldSpent > 0)
        {
            int before = manual.Owner.Gold;
            try { await PlayerCmd.LoseGold(change.GoldSpent, manual.Owner, GoldLossType.Spent); }
            catch
            {
                if (manual.Owner.Gold == before && manual.HbrFateDiceData == change.State.Save()) manual.Fate = state;
                throw;
            }
        }
        return true;
    }
}
