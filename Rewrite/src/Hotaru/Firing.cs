using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Senses;
using static HBRGOSakiMod.Hotaru.Gun;
using static HBRGOSakiMod.Hotaru.Move;

namespace HBRGOSakiMod.Hotaru;

public sealed class Firing(Battery run, Wing wing, Rhythm rhythm)
{
    private Dictionary<Gun,int> streaks = [];

    public void Chain(IEnumerable<Gun> simultaneous)
    {
        var current = new Dictionary<Gun,int>();
        foreach (var g in simultaneous.Distinct())
        {
            int streak = streaks.GetValueOrDefault(g) + 1;
            if (streak > 1 && run.Fate(Happiness) == Retirement.Redemption)
                wing[g].Amplification += rhythm[MyHappiness] * 10m * streak;
            current.Add(g,streak);
        }
        streaks = current;
    }

    public int Hits(Gun g, Intent intent) =>
        (run.Fate(Absolution) switch
        {
            Retirement.None => g == Absolution,
            Retirement.Redemption => true,
            _ => false
        }) && rhythm[MyIndulgence] > 0 ? intent.Hits * 2 : intent.Hits;

    public decimal BaseDamage(Gun g, Intent intent, int debuffs, int fragile, int doom)
    {
        decimal value = intent.Damage + wing[g].BaseDamageBonus;
        int level = wing.Level(g,run);
        if (g == Contest) value += debuffs + (level >= 4 ? fragile : 0);
        if (g == Absolution)
        {
            if (!run.Lost(Absolution)) value += rhythm[MyIndulgence,"+"] * 2m;
            if (level >= 7) value += doom * .2m;
        }
        return value;
    }

    public decimal ContestFactor(int stacks, Gun? kind, bool outgoing = false)
    {
        if (stacks <= 0) return 1;
        return run.Fate(Contest) switch
        {
            Retirement.None when outgoing || kind == Contest => 1m + stacks,
            Retirement.Sacrifice when outgoing || kind == null => 1m + stacks * 1.25m,
            Retirement.Redemption when outgoing || kind.HasValue => 1m + stacks,
            _ => 1m
        };
    }

    public decimal DamageFactor(Gun g)
    {
        decimal factor = wing.Soul(g,run) / 100m;
        if (run.Fate(Absolution) == Retirement.Redemption && rhythm[MyIndulgence,"+"] != 0)
            factor *= 2;
        return factor;
    }

    public decimal Block(Gun g, decimal amount, int dexterity, bool trio, decimal factor)
    {
        decimal value = Math.Max(0, amount + dexterity + wing[g].BaseBlockBonus);
        decimal percent = rhythm.CannonPercent + (trio ? rhythm[TripleSilence,"Percent"] : 0);
        if (g == Coffin && wing.Level(g,run) >= 1) factor *= 1.5m;
        return Numbers.Whole(Numbers.Multiply(value, .5m * factor * (1 + percent / 100)));
    }

    public decimal Amplification(Gun g) =>
        wing[g].Amplification + rhythm.CannonPercent + rhythm.DamageOnly;

    public void Propagate(Gun g, decimal added)
    {
        if (g != Happiness || added <= 0 || run.Lost(Happiness) || rhythm[MyHappiness] == 0) return;
        foreach (var other in Enum.GetValues<Gun>())
            if (other != Happiness && wing.Available(other,run))
                wing[other].Amplification += SkillPower.DamagePercent(added) * rhythm[MyHappiness];
    }

    public void Settled(Gun gun, decimal settled, bool fired)
    {
        if (settled <= 0 || gun != Happiness) return;
        int level = wing.Level(gun,run);
        var state = wing[gun];
        if (level >= 4) state.Amplification += settled / 1000m;
        if (fired) state.NextHappinessIncrease = decimal.Floor(state.NextHappinessIncrease / 2m) +
            (level >= 2 ? 2 : 0);
    }

    public static decimal RollFactor(Die? die, bool doubleScore, bool doubleBonus)
    {
        if (die is not { } roll) return 1;
        var grade = !doubleScore || roll.Critical ? roll.Grade
            : Die.GradeOf((int)Math.Min(int.MaxValue, roll.Score * 2L));
        decimal factor = RollBonus.For(Overdrive.CardKind.Attack, grade, RollTraits.None, false).DamageAndBlock;
        return doubleBonus ? factor * 2 - 1 : factor;
    }
}
