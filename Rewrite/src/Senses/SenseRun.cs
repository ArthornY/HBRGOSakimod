using HBRGOSakiMod.Overdrive;

namespace HBRGOSakiMod.Senses;

// Property and ordinal order match the stored allocation and multiplayer payload.
public enum Sense { LeadershipCharm, Talent, Gentleness, MentalStrength, Simplicity, Madness }
public enum AllRounder { None, Basic, Enhanced }

public readonly record struct Levels(
    int LeadershipCharm, int Talent, int Gentleness, int MentalStrength, int Simplicity, int Madness)
{
    public int this[Sense key] => key switch
    {
        Sense.LeadershipCharm => LeadershipCharm,
        Sense.Talent => Talent,
        Sense.Gentleness => Gentleness,
        Sense.MentalStrength => MentalStrength,
        Sense.Simplicity => Simplicity,
        Sense.Madness => Madness,
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };

    public long Sum => (long)LeadershipCharm + Talent + Gentleness + MentalStrength + Simplicity + Madness;

    public Levels Set(Sense key, int value) => key switch
    {
        Sense.LeadershipCharm => this with { LeadershipCharm = value },
        Sense.Talent => this with { Talent = value },
        Sense.Gentleness => this with { Gentleness = value },
        Sense.MentalStrength => this with { MentalStrength = value },
        Sense.Simplicity => this with { Simplicity = value },
        Sense.Madness => this with { Madness = value },
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };

    public decimal Effective(Sense key, AllRounder allRounder, bool smallForm)
    {
        decimal scale = allRounder switch { AllRounder.Basic => 1.5m, AllRounder.Enhanced => 2m, _ => 1m };
        if (smallForm)
            scale *= key switch { Sense.Gentleness => 1.25m, Sense.Madness => 0.75m, _ => 1m };
        return this[key] * scale;
    }
}

/// <summary>Immutable progress for one character. Random draws use the player's reward stream,
/// with an exclusive upper bound. Replace the snapshot only after a successful operation.</summary>
public sealed record SenseRun
{
    public const int Cap = 99;
    internal static readonly IReadOnlyList<Sense> Order = Array.AsReadOnly(Enum.GetValues<Sense>());
    private static readonly (Sense First, Sense Second)[] Pairs =
    [
        (Sense.Madness, Sense.LeadershipCharm),
        (Sense.Simplicity, Sense.MentalStrength),
        (Sense.Talent, Sense.Gentleness)
    ];

    public Levels Levels { get; private init; }
    public int Points { get; private init; }
    public int Revision { get; private init; }
    public bool Started { get; private init; }
    public bool Settled { get; private init; }
    public int Pending { get; private init; }
    public int PendingAll { get; private init; }
    public int MemoryTier => (int)((Levels.Sum + Points) / 60);

    public SenseRun(Levels levels = default, int points = 0, int revision = 0, bool started = false,
        bool settled = false, int pending = 0, int pendingAll = 0)
    {
        foreach (var key in Order) ArgumentOutOfRangeException.ThrowIfNegative(levels[key]);
        Levels = levels;
        Points = Math.Clamp(points, 0, Capacity(levels));
        Revision = Math.Max(0, revision);
        Started = started;
        Settled = settled;
        Pending = Math.Max(0, pending);
        PendingAll = Math.Max(0, pendingAll);
    }

    private static int Capacity(Levels levels) => Order.Sum(key => Math.Max(Cap - levels[key], 0));

    private static int Choose(Func<int, int> next, int size)
    {
        int choice = next(size);
        if ((uint)choice >= size) throw new InvalidOperationException("Reward stream returned an invalid index.");
        return choice;
    }

    private SenseRun Replace(Levels values) =>
        this with { Levels = values, Points = Math.Min(Points, Capacity(values)) };

    public SenseRun Start(Func<int, int> next)
    {
        if (Started) return this;
        var values = Levels;
        foreach (var (first, second) in Pairs)
        {
            int split = Choose(next, 6);
            values = values.Set(first, (int)Math.Min(Cap, (long)values[first] + split))
                           .Set(second, (int)Math.Min(Cap, (long)values[second] + 5 - split));
        }
        return Replace(values) with { Started = true };
    }

    public SenseRun BeginCombat() => this with { Settled = false, Pending = 0, PendingAll = 0 };

    // Attribute-specific drops and critical rewards both become unassigned points.
    public SenseRun Queue(int points = 1, int each = 0) => this with
    {
        Pending = (int)Math.Min(int.MaxValue, (long)Pending + Math.Max(0, points)),
        PendingAll = (int)Math.Min(int.MaxValue, (long)PendingAll + Math.Max(0, each))
    };

    public SenseRun Grant(long amount)
    {
        int room = Capacity(Levels) - Points;
        return this with { Points = Points + (int)Math.Clamp(amount, 0L, room) };
    }

    public SenseRun Win(Victory room, Func<int, int> next, bool ketsu = false)
    {
        if (Settled) return this;
        var values = Levels;
        foreach (var (first, second) in Pairs)
        {
            bool a = values[first] < Cap, b = values[second] < Cap;
            if (!a && !b) continue;
            int pick = Choose(next, a && b ? 2 : 1);
            var key = a && pick == 0 ? first : second;
            values = values.Set(key, values[key] + 1);
        }
        int extra = room switch { Victory.Elite => 1, Victory.Boss => 3, _ => 0 };
        long points = (long)Pending + extra + (ketsu ? 2 : 1);
        if (PendingAll > 0)
            foreach (var key in Order)
                if (values[key] < Cap)
                    values = values.Set(key, (int)Math.Min(Cap, (long)values[key] + PendingAll));

        return Replace(values).Grant(points) with { Pending = 0, PendingAll = 0, Settled = true };
    }

    public SenseRun? Increase(Sense key, bool bypassCap = false)
    {
        int current = Levels[key];
        if (current >= (bypassCap ? int.MaxValue : Cap)) return null;
        return Replace(Levels.Set(key, current + 1));
    }

    public IReadOnlyList<Sense> Offer(IEnumerable<Sense> retained, Action<List<Sense>> shuffle,
        bool ketsu = false, bool bypassCap = false)
    {
        var available = Order.Where(key => bypassCap || Levels[key] < Cap).ToList();
        int count = Math.Min(available.Count, ketsu ? 4 : 3);
        var offer = retained.Where(available.Contains).Distinct().Take(count).ToList();
        if (offer.Count < count)
        {
            available.RemoveAll(offer.Contains);
            shuffle(available);
            offer.AddRange(available.Take(count - offer.Count));
        }
        return offer.AsReadOnly();
    }

    public SenseRun? TryAllocate(int revision, Levels delta)
    {
        if (revision != Revision || revision == int.MaxValue || delta.Sum <= 0 || delta.Sum > Points)
            return null;

        var values = Levels;
        foreach (var key in Order)
        {
            if (delta[key] < 0 || delta[key] > Math.Max(0, Cap - values[key])) return null;
            values = values.Set(key, values[key] + delta[key]);
        }
        return this with { Levels = values, Points = Points - (int)delta.Sum, Revision = Revision + 1 };
    }
}

/// <summary>Preview a manual edit without spending a point. A newer commit invalidates the draft.</summary>
public readonly record struct Allocation(int Revision, Levels Delta = default)
{
    public Allocation Sync(SenseRun run)
    {
        if (run.Revision != Revision) return new(run.Revision);
        int remaining = run.Points;
        var delta = Delta;
        foreach (var key in SenseRun.Order)
        {
            int room = Math.Clamp(SenseRun.Cap - run.Levels[key], 0, remaining);
            int assigned = Math.Clamp(Delta[key], 0, room);
            delta = delta.Set(key, assigned);
            remaining -= assigned;
        }
        return new(Revision, delta);
    }

    public Allocation Adjust(SenseRun run, Sense key, int step)
    {
        var draft = Sync(run);
        int count = draft.Delta[key];
        if (step == 1 && draft.Delta.Sum < run.Points && run.Levels[key] + count < SenseRun.Cap ||
            step == -1 && count > 0)
            return draft with { Delta = draft.Delta.Set(key, count + step) };
        return draft;
    }
}
