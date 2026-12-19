using System.Globalization;

namespace HBRGOSakiMod.Presentation;

/// <summary>Numbers that fit the badge and full precision for the hover line.</summary>
public readonly record struct StatusMark(string Key, decimal Value, string Detail = "", string Art = "")
{
    public string Number => Value.ToString("0.##", CultureInfo.InvariantCulture);
    public string Badge => Value switch
    {
        >= 1_000_000 => "1M+",
        >= 10_000 => ((int)(Value / 1000)).ToString(CultureInfo.InvariantCulture) + "k",
        >= 100 => decimal.Floor(Value).ToString(CultureInfo.InvariantCulture),
        _ => Number
    };
    public bool IsDebuff => Key is "BREAK" or "PERMANENT_BREAK" or "SPIRIT_TALISMAN" or "HBR_NEGATIVITY";

    public static string NativeKey(string entry)
    {
        const string prefix = "HBRGO_SAKI_MOD_POWER_";
        return entry.StartsWith(prefix, StringComparison.Ordinal) ? entry[prefix.Length..] :
            entry[(entry.LastIndexOf('-') + 1)..];
    }

    // DP and destruction are combat values, not additional powers.
    public static IEnumerable<StatusMark> Enemy(int breakTurns, int talismans)
    {
        if (breakTurns > 0) yield return new("BREAK", breakTurns);
        if (talismans > 0) yield return new("SPIRIT_TALISMAN", talismans);
    }
}

public readonly record struct StatusLayout(int Columns, float Width, float Height, float Offset = 0)
{
    public float X(int index) => index % Columns * Width;
    public float Y(int index) => index / Columns * Height;

    // Keep the original NPowerContainer two-row wrap and centering.
    public static StatusLayout UnderHealth(float width, float step, int count)
    {
        step = Math.Max(1, step);
        int columns = Math.Max((count + 1) / 2, (int)Math.Ceiling(width / step));
        float span = Math.Min(count, columns) * step;
        return new(Math.Max(1, columns), step, step, -Math.Max(0, span - width) / 2);
    }

    public static StatusLayout? TopBar(float available)
    {
        const int width = 48;
        int columns = (int)(available / width);
        return columns < 1 ? null : new(columns, width, 42);
    }
}
