using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Shared;

namespace HBRGOSakiMod.Garden;

/// <summary>The spirit uses a normal enemy's spawn health, irrespective of its summoner's HP.</summary>
public readonly record struct SpiritStats(int Hp, int Dp, int Inspiration, int Smile)
{
    public static SpiritStats Summon(decimal fullHp, Skills learned)
    {
        int hp = (int)decimal.Floor(Math.Clamp(fullHp * (learned.Has(6) ? .6m : .3m), 1m, int.MaxValue));
        return Living(hp, learned);
    }

    public static SpiritStats Living(int hp, Skills learned) =>
        new(hp, hp / 5, learned.Has(0) ? 15 : 0, learned.Has(5) ? 15 : 0);

    public Hit Empower(Hit attack) => attack with
    {
        TemporaryPercent = attack.TemporaryPercent + Inspiration,
        AttackPercent = attack.AttackPercent + Smile
    };

    // Even the last point of DP stops an entire hit. Block always resolves before the shell.
    public static (int Remaining, decimal Blocked) Deflect(int current, decimal incoming, decimal block, bool bypass)
    {
        if (bypass || current <= 0 || incoming <= block) return (current, block);
        return (current - (int)Math.Min(current, decimal.Ceiling(incoming - block)), incoming);
    }

    public static bool Eligible(string name, bool visible) => visible && name is not
        ("BattleFriendV1" or "BattleFriendV2" or "BattleFriendV3" or "GasBomb" or "TorchHeadAmalgam" or
         "KinFollower" or "Rocket" or "EyeWithTeeth" or "Crusher" or "Parafright" or "ToughEgg" or
         "Zapbot" or "Stabbot" or "Guardbot" or "Noisebot" or "Osty" or "RedCrimson");
}

public static class BoostUp
{
    public static Requirement FormOf(Technique move) => move switch
    {
        Technique.MimicFullBodyShot => Requirement.Bow,
        Technique.FocusedShot => Requirement.None,
        _ => SharedRules.Mode(move)
    };

    public static Requirement[] Dominant(IEnumerable<Technique> deck)
    {
        var counts = deck.Select(FormOf).Where(form => form != Requirement.None)
            .GroupBy(form => form).ToDictionary(g => g.Key, g => g.Count());
        if (counts.Count == 0) return [];
        int max = counts.Values.Max();
        return counts.Keys.Where(form => counts[form] == max).Order().ToArray();
    }

    public static bool Discount(Technique move, IEnumerable<Technique> deck, bool used, bool costsX, decimal price) =>
        !used && !costsX && price > 0 && Dominant(deck).Contains(FormOf(move));

    public static int Torque(int handCount, Skills skills) => skills.Has(2) && handCount > 5 ? 15 : 0;
}

public sealed class GardenHits(bool reunion, bool truth, int energy)
{
    private int charge = truth ? Math.Max(0, energy) : 0;
    public int Next()
    {
        int hits = (reunion ? 1 : 0) + charge;
        charge = 0;
        return hits;
    }
}
