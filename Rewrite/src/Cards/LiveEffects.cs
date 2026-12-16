using HBRGOSakiMod.Combat;

namespace HBRGOSakiMod.Cards;

public static class LiveEffects
{
    // Each face is a separate attack. Its counters are sampled immediately before it begins.
    public static Attack Refresh(Attack attack, Situation state, int brokenNow, int breaksNow, int chargeNow, int livingNow)
    {
        if (attack.BowVolley) attack = attack with { Hits = 3 + Math.Max(0, brokenNow) };
        if (attack.PerBreak > 0) attack = attack with { Amount = 8m + (decimal)attack.PerBreak * breaksNow };
        if (attack.UseCharge) attack = attack with { Amount = Math.Max(0, chargeNow) };
        if (livingNow == 1 && state.Stance.Current == Form.Bow)
            attack = attack with { BowFactor = state.Has(Card.DualSwordsEnhancement) ? 1.5m : 1.25m };
        return attack;
    }
}

public static class GhostPhase
{
    // The partial derivative shield uses the reference DP (2/7 of HP divided by
    // the standard 30% share), independent of the ordinary shell percentage.
    public static Combatant Shield(Combatant initial, int act, EnemyScaling scaling, int ascension)
    {
        decimal dp = initial.MaxHp * 20m / 21m;
        decimal growth = 1 + Math.Clamp(scaling.ShellGrowthPercent, 0, 1000) / 100m;
        for (int i = 1; i < act && growth > 1 && dp < Combatant.StatLimit; i++) dp *= growth;
        if (ascension >= 10) dp *= 1.5m;
        return Combatant.Enemy(initial.MaxHp, Math.Max(1, decimal.Floor(dp)), initial.Tier);
    }

    public static Combatant Tick(Combatant body, bool permanent) => permanent ? body : body.TickBreak();

    public static Hit Incoming(Hit hit, bool active)
    {
        if (!active || hit.Route == HitRoute.DpOnly) return hit;
        return hit.Kind == HitKind.Fixed || hit.Route == HitRoute.HpOnly
            ? hit with { Units = hit.Units * 1.5m } : hit with { FinalMultiplier = hit.FinalMultiplier * 1.5m };
    }
    public static int HammerHits(bool active) => active ? 2 : 1;
    public static decimal PiercingBonus(bool active, int vulnerable) => active ? 2m * Math.Max(0, vulnerable) : 0;
}
