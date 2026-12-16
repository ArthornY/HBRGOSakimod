using System.Text.Json;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Garden;

public readonly record struct Skills(int Mask)
{
    public bool Has(int index) => (uint)index < 8 && (Mask & 1 << index) != 0;
    public int Count => System.Numerics.BitOperations.PopCount((uint)Mask);

    public bool Allows(Member member, int effect)
    {
        var card = Gallery.Get(member);
        return effect >= 0 && effect < card.Candidates && Count < card.Limit && !Has(effect) &&
            (member, effect) switch
            {
                (Anon, 5) => Has(4),
                (Soyo, 1) => Has(0),
                (TezukaSaki, 3) => !Has(0),
                (TezukaSaki, 0) => !Has(3),
                _ => true
            };
    }

    public static Skills Read(IEnumerable<int> effects)
    {
        int bits = 0;
        foreach (int effect in effects)
            if ((uint)effect < 8) bits |= 1 << effect;
        return new(bits);
    }

    public bool CanLearn(Member member, int skill, Skills reserved = default) =>
        Allows(member, skill) && !reserved.Has(skill) && !(member == TezukaSaki &&
            (skill == 0 && reserved.Has(3) || skill == 3 && reserved.Has(0)));

    public int[] Offers(Member member, Func<int, int> draw, Skills blocked = default)
    {
        var remaining = new List<int>();
        for (int id = 0; id < Gallery.Get(member).Candidates; id++)
            if (CanLearn(member, id, blocked)) remaining.Add(id);
        int[] result = new int[Math.Min(3, remaining.Count)];
        for (int i = 0; i < result.Length; i++)
        {
            int choice = remaining.Count == 1 ? 0 : draw(remaining.Count);
            result[i] = remaining[choice];
            remaining.RemoveAt(choice);
        }
        return result;
    }

    public bool CostsX(Member member) => member == Charlotta || member == Ruka && Has(4) ||
        member == TezukaSaki && Has(3);

    public bool Discount(Member member) => Has(member switch
    {
        Taki => 6, Anon => 0, Soyo or Megumi => 2, Yuki => 5, Tama or Sumomo or Nanami => 3,
        Erika or Seika => 4, Kozue => 1,
        Tsukasa or Karen or TezukaSaki or Byakko or Ichigo or Wakki or Yayoi or Adelheid or Miko or Seira
            or Misato or Iroha or Risa or Akari or Aina or Nina or Minori or Isuzu or Mua or Yuina or Miya
            or Monaka or Satomi or Chie or Hisame or Mion or Kanata or Shiki or Chiroru or Inori or Maki
            or Carol or Irene or Maria or Vritika or Yingxia => 0,
        _ => -1
    });

    public int Orchestra(IEnumerable<Member> roster)
    {
        int others = roster.Where(item => item != Shiki).Distinct().Take(5).Count();
        return Math.Max(Has(2) ? 65 : 0, (Has(1) ? 75 : 50) + others * (Has(5) ? 10 : 5));
    }

    public bool All(Member member, int servants = 0) => member switch
    {
        Ruka => Has(0), Karen or TezukaSaki or Irene or Carol or Seika => Has(2),
        Shiki => Has(2) && !Has(3),
        Sumomo => Has(4), Wakki => Has(6) && servants >= 6,
        Miko or Akari or Nina or Minori or Charlotta or Risa => Has(1),
        _ => Gallery.Get(member).Target == Aim.All
    };
}

/// <summary>One run-wide order for each card ID. Preserve unknown entries from other versions.</summary>
public sealed class Album
{
    private readonly SortedDictionary<string, int[]> items = new(StringComparer.Ordinal);
    public Album(string? saved = null)
    {
        if (string.IsNullOrWhiteSpace(saved)) return;
        try
        {
            var input = JsonSerializer.Deserialize<Dictionary<string, int[]?>>(saved);
            if (input != null)
                foreach (var pair in input) items[pair.Key] = pair.Value ?? [];
        }
        catch (JsonException) { /* Derive missing entries from real deck cards. */ }
    }
    public string Save() => JsonSerializer.Serialize(items);

    public static int[] Normalize(Member member, IEnumerable<int> source)
    {
        var accepted = new List<int>();
        foreach (int effect in source)
            if (Skills.Read(accepted).Allows(member, effect)) accepted.Add(effect);
        return [.. accepted];
    }

    public int[] Effects(Member member, IEnumerable<int>? fallback = null) =>
        Normalize(member, items.TryGetValue(Gallery.Get(member).Key, out var value) ? value : fallback ?? []);

    public void Set(Member member, IEnumerable<int> effects) => items[Gallery.Get(member).Key] = Normalize(member, effects);

    // A temporary loss never invalidates a prerequisite that is still needed when the
    // hidden skill returns. Combat-only losses leave the permanent record untouched.
    public static int[] Removable(Member member, IReadOnlyList<int> learned, Skills pending = default)
    {
        var known = new Skills(Skills.Read(learned).Mask | pending.Mask);
        return learned.Where(id => (member, id) switch
        {
            (Anon, 4) => !known.Has(5),
            (Soyo, 0) => !known.Has(1),
            _ => true
        }).ToArray();
    }

    public static int[] Visible(IEnumerable<int> mastered, Skills hidden) =>
        mastered.Where(i => !hidden.Has(i)).ToArray();

    public static int[] Merge(Member member, int[] mastered, int[] visible, Skills hidden) =>
        Normalize(member, mastered.Where(i => hidden.Has(i) || visible.Contains(i)).Concat(visible.Except(mastered)));

    public static string Meet(string? saved, IEnumerable<string> actors) =>
        string.Join(',', (saved ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Concat(actors.Where(Gallery.ByActor.ContainsKey)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    public static IReadOnlyList<Memory> Encounters(string? saved)
    {
        var known = (saved ?? "").Split(',').ToHashSet(StringComparer.Ordinal);
        return Gallery.All.Where(m => known.Contains(m.Actor)).ToArray();
    }
}

public readonly record struct RosterSet(ulong Cards)
{
    public static RosterSet From(IEnumerable<Member> members) =>
        new(members.Aggregate(0UL, (bits, member) => bits | 1UL << (int)member));
    public bool Has(Member member) => (Cards & (1UL << (int)member)) != 0;
    public int Count(Squad squad)
    {
        int count = 0;
        foreach (var card in Gallery.All)
            if (Has(card.Id) && card.BelongsTo(squad)) count++;
        return count;
    }
    public bool Snack => Has(Rana) && Has(Byakko);
    public bool Family => Has(Ichigo) && Has(Sumomo);
    public bool Familiar => Has(Wakki) && Has(Yayoi);
    public int Bonds => (Snack ? 1 : 0) + (Family ? 1 : 0) + (Familiar ? 1 : 0);
    public int Chatter => Count(Squad.A31) / 2;
    public int Cavalry => Math.Min(2, Count(Squad.C31) / 2);
    public int Cross => Count(Squad.X31) / 2;
    public int AwardLevels => Count(Squad.MyGo) switch { >= 5 => 2, >= 3 => 1, _ => 0 };
}

public readonly record struct ShopQuote(int Gold, bool First, int Slots)
{
    public static ShopQuote Price(int gold, bool craft, bool charm, bool first, int allies, Skills skills)
    {
        decimal cost = gold * (skills.Has(0) ? .90m : 1m);
        if (craft && allies >= 3 && skills.Has(3)) cost *= .80m;
        if (first && skills.Has(5)) cost /= 2;
        return new(Math.Max(1, (int)cost), first, craft && !charm && skills.Has(1) ? 1 : 0);
    }
    public int Quality(int stars, int act, int die, bool firstCraft, Skills skills) =>
        Math.Clamp((firstCraft && skills.Has(2) ? Math.Clamp(act + 3, 4, 6) : stars) + (die <= 30 ? 1 : 0), 1, 6);
    public int Refund(int die, Skills skills) => skills.Has(4) && die > 50 ? Gold / 2 : 0;
    public int Reroll => Math.Max(1, Gold / 2);
}
