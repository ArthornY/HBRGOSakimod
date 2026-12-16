using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Runs;

namespace HBRGOSakiMod.Presentation;

/// <summary>Visual quote only. The card may still be blocked by stars or another play condition.</summary>
public readonly record struct CostBadge(int Energy, long Hearts, bool Enough, bool Chase)
{
    public const string Icon = "res://images/powers/swordheart_power.png";
    public static CostBadge Read(Fighter hero, int available, int cost, bool attack, bool overclock)
    {
        bool chase = attack && (hero.CanChase || overclock && hero.Stance is { Current: Form.Dual, Switches: > 0 });
        int energy = Math.Max(0, available);
        if (cost <= energy || !hero.MagicMode && hero.Power(Card.MagicSwordUniversality) <= 0)
            return new(cost, 0, true, chase);
        long hearts = (long)(cost - energy) * hero.HeartFactor;
        return new(energy, hearts, hearts <= hero.Hearts, chase);
    }
}

public readonly record struct ProposalSeal(bool Sealed, bool WholeBattle, int Hearts)
{
    public static string Picture(string name) => $"res://images/ui/thirty_g_proposal/{name}.png";
    public static ProposalSeal Read(int status, int permanent, bool miya) => status < 0
        ? new(true, miya || status == -2, 0)
        : new(false, false, Math.Min(2, Math.Clamp(permanent, 0, 2) + (status > 0 ? 1 : 0)));
    public bool Revives(ProposalSeal next) => Sealed && !WholeBattle && !next.Sealed && next.Hearts > 0;
}

public readonly record struct Revival(float Grey, float Rise, float Spirit, float Stamp, float Flash, float Tag)
{
    public const float End = 2.3f;
    public static Revival At(float time)
    {
        static float Ramp(float time, float start, float end) => Math.Clamp((time - start) / (end - start), 0, 1);
        static float Fade(float x) => 1 - x * x * (3 - 2 * x);
        return new(Fade(Ramp(time, .95f, 1.25f)), Fade(Ramp(time, .35f, .95f)),
            1 - Ramp(time, .85f, 1), 1 - Ramp(time, .95f, 1.2f),
            .59f * Ramp(time, .92f, .95f) * (1 - Ramp(time, .95f, 1.3f)),
            Ramp(time, 1.05f, 1.25f) * (1 - Ramp(time, 1.9f, 2.2f)));
    }
}
