namespace HBRGOSakiMod.Presentation;

// Measure from the input event, so a press and release in one render frame
// still produce a visible pulse.
public sealed class CursorPress
{
    public const int Steps = 8;
    public const double Lifetime = .55;
    private double changedAt;
    private double depth;
    public bool Down { get; private set; }

    private double Depth(double now)
    {
        double elapsed = Math.Max(0, now - changedAt);
        return Down ? Math.Min(1, depth + elapsed / .075) : Math.Max(0, depth - elapsed / .12);
    }

    public void Set(bool pressed, double now)
    {
        depth = Math.Max(pressed ? .25 : 0, Depth(now));
        changedAt = now;
        Down = pressed;
    }

    public int Frame(double now) => (int)Math.Round(Depth(now) * Steps);
    public static float Scale(int frame) => 1f - .25f * frame / Steps;

    public void Reset()
    {
        Down = false;
        depth = changedAt = 0;
    }
}
