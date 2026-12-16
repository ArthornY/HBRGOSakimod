using System.Collections.Immutable;
using System.Text.Json;

namespace HBRGOSakiMod.Fate;

/// <summary>Immutable 31O run state. Rejected actions return the same instance.</summary>
public sealed record FateRun
{
    private FateRun() { }

    public int Version { get; private init; } = 1;
    public int Revision { get; private init; }
    public int Swordheart { get; private init; }
    public int BossesDefeated { get; private init; }
    public int Cracks { get; private init; }
    public ImmutableArray<Fragment> Equipped { get; private init; } = [];
    public ImmutableArray<Fragment> Bag { get; private init; } = [];
    public ImmutableArray<string> Receipts { get; private init; } = [];
    public ImmutableArray<string> Claimed { get; private init; } = [];

    public int Slots => 2 + Math.Min(BossesDefeated, 3);
    public int Capacity => Math.Max(0, Slots - Cracks);
    public int RawPenalty => (int)Math.Clamp(3L * (Cracks - Slots), 0, int.MaxValue);
    public bool Owns(Fragment id) => Equipped.Contains(id) || Bag.Contains(id);

    public static FateRun Start(int bossesBeforeAct = 0) =>
        new() { BossesDefeated = Math.Max(0, bossesBeforeAct) };

    // The persisted relic field is HbrFateDiceData. Keep its wire format independent of gameplay types.
    private sealed record SaveData(int Version, int Revision, int Swordheart, int BossesDefeated,
        int Cracks, string[]? Equipped, string[]? Bag, string[]? Receipts, string[]? Claimed);

    public string Save() => JsonSerializer.Serialize(new SaveData(
        Version, Revision, Swordheart, BossesDefeated, Cracks,
        [.. Equipped.Select(id => id.Info().Key)], [.. Bag.Select(id => id.Info().Key)],
        [.. Receipts], [.. Claimed]));

    public static FateRun Load(string? data, int bossesBeforeAct = 0)
    {
        SaveData? saved = null;
        if (!string.IsNullOrWhiteSpace(data))
        {
            try { saved = JsonSerializer.Deserialize<SaveData>(data); }
            catch (JsonException) { return Start(bossesBeforeAct); }
        }
        if (saved is null) return Start(bossesBeforeAct);

        HashSet<Fragment> seen = [];
        IEnumerable<Fragment> Read(string[]? keys)
        {
            foreach (var key in keys ?? [])
                if (Fragments.Parse(key) is { } id && seen.Add(id))
                    yield return id;
        }

        var restored = new FateRun
        {
            Version = Math.Max(1, saved.Version),
            Revision = saved.Revision,
            Swordheart = Math.Max(0, saved.Swordheart),
            BossesDefeated = Math.Max(0, saved.Version > 0 ? saved.BossesDefeated : bossesBeforeAct),
            Cracks = Math.Max(0, saved.Cracks),
            Equipped = [.. Read(saved.Equipped)],
            Bag = [.. Read(saved.Bag)],
            Receipts = [.. saved.Receipts ?? []],
            Claimed = [.. saved.Claimed ?? []]
        };
        return restored.ReturnOverflow();
    }

    private FateRun ReturnOverflow() => Equipped.Length <= Capacity ? this : this with
    {
        Equipped = Equipped[..Capacity],
        Bag = Bag.AddRange(Equipped[Capacity..])
    };

    public FateRun Acquire(Fragment id)
    {
        if (!Enum.IsDefined(id) || Owns(id)) return this;
        return (this with { Revision = Revision + 1, Equipped = Equipped.Add(id) }).ReturnOverflow();
    }

    public FateRun SetEquipped(Fragment id, bool equip, bool inCombat)
    {
        if (inCombat || !Owns(id) || Equipped.Contains(id) == equip) return this;
        if (equip && Equipped.Length == Capacity) return this;
        return this with
        {
            Revision = Revision + 1,
            Equipped = equip ? Equipped.Add(id) : Equipped.Remove(id),
            Bag = equip ? Bag.Remove(id) : Bag.Add(id)
        };
    }

    public FateRun Crack() =>
        (this with { Cracks = Cracks + 1, Revision = Revision + 1 }).ReturnOverflow();

    public FateRun Repair() =>
        Cracks == 0 ? this : this with { Cracks = Cracks - 1, Revision = Revision + 1 };

    public FateRun FinishCombat(int swordheart, bool bossVictory, int keptMaximum = 7)
    {
        int kept = Math.Clamp(swordheart, 0, Math.Max(0, keptMaximum));
        int victories = bossVictory ? 1 : 0;
        int changes = victories + (kept == Swordheart ? 0 : 1);
        return changes == 0 ? this : this with
        {
            Revision = Revision + changes,
            BossesDefeated = BossesDefeated + victories,
            Swordheart = kept
        };
    }

    // Receipts and claims have separate 64-entry histories; acquiring a fragment also advances revision.
    private static ImmutableArray<string> Append(ImmutableArray<string> history, string key) =>
        history.Length < 64 ? history.Add(key) : history[^63..].Add(key);

    internal FateRun Record(string key) => Receipts.Contains(key) ? this : this with
    {
        Revision = Revision + 1,
        Receipts = Append(Receipts, key)
    };

    public FateRun Claim(string receipt, Fragment id)
    {
        if (!Receipts.Contains(receipt) || Claimed.Contains(receipt) || !Enum.IsDefined(id)) return this;
        var next = Acquire(id);
        return next with { Revision = next.Revision + 1, Claimed = Append(Claimed, receipt) };
    }
}
