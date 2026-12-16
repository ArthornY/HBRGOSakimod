using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Overdrive;
using static HBRGOSakiMod.Equipment.AttributeId;

namespace HBRGOSakiMod.Equipment;

public readonly record struct Gem(AttributeId Stat, int Level)
{
    public decimal Raw => Level * (Stat switch { Dp => 20m, CriticalRate => .1m, _ => 1m });
}

public sealed record Item(int Id, string Key, ImmutableArray<int> Rolls, ImmutableArray<Gem> Gems)
{
    [JsonIgnore] public Gear Gear => Catalog.Lookup[Key];
    [JsonIgnore] public int Grade => Gems.Sum(m => m.Level) + Rolls.Select((choice,i) => Gear.Table[i].Grade(choice)).Sum();
    [JsonIgnore] public int SellPrice => Gear.Price > 0 ? Gear.Price/2 : 5 * Gear.Stars + 2 * Grade;

    internal bool Valid() => Id > 0 && Key != null && Catalog.Lookup.TryGetValue(Key,out var g) &&
        !Gems.IsDefault && Gems.Length <= g.Sockets && Gems.All(x => x.Level is >= 1 and <= 3 &&
            x.Stat is >= Strength and <= CriticalRate) && !Rolls.IsDefault && Rolls.Length == g.Table.Length &&
        Rolls.Select((value,i) => value >= 0 && value < g.Table[i].Values.Length).All(ok => ok);

    public IEnumerable<(AttributeId Id,decimal Value)> Stats()
    {
        decimal Scale(AttributeId id, decimal n) => id < CriticalRate ? n * Gear.Factor : n;
        foreach (var (id,value) in Gear.Base) yield return (id,Scale(id,value));
        foreach (var gem in Gems) yield return (gem.Stat,Scale(gem.Stat,gem.Raw));
        for (int i = 0; i < Rolls.Length; i++)
        {
            var table = Gear.Table[i];
            yield return (table.Attribute,Scale(table.Attribute,table.Values[Rolls[i]]));
        }
    }
}

public sealed class Bonuses
{
    private readonly decimal[] totals = new decimal[Enum.GetValues<AttributeId>().Length];
    public Bonuses(IEnumerable<Item> equipped)
    {
        foreach (var item in equipped)
            foreach (var stat in item.Stats()) totals[(int)stat.Id] += stat.Value;
    }
    public decimal this[AttributeId attribute] => totals[(int)attribute];
    public int Native(AttributeId stat) => (int)decimal.Floor(this[stat] / (stat switch
    {
        Strength => 180, Dexterity => 130, Vitality => 14, Spirit => 24,
        Intelligence => 3.5m, Luck => 11, Dp => 31, CriticalRate => .06m, _ => 1
    }));
    public int Roll(CardKind kind) => kind switch
    {
        CardKind.Attack => Native(AttackRoll), CardKind.Skill => Native(SkillRoll), CardKind.Power => Native(PowerRoll), _ => 0
    };

    public decimal Effect(AttributeId key, int hits)
    {
        var max = this[key];
        if (max == 0) return 0;
        int step = Math.Clamp(hits,1,10) - 1;
        if (key is DpDamage or HpDamage) step = 9-step;
        return 5 + (max-5) * step / 9;
    }
    public decimal Taken(bool boss) => Math.Max(0,1 - (this[DamageTaken] + (boss ? this[BossDamageTaken] : 0)) / 100m);
    public decimal Drive(int hits) => 1 + Effect(OverdriveGain,hits) / 100m;
    public Hit Boost(Hit hit, int hits) => hit.Kind != HitKind.Attack || hit.Route is HitRoute.DpOnly or HitRoute.HpOnly
        ? hit : hit with
        {
            AttackPercent = hit.AttackPercent + this[SkillDamage],
            DpMultiplier = hit.DpMultiplier * (1 + Effect(DpDamage,hits) / 100),
            HpMultiplier = hit.HpMultiplier * (1 + Effect(HpDamage,hits) / 100),
            DestructionGainMultiplier = hit.DestructionGainMultiplier *
                (1 + (this[DestructionFlat] + Effect(DestructionGain,hits)) / 100)
        };
}

public sealed record Reforge(int Original, int Paid, int Tier, Slot Slot, bool Promoted, bool Extra, bool Highest,
    Item? Candidate = null);

public sealed record Loadout
{
    public const int Capacity = 15;
    public int Revision { get; init; }
    public int NextId { get; init; } = 1;
    public int Counter { get; init; }
    public ImmutableArray<Item> Items { get; init; } = [];
    public ImmutableArray<int> Slots { get; init; } = new int[Capacity].ToImmutableArray();
    public int Openers { get; init; }
    public int Stones { get; init; }
    public ImmutableArray<int> Orders { get; init; } = [];
    public ImmutableArray<int> Crafts { get; init; } = [];
    public ImmutableArray<string> Receipts { get; init; } = [];
    public Reforge? Last { get; init; }
    [JsonIgnore] public int Level
    {
        get
        {
            var accessories = Enumerable.Range(1,4).Select(At).OfType<Item>().ToArray();
            return accessories.Sum(item => item.Gear.Stars) + accessories.Sum(item => item.Grade) / 2;
        }
    }
    [JsonIgnore] public int Charms => Math.Min(6,Level/4);
    [JsonIgnore] public int Chips => At(0)?.Gear.Chips ?? 0;
    [JsonIgnore] public Bonuses Active => new(Slots.Where(id => id > 0).Select(Get).OfType<Item>());
    public static Slot? Kind(int position) => position switch
    {
        >= 0 and < 5 => (Slot)position, >= 5 and < 9 => Slot.Chip, >= 9 and < Capacity => Slot.Charm, _ => null
    };
    public bool Open(int position) => Kind(position) switch
    {
        null => false, Slot.Chip => position < 5 + Chips, Slot.Charm => position < 9 + Charms, _ => true
    };
    public Item? Get(int id) => id <= 0 ? null : Items.FirstOrDefault(i => i.Id == id);
    public Item? At(int pos) => Kind(pos) != null ? Get(Slots[pos]) : null;
    public bool Equipped(int id) => id > 0 && Slots.Contains(id);

    internal Loadout Adjust()
    {
        var assigned = new HashSet<int>();
        var result = this;
        for (int i = 0; i < Capacity; i++)
        {
            int id = Slots[i];
            if (id == 0) continue;
            if (!result.Open(i) || result.Get(id)?.Gear.Slot != Kind(i) || !assigned.Add(id))
                result = result with { Slots = result.Slots.SetItem(i,0) };
        }
        return result;
    }

    internal Loadout Add(Item item) => this with
    {
        Items = Items.Add(item with { Id = NextId }), NextId = checked(NextId+1)
    };

    public string Save() => JsonSerializer.Serialize(this);

    public static Loadout Load(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new();
        try
        {
            var state = JsonSerializer.Deserialize<Loadout>(text);
            if (state == null || state.Items.IsDefault || state.Slots.IsDefault || state.Revision < 0 ||
                state.Counter < 0 || state.NextId <= 0 || state.Slots.Length != Capacity || state.Stones < 0 ||
                state.Openers < 0 || state.Crafts.IsDefault || state.Orders.IsDefault || state.Receipts.IsDefault ||
                state.Items.Any(item => item == null || item.Id >= state.NextId || !item.Valid()) ||
                state.Items.Select(i => i.Id).Distinct().Count() != state.Items.Length) return new();
            if (state.Last is { } last && (last.Tier is < 0 or > 2 || state.Get(last.Original)?.Gear.Slot != last.Slot ||
                last.Slot is < Slot.Ring or > Slot.Charm or Slot.Chip || last.Paid <= 0 ||
                last.Candidate is { } item && (!item.Valid() || item.Gear.Slot != last.Slot || item.Id != last.Original)))
                state = state with { Last = null };
            return state.Adjust();
        }
        catch (JsonException) { return new(); }
    }
}
