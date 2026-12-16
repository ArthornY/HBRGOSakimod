using System.Globalization;

namespace HBRGOSakiMod.Settings;

public static class SettingsInput
{
    public static bool TryPercent(string? input, out int percent)
    {
        percent = 0;
        var text = input.AsSpan().Trim();
        if (text.IsEmpty) return false;
        if (text[^1] is '%' or '％') text = text[..^1].TrimEnd();
        const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;
        bool ok = double.TryParse(text, styles, CultureInfo.InvariantCulture, out double value) ||
            double.TryParse(text, styles, CultureInfo.CurrentCulture, out value);
        if (!ok || !double.IsFinite(value)) return false;
        percent = (int)Math.Round(Math.Clamp(value, 0, 1000), MidpointRounding.AwayFromZero);
        return true;
    }

    public static int Resize(int percent, int direction, float factor)
    {
        if (!float.IsFinite(factor) || factor <= 0) factor = 1;
        int ticks = Math.Clamp((int)MathF.Round(Math.Min(10, factor) * 10), 1, 100);
        long next = (long)percent + ticks * Math.Sign(direction);
        return (int)Math.Clamp(next, 50, 400);
    }
}
