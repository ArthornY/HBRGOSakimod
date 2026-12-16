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
    public static int Columns(float width) => Math.Clamp((int)(width / 32), 4, 10);
    public static int Cell(float x, float y, int columns, int count)
    {
        if (x < 0 || y < 0 || x >= columns * 32 || y >= count * 32) return -1;
        int cell = (int)y / 32 * columns + (int)x / 32;
        return cell < count ? cell : -1;
    }
}
