using HBRGOSakiMod.Fate;

namespace HBRGOSakiMod.Senses;

/// <summary>Aggregate reactions while a card is resolving. Nested plays own separate payouts.
/// Charge loss uses the balance after card effects, including any charge gained by the card.</summary>
public readonly record struct SoulPayout(int Criticals, int RegularHearts, int CriticalHearts, FateEffects Fragments)
{
    public SoulPayout Add(RollResult roll) => new(
        Criticals + (roll.Best.Critical ? 1 : 0),
        RegularHearts + roll.RegularHearts,
        CriticalHearts + roll.CriticalHearts,
        Fragments + roll.Fragments);

    public int ChargeAfter(int charge, bool protectedCharge = false)
    {
        if (charge <= 0 || protectedCharge) return charge;
        return charge >> Math.Clamp(Criticals, 0, 31);
    }

    public int HeartsGained(int current, bool clarity = false, int bonusCapacity = 0)
    {
        int factor = clarity ? 2 : 1;
        long free = Math.Max(0L, (7L + bonusCapacity) * factor - current);
        long wanted = ((long)RegularHearts + CriticalHearts) * factor;
        return (int)Math.Clamp(wanted, 0, Math.Min(free, int.MaxValue));
    }

    public SenseRun Credit(SenseRun run) => run.Queue(Criticals);
}

/// <summary>One journal per combat. Record only confirmed plays and cannon results, never previews.</summary>
public sealed class RollHistory
{
    private readonly List<(string Source, RollResult Result)> entries = [];
    public IReadOnlyList<(string Source, RollResult Result)> Entries => entries.AsReadOnly();
    public int Last => entries.Count == 0 ? 0 : Math.Max(0, entries[^1].Result.Best.Score);
    public int Criticals { get; private set; }

    public void Record(string source, RollResult result)
    {
        entries.Add((source, result));
        if (result.Best.Critical) Criticals++;
    }
}

/// <summary>Equal-strength buffs share a duration. Different strengths spend one use in parallel.
/// Spending when the request is reserved prevents recursive plays from reusing the same bonus.</summary>
public sealed class RollPowers
{
    private readonly Dictionary<(bool Dice, int Value), int> uses = [];

    // Inspection must not reserve uses. Equal-strength stacks share one
    // modifier, just as they do when the next roll is eventually reserved.
    public int Percent => (int)Math.Clamp(uses.Keys.Sum(k => k.Dice ? 0L : k.Value), int.MinValue, int.MaxValue);

    public void AddPercent(int amount, int duration) => Add(false, amount, duration);
    public void AddDice(int dice, int duration) => Add(true, Math.Max(0, dice), duration);

    private void Add(bool dice, int value, int duration)
    {
        if (value == 0 || duration < 1) return;
        var key = (dice, value);
        uses[key] = (int)Math.Min(int.MaxValue, (long)uses.GetValueOrDefault(key) + duration);
    }

    public void Double()
    {
        var prior = uses.ToArray();
        uses.Clear();
        foreach (var ((dice, value), count) in prior)
            Add(dice, (int)Math.Clamp(2L * value, int.MinValue, int.MaxValue), count);
    }

    public RollRequest Reserve(RollRequest request)
    {
        int percent = Percent;
        long advantage = request.Advantage;
        foreach (var (key, count) in uses.ToArray())
        {
            if (key.Dice) advantage += key.Value;
            if (count > 1) uses[key] = count - 1;
            else uses.Remove(key);
        }
        var updated = request with { Advantage = (int)Math.Clamp(advantage, 0, int.MaxValue) };
        if (percent == 0) return updated;
        var bonus = new RollModifier("RollBonus", percent,
            Scope: ModifierScope.Counted);
        return updated with { Modifiers = [.. request.Modifiers, bonus] };
    }
}
