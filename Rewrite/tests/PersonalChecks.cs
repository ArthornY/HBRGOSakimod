using System.Text.Json;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Shared;

namespace HBRGOSakiMod.Tests;

internal static class PersonalChecks
{
    private static void Require(bool ok, string rule)
    {
        if (!ok) throw new InvalidOperationException("Personal turn: " + rule);
    }

    public static void Run()
    {
        var turns = new PersonalQueue("floor4");
        turns.Grant(11, 0);
        Require(!turns.Busy, "empty batch");
        turns.Grant(11, 2);
        turns.Grant(22, 1);
        var first = turns.Next!;
        var network = JsonSerializer.Deserialize<PersonalOrder>(JsonSerializer.SerializeToUtf8Bytes(first))!;
        Require(network == first && !turns.Begin(22, network) && !turns.Begin(11, first with { Room = "floor3" })
            && !turns.Begin(11, first with { Ordinal = 1 }), "sender, room and order");
        Require(turns.Begin(11, network) && !turns.Begin(11, network) && turns.Next == null, "single entry");
        Require(!turns.EndVote(22) && turns.EndVote(11) && !turns.StartFlush(11, first), "end during draw");
        Require(turns.Drawn(first) && turns.Ending && !turns.Drawn(first), "remember end vote");
        Require(!turns.StartFlush(22, first) && turns.StartFlush(11, first) && !turns.StartFlush(11, first),
            "exactly one flush");
        turns.Grant(33, 1);
        Require(turns.Release(first) && !turns.Release(first) && !turns.Ending &&
            turns.Next == first with { Ordinal = 1 }, "resume batch after nested grant");
        var second = turns.Next!;
        Require(!turns.Begin(11, first) && turns.Begin(11, second) && turns.Drawn(second) &&
            !turns.StartFlush(11, second) && !turns.Release(first), "late messages");
        Require(turns.Release(second), "death releases active seat");
        turns.SkipUnavailable(id => id != 22);
        Require(turns.Next?.Owner == 33, "dead player skipped");
        turns.SkipUnavailable(_ => false);
        Require(!turns.Busy, "ordinary end resumes");

        // Seed each client identically. Deliver acknowledgements twice, including
        // one after a later player's turn. Neither client may change the order.
        for (int size = 1; size <= 4; size++)
        {
            var peers = Enumerable.Range(0, size).Select(_ => new PersonalQueue("room")).ToArray();
            foreach (var peer in peers)
                for (int i = 0; i < size; i++) peer.Grant((ulong)i, i + 1);
            int count = 0;
            while (peers[0].Next is { } action)
            {
                foreach (var peer in peers)
                {
                    Require(peer.Next == action && peer.Begin(action.Owner, action), "peer agreement");
                    Require(peer.Drawn(action) && peer.EndVote(action.Owner) && peer.StartFlush(action.Owner, action)
                        && peer.Release(action) && !peer.Begin(action.Owner, action), "repeated packet");
                }
                ++count;
            }
            Require(count == size * (size + 1) / 2 && peers.All(p => !p.Busy), "award count");
        }

        Require(SharedRules.SongAmount(0, 2) == 3 && SharedRules.SongAmount(0, 0) == 1 &&
            SharedRules.SongAmount(1, 2) == 1 && SharedRules.SongAmount(5, 2) == 5, "song fallback");
        foreach (Member member in Enum.GetValues<Member>())
        for (int level = 0; level <= 7; level++)
        {
            int draws = 0;
            var result = SharedRules.MemoryEffects(member, level, n =>
            {
                Require(n > 1, "forced draw consumed RNG");
                ++draws;
                return n - 1;
            });
            Require(result.SequenceEqual(Album.Normalize(member, result)) &&
                result.Length == Math.Min(level, Gallery.Get(member).Limit) && draws <= level,
                $"With Me {member} +{level}");
        }
    }
}
