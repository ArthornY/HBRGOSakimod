using System.Collections.Immutable;

namespace HBRGOSakiMod.Fate;

public readonly record struct ShopItem(Fragment Id, int Price, bool Sold);
public sealed record FragmentReward(FateRun State, string Receipt, ImmutableArray<Fragment> Choices);

/// <summary>One deterministic set of offers per room. Does not advance the shared combat RNG.</summary>
public sealed class FateRoom(ulong playerSeed, string roomKey)
{
    public string Identifier => roomKey;

    public static string Key(int act, (int Col, int Row)? position, int visit, string roomType, string? model)
    {
        var tile = position is { } xy ? FormattableString.Invariant($"{xy.Col}:{xy.Row}") : "none";
        return FormattableString.Invariant($"{act}:{tile}:{(roomType == "RestSite" ? 0 : Math.Max(1, visit))}:{roomType}:{model}");
    }

    public FragmentReward Rewards(FateRun run, bool boss)
    {
        string receipt = $"fate:{roomKey}";
        if (string.IsNullOrEmpty(roomKey) || run.Claimed.Contains(receipt))
            return new(run, receipt, []);

        // Elites mix common and uncommon first. Bosses exhaust each rarity from rare down.
        int Priority(FragmentInfo entry) => boss ? -(int)entry.Rarity : entry.Rarity == Rarity.Rare ? 1 : 0;
        var random = new RoomRandom(playerSeed, receipt);
        var tiers = Fragments.Catalog.Where(f => !run.Owns(f.Id)).GroupBy(Priority).OrderBy(t => t.Key);
        var picks = tiers.SelectMany(random.Shuffle).Take(3).Select(f => f.Id);
        return new(run.Record(receipt), receipt, [.. picks]);
    }

    private string Bill(Fragment id) => $"shop:{roomKey}:{id.Info().Key}";

    public ImmutableArray<ShopItem> Stock(FateRun run)
    {
        if (string.IsNullOrEmpty(roomKey)) return [];
        var random = new RoomRandom(playerSeed, $"shop:{roomKey}");
        int size = 1 + random.Index(2);
        return [.. random.Shuffle(Fragments.Catalog)
            .Select(f => new ShopItem(f.Id, f.Price, run.Receipts.Contains(Bill(f.Id))))
            .Where(item => item.Sold || !run.Owns(item.Id))
            .Take(size)];
    }

    public FateChange Buy(FateRun run, string requestedRoom, Fragment id, int gold)
    {
        if (requestedRoom == roomKey && !run.Owns(id))
        {
            foreach (var item in Stock(run))
                if (item.Id == id && !item.Sold && gold >= item.Price)
                    return new(run.Acquire(id).Record(Bill(id)), item.Price);
        }
        return new(run, 0);
    }

    public FateRun Steal(FateRun run, bool hasLordsParasol)
    {
        if (!hasLordsParasol) return run;
        foreach (var item in Stock(run))
            if (!item.Sold && !run.Owns(item.Id))
                run = run.Acquire(item.Id).Record(Bill(item.Id));
        return run;
    }

    // Replays require the original UTF-16 key fold and SplitMix64 stream. Removing by index
    // preserves the order of the remaining entries, unlike swapping with the last item.
    private sealed class RoomRandom
    {
        private const ulong Step = 0x9E3779B97F4A7C15;
        private const ulong Tag = 0x46415445;
        private ulong position;

        public RoomRandom(ulong seed, string key)
        {
            ulong folded = 1469598103934665603;
            foreach (char unit in key)
                folded = unchecked((folded ^ unit) * 1099511628211UL);
            position = unchecked(seed * Step + Tag) ^ Tag ^ folded;
        }

        public int Index(int count)
        {
            unchecked
            {
                position += Step;
                ulong value = (position ^ (position >> 30)) * 0xBF58476D1CE4E5B9;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
                return (int)((value ^ (value >> 31)) % (ulong)count);
            }
        }

        public IEnumerable<FragmentInfo> Shuffle(IEnumerable<FragmentInfo> source)
        {
            var pool = source.ToList();
            while (pool.Count != 0)
            {
                int slot = Index(pool.Count);
                yield return pool[slot];
                pool.RemoveAt(slot);
            }
        }
    }
}
