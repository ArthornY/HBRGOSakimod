using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Presentation;

// The original action payloads have no transient local UI fields. Send a desired
// state instead of a toggle so two queued clicks cannot open and close the sword.
public readonly record struct SwordOrder(bool Open)
{
    public bool Accepts(bool inPlay, bool active, int hearts) =>
        inPlay && Open != active && (!Open || hearts > 0);

    public static SwordOrder Read(ReadOnlySpan<byte> data)
    {
        var reader = new Utf8JsonReader(data);
        if (reader.Read() && reader.TokenType == JsonTokenType.StartObject &&
            reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals("Open") &&
            reader.Read() && reader.TokenType is JsonTokenType.False or JsonTokenType.True)
        {
            var result = new SwordOrder(reader.GetBoolean());
            if (reader.Read() && reader.TokenType == JsonTokenType.EndObject && !reader.Read()) return result;
        }
        throw new JsonException("Expected a single sword state.");
    }
}

public sealed record DriveOrder
{
    public required int Level { get; init; }
    public required ulong OwnerNetId { get; init; }

    public static DriveOrder Read(ReadOnlySpan<byte> data) =>
        JsonSerializer.Deserialize<DriveOrder>(data) is { Level: >= 1 and <= 3 } order
            ? order : throw new JsonException("OD level outside the playable range.");

    public T? FindOwner<T>(IEnumerable<T> participants, Func<T, ulong> id, Func<T, bool> alliedRelic)
        where T : class => participants.FirstOrDefault(p => id(p) == OwnerNetId && alliedRelic(p));
}

public readonly record struct CombatReadout(Form Form, int Hearts, int Maximum, int Spent, bool Sword,
    bool Chase, int Charge, Meter Drive, PartyBudget Budget)
{
    public bool Scythe { get; init; }
    public static CombatReadout Read(Fighter fighter, Meter meter, PartyBudget budget) =>
        new(fighter.Stance.Current, fighter.Hearts, fighter.MaximumHearts, fighter.SpentHearts,
            fighter.MagicMode, fighter.CanChase, fighter.Charge, meter, budget);

    public decimal Segment(int level)
    {
        if (level is < 1 or > 3 || Drive.Unit == 0) return 0;
        return Math.Clamp(Drive.Charge / Drive.Unit - level + 1, 0, 1);
    }

    public bool CanChoose(int level) => Drive.Begin(Budget, level) != null;
    public bool CanSwitch(bool inPlay) => new SwordOrder(!Sword).Accepts(inPlay, Sword, Hearts);
}

public readonly record struct ProtectionReadout(decimal Current, decimal Max, int Broken, decimal Destruction,
    decimal DestructionLimit)
{
    public static ProtectionReadout Read(Combatant unit) =>
        new(unit.Dp, unit.MaxDp, unit.BreakTurns, unit.DestructionPercent, unit.DestructionLimit);

    public string? DestructionCaption => Broken > 0 || Destruction > 100
        ? FormattableString.Invariant($"{Destruction:0.0}/{DestructionLimit:0.0}%") : null;

    public decimal Fill => Max > 0 ? Math.Clamp(Current / Max, 0, 1) : 0;
    public bool Visible => Current > 0 && Max > 0;
    public bool Overcharged => Current > Max;
}

public readonly record struct DamageTotals(int Hits, decimal Block, decimal Dp, decimal Hp)
{
    public decimal Settled => Block + Dp + Hp;
    public DamageTotals Add(HitResult hit) => new(Hits + 1,
        Block + hit.BlockSpent, Dp + hit.DpDamage, Hp + hit.HpDamage);
}

public sealed record PlayedCard(int Round, string Key, RollResult Roll, DamageTotals Damage);

public readonly record struct CardTotal(int Turn, string Title, decimal Damage);

public sealed class PlayHistory
{
    private readonly List<PlayedCard> plays = [];
    private readonly List<CardTotal> totals = [];
    public int Revision { get; private set; }
    public int DamageCount => totals.Count;
    public Action<decimal> Track(int turn, string title)
    {
        int slot = totals.Count;
        totals.Add(new(turn, title, 0));
        Revision++;
        return amount =>
        {
            totals[slot] = totals[slot] with { Damage = amount };
            Revision++;
        };
    }
    public IEnumerable<CardTotal> DamagePage(int offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        for (int i = totals.Count - 1 - offset; i >= 0 && count > 0; --i, --count) yield return totals[i];
    }

    public int Count => plays.Count;
    public PlayedCard? Latest => plays.Count == 0 ? null : plays[^1];
    public void Add(PlayedCard play) { plays.Add(play); Revision++; }

    public IEnumerable<PlayedCard> Page(int offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        for (int i = Count - 1 - offset; i >= 0 && count > 0; --i, --count) yield return plays[i];
    }
}
