using System.Globalization;

namespace HBRGOSakiMod.Combat;

// A reaction or automatic play within another card adds to the initiating
// play. Independent async call chains (including different players) stay separate.
public sealed class PlayDamage<T> where T : class
{
    private static readonly AsyncLocal<PlayDamage<T>?> Scope = new();
    private bool closed;

    private readonly Action<decimal>? observe;
    private PlayDamage(T owner, Action<decimal>? observe) => (Owner, this.observe) = (owner, observe);
    public T Owner { get; }
    public decimal Total { get; private set; }
    public static PlayDamage<T>? Current => Scope.Value is { closed: false } play ? play : null;

    public static PlayDamage<T>? Begin(T owner, Action<decimal>? observe = null)
    {
        if (Current != null) return null;
        return Scope.Value = new(owner, observe);
    }

    public decimal Add(decimal amount)
    {
        if (!closed && amount > 0)
        {
            Total += Math.Min(amount, decimal.MaxValue - Total);
            observe?.Invoke(Total);
        }
        return Total;
    }

    // The host returns a Task. Detach from the caller immediately, but keep
    // the captured context alive until the play (including its awaits) ends.
    public Task Leave(Task? pending)
    {
        if (Scope.Value == this) Scope.Value = null;
        if (pending is { IsCompleted: false }) return Complete(pending);
        closed = true;
        return pending ?? Task.CompletedTask;
    }

    private async Task Complete(Task pending)
    {
        try { await pending; }
        finally { closed = true; }
    }

    public static decimal Parse(string? value) =>
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var peak)
            ? Math.Max(0, peak) : 0;

    public static string Save(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
    public static string Display(decimal value) => value.ToString("#,0.############################", CultureInfo.InvariantCulture);
}
