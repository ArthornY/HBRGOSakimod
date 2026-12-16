namespace HBRGOSakiMod.Overdrive;

public enum Victory { Normal, Elite, Boss }
public enum CardKind { Other, Attack, Skill, Power }

/// <summary>One budget per party. Act numbers start at one.</summary>
public readonly record struct PartyBudget
{
    public int Remaining { get; }
    public int ActsCredited { get; }

    public PartyBudget(int remaining, int actsCredited)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(actsCredited);
        Remaining = Math.Clamp(remaining, 0, 9);
        ActsCredited = actsCredited;
    }

    public PartyBudget EnterAct(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        if (number <= ActsCredited) return this;
        long earned = 2L * (number - ActsCredited) + (ActsCredited == 0 ? 1 : 0);
        return new((int)Math.Min(9, Remaining + earned), number);
    }

    public PartyBudget Win(Victory room) => Restore(room switch
    {
        Victory.Elite => 1, Victory.Boss => 3, _ => 0
    });

    public PartyBudget Restore(int levels) =>
        new(Remaining + Math.Clamp(levels, 0, 9), ActsCredited);

    internal PartyBudget Spend(int levels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(levels);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(levels, Remaining);
        return new(Remaining - levels, ActsCredited);
    }
}

public readonly record struct TurnBonus(int Energy, int Draw, decimal DamageFactor)
{
    public static TurnBonus ShadowDance => new(2, 3, 1);
    public long EnergyFor(int modeBonus) => (long)Energy + modeBonus;
}

/// <summary>Per-player gauge. A paid turn reserves levels until it ends, so hits
/// during the turn can recover charge even when the gauge started full.</summary>
public readonly record struct Meter
{
    public int Unit { get; }
    public decimal Charge { get; }
    public int Active { get; }
    public int Reserved { get; }
    public int Level => Unit == 0 ? 0 : Math.Min(3, (int)(Charge / Unit));
    public TurnBonus Bonus => BonusFor(Active);
    public static TurnBonus BonusFor(int level) => level switch
    {
        1 => new(2, 3, 1.1m), 2 => new(2, 5, 1.2m), 3 => new(3, 8, 1.5m),
        _ => new(0, 0, 1)
    };

    public Meter(int players) : this(checked(100 * Math.Max(1, players)), 0, 0, 0) { }

    private Meter(int unit, decimal charge, int active, int reserved)
    {
        Unit = unit;
        Charge = charge;
        Active = active;
        Reserved = reserved;
    }

    private Meter Adjust(decimal delta)
    {
        decimal next = Math.Clamp(Charge + delta, 0, (3m + Active) * Unit);
        return new(Unit, decimal.Round(next, 2, MidpointRounding.AwayFromZero), Active, Reserved);
    }

    public Meter ChangeProgress(decimal percent) => Adjust(Unit * percent / 100);
    public Meter Credit(decimal raw) => raw > 0 ? Adjust(raw) : this;
    public static decimal CardCharge(CardKind kind, decimal multiplier = 1) => multiplier * (kind switch
    {
        CardKind.Attack => 2, CardKind.Skill => 5, CardKind.Power => 10, _ => 0
    });

    // Beginning a turn is atomic. The caller publishes both new values only
    // after the host accepts the turn, so a refused request costs nothing.
    public (Meter Meter, PartyBudget Budget)? Begin(PartyBudget budget, int level, bool reward = false)
    {
        if (Unit == 0 || Active != 0 || level is < 1 or > 3) return null;
        int cost = reward ? 0 : level;
        if (cost > budget.Remaining || cost > Level) return null;
        return (new(Unit, Charge, level, cost), budget.Spend(cost));
    }

    public Meter Promote(int level) => Active == 0 ? this :
        new(Unit, Charge, Math.Clamp(level, Active, 3), Reserved);

    public Meter Finish() => Active == 0 ? this :
        new(Unit, Math.Max(0, Charge - (decimal)Reserved * Unit), 0, 0);

    public Meter Reset() => new(Unit, 0, 0, 0);
}

/// <summary>A hit can generate several callbacks for block, DP and HP. Credit
/// its settled total just once per relic, including across nested attacks.</summary>
public sealed class ChargeLedger
{
    private readonly Dictionary<long, decimal> pending = [];
    private readonly HashSet<long> counted = [];

    public void StartCard(long playId, CardKind kind, decimal multiplier = 1) =>
        pending.TryAdd(playId, Meter.CardCharge(kind, multiplier));

    public decimal EndCard(long playId, bool resolved = true) =>
        pending.Remove(playId, out var amount) && resolved ? amount : 0;

    public decimal Hit(long hitId, decimal settled, decimal cardFactor = 1, decimal equipmentFactor = 1)
    {
        if (settled <= 0 || !counted.Add(hitId)) return 0;
        return settled * cardFactor * equipmentFactor;
    }

    public void Clear()
    {
        pending.Clear();
        counted.Clear();
    }
}
