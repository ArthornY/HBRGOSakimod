namespace HBRGOSakiMod.Combat;

public enum CombatantKind { Player, Enemy, Phantom }
public enum EncounterTier { Normal, Elite, Boss }
public readonly record struct DpRecovery(Combatant After, decimal Restored, decimal Overflow);

/// <summary>Immutable combat resources. Run state can carry the player's HP
/// and DP forward without also retaining temporary block or enemy effects.</summary>
public sealed partial record Combatant
{
    public const decimal StatLimit = 18_446_744_073_709_551_616m;
    public CombatantKind Kind { get; }
    public EncounterTier Tier { get; }
    public decimal MaxHp { get; private init; }
    public decimal Hp { get; private init; }
    public decimal MaxDp { get; private init; }
    public decimal Dp { get; private init; }
    public decimal Block { get; private init; }
    public bool IsAlive => Hp > 0;
    public bool IsDpBroken => Dp == 0 && MaxDp > 0;
    public decimal DpCeilingPercent { get; private init; } = 100;
    private decimal DpLimit => Kind == CombatantKind.Player ? int.MaxValue : StatLimit;

    private Combatant(CombatantKind kind, decimal hp, decimal dp, EncounterTier tier = EncounterTier.Normal)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(hp, 1m);
        Kind = kind;
        Tier = tier;
        MaxHp = Hp = Numbers.Whole(hp);
        MaxDp = Dp = Numbers.Whole(dp, DpLimit);
        DestructionLimit = tier == EncounterTier.Normal ? 150 : 300;
    }

    public static Combatant Player(decimal maxHp, decimal? maxDp = null) =>
        new(CombatantKind.Player, maxHp, maxDp ?? Numbers.Whole(maxHp) * 2);

    public static Combatant Enemy(decimal maxHp, decimal maxDp, EncounterTier tier = EncounterTier.Normal) =>
        new(CombatantKind.Enemy, maxHp, maxDp, tier);

    public static Combatant Phantom(decimal maxHp, decimal extraDp = 0) =>
        new(CombatantKind.Phantom, maxHp, Numbers.Add(Math.Max(1, decimal.Floor(Numbers.Whole(maxHp) / 5)), extraDp));

    /// <summary>Load current values, e.g. at battle entry. An existing overcharge
    /// is retained only if the caller also supplies its saved ceiling.</summary>
    public Combatant WithResources(decimal hp, decimal dp, decimal block = 0, decimal dpCeilingPercent = 100)
    {
        decimal ceiling = dpCeilingPercent > 100 ? OverchargeLimit(dpCeilingPercent) : 100;
        decimal current = Numbers.Whole(dp, DpCeiling(ceiling));
        return this with
        {
            Hp = Numbers.Whole(hp, MaxHp), Dp = current, Block = Numbers.Whole(block),
            DpCeilingPercent = current > MaxDp ? ceiling : 100
        };
    }

    public Combatant GainBlock(decimal amount) => !IsAlive ? this :
        this with { Block = Numbers.Whole(Block + Numbers.Whole(amount)) };

    public Combatant Heal(decimal amount) => !IsAlive ? this :
        this with { Hp = Math.Min(MaxHp, Hp + Numbers.Whole(amount)) };

    /// <summary>Pay a cost without triggering the damage or break callbacks.</summary>
    public Combatant SpendDp(decimal amount) => WithResources(Hp, Dp - Numbers.Whole(amount), Block, DpCeilingPercent);

    public Combatant ChangeMaxDp(decimal delta, bool fillIncrease = true)
    {
        decimal next = Numbers.Whole(Numbers.Add(MaxDp, decimal.Truncate(delta)), DpLimit);
        decimal gain = fillIncrease && Dp > 0 ? Math.Max(0, next - MaxDp) : 0;
        return (this with { MaxDp = next }).WithResources(Hp, Dp + gain, Block, DpCeilingPercent);
    }

    /// <summary>Deflector Protection redirects permanent HP changes one for one
    /// after initialization. Explicit temporary HP changes bypass the conversion.</summary>
    public Combatant ChangeMaxHp(decimal delta, bool temporary = false)
    {
        if (Kind == CombatantKind.Player && !temporary)
            return ChangeMaxDp(Math.Clamp(delta, -999_999_999, 999_999_999));
        decimal next = Math.Max(1, Numbers.Whole(Numbers.Add(MaxHp, decimal.Truncate(delta))));
        return this with { MaxHp = next, Hp = Math.Min(Hp, next) };
    }

    public static decimal DpRecoveryFactor(int disabledStacks) => 1 - Math.Clamp(disabledStacks, 0, 2) * 0.5m;

    private static decimal OverchargeLimit(decimal percent) =>
        Math.Clamp(decimal.Ceiling(percent), 120, int.MaxValue);
    private decimal DpCeiling(decimal percent) => Numbers.Whole(MaxDp * (percent / 100), DpLimit);

    /// <summary>Null means ordinary recovery. An explicit ceiling enables
    /// overcharge to at least 120%. Ordinary recovery never strips excess DP.</summary>
    public DpRecovery RecoverDp(decimal amount, decimal multiplier = 1, decimal? ceilingPercent = null)
    {
        if (!IsAlive || MaxDp == 0 || amount <= 0 || multiplier <= 0 ||
            (Dp == 0 && Kind != CombatantKind.Phantom))
            return new(this, 0, 0);
        decimal requested = Numbers.Whole(Numbers.Multiply(amount, multiplier), DpLimit);
        decimal ceiling = ceilingPercent is {} percent ? OverchargeLimit(percent) : 100;
        decimal gain = Math.Min(requested, Math.Max(0, DpCeiling(ceiling) - Dp));
        var next = WithResources(Hp, Dp + gain, Block, Math.Max(DpCeilingPercent, ceiling));
        return new(next, gain, requested - gain);
    }

    public Combatant ReviveDp(decimal percent = 30, decimal multiplier = 1)
    {
        if (!IsAlive || !IsDpBroken || Kind != CombatantKind.Player || percent <= 0 || multiplier <= 0)
            return this;
        decimal units = Numbers.Whole(Numbers.Multiply(MaxDp, percent / 100), DpLimit);
        return this with { Dp = Numbers.Whole(Numbers.Multiply(units, multiplier), MaxDp) };
    }

    public Combatant Rest(decimal healAmount, decimal dpMultiplier = 1)
    {
        var healed = Heal(healAmount);
        return healed.RecoverDp(Numbers.Multiply(MaxDp, healAmount) / MaxHp, dpMultiplier).After;
    }

    public Combatant AncientRecovery(bool wearyTraveler, decimal dpMultiplier = 1)
    {
        decimal percent = wearyTraveler ? 80 : 100;
        if (IsDpBroken) return ReviveDp(percent, dpMultiplier);
        var healed = Heal((MaxHp - Hp) * percent / 100);
        return healed.RecoverDp((MaxDp - Dp) * percent / 100, dpMultiplier).After;
    }
}
