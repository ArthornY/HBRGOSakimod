namespace HBRGOSakiMod.Fate;

/// <summary>One instance per combatant per encounter. The active loadout is locked during battle.</summary>
public sealed class FateCombat(FateRun run)
{
    private bool rerolled;
    private int? lastRound;

    private bool Has(Fragment id) => run.Equipped.Contains(id);

    public int CriticalRange(bool belowHalfLife) =>
        (Has(Fragment.WideEdge) ? 2 : 0) + (Has(Fragment.WildDie) ? 5 : 0)
        + (belowHalfLife && Has(Fragment.LastStand) ? 5 : 0);

    public bool BlocksAdvantage => Has(Fragment.AllIn);

    public int PercentBonus => (Has(Fragment.Acceleration) ? 20 : 0)
        + (BlocksAdvantage ? 15 : 0) - (Has(Fragment.ProtagonistPrivilege) ? 10 : 0);

    /// <summary>Count bonus dice once per roll, including rounds where advantage is suppressed.</summary>
    public int BeginRoll(int round)
    {
        bool opening = lastRound != round;
        lastRound = round;
        if (BlocksAdvantage) return 0;
        return (opening && Has(Fragment.FirstMove) ? 1 : 0) + (Has(Fragment.ProtagonistPrivilege) ? 1 : 0);
    }

    /// <summary>Consume the caller's shared D100 stream. Inherited dice must skip this step.</summary>
    public int Draw(Func<int> d100)
    {
        int Next() => Math.Max(1, d100() - run.RawPenalty);
        int value = Next();
        if (rerolled || value > 10 || !Has(Fragment.Reroll)) return value;
        rerolled = true;
        return Next();
    }

    /// <summary>Lucky sevens preserve the natural face. The floor instead replaces it.</summary>
    public (int Raw, int Value, bool Lucky) Evaluate(int raw, bool dualSwords, bool advantageOnly, bool inherited)
    {
        if (dualSwords && !advantageOnly && raw is 7 or 77 && Has(Fragment.LuckyNumbers))
            return (raw, 100, true);
        int face = !inherited && Has(Fragment.Floor) ? Math.Max(20, raw) : raw;
        return (face, face, false);
    }

    public bool IsMirror(int raw) => raw is >= 11 and <= 99 && raw % 11 == 0 && Has(Fragment.Mirror);

    public int CriticalSwordheart => Has(Fragment.SwordSong) ? 4 : 2;

    public int RegularSwordheart(int raw)
    {
        if (raw <= 0) return 0;
        bool seal = Has(Fragment.SevenSeal);
        if (raw % 7 == 0) return seal ? 2 : 1;
        return seal && (raw % 10 == 7 || raw / 10 == 7) ? 1 : 0;
    }

    public FateEffects Effects(int raw, bool critical, bool bow) => new(
        SelfHits: raw <= 10 && Has(Fragment.WildDie) ? 1 : 0,
        Bursts: critical && bow && Has(Fragment.HawkEye) ? 1 : 0,
        Draws: raw > 0 && raw % 10 == 0 && Has(Fragment.RoundNumber) ? 1 : 0);
}

/// <summary>Retain distinct hits and applications. Drawing is last and skipped if a hit was fatal.</summary>
public readonly record struct FateEffects(int SelfHits, int Bursts, int Draws)
{
    public static FateEffects operator +(FateEffects left, FateEffects right) =>
        new(left.SelfHits + right.SelfHits, left.Bursts + right.Bursts, left.Draws + right.Draws);

    public async ValueTask ResolveAsync(Func<bool> alive, Func<int, ValueTask> hitSelf,
        Func<int, ValueTask> applyFragileToAll, Func<int, ValueTask> draw)
    {
        for (int i = 0; i < SelfHits && alive(); i++) await hitSelf(7);
        for (int i = 0; i < Bursts && alive(); i++) await applyFragileToAll(2);
        if (Draws > 0 && alive()) await draw(Draws);
    }
}
