using System.Numerics;
using System.Text.Json;
using static HBRGOSakiMod.Hotaru.Gun;

namespace HBRGOSakiMod.Hotaru;

public enum Gun { Happiness, Coffin, Contest, Longing, Absolution, Endgame }
public enum Retirement { None, Sacrifice, Redemption }
public enum Phase { Start, End, Activate, Fire, Salvo }

/// <summary>Persistent upgrades and the current soul pool have independent lifetimes.
/// All mutators use the same checks for a local or a remote request.</summary>
public sealed class Battery
{
    public static readonly IReadOnlyList<Gun> Originals = Array.AsReadOnly(Enum.GetValues<Gun>()[..5]);
    public int[] Levels { get; } = new int[5];
    public int[] Souls { get; } = [50,50,50,50,50];
    public int[] Earned { get; } = new int[5];
    public int Retired { get; set; }
    public int Decisions { get; set; }
    public int First { get; set; } = -1;
    public int Offers { get; set; }
    public bool Declined { get; set; }
    public int Millsage { get; set; } = 1;
    public int Rainbow { get; set; } = 1;
    public decimal Permanent { get; set; }
    public string LastRoom { get; set; } = "";
    public int Count => BitOperations.PopCount((uint)Retired & 31);
    public int Sign => Count == 0 ? 0 : Math.Sign(Millsage - Rainbow);
    public bool Lost(Gun kind) => kind < Endgame && (Retired & (1 << (int)kind)) != 0;
    public Retirement Fate(Gun kind) => Lost(kind) ? (Retirement)((Decisions >> (2 * (int)kind)) & 3) : Retirement.None;
    public int Level(Gun kind) => kind == Endgame || Lost(kind) ? 0 : Levels[(int)kind];
    public int Max(Gun kind) => kind == Endgame ? Sign > 0 ? 80 : 50 + 10 * Count :
        (int)Math.Clamp(50L + 10 * Levels[(int)kind] + Earned[(int)kind], 0, int.MaxValue);
    public int Soul(Gun kind) => kind == Endgame ? Max(kind) : Math.Clamp(Souls[(int)kind], 0, Max(kind));

    public bool Upgrade(Gun kind, int expected, int available)
    {
        if (kind >= Endgame || kind < 0 || available < 1 || Lost(kind) || Level(kind) != expected || expected >= 7)
            return false;
        int now = Soul(kind);
        Levels[(int)kind]++;
        Souls[(int)kind] = (int)Math.Min(now + 10L, Max(kind));
        return true;
    }

    public bool Offer(Gun kind)
    {
        if (Declined || Level(kind) != 7 || (Offers & (1 << (int)kind)) != 0) return false;
        Offers |= 1 << (int)kind;
        return true;
    }

    public bool Retire(Gun kind, Retirement choice)
    {
        if (Level(kind) != 7 || choice is not (Retirement.Sacrifice or Retirement.Redemption)) return false;
        if (Count == 0) First = (int)kind;
        Retired |= 1 << (int)kind;
        int shift = 2 * (int)kind;
        Decisions = (Decisions & ~(3 << shift)) | ((int)choice << shift);
        if (choice == Retirement.Sacrifice)
        {
            Rainbow = Math.Min(6, Rainbow + 1);
            Permanent += Soul(kind);
        }
        else Millsage = Math.Min(6, Millsage + 1);
        return true;
    }

    public void Critical(Gun kind)
    {
        if (kind >= Endgame || Lost(kind)) return;
        int prior = Soul(kind);
        int i = (int)kind;
        Earned[i] = (int)Math.Min(int.MaxValue, Earned[i] + 1L);
        Souls[i] = (int)Math.Min(Max(kind), prior + 1L);
    }

    public bool Wear(string room, int amount)
    {
        if (room.Length == 0 || room == LastRoom || amount <= 0) return false;
        LastRoom = room;
        Shift(-amount);
        return true;
    }

    public void Shift(int delta)
    {
        foreach (var gun in Originals)
            if (!Lost(gun)) Souls[(int)gun] = (int)Math.Clamp((long)Soul(gun) + delta, 0, Max(gun));
    }

    public int FinalDamage
    {
        get
        {
            if (Sign == 0) return 0;
            if (Sign > 0) return Enumerable.Range(1, Count).Aggregate(1, (a,b) => a * b);
            return Lost(Happiness) ? (int)Math.Pow(3, Count) - 1 : 1 << Count;
        }
    }

    public int FinalHits(bool opening) => opening
        ? (Sign > 0 ? 1 : 0) + (Sign != 0 && Lost(Absolution) ? 1 : 0) : Sign < 0 ? 1 : 0;
}

public sealed class GunState
{
    public decimal HappinessDamage { get; set; }
    public decimal NextHappinessIncrease { get; set; } = 1;
    public decimal BaseDamageBonus { get; set; }
    public decimal BaseBlockBonus { get; set; }
    public decimal PendingReplyBlock { get; set; }
    public int PendingReplyDraw { get; set; }
    public int PendingLightVulnerable { get; set; }
    public int PendingLightFragile { get; set; }
    public List<int> PendingRollBonuses { get; set; } = [];
    public int PendingActionRepeats { get; set; }
    public int RecalledUpgradeLevel { get; set; }
    public int RecalledSoulPercent { get; set; }
    public int RecalledSoulMaximumBonus { get; set; }
    public decimal Amplification { get; set; }

    public void AddBase(decimal amount)
    {
        BaseDamageBonus += amount;
        BaseBlockBonus += amount;
    }

    public decimal Grow(int extra = 0)
    {
        const decimal ceiling = 18446744073709551616m;
        decimal increment = Math.Clamp(NextHappinessIncrease, 0, ceiling);
        decimal before = HappinessDamage;
        HappinessDamage = Math.Min(ceiling, before + increment + Math.Max(0, extra));
        NextHappinessIncrease = Math.Min(ceiling, increment + 1);
        return HappinessDamage - before;
    }

    public void Charge(int count)
    {
        if (count > 0) PendingActionRepeats = (int)Math.Min(int.MaxValue - 1, (long)PendingActionRepeats + count);
    }

    public int Take()
    {
        int n = PendingActionRepeats;
        PendingActionRepeats = 0;
        return 1 + n;
    }
}

public readonly record struct ActionSlot(Gun Gun, bool Extra);
public readonly record struct Intent(int Hits, decimal Damage, int Block, bool Growth = false);
public sealed class Wing
{
    public GunState[] Cannons { get; set; } = Enum.GetValues<Gun>().Select(_ => new GunState()).ToArray();
    public int PhaseVersion { get; set; } = 2;
    public int LastNaturalStartTurn { get; set; }
    public int LastNaturalEndTurn { get; set; }
    public bool EndRewardPending { get; set; } = true;
    public GunState this[Gun gun] => Cannons[(int)gun];

    public static Wing Load(string text)
    {
        Wing? wing;
        try { wing = JsonSerializer.Deserialize<Wing>(text); }
        catch (JsonException) { return new(); }
        if (wing?.Cannons == null) return new();
        wing.Cannons = Enum.GetValues<Gun>().Select(g => wing.Cannons.ElementAtOrDefault((int)g) ?? new()).ToArray();
        foreach (var item in wing.Cannons)
        {
            item.PendingActionRepeats = Math.Clamp(item.PendingActionRepeats, 0, int.MaxValue - 1);
            item.PendingRollBonuses ??= [];
            item.RecalledUpgradeLevel = Math.Clamp(item.RecalledUpgradeLevel, 0, 7);
        }
        return wing;
    }

    public bool Available(Gun g, Battery b) => g == Endgame ? b.Sign != 0 : !b.Lost(g) || this[g].RecalledUpgradeLevel > 0;
    public int Level(Gun g, Battery b) => Math.Max(b.Level(g), this[g].RecalledUpgradeLevel);
    public int Soul(Gun g, Battery b) => this[g].RecalledUpgradeLevel > 0 ? this[g].RecalledSoulPercent : b.Soul(g);
    public void Gain(Gun g, Battery b)
    {
        if (this[g].RecalledUpgradeLevel == 0) b.Critical(g);
        else { this[g].RecalledSoulPercent++; this[g].RecalledSoulMaximumBonus++; }
    }

    public Intent Plan(Gun g, Phase phase, Battery b)
    {
        int level = Level(g,b);
        bool start = phase == Phase.Start;
        if (!Available(g,b)) return default;
        return g switch
        {
            Happiness when phase is Phase.Fire or Phase.Salvo => new(level == 7 ? 2 : 1, this[g].HappinessDamage, 0),
            Happiness when !start => new(0,0,0,true),
            Coffin when start => new(0,0,4),
            Contest when !start => new(level == 7 ? 2 : 1,2,0),
            Longing => start ? new(0,0,3) : new(1,3,0),
            Absolution => start ? new(3,1,0) : new(level >= 1 ? 3 : 1,2,0),
            Endgame => new(b.FinalHits(start),b.FinalDamage,0),
            _ => default
        };
    }

    // Take each repeat counter once at the beginning of the batch. New charges
    // received during a reaction belong to the next action, never this loop.
    public IEnumerable<ActionSlot> Schedule(Battery b, IEnumerable<Gun> guns, Phase phase)
    {
        var schedule = guns.Distinct().Where(g => Available(g,b) && (phase switch
        {
            Phase.Activate => true,
            Phase.Fire => g == Happiness,
            Phase.Salvo => g != Coffin,
            _ => Plan(g,phase,b) is { Hits: > 0 } or { Block: > 0 } or { Growth: true }
        })).Select(g => (Gun: g, Times: this[g].Take())).ToArray();
        for (int round = 0; schedule.Any(s => s.Times > round); round++)
            foreach (var order in schedule)
                if (order.Times > round) yield return new(order.Gun, round > 0 || phase is not (Phase.Start or Phase.End));
    }

    public static Gun[] Pick(IReadOnlyList<Gun> active, int requested, Func<int,int> next)
    {
        var pool = active.Distinct().ToList();
        var result = new List<Gun>();
        while (result.Count < requested && pool.Count != 0)
        {
            int i = next(pool.Count);
            result.Add(pool[i]);
            pool.RemoveAt(i);
        }
        return result.ToArray();
    }
}
