using System.Collections.Frozen;
using System.Globalization;

namespace HBRGOSakiMod.Equipment;

public enum Slot { Booster, Ring, Earring, Bracelet, Necklace, Chip, Charm }
public enum AttributeId
{
    Strength, Dexterity, Vitality, Spirit, Intelligence, Luck, Dp, CriticalRate,
    AttackRoll, SkillRoll, PowerRoll, DpDamage, HpDamage, OverdriveGain, DestructionGain, SkillDamage,
    DestructionFlat, DamageTaken, BossDamageTaken, EnergyPerTurn, PerfectStrike
}
[Flags] public enum Supply { Shop = 1, Treasure = 2, Drop = 4, Alchemy = 8, Boss = 16, Common = Drop | Alchemy }
public sealed record Variation(AttributeId Attribute, decimal[] Values, int[]? Weights = null)
{
    public int Grade(int choice) => Values.Length == 9 ? choice / 4 : choice;
}

public sealed record Gear(string Key, Slot Slot, int Stars, int Minimum, int Maximum, Supply Supply, int Chips,
    int Price, string Name, string Original, string Flavor, string Icon, KeyValuePair<AttributeId,decimal>[] Base,
    Variation[] Table)
{
    public decimal Factor => (Slot == Slot.Booster ? Minimum : (Stars-1) / 2) switch
    {
        0 => 1.75m, 1 => 1.9m, _ => 2.1m
    };
    public int Sockets => Slot is >= Slot.Ring and <= Slot.Necklace ? Math.Min(3,Stars-1) : 0;
    public bool Eligible(int tier, Supply supply) => (Supply & supply) != 0 && tier >= Minimum && tier <= Maximum;
}

public static partial class Catalog
{
    public static readonly IReadOnlyList<Gear> Inventory = Array.AsReadOnly(Rows.Split('\n',
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray());
    public static readonly FrozenDictionary<string,Gear> Lookup = Inventory.ToFrozenDictionary(g => g.Key);
    public static int Tier(int act) => Math.Clamp(act,0,2);

    private static Gear Parse(string line)
    {
        var v = line.Split('|');
        int Number(int at) => int.Parse(v[at],CultureInfo.InvariantCulture);
        var values = v[12].Split(',',StringSplitOptions.RemoveEmptyEntries).Select(pair =>
        {
            var parts = pair.Split('=');
            return KeyValuePair.Create(Enum.Parse<AttributeId>(parts[0]),decimal.Parse(parts[1],CultureInfo.InvariantCulture));
        });
        Variation[] tables = v[13] switch
        {
            "" => [],
            "guard" => [new(AttributeId.Vitality,[29,30,31,32,34,36,38,40,45]),
                new(AttributeId.Spirit,[29,30,31,32,34,36,38,40,45])],
            "fortune" => [new(AttributeId.Luck,[48])],
            _ when v[1] == "Charm" => [new(Enum.Parse<AttributeId>(v[13]),[6,9,12,14,15],[34,34,18,9,5])],
            _ => [new(Enum.Parse<AttributeId>(v[13]),[10,12,15]),
                new(AttributeId.Dp,[400,450,500,550,600,700,800,900,1200]),
                new(AttributeId.Intelligence,[32,33,34,35,37,39,41,43,48])]
        };
        return new(v[0],Enum.Parse<Slot>(v[1]),Number(2),Number(3),Number(4),Enum.Parse<Supply>(v[5]),
            Number(6),Number(7),v[8],v[9],v[10],v[11],values.ToArray(),tables);
    }
}
