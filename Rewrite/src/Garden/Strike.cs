using HBRGOSakiMod.Combat;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Garden;

/// <summary>Immutable inputs keep hover previews independent of RNG and counters.</summary>
public readonly record struct Measure
{
    public int Alive { get; init; }
    public bool Broken { get; init; }
    public bool AnyBroken { get; init; }
    public bool Single { get; init; }
    public bool Cancer { get; init; }
    public bool HasBuff { get; init; }
    public bool Overdrive { get; init; }
    public bool First { get; init; }
    public bool HighDestruction { get; init; }
    public bool Negative { get; init; }
    public int Buffs { get; init; }
    public int X { get; init; }
    public int Die { get; init; }
    public int Morale { get; init; }
    public int Servants { get; init; }
    public int PriorTypes { get; init; }
    public int PriorMemories { get; init; }
    public int PriorCards { get; init; }
    public int Belief { get; init; }
    public int Growth { get; init; }
    public int Removed { get; init; }
    public int OtherF { get; init; }
    public decimal DpRatio { get; init; }
}

public readonly record struct Volley(Hit Strike, int Hits, bool Area)
{
    public static Volley For(Memory card, Skills s, Measure m)
    {
        var id = card.Id;
        int n = card.Hits;
        decimal skill = card.Skill;
        decimal damage = 1, dp = 1, hp = 1, rate = 1, power = 1;
        bool U(int i) => s.Has(i);
        switch (id)
        {
            case Rana:
                if (U(5)) n++;
                if (U(6) && m.HasBuff) damage *= 1.5m;
                break;
            case Ruka: if (U(4)) n = m.X; break;
            case Karen:
                dp = 1.5m;
                if (U(3)) rate *= 2;
                if (U(4) && m.Broken) { damage *= 1.5m; rate *= 2; }
                if (U(5)) n++;
                break;
            case TezukaSaki: if (U(3)) n = m.X; break;
            case Byakko:
                rate = 1.5m;
                if (U(1)) damage *= 1.5m;
                if (U(2)) { n++; damage *= 1.5m; }
                if (U(3) && m.Single) n++;
                break;
            case Ichigo:
                if (U(1) && m.Single) damage *= 2;
                hp = U(3) ? 1.5m : 1.3m;
                if (U(4)) skill += m.Growth * 10m;
                if (U(5) && m.Morale >= 5) n *= 2;
                break;
            case Sumomo:
                dp = 1.3m;
                if (U(4)) n = 3;
                if (U(5)) { n++; rate *= 2; }
                break;
            case Wakki:
                hp = U(3) && m.Servants >= 3 ? 1.5m : 1.3m;
                if (U(1) && m.Broken) rate *= 2;
                if (U(2) && m.AnyBroken) damage *= 1.25m;
                if (U(5) && m.First) damage *= 1.5m;
                if (U(6) && m.Servants >= 6) n = 6;
                break;
            case Yayoi:
                dp = U(1) ? 1.6m : 1.3m;
                if (U(1)) damage *= 1 + .05m * m.Servants;
                if (U(3) && m.Die > 0) damage *= m.Die > 30 ? 2 : 0;
                if (U(6) && m.First) damage *= 2;
                break;
            case Adelheid:
                rate = 4.8m;
                if (U(2)) { n = 4; power += 2; }
                if (U(5) && m.Overdrive) { rate *= 1.2m; damage *= 1.05m; }
                if (U(6)) skill += m.Growth;
                break;
            case Misato:
                if (U(2) && m.Overdrive) damage *= 2;
                if (U(6)) skill += m.Growth;
                break;
            case Fubuki:
                if (U(1)) { skill = 80; rate = 1.4m; }
                if (U(5)) damage *= 1 + .75m * (1 - Math.Min(1, m.DpRatio));
                if (U(6)) n += Math.Min(2, m.PriorTypes);
                break;
            case Akari:
                if (U(4) && !m.Negative) { damage *= 1.5m; rate *= 3; }
                if (U(5)) { skill = 50; n = 5; }
                break;
            case Aina:
                rate = U(1) ? 1.6m : 1.2m;
                if (U(1)) skill = 232;
                if (U(6) && m.AnyBroken) rate *= 2;
                break;
            case Nina:
                rate = U(3) ? 8 : 4;
                if (U(4) && m.HighDestruction) damage *= 1.25m;
                if (U(6)) damage *= 1 + .1m * m.Buffs;
                break;
            case Minori:
                hp = 1.3m;
                if (U(1)) { n = 1; skill = 396; rate = 2.2m; }
                break;
            case Yotsuha: rate = 1.4m; break;
            case Isuzu: rate = U(1) ? 1.6m : 1.2m; break;
            case Mua: rate = 1.6m; break;
            case Yuina:
                hp = 1.5m;
                if (U(3)) power += 3;
                if (U(6)) skill += m.Growth * 40m;
                break;
            case Monaka:
                damage *= 1 + .16m * Math.Min(m.Belief, 10);
                if (U(2) && m.Belief >= 5) hp = 1.5m;
                if (U(6) && m.Belief >= 10) damage *= 2;
                break;
            case Satomi:
                if (U(1) && m.Broken) { n = 3; skill = 200; power += 2; }
                break;
            case Hisame:
                if (!m.Cancer) { n = 1; skill = 325; hp = U(2) ? 2m : 1.5m; if (U(1)) damage *= 1.5m; }
                else dp = 1.3m;
                if (U(6)) skill += 15m * m.Growth;
                break;
            case Kanata: rate = 24; if (U(1)) dp = 1.3m; break;
            case Shiki: rate = 1.6m; break;
            case Inori:
                rate = 1.5m;
                if (U(4) && m.PriorCards == 0) damage *= 1.5m;
                if (U(6)) skill += m.OtherF * 10m;
                break;
            case Maki: rate = U(1) ? 4m : 1.8m; break;
            case Carol:
                hp = U(4) ? 1.5m : 1.3m;
                rate = 2.375m;
                if (U(6) && m.DpRatio > 0) damage *= 1.3m;
                break;
            case Irene:
                dp = 1.3m;
                if (U(3)) damage *= 1.5m;
                if (U(6)) damage *= 1 + .1m * m.Removed;
                break;
            case Maria: rate = 1.625m; damage *= 1 + .16m * m.Belief; break;
            case Vritika: rate = 1.2m; break;
            case Charlotta:
                skill *= m.X + (U(0) ? 1 : 0) + (U(5) ? Math.Min(2, m.PriorMemories) : 0);
                break;
        }
        var hit = Hit.Skill(skill, card.Divisor) with
        {
            DpMultiplier = dp, HpMultiplier = hp, BreakPower = power,
            DestructionGainMultiplier = rate, FinalMultiplier = damage
        };
        return new(hit, Math.Max(0, n), s.All(id, m.Servants));
    }
}
