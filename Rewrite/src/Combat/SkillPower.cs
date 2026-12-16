namespace HBRGOSakiMod.Combat;

/// <summary>Power is expressed in percentage points. Keep fractional units
/// until all bonuses apply, even when a skill divides its power across hits.</summary>
public static class SkillPower
{
    public static decimal Damage(decimal percent, decimal divisor = 1) => Convert(percent, divisor, 0.06m);
    public static decimal Block(decimal percent, decimal divisor = 1) => Convert(percent, divisor, 0.05m);
    public static decimal DamagePercent(decimal units) => Convert(units, 0.06m, 1);
    public static decimal BlockPercent(decimal units) => Numbers.Multiply(units, 20);

    private static decimal Convert(decimal percent, decimal divisor, decimal rate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(divisor);
        if (divisor < 1 && Math.Abs(percent) < 1) return percent / divisor * rate;
        try { return percent * rate / divisor; }
        catch (OverflowException) { return percent > 0 ? decimal.MaxValue : decimal.MinValue; }
    }
}

internal static class Numbers
{
    internal static decimal Whole(decimal value, decimal limit = Combatant.StatLimit) =>
        decimal.Floor(Math.Clamp(value, 0, limit));

    // Some runs can exceed decimal range before a later reduction or hit cap.
    internal static decimal Multiply(decimal a, decimal b)
    {
        try { return a * b; }
        catch (OverflowException) { return Math.Sign(a) == Math.Sign(b) ? decimal.MaxValue : decimal.MinValue; }
    }

    internal static decimal Add(decimal a, decimal b)
    {
        try { return a + b; }
        catch (OverflowException) { return a > 0 ? decimal.MaxValue : decimal.MinValue; }
    }
}
