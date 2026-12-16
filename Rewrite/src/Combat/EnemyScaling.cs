namespace HBRGOSakiMod.Combat;

/// <summary>Per-run settings for standard enemies. Act numbers start at one.
/// Enemies with authored, fixed pools can use Combatant.Enemy directly.</summary>
public sealed record EnemyScaling
{
    public int HealthPercent { get; init; } = 100;
    public int DamagePercent { get; init; } = 100;
    public int ShellPercent { get; init; } = 30;
    public int HealthGrowthPercent { get; init; }
    public int DamageGrowthPercent { get; init; }
    public int ShellGrowthPercent { get; init; }

    private static decimal Ratio(int percent) => Math.Clamp(percent, 0, 1_000) / 100m;

    private static decimal ForAct(int initial, int growth, int act, decimal limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(act, 1);
        decimal result = Ratio(initial);
        if (result == 0 || growth <= 0) return result;
        decimal factor = 1 + Ratio(growth);
        // Even long endless runs terminate once the bounded stat saturates.
        for (int i = 1; i < act && result < limit; i++)
            result *= factor;
        return Math.Min(limit, result);
    }

    public decimal DamageMultiplier(int act) =>
        ForAct(DamagePercent, DamageGrowthPercent, act, 999_999_999);

    public Combatant NativeEnemy(decimal baseHp, int act, EncounterTier tier = EncounterTier.Normal,
        int ascension = 0, bool suppressShellBonus = false)
    {
        decimal scale = ForAct(HealthPercent, HealthGrowthPercent, act, Combatant.StatLimit);
        decimal hp = Math.Max(1, Numbers.Whole(Numbers.Multiply(baseHp, scale)));
        if (ShellPercent <= 0) return Combatant.Enemy(hp, 0, tier);

        decimal defaultShare = act switch { 1 => 30, 2 => 45, _ => 65 };
        decimal shell = Ratio(ShellPercent) * defaultShare / 30;
        if (ascension >= 10 && !suppressShellBonus) shell *= 1.5m;
        shell *= ForAct(100, ShellGrowthPercent, act, Combatant.StatLimit);
        decimal dp = Math.Max(1, Numbers.Whole(Numbers.Multiply(hp, shell)));
        return Combatant.Enemy(hp, dp, tier);
    }
}
