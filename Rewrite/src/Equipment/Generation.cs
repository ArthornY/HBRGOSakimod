using System.Collections.Immutable;
using static HBRGOSakiMod.Equipment.AttributeId;

namespace HBRGOSakiMod.Equipment;

public enum RoomRank { Ordinary, Elite, Boss }
public readonly record struct Parcel(Item? Item, int Openers = 0, int Stones = 0);
public readonly record struct ShopContext(ulong Seed, int Act, int Gold, bool Fighting = false, bool Mari = false,
    Garden.Skills Skills = default, int Allies = 0)
{
    public int Tier => Catalog.Tier(Act);
}
public readonly record struct BattleDrop(ulong Seed, string Room, int Act, RoomRank Rank, bool GoldHopper)
{
    public string Receipt(int index) => $"gear:{Room}:{index}";
}

// Counter-based SplitMix64. Room drops and paid rolls use independent streams.
// The room key, never an item chosen by the client, determines a reward.
internal sealed class GearDice
{
    private const ulong Increment = 0x9e3779b97f4a7c15;
    private readonly ulong seed;
    internal int Count { get; private set; }
    internal GearDice(ulong playerSeed, int step = 0, string? room = null)
    {
        Count = step;
        seed = unchecked(playerSeed * Increment + 1212305991UL);
        if (room == null) return;
        ulong folded = 1469598103934665603;
        foreach (char character in room) folded = unchecked((folded ^ character) * 1099511628211UL);
        seed ^= folded;
    }
    internal int Next(int n)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n,1);
        unchecked
        {
            ulong v = seed + (ulong)++Count * Increment;
            v = (v ^ v >> 30) * 0xbf58476d1ce4e5b9;
            v = (v ^ v >> 27) * 0x94d049bb133111eb;
            return (int)((v ^ v >> 31) % (uint)n);
        }
    }
    private int Draw(params int[] weights)
    {
        int ticket = Next(weights.Sum());
        for (int i = 0; i < weights.Length; i++)
            if ((ticket -= weights[i]) < 0) return i;
        throw new InvalidDataException("No positive equipment weights.");
    }

    internal Gem Gem()
    {
        AttributeId[] stats = [Dp,Strength,Dexterity,Vitality,Spirit,Intelligence,Luck,CriticalRate];
        return new(stats[Next(stats.Length)],1 + Draw(55,30,15));
    }

    private Item Create(Gear gear, bool extra = false)
    {
        var rolled = gear.Table.Select(t => t.Weights != null ? Draw(t.Weights) : Next(t.Values.Length)).ToImmutableArray();
        int count = gear.Slot is Slot.Chip or Slot.Charm ? 0 :
            Math.Min(gear.Sockets, Draw(50,30,15,5) + (extra ? 1 : 0));
        return new(0,gear.Key,rolled,[.. Enumerable.Range(0,count).Select(_ => Gem())]);
    }

    private Gear Pick(IEnumerable<Gear> candidates)
    {
        var pool = candidates.ToArray();
        return pool[Next(pool.Length)];
    }

    private int Rarity(int tier, bool craft) => 1 + (tier switch
    {
        0 => Draw(35,40,20,5), 1 => Draw(0,15,40,35,10),
        _ when craft => Draw(0,0,0,25,40,35), _ => Draw(0,0,15,35,35,15)
    });

    private Item Nearest(Slot slot, int tier, Supply supply, int stars, bool higher, bool extra, bool mari = false)
    {
        var pool = Catalog.Inventory.Where(g => g.Slot == slot && g.Eligible(tier,supply)).ToArray();
        if (mari && !pool.Any(g => g.Stars == stars))
        {
            var drops = Catalog.Inventory.Where(g => g.Slot == slot && g.Stars == stars && g.Eligible(tier,Supply.Drop)).ToArray();
            if (drops.Length != 0) pool = drops;
        }
        int best = pool.Select(g => g.Stars).OrderBy(v => Math.Abs(stars - v)).ThenBy(v => higher ? -v : v).First();
        return Create(Pick(pool.Where(g => g.Stars == best)),extra);
    }

    internal Item Craft(Reforge transaction)
    {
        var (tier,slot) = (transaction.Tier,transaction.Slot);
        if (slot == Slot.Charm)
        {
            int chance = (tier switch { 0 => 0, 1 => 10, _ => 25 }) + (transaction.Promoted ? 30 : 0);
            bool high = transaction.Highest || Next(100) < chance;
            return Create(Pick(Catalog.Inventory.Where(g => g.Slot == slot && (g.Table.Length == 0) == high &&
                (g.Eligible(tier,Supply.Alchemy) || high && transaction.Promoted))));
        }
        int stars = transaction.Highest ? tier + 4 : Rarity(tier,true);
        bool promoted = transaction.Promoted && Next(100) < 30;
        return Nearest(slot,tier,Supply.Alchemy,Math.Min(6,stars + (promoted ? 1 : 0)),promoted,
            transaction.Extra,transaction.Promoted);
    }

    internal Parcel[] Loot(BattleDrop battle)
    {
        int tier = Catalog.Tier(battle.Act);
        int openers = battle.GoldHopper ? 1 : 0;
        int stones = 0;
        var rewards = new List<Parcel>();
        if (battle.Rank != RoomRank.Ordinary || Next(100) < 35)
        {
            Slot kind = (Slot)(1 + Draw(30,25,25,20));
            bool better = battle.Rank != RoomRank.Ordinary;
            int stars = Math.Min(6,Rarity(tier,false) + (better ? 1 : 0));
            rewards.Add(new(Nearest(kind,tier,Supply.Drop,stars,better,false)));
        }
        if (battle.Rank == RoomRank.Elite && Next(100) < 50) openers++;
        if (battle.Rank == RoomRank.Boss)
        {
            openers++;
            stones++;
            if (tier == 2 && Next(100) < 50)
                rewards.Add(new(Create(Pick(Catalog.Inventory.Where(g => g.Supply == Supply.Treasure)))));
            void Bonus(Slot slot, int chance)
            {
                if (Next(100) >= chance) return;
                var pool = Catalog.Inventory.Where(g => g.Slot == slot && g.Eligible(tier,Supply.Boss)).ToArray();
                if (pool.Length > 0) rewards.Add(new(Create(Pick(pool))));
            }
            Bonus(Slot.Bracelet,40);
            Bonus(Slot.Necklace,30);
        }
        if (openers > 0 || stones > 0) rewards.Add(new(null,openers,stones));
        return [..rewards];
    }
}
