namespace HBRGOSakiMod.Presentation;

// Shield absorption and native HP loss can arrive separately for one hit.
// Keep the number of accumulated entries proportional to targets, not hits.
public sealed class HitFigures<T> where T : class
{
    public const int Limit = 10;
    private readonly Dictionary<T, int> counts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<T, decimal> damage = new(ReferenceEqualityComparer.Instance);
    public IReadOnlyDictionary<T, decimal> Totals => damage;
    public bool Combined { get; private set; }
    public void Expect(decimal expected) => Combined |= expected > Limit;
    public void Report(T target, decimal amount, bool segment = true)
    {
        if (segment)
        {
            int hits = counts.GetValueOrDefault(target);
            if (hits <= Limit) Expect(counts[target] = hits + 1);
        }
        decimal before = damage.GetValueOrDefault(target);
        damage[target] = before + Math.Clamp(amount, 0, decimal.MaxValue - before);
    }
}
