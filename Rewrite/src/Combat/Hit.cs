namespace HBRGOSakiMod.Combat;

public enum HitKind { Attack, Effect, Reaction, Fixed }
public enum HitRoute { Normal, Unblockable, HpOnly, DpOnly }

/// <summary>One hit, in native damage units. Percentages use 100 for 100%.
/// Multipliers use 1 for unchanged. A multi-hit card resolves a fresh hit
/// against the last result's After state, so the next hit sees any break.</summary>
public sealed record Hit(decimal Units)
{
    public const decimal SingleHitLimit = 2_000_000_000m;
    public const decimal TemporaryBonusLimit = 2_147_483_648m;

    public HitKind Kind { get; init; }
    public HitRoute Route { get; init; }
    public decimal FlatBonus { get; init; }
    public decimal FormMultiplier { get; init; } = 1;
    public decimal ManualPercent { get; init; }
    public decimal AttackPercent { get; init; }
    public decimal TemporaryPercent { get; init; }
    public decimal DefenseDownPercent { get; init; }
    public decimal DpDefenseDownPercent { get; init; }
    public decimal DpMultiplier { get; init; } = 1;
    public decimal HpMultiplier { get; init; } = 1;
    public decimal FinalMultiplier { get; init; } = 1;
    public decimal DamageCap { get; init; } = SingleHitLimit;
    public decimal ExtraDpDamage { get; init; }
    public decimal BreakPower { get; init; } = 1;
    public decimal DestructionGainMultiplier { get; init; } = 1;
    public bool DestructionThroughDp { get; init; }
    public int ExtraBreakTurns { get; init; }

    public static Hit Skill(decimal percent, decimal divisor = 1) => new(SkillPower.Damage(percent, divisor));

    /// <summary>Apply a max-HP based hit limit. For a turn limit supply the
    /// damage already counted against it. Multiple restrictions take the minimum.</summary>
    public Hit WithHealthCap(Combatant target, decimal percent, decimal alreadyTaken = 0)
    {
        decimal allowance = Math.Max(1, Numbers.Whole(Numbers.Multiply(target.MaxHp, percent / 100)));
        decimal remaining = Math.Max(0, allowance - Math.Max(0, alreadyTaken));
        return this with { DamageCap = Math.Min(DamageCap, remaining) };
    }

    /// <summary>Use the host's resolved D100. A successful shield subtracts
    /// percentage points in the attack group, before the defense multiplier.</summary>
    public Hit WithStrongestShield(int stacks, int roll, bool enhanced = false)
    {
        if (Kind != HitKind.Attack || Route is HitRoute.HpOnly or HitRoute.DpOnly) return this;
        decimal threshold = stacks switch { <= 0 => 100, 1 => 67, 2 => 50.5m, 3 => 25.75m, _ => 0 };
        if (stacks <= 0 || roll <= threshold) return this;
        return this with { AttackPercent = Numbers.Add(AttackPercent, enhanced ? -75 : -50) };
    }

    // Weak multiplies the attack independently. Vulnerable joins fragile in
    // the defense group before rounding, including when an enemy still has DP.
    public Hit WithNativeModifiers(decimal flat, decimal weak, decimal vulnerable)
    {
        if (Kind != HitKind.Attack || Route is HitRoute.HpOnly or HitRoute.DpOnly) return this;
        decimal defense = Numbers.Multiply(Math.Max(0, vulnerable - 1m), 100);
        decimal factor = Numbers.Multiply(Math.Max(0, weak), Math.Clamp(vulnerable, 0, 1));
        return this with
        {
            FlatBonus = Numbers.Add(FlatBonus, flat),
            DefenseDownPercent = Numbers.Add(DefenseDownPercent, defense),
            FinalMultiplier = Numbers.Multiply(FinalMultiplier, factor)
        };
    }

    public decimal AttackMultiplier
    {
        get
        {
            decimal baseline = Numbers.Multiply(Math.Max(0, FormMultiplier), Math.Max(0, 1 + ManualPercent / 100));
            decimal temporary = Math.Clamp(baseline - 1, 0, TemporaryBonusLimit / 100)
                + Math.Clamp(TemporaryPercent, 0, TemporaryBonusLimit) / 100;
            return Math.Max(0, Math.Min(1, baseline) + Math.Min(temporary, TemporaryBonusLimit / 100)
                + AttackPercent / 100 + Math.Min(0, TemporaryPercent) / 100);
        }
    }

    /// <summary>Damage before block. Fixed and direct resource hits already
    /// have a resolved amount. Do not multiply their bonuses again.</summary>
    public decimal Preview(Combatant target)
    {
        if (!target.IsAlive) return 0;
        decimal cap = Math.Clamp(DamageCap, 0, SingleHitLimit);
        if (Kind == HitKind.Fixed || Route is HitRoute.HpOnly or HitRoute.DpOnly)
            return Numbers.Whole(Units, cap);

        decimal baseUnits = Math.Max(0, Numbers.Add(Units, FlatBonus));
        decimal conditional = target.Dp > 0 ? DpMultiplier : HpMultiplier;
        decimal defense = 1 + DefenseDownPercent / 100 + (target.Dp > 0 ? DpDefenseDownPercent / 100 : 0);
        decimal value = Numbers.Multiply(baseUnits, Math.Max(0, conditional));
        value = Numbers.Multiply(value, AttackMultiplier);
        value = Numbers.Multiply(value, Math.Max(0, defense));
        value = Numbers.Multiply(value, target.DestructionFactor(DestructionThroughDp));
        return Numbers.Whole(Numbers.Multiply(value, FinalMultiplier), cap);
    }
}

/// <summary>Only actual resource losses count for damage rewards. A hit that
/// spends the last DP can have Damage greater than the total spent.</summary>
public readonly record struct HitResult(Combatant After, decimal Damage, decimal BlockSpent, decimal DpDamage, decimal HpDamage)
{
    public bool BrokeDp => DpDamage > 0 && After.Dp == 0;
    public decimal Settled => BlockSpent + DpDamage + HpDamage;
    public int WeakApplied => BrokeDp ? 1 : 0;
    public int VulnerableApplied => BrokeDp && After.Kind == CombatantKind.Player ? 1 : 0;
    public bool ClearCharge => BrokeDp;
}

public sealed partial record Combatant
{
    public int BreakTurns { get; private init; }
    public decimal DestructionPercent { get; private init; } = 100;
    public decimal DestructionLimit { get; private init; }

    /// <summary>Cap bonuses are added to the total percentage before doubling.</summary>
    public Combatant ConfigureDestruction(decimal extraPoints, bool doubleLimit = false)
    {
        decimal baseline = Tier == EncounterTier.Normal ? 150 : 300;
        decimal limit = Math.Min(int.MaxValue + 99m, (baseline + Numbers.Whole(extraPoints)) * (doubleLimit ? 2 : 1));
        return this with { DestructionLimit = limit, DestructionPercent = Math.Min(DestructionPercent, limit) };
    }

    public Combatant GainDestruction(decimal points) => Kind != CombatantKind.Enemy || points <= 0 ? this :
        this with { DestructionPercent = Math.Min(DestructionLimit, Numbers.Add(DestructionPercent, points)) };

    public Combatant DoubleDestruction() => BreakTurns <= 0 ? this : GainDestruction(DestructionPercent);

    public Combatant ExtendBreak(int turns) => BreakTurns <= 0 || turns <= 0 ? this :
        this with { BreakTurns = (int)Math.Min(int.MaxValue, (long)BreakTurns + turns) };

    public decimal DestructionFactor(bool throughDp = false) => Dp == 0 ? DestructionPercent / 100 :
        throughDp ? 1 + (DestructionPercent - 100) / 200 : 1;

    /// <summary>Called once before the owner's turn, even on a skipped turn.</summary>
    public Combatant TickBreak()
    {
        if (!IsAlive || BreakTurns == 0) return this;
        if (BreakTurns > 1) return this with { BreakTurns = BreakTurns - 1 };
        return this with { BreakTurns = 0, DestructionPercent = 100, Dp = MaxDp };
    }

    public HitResult TakeHit(Hit hit)
    {
        decimal damage = hit.Preview(this);
        decimal blocked = hit.Route == HitRoute.Normal ? Math.Min(Block, damage) : 0;
        decimal incoming = damage - blocked;
        bool usesDp = Dp > 0 && hit.Route != HitRoute.HpOnly &&
            !(hit.Route == HitRoute.Unblockable && Kind == CombatantKind.Phantom);

        // Any active DP layer absorbs the entire remaining hit, including
        // overflow. Extra shell damage is only dealt if the hit reached DP.
        decimal lostDp = 0;
        decimal lostHp = 0;
        if (usesDp && incoming > 0)
        {
            decimal extra = Kind == CombatantKind.Enemy && hit.Route != HitRoute.DpOnly
                ? Numbers.Whole(hit.ExtraDpDamage) : 0;
            lostDp = Math.Min(Dp, incoming + extra);
        }
        else if (hit.Route != HitRoute.DpOnly)
            lostHp = Math.Min(Hp, incoming);
        var next = WithResources(Hp - lostHp, Dp - lostDp, Block - blocked, DpCeilingPercent);

        if (Kind == CombatantKind.Enemy && lostDp > 0 && next.Dp == 0)
        {
            int turns = Tier == EncounterTier.Normal ? 2 : 3;
            next = next with { BreakTurns = (int)Math.Min(int.MaxValue, turns + (long)Math.Max(0, hit.ExtraBreakTurns)) };
        }
        else if (Kind == CombatantKind.Enemy && hit.Kind == HitKind.Attack &&
            hit.Route is HitRoute.Normal or HitRoute.Unblockable)
        {
            // In the 1.4.0.15 rules the *actual* loss of each hit is the
            // basis, without a second division by the number of hits.
            decimal basis = BreakTurns > 0 ? lostHp : hit.DestructionThroughDp ? lostDp : 0;
            decimal points = Numbers.Multiply(basis, Math.Max(0, hit.BreakPower));
            next = next.GainDestruction(Numbers.Multiply(points, hit.DestructionGainMultiplier));
        }
        return new(next, damage, blocked, lostDp, lostHp);
    }
}
