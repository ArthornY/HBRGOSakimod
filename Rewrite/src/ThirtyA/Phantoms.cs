using System.Collections.Immutable;
using System.Globalization;
using static System.FormattableString;

namespace HBRGOSakiMod.ThirtyA;

internal readonly record struct Gene(int Key, string Name, decimal Initial, decimal More,
    decimal Secondary = 0, decimal SecondaryMore = 0);

public readonly record struct Fusion(int Id, int Count, decimal FromParents = 0, decimal SecondaryFromParents = 0)
{
    internal Gene Data => Inheritance.Get(Id);
    public decimal Value(bool second = false)
    {
        var branch = second ? (Data.Secondary, Data.SecondaryMore, SecondaryFromParents)
            : (Data.Initial, Data.More, FromParents);
        return Math.Max(0, branch.Item3 + (Count == 0 ? 0 : branch.Item1 + (Count - 1) * branch.Item2));
    }

    internal string Encode() => Invariant($"{Id}:{Count}:{FromParents}:{SecondaryFromParents}");

    internal static IEnumerable<Fusion> Read(string data)
    {
        foreach (var token in data.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = token.Split(':');
            if (fields.Length is not (2 or 4) || !int.TryParse(fields[0], out int key) ||
                Inheritance.Get(key).Key == 0) continue;
            var count = PhantomEntry.Number(fields[1], 1_000_000);
            int whole = (int)count;
            if (fields.Length == 4)
                yield return new(key, whole, PhantomEntry.Number(fields[2]), PhantomEntry.Number(fields[3]));
            else
            {
                var gene = Inheritance.Get(key);
                yield return new(key, whole, (count - whole) * gene.Initial, (count - whole) * gene.Secondary);
            }
        }
    }
}

public sealed record PhantomEntry(int Serial, string Monster, int Rank = 1)
{
    public int Experience { get; init; }
    public int Upgrades { get; init; }
    public decimal ExtraAttack { get; init; }
    public decimal ExtraDefense { get; init; }
    public decimal ExtraHealth { get; init; }
    public decimal ExtraRoll { get; init; }
    public ImmutableSortedDictionary<int, Fusion> Effects { get; init; } = ImmutableSortedDictionary<int, Fusion>.Empty;

    public int Slots => Rank switch { 4 => 7, 2 => 5, _ => 4 };
    public int Value => Rank switch { >= 4 => 4, >= 2 => 2, _ => 1 };
    private static long Threshold(int earned) => 5L * earned * (earned + 3) / 2;
    // 10, 15, 20, ... experience per additional level.
    public int Level => 1 + (int)((Math.Sqrt(9 + 1.6 * Experience) - 3) / 2);
    public int Progress => Experience - (int)Threshold(Level - 1);
    public int Cost => 5 * (Level + 1);
    public decimal Roll => Level - 1 + ExtraRoll;
    public decimal Factor => Value switch { 4 => .7m, 2 => 1.2m, _ => 1.5m };
    public decimal Attack => Factor * ((Value == 4 ? 0 : Value == 2 ? 10 : 20) + ExtraAttack + 10m * (Level - 1)
        + Sum("AssassinRubyRaider","FuzzyWurmCrawler","TwigSlimeS","TwigSlimeM","CrestHopper","ClayKnocker",
            "Knocker","CatHorn","NeedleBird","CrowHorse","CrestHopperKiller","CatHornKiller","DiamondEyeball",
            "CorollaKnife","GiraffeHalo","ArachneLine","TheInsatiable*","SlimedBerserker*","MechaKnight*",
            "SoulNexus*","FlailKnight*","MagiKnight*","TestSubject*")
        - Bonus("TurretOperator", true) + 3 * Bonus("ScrollOfBiting", true));
    public decimal Defense => Math.Clamp(ExtraDefense + 5m * (Level - 1) + Sum("AxeRubyRaider", "Marionette",
        "MarionetteKiller", "BalbFlea", "ShrimpCrab", "LivingShield*", "OwlMagistrate*"), 0, 50);
    public decimal BonusHp => ExtraHealth + 5m * (Level - 1) + Sum("LeafSlimeS", "LeafSlimeM", "TwigSlimeS*",
        "TwigSlimeM*", "DecimillipedeSegment", "SlimedBerserker", "ScrollOfBiting*", "IvoryScooper", "PileGolemEdge", "SlimySerpent");
    public decimal BonusDp => Sum("SmallHopper","ClayKnocker*","Knocker*","TezukaSaki","OctopusTail",
        "OctopusTailKiller","BigotryGate","PillarGuardian");

    public decimal Bonus(string name, bool secondary = false) =>
        Effects.TryGetValue(Inheritance.Get(name).Key, out var effect) ? effect.Value(secondary) : 0;

    private decimal Sum(params string[] keys)
    {
        if (Effects.Count == 0) return 0;
        return keys.Sum(k => k.EndsWith('*') ? Bonus(k[..^1], true) : Bonus(k));
    }

    public int Maximum(int monsterHealth, int adjustment) => (int)Math.Clamp(
        Math.Max(1, monsterHealth / (Value == 4 ? 10 : 2)) + BonusHp + adjustment, 1, int.MaxValue);

    public static int Reward(long amount, bool ticket, bool familiarity = false)
    {
        amount = Math.Clamp(amount, 0, 1_000_000_000);
        if (familiarity) amount *= 2;
        return (int)Math.Min(1_000_000_000, ticket ? amount * 3 / 2 : amount);
    }

    public PhantomEntry Gain(long amount) => this with
    {
        Experience = (int)Math.Min(1_000_000_000, Experience + Math.Clamp(amount, 0L, 1_000_000_000))
    };

    public PhantomEntry LevelBy(int count)
    {
        int target = Math.Clamp(Level - 1 + Math.Clamp(count, -25000, 25000), 0, 25000);
        int progress = Math.Min(Progress, 9 + target * 5);
        return this with { Experience = (int)Math.Min(1_000_000_000, Threshold(target) + progress) };
    }

    // Generate a candidate first. The caller chooses traits if the cap is
    // exceeded and consumes the material only after accepting the candidate.
    public PhantomEntry Fuse(PhantomEntry material, string monster, bool full = false)
    {
        decimal ratio = full ? 1 : .5m;
        var next = Effects.ToBuilder();
        int key = Inheritance.Get(monster).Key;
        if (key != 0)
        {
            var prior = next.GetValueOrDefault(key, new Fusion(key, 0));
            next[key] = prior with { Count = Math.Min(1_000_000, prior.Count + 1) };
        }
        foreach (var (id, piece) in material.Effects)
        {
            var prior = next.GetValueOrDefault(id, new Fusion(id, 0));
            next[id] = prior with
            {
                FromParents = prior.FromParents + ratio * piece.Value(),
                SecondaryFromParents = prior.SecondaryFromParents + ratio * piece.Value(true)
            };
        }
        decimal growth = material.Level - 1;
        return this with
        {
            Upgrades = (int)Math.Min(int.MaxValue, (long)Upgrades + 1),
            ExtraAttack = ExtraAttack + ratio * (material.ExtraAttack + growth * 10),
            ExtraDefense = ExtraDefense + ratio * (material.ExtraDefense + growth * 5),
            ExtraHealth = ExtraHealth + ratio * (material.ExtraHealth + growth * 5),
            ExtraRoll = ExtraRoll + ratio * material.Roll,
            Effects = next.ToImmutable()
        };
    }

    public string Encode() => Invariant($"v4|{Serial}|{Upgrades}|{Experience}|{Value}|{ExtraAttack}|{ExtraDefense}|{ExtraHealth}|{ExtraRoll}|{string.Join(',', Effects.Values.Select(e => e.Encode()))}|{Monster}");

    internal static decimal Number(string s, decimal limit = 1_000_000_000) =>
        decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal n) ? Math.Clamp(n, 0, limit) : 0;

    public static IEnumerable<PhantomEntry> Parse(string saved)
    {
        var ids = new HashSet<int>();
        int fallback = 1;
        foreach (string row in saved.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.Split('|', row.StartsWith("v2|", StringComparison.Ordinal) ? 10 : 11);
            bool modern = fields[0] is "v3" or "v4";
            bool old = fields[0] == "v2";
            if ((modern && fields.Length != 11) || (old && fields.Length != 10)) continue;
            if (!modern && !old && fields.Length is not (1 or 3 or 8)) continue;
            string id = fields[^1];
            if (string.IsNullOrWhiteSpace(id)) continue;
            int Required(int index) => (int)Number(fields[index]);
            int serial = fields.Length == 1 ? 0 : Required(modern || old ? 1 : 0);
            if (serial == 0 || !ids.Add(serial))
            {
                while (!ids.Add(fallback)) fallback++;
                serial = fallback++;
            }
            int rank = modern || old ? Required(4) : fields.Length == 8 ? Required(3) : 1;
            var entry = new PhantomEntry(serial, id, rank >= 4 ? 4 : rank >= 2 ? 2 : 1);
            if (modern || old)
            {
                entry = entry with
                {
                    Upgrades = Required(2), Experience = Required(3), ExtraAttack = Number(fields[5]),
                    ExtraDefense = Number(fields[6]), ExtraHealth = Number(fields[7]),
                    ExtraRoll = modern ? Number(fields[8]) : 0,
                    Effects = Fusion.Read(fields[^2]).DistinctBy(f => f.Id).ToImmutableSortedDictionary(f => f.Id, f => f)
                };
            }
            else if (fields.Length >= 3)
            {
                entry = entry with { Upgrades = Required(1) };
                if (fields.Length == 8)
                    entry = entry with { Experience = Required(2), ExtraAttack = Number(fields[5]),
                        ExtraDefense = Number(fields[5]) / 2, ExtraHealth = Number(fields[6]) };
            }
            yield return entry;
        }
    }
}
