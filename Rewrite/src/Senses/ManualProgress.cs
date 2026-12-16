using System.Text.Json;

namespace HBRGOSakiMod.Senses;

/// <summary>Only a complete six-value delta can be committed. The run checks both the
/// balance and the revision again when the action reaches the front of the queue.</summary>
public static class AllocationMessage
{
    public const string Key = "allocate_six_sense_points";
    private sealed record Wire(int? Revision, int[]? Increases);

    public static byte[] Encode(Allocation draft) =>
        JsonSerializer.SerializeToUtf8Bytes(new Wire(draft.Revision,
            [.. SenseRun.Order.Select(id => draft.Delta[id])]));

    public static Allocation? Decode(ReadOnlySpan<byte> message)
    {
        Wire? values;
        try { values = JsonSerializer.Deserialize<Wire>(message); }
        catch (JsonException) { return null; }
        if (values?.Increases is not { Length: 6 } delta || values.Revision is not >= 0 or int.MaxValue ||
            delta.Any(n => n is < 0 or > SenseRun.Cap) || delta.All(n => n == 0)) return null;
        return new Allocation(values.Revision.Value, new(delta[0], delta[1], delta[2], delta[3], delta[4], delta[5]));
    }
}

/// <summary>A room can grant points once. A removed card does not reset deck growth.
/// The current unspent balance is separate from the highest tier ever rewarded.</summary>
public readonly record struct GardenProgress(int Balance, int InitialSize, int HighWater, int PaidTier, string Rooms)
{
    public GardenProgress ObserveDeck(int size)
    {
        int peak = Math.Max(Math.Max(0, InitialSize), Math.Max(size, HighWater));
        int tier = Math.Max(PaidTier, (peak - Math.Max(0, InitialSize)) / 3);
        return this with { HighWater = peak, PaidTier = tier, Balance = Add((long)tier - PaidTier) };
    }

    public GardenProgress Visit(string key, int points)
    {
        if (points <= 0 || string.IsNullOrWhiteSpace(key) || key.Contains('\n')) return this;
        var rooms = new SortedSet<string>((Rooms ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.Ordinal);
        return rooms.Add(key) ? this with { Rooms = string.Join('\n', rooms), Balance = Add(points) } : this;
    }

    private int Add(long points) => (int)Math.Clamp(Balance + points, 0, int.MaxValue);
}
