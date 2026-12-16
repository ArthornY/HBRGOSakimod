using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;

namespace HBRGOSakiMod.Senses;

public enum RollGrade { Miss, First, Second, Third, Critical }
public enum RollUse { Play, Additional, AdvantageOnly, Cannon, Contest }
public enum ModifierType { Flat, Percent, Echo }
public enum ModifierScope { Normal, IncludingAdvantageOnly, Counted, ThisBeat }

public readonly record struct RollModifier(string Source, int Amount, ModifierType Type = ModifierType.Percent,
    ModifierScope Scope = ModifierScope.Normal);

[Flags]
public enum RollTraits
{
    None = 0, Saki31O = 1, DualSwords = 2, Bow = 4, MagicSword = 8, Copy = 16, BelowHalfLife = 32,
    CrimsonBlade = 64, TinyMoments = 128, Fortissimo = 256, CertainVoice = 512, Cadenza = 1024,
    NextCritical = 2048, FixedHundred = 4096, SkipMagicSwordBonus = 8192
}

public sealed record RollRequest(CardKind Kind)
{
    public RollUse Use { get; init; }
    public RollTraits Traits { get; init; }
    public int Round { get; init; }
    public int EnergySpent { get; init; }
    public int ExtraDice { get; init; }
    public int Advantage { get; init; }
    public int Charge { get; init; }
    public int AddedRange { get; init; }
    public int RegularHeartsSpent { get; init; }
    public Die? Inherited { get; init; }
    public IReadOnlyList<RollModifier> Modifiers { get; init; } = [];
    internal bool Has(RollTraits flag) => (Traits & flag) != 0;
}

public readonly record struct Die(int Raw, int Score, RollGrade Grade)
{
    public bool Critical => Grade == RollGrade.Critical;

    public static RollGrade GradeOf(int score) => score switch
    {
        < 50 => RollGrade.Miss, <= 75 => RollGrade.First, <= 90 => RollGrade.Second, _ => RollGrade.Third
    };

    public Die SuppressCritical() => this with { Grade = GradeOf(Score) };
}

public readonly record struct RollBonus(decimal Values, decimal DamageAndBlock, int Draw, int Energy)
{
    public int AmplifyCount(int count) => count <= 0 ? count :
        (int)Math.Min(int.MaxValue, decimal.Round(count * Values, 0, MidpointRounding.AwayFromZero));

    public static RollBonus For(CardKind kind, RollGrade grade, RollTraits traits, bool mirror)
    {
        bool critical = grade == RollGrade.Critical;
        int copies = traits.HasFlag(RollTraits.CrimsonBlade) ? 2 : 1;
        if (critical && traits.HasFlag(RollTraits.TinyMoments)) copies *= 2;

        (decimal bonus, int draw, int energy) = grade switch
        {
            RollGrade.First => (0.15m, 1, 0),
            RollGrade.Second => (0.20m, 1, 1),
            RollGrade.Third => (0.30m, 2, 1),
            RollGrade.Critical => (traits.HasFlag(RollTraits.Fortissimo) ? 2m : 1m, 2, 2),
            _ => (0m, 0, 0)
        };
        decimal factor = 1m + copies * bonus;
        return kind switch
        {
            CardKind.Attack or CardKind.Skill => new(factor, mirror ? 2 * factor : factor, 0, 0),
            CardKind.Power => new(1, 1, draw * copies, energy * copies),
            _ => new(1, 1, 0, 0)
        };
    }
}

public sealed record RollResult(IReadOnlyList<Die> Pool, int Winner, int Threshold, RollBonus Bonus,
    int RegularHearts, int CriticalHearts, FateEffects Fragments, IReadOnlyList<RollModifier> Modifiers)
{
    public static RollResult Disabled { get; } = new([new(0, 0, RollGrade.Miss)], 0, 100, new(1, 1, 0, 0), 0, 0, default, []);
    public Die Best => Pool[Winner];
    public bool NaturalCritical => Best.Raw >= Threshold && Best.Raw <= 100;
    public IEnumerable<Die> Discarded => Pool.Where((_, index) => index != Winner);
}

/// <summary>One engine per combatant. Supply the run's 1–100 random stream, shared with rerolls.</summary>
public sealed class SoulDice(Func<int> d100, FateCombat? fate = null, Func<bool>? forceHundred = null)
{
    private int Next()
    {
        int value = d100();
        return value is >= 1 and <= 100 ? value :
            throw new InvalidOperationException("D100 must return a value between 1 and 100.");
    }

    public int Threshold(RollRequest request)
    {
        int fragments = fate?.CriticalRange(request.Has(RollTraits.BelowHalfLife)) ?? 0;
        return (int)Math.Max(1, 100L - Math.Max(0, request.Charge) - Math.Max(0, request.AddedRange) - fragments);
    }

    public RollResult Roll(RollRequest request)
    {
        if (forceHundred?.Invoke() == true) request = request with { Traits = request.Traits | RollTraits.FixedHundred };
        bool contest = request.Use == RollUse.Contest;
        bool limited = request.Use == RollUse.AdvantageOnly;
        bool inherited = request.Inherited is not null;
        bool guarantee = !inherited && !contest && request.Has(RollTraits.NextCritical);
        bool fixedRoll = !inherited && (guarantee || request.Has(RollTraits.FixedHundred));
        int threshold = Threshold(request);
        var adjustments = SelectModifiers(request, limited, fixedRoll, guarantee);
        var pool = new List<Die>();

        Die Resolve(int raw)
        {
            var face = !fixedRoll && fate != null
                ? fate.Evaluate(raw, request.Has(RollTraits.DualSwords), limited, inherited)
                : (Raw: raw, Value: raw, Lucky: false);
            int value = Score(face.Value, adjustments);
            bool forced = request.Inherited?.Critical ?? (face.Lucky || request.Has(RollTraits.CertainVoice));
            bool critical = forced || face.Raw >= threshold && face.Raw <= 100;
            return new(face.Raw, value, critical ? RollGrade.Critical : Die.GradeOf(value));
        }

        Die Cast()
        {
            int raw = fate?.Draw(Next) ?? Next();
            return Resolve(!limited && request.Has(RollTraits.Cadenza) ? 100 : raw);
        }

        if (fixedRoll)
        {
            pool.Add(Resolve(100));
        }
        else
        {
            int dice = !inherited && request.Use is RollUse.Play or RollUse.Additional
                ? checked(Math.Max(1, request.EnergySpent) + Math.Max(0, request.ExtraDice)) : 1;
            bool blocked = fate?.BlocksAdvantage ?? false;
            for (int i = 0; i < dice; i++)
            {
                Die die = request.Inherited is { } input ? Resolve(input.Raw) : Cast();
                // All In discards extra paid dice after drawing, preserving the random stream.
                if (i == 0 || !blocked) pool.Add(die);
            }
            int fragments = fate?.BeginRoll(request.Round) ?? 0;
            if (!blocked && !inherited)
            {
                int extra = checked(Math.Max(0, request.Advantage) + fragments);
                for (int i = 0; i < extra; i++) pool.Add(Cast());
            }
        }

        // MaxBy keeps the earliest die on ties. A contest only compares modified scores.
        int index = Enumerable.Range(0, pool.Count).MaxBy(i => (!contest && pool[i].Critical, pool[i].Score));
        var winner = pool[index];
        var bonus = RollBonus.For(request.Kind, winner.Grade, request.Traits, fate?.IsMirror(winner.Raw) == true);
        var effects = contest ? default : fate?.Effects(winner.Raw, winner.Critical, request.Has(RollTraits.Bow)) ?? default;
        var (regular, critical) = Swordheart(request, pool, winner);
        return new(pool.AsReadOnly(), index, threshold, bonus, regular, critical, effects, adjustments.AsReadOnly());
    }

    private (int Regular, int Critical) Swordheart(RollRequest request, List<Die> pool, Die best)
    {
        if (!request.Has(RollTraits.Saki31O) || request.Has(RollTraits.Copy | RollTraits.MagicSword) ||
            request.Use is RollUse.Contest or RollUse.Cannon) return default;

        int budget = Math.Max(0, request.EnergySpent - Math.Max(0, request.RegularHeartsSpent));
        int regular = 0;
        IEnumerable<Die> eligible = request.Use == RollUse.Play ? pool : [best];
        foreach (var die in eligible)
        {
            if (die.Critical) continue;
            int reward = fate?.RegularSwordheart(die.Raw) ?? (die.Raw > 0 && die.Raw % 7 == 0 ? 1 : 0);
            regular += Math.Min(budget - regular, reward);
        }
        return (regular, best.Critical ? fate?.CriticalSwordheart ?? 2 : 0);
    }

    private List<RollModifier> SelectModifiers(RollRequest request, bool limited, bool fixedRoll, bool guarantee)
    {
        var result = new List<RollModifier>();
        foreach (var entry in request.Modifiers)
        {
            bool apply = entry.Type == ModifierType.Echo ? !limited : entry.Scope switch
            {
                ModifierScope.ThisBeat => true,
                ModifierScope.Counted => !fixedRoll || guarantee,
                ModifierScope.IncludingAdvantageOnly => !fixedRoll,
                _ => !fixedRoll && !limited
            };
            if (apply) result.Add(entry);
        }
        if (!fixedRoll && !limited)
        {
            if (fate != null && fate.PercentBonus != 0) result.Add(new("Fate", fate.PercentBonus));
            if (request.Kind == CardKind.Attack && request.Has(RollTraits.MagicSword) &&
                !request.Has(RollTraits.SkipMagicSwordBonus)) result.Add(new("MagicSword", 77));
        }
        return result;
    }

    public static int Score(int value, IReadOnlyList<RollModifier> adjustments)
    {
        decimal flat = value, percent = 100;
        foreach (var adjustment in adjustments)
        {
            if (adjustment.Type == ModifierType.Flat) flat += adjustment.Amount;
            if (adjustment.Type == ModifierType.Percent) percent += adjustment.Amount;
        }
        var score = Math.Clamp(decimal.Round(flat * (percent / 100), 0, MidpointRounding.AwayFromZero),
            int.MinValue, int.MaxValue);
        foreach (var adjustment in adjustments)
            if (adjustment.Type == ModifierType.Echo)
                score = Math.Clamp(score + adjustment.Amount, int.MinValue, int.MaxValue);
        return (int)score;
    }
}
