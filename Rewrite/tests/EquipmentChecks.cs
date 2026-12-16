using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Equipment;
using HBRGOSakiMod.Garden;
using static HBRGOSakiMod.Equipment.AttributeId;
using static HBRGOSakiMod.Equipment.GearAction;

namespace HBRGOSakiMod.Tests;

internal static class EquipmentChecks
{
    private static readonly ShopContext Shop = new(723,0,10_000);
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidDataException("Equipment " + name);
    }

    private static GearChange Apply(Loadout bag, GearAction action, int id = 0, int index = 0, string key = "",
        ShopContext? context = null)
    {
        var order = new GearRequest(action,bag.Revision,id,index,key);
        Check(GearRequest.Decode(order.Encode()) == order,"command round trip");
        var result = order.Apply(bag,context ?? Shop) ?? throw new InvalidDataException(order.ToString());
        Check(result.Next.Revision == bag.Revision+1 && order.Apply(result.Next,context ?? Shop) == null,"stale edit");
        return result;
    }

    public static void Run()
    {
        int[] counts = [28,38,13,57,20,36,12];
        Check(Catalog.Lookup.Count == 204 && Catalog.Inventory.Count == 204,"published item count");
        foreach (var slot in Enum.GetValues<Slot>())
            Check(Catalog.Inventory.Count(g => g.Slot == slot) == counts[(int)slot],slot.ToString());
        foreach (var gear in Catalog.Inventory)
        {
            Check(gear.Stars is >= 1 and <= 6 && gear.Minimum >= 0 && gear.Maximum <= 2 &&
                gear.Minimum <= gear.Maximum && gear.Sockets is >= 0 and <= 3,"catalog bounds " + gear.Key);
            var sample = new Item(1,gear.Key,[..gear.Table.Select(t => t.Values.Length-1)],[]);
            var state = new Loadout { Items = [sample], NextId = 2 };
            var loaded = Loadout.Load(state.Save());
            Check(loaded.Items.Length == 1 && loaded.Items[0].Stats().SequenceEqual(sample.Stats()),gear.Key);
        }
        Check(GearRequest.Decode("not an order"u8) == null && GearRequest.Decode("{\"Action\":82}"u8) == null,"bad action");
        Check(Loadout.Load("{").Items.Length == 0,"corrupt state");
        Sockets();
        Trading();
        Loot();
        Impacts();
    }

    private static void Sockets()
    {
        var bag = new Loadout();
        Check(!bag.Open(-1) && !bag.Open(15) && !bag.Open(5) && !bag.Open(9) && bag.Open(4),"slot limits");
        Check(new GearRequest(Buy,0,Key:"SBooster_0702").Apply(bag,Shop) == null &&
            new GearRequest(Buy,0,Key:"SBooster_0101").Apply(bag,Shop with { Gold = 1 }) == null,"act and gold");
        bag = Apply(bag,Buy,key:"SBooster_0102").Next;
        bag = Apply(bag,Buy,key:"SChip_2001").Next;
        Check(new GearRequest(Equip,bag.Revision,2,5).Apply(bag,Shop) == null,"chip without booster");
        bag = Apply(bag,Equip,1,0).Next;
        bag = Apply(bag,Equip,2,6).Next;
        Check(bag.Chips == 2 && bag.Active.Native(CriticalRate) == 3 && bag.Active.Native(Vitality) == 1,"starter setup");
        Check(new GearRequest(Sell,bag.Revision,2).Apply(bag,Shop) == null &&
            new GearRequest(Unequip,bag.Revision,Index:0).Apply(bag,Shop with { Fighting = true }) == null,"equipped item protected");
        bag = Apply(bag,Unequip,index:0).Next;
        Check(bag.At(6) == null && bag.Items.Length == 2 && !bag.Open(6),"auto return");
        var sale = Apply(bag,Sell,1);
        Check(sale.Gain == 20 && sale.Next.Get(1) == null,"sale");
        bag = new Loadout
        {
            Items = [new(1,"Acc.Earring006.F001",[2,8,8],[]),new(2,"Acc.Charm01.F001",[3],[])],
            NextId = 3, Openers = 1, Stones = 1
        };
        bag = Apply(bag,Equip,1,2).Next;
        Check(bag.Level == 9 && bag.Charms == 2 && !bag.Open(11),"charm threshold and roll plus");
        bag = Apply(bag,Equip,2,10).Next;
        bag = Apply(bag,Open,1).Next;
        Check(bag.Openers == 0 && bag.Get(1)!.Gems.Length == 1,"release gem");
        Check(new GearRequest(Change,bag.Revision,1,4).Apply(bag,Shop) == null,"invalid gem");
        bag = Apply(bag,Change,1,0).Next;
        Check(bag.Stones == 0 && bag.Counter > 0,"reroll gem");
        bag = Apply(bag,Unequip,index:2).Next;
        Check(!bag.Equipped(2) && bag.Items.Length == 2 && bag.Charms == 0,"charm returned");
    }

    private static void Trading()
    {
        var mari = Shop with { Mari = true, Skills = new Skills(127), Allies = 3 };
        var first = Apply(new(),Buy,key:"open",context:mari);
        Check(first.Spend == 18 && first.Next.Openers == 1,"first purchase discount");
        var craft = Apply(first.Next,Buy,key:"craft.Charm",context:mari);
        Check(craft.Spend == 28 && craft.Next.Get(1)!.Gear.Stars == 4 &&
            craft.Next.Crafts.SequenceEqual([0]) && craft.Next.Orders.SequenceEqual([0]),"independent per-act flags");
        Check(new GearRequest(Reroll,craft.Next.Revision,1).Apply(craft.Next,Shop) == null,"mari upgrade required");
        var offer = Apply(craft.Next,Reroll,1,context:mari);
        Check(offer.Spend == 14 && offer.Next.Last?.Candidate != null,"reforge price");
        Check(new GearRequest(Sell,offer.Next.Revision,1).Apply(offer.Next,mari) == null,"decision lock");
        var loaded = Loadout.Load(offer.Next.Save());
        var chosen = Apply(loaded,Keep,1,1,context:mari).Next;
        Check(chosen.Items.Length == 1 && chosen.Get(1)!.Key == offer.Next.Last!.Candidate!.Key &&
            chosen.Last == null && new GearRequest(Reroll,chosen.Revision,1).Apply(chosen,mari) == null,"select once");
        foreach (int act in new[] { 0,1,2,8 })
        {
            foreach (var entry in GearRequest.Stock(act))
            {
                var shop = Shop with { Act = act };
                var a = Apply(new(),Buy,key:entry.Key,context:shop);
                var b = Apply(new(),Buy,key:entry.Key,context:shop);
                Check(a.Spend == entry.Price && a.Next.Save() == b.Next.Save(),"deterministic quote " + entry.Key);
                if (entry.Recipe != null) Check(a.Next.Get(1)?.Gear.Slot == entry.Recipe,"recipe result");
            }
        }
    }

    private static void Loot()
    {
        var observed = new HashSet<Supply>();
        for (int i = 0; i < 100; i++)
        {
            var drop = new BattleDrop(19,"boss"+i,2,RoomRank.Boss,false);
            var rewards = GearRequest.Rewards(drop);
            Check(rewards.Length is >= 2 and <= 5 && rewards[^1] == new Parcel(null,1,1),"boss drop");
            foreach (var reward in rewards)
                if (reward.Item != null) observed.Add(reward.Item.Gear.Supply);
            var bag = new Loadout();
            for (int n = 0; n < rewards.Length; n++)
            {
                var take = new GearRequest(Claim,0,Index:n,Key:drop.Receipt(n));
                Check(take.Apply(bag,Shop,drop with { Room = "another" }) == null,"wrong room");
                bag = take.Apply(bag,Shop,drop)!.Next;
                Check(take.Apply(bag,Shop,drop) == null,"duplicate receipt");
            }
            Check(bag.Items.Length == rewards.Length-1 && Loadout.Load(bag.Save()).Save() == bag.Save(),"loot reload");
        }
        Check(observed.Contains(Supply.Boss) && observed.Contains(Supply.Treasure),"boss side pools");
        Check(GearRequest.Rewards(new(90,"hopper",0,RoomRank.Ordinary,true))[^1].Openers == 1,"hopper");
        Check(GearRequest.Rewards(new(90,"elite",0,RoomRank.Elite,false))[0].Item != null,"elite guarantee");
    }

    private static void Impacts()
    {
        var bonus = new Bonuses([new(1,"Acc.Earring006.F001",[2,8,8],[]),new(2,"Acc.Earring006.F003",[2,8,8],[])]);
        Check(bonus.Native(Dp) == 162 && bonus.Native(Intelligence) == 57,"rate conversion");
        Check(bonus.Effect(DpDamage,1) == 15 && bonus.Effect(DpDamage,10) == 5 &&
            bonus.Drive(1) == 1.05m && bonus.Drive(10) == 1.15m,"hit curves");
        var hit = bonus.Boost(new Hit(100),1);
        Check(hit.Preview(Combatant.Enemy(500,300)) == 115 && hit.Preview(Combatant.Enemy(500,0)) == 100 &&
            bonus.Boost(new Hit(100) { Kind = HitKind.Fixed },1).DpMultiplier == 1,"per-resource damage");
    }
}
