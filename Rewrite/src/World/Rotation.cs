using System.Collections.Frozen;

namespace HBRGOSakiMod.World;

public sealed record Spawn(string Species, int Variant = 0, int Start = 0);
public sealed record Formation(string Id, int Act, string Room, bool Weak, Spawn[] Members);
public sealed record Intent(string Name, int Normal, int Ascended, int Hits, int AscendedHits, string Traits)
{
    public string Id => Name + "_MOVE";
    public int Damage(bool hard) => hard ? Ascended : Normal;
    public int Count(bool hard) => hard ? AscendedHits : Hits;
}

public sealed record Choice(string Name, int Weight);
public sealed record TurnStep(Choice[] Options, bool Once, bool NeedsCharge)
{
    public static TurnStep[] Parse(string pattern) => pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(word => new TurnStep(word.TrimStart('*', '?').Split(',').Select(entry =>
        {
            var pair = entry.Split(':');
            return new Choice(pair[0], pair.Length == 1 ? 100 : int.Parse(pair[1]));
        }).ToArray(), word.Contains('*'), word.Contains('?'))).ToArray();
}

public sealed class Pattern(string armor, string exposed)
{
    public TurnStep[] Armored { get; } = TurnStep.Parse(armor);
    public TurnStep[] Broken { get; } = TurnStep.Parse(exposed);
}

public sealed record EnemyProfile(string Id, int Minimum, int Maximum, int ToughMinimum, int ToughMaximum,
    decimal Recovery, Pattern[] Variants, Intent[] Moves)
{
    public FrozenDictionary<string, Intent> ByName { get; } = Moves.ToFrozenDictionary(x => x.Name);
    public int Lives => Id switch { "FLAT_HAND" => 3, "SKULL_FEATHER" or "DEATH_SLUG" => 2, _ => 1 };
    public int NextLife(int phase, bool tough) => (Id, phase) switch
    {
        ("DEATH_SLUG", 1) => tough ? 330 : 300,
        ("SKULL_FEATHER", 1) => tough ? 1000 : 900,
        ("FLAT_HAND", 1 or 2) => tough ? 420 + 175 * phase : 350 + 140 * phase,
        _ => 0
    };
    public static int Explosion(decimal dp, decimal limit) =>
        limit <= 0 || dp < limit * .25m ? 9 : dp < limit * .5m ? 16 : dp < limit * .75m ? 25 : 51;
}

public sealed class Rotation
{
    public int Index { get; private set; }
    public bool Exposed { get; private set; }
    public int Variant { get; private set; }
    private readonly HashSet<(bool, int)> seen = [];
    public void Reset(int variant, int start = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(variant);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        Variant = variant;
        Index = start;
        Exposed = false;
        seen.Clear();
    }
    public Intent Next(EnemyProfile foe, bool depleted, bool charged, Func<int, int> roll)
    {
        var moves = foe.Variants[Variant];
        bool broken = depleted && moves.Broken.Length != 0;
        if (Exposed != broken) { Exposed = broken; Index = 0; }
        var table = broken ? moves.Broken : moves.Armored;
        for (int tried = 0; tried < table.Length; tried++)
        {
            int step = Index % table.Length;
            Index = (step + 1) % table.Length;
            var group = table[step];
            if (group.NeedsCharge && !charged || group.Once && !seen.Add((broken, step))) continue;
            if (group.Options.Length == 1) return foe.ByName[group.Options[0].Name];
            int total = group.Options.Sum(option => option.Weight);
            int value = roll(total);
            if ((uint)value >= total) throw new ArgumentOutOfRangeException(nameof(roll));
            foreach (var option in group.Options)
                if ((value -= option.Weight) < 0) return foe.ByName[option.Name];
        }
        return foe.ByName[table[^1].Options[0].Name];
    }
}
