using System.Text.Json;
using HBRGOSakiMod.Garden;

namespace HBRGOSakiMod.Equipment;

public enum GearAction { Equip, Unequip, Buy, Open, Change, Sell, Claim, Reroll, Keep }
public sealed record GearOffer(string Key, int Price, Slot? Recipe = null, Gear? Product = null)
{
    public ShopQuote Quote(Loadout bag, ShopContext shop) =>
        ShopQuote.Price(Price,Recipe != null,Recipe == Slot.Charm,!bag.Orders.Contains(shop.Act),shop.Allies,
            shop.Mari ? shop.Skills : default);
}

public sealed record GearChange(Loadout Next, int Spend = 0, int Gain = 0)
{
    public GearChange Commit() => this with { Next = (Next with { Revision = checked(Next.Revision + 1) }).Adjust() };
}

public sealed record GearRequest(GearAction Action, int Revision, int Id = 0, int Index = 0, string Key = "")
{
    public byte[] Encode() => JsonSerializer.SerializeToUtf8Bytes(this);
    public static GearRequest? Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > 4096) return null;
        try
        {
            var order = JsonSerializer.Deserialize<GearRequest>(bytes);
            return order is { Revision: >= 0, Index: >= 0 and < Loadout.Capacity, Key.Length: <= 768 } &&
                Enum.IsDefined(order.Action) ? order : null;
        }
        catch (JsonException) { return null; }
    }

    public static IEnumerable<GearOffer> Stock(int act)
    {
        int tier = Catalog.Tier(act);
        foreach (var gear in Catalog.Inventory.Where(g => g.Eligible(tier,Supply.Shop)))
            yield return new(gear.Key,gear.Price,Product:gear);
        yield return new("open",40);
        yield return new("change",20);
        foreach (var type in new[] { Slot.Ring,Slot.Earring,Slot.Bracelet,Slot.Necklace,Slot.Charm })
            yield return new("craft."+type,type == Slot.Charm ? 40 + 15*tier : 50 + 25*tier,type);
    }

    public static Parcel[] Rewards(BattleDrop drop) => new GearDice(drop.Seed,room:drop.Room).Loot(drop);

    public GearChange? Apply(Loadout bag, ShopContext shop, BattleDrop? battle = null)
    {
        if (bag.Revision == int.MaxValue) return null;
        if (Action == GearAction.Claim)
        {
            if (battle is not { } drop || Key != drop.Receipt(Index) || bag.Receipts.Contains(Key) ||
                string.IsNullOrEmpty(drop.Room)) return null;
            var pending = Rewards(drop);
            if ((uint)Index >= pending.Length) return null;
            var gift = pending[Index];
            var next = gift.Item is { } item ? bag.Add(item) : bag;
            return new GearChange(next with { Openers = bag.Openers + gift.Openers, Stones = bag.Stones + gift.Stones,
                Receipts = bag.Receipts.Add(Key) }).Commit();
        }
        if (Revision != bag.Revision || bag.Last?.Candidate != null && Action != GearAction.Keep) return null;
        var dice = new GearDice(shop.Seed,bag.Counter);
        var result = Change(bag,shop,dice);
        return result?.Commit();
    }

    private GearChange? Change(Loadout bag, ShopContext shop, GearDice dice)
    {
        var current = bag.Get(Id);
        switch (Action)
        {
            case GearAction.Equip when !shop.Fighting && current != null && bag.Open(Index) &&
                Loadout.Kind(Index) == current.Gear.Slot && bag.Slots[Index] != Id:
                int old = bag.Slots.IndexOf(Id);
                var slots = old < 0 ? bag.Slots : bag.Slots.SetItem(old,0);
                return new(bag with { Slots = slots.SetItem(Index,Id) });
            case GearAction.Unequip when !shop.Fighting && bag.At(Index) != null:
                return new(bag with { Slots = bag.Slots.SetItem(Index,0) });
            case GearAction.Sell when current != null && !bag.Equipped(Id):
                return new(bag with { Items = bag.Items.Remove(current), Last = bag.Last?.Original == Id ? null : bag.Last },
                    Gain:current.SellPrice);
            case GearAction.Open:
            case GearAction.Change:
                if (current == null || shop.Fighting && bag.Equipped(Id)) return null;
                var gems = current.Gems;
                bool add = Action == GearAction.Open;
                if (add ? bag.Openers <= 0 || gems.Length >= current.Gear.Sockets :
                    bag.Stones <= 0 || (uint)Index >= gems.Length) return null;
                gems = add ? gems.Add(dice.Gem()) : gems.SetItem(Index,dice.Gem());
                return new(bag with { Items = bag.Items.Replace(current,current with { Gems = gems }),
                    Openers = bag.Openers - (add ? 1 : 0), Stones = bag.Stones - (add ? 0 : 1), Counter = dice.Count });
            case GearAction.Buy:
                return Buy(bag,shop,dice);
            case GearAction.Reroll when shop.Mari && shop.Skills.Has(6) && bag.Last is { Candidate:null } last &&
                current != null && last.Original == Id && (!shop.Fighting || !bag.Equipped(Id)):
                int due = new ShopQuote(last.Paid,false,0).Reroll;
                if (shop.Gold < due) return null;
                var alternative = dice.Craft(last) with { Id = Id };
                return new(bag with { Last = last with { Candidate = alternative }, Counter = dice.Count },due);
            case GearAction.Keep when Index is 0 or 1 && bag.Last is { Candidate: { } candidate } && current != null &&
                candidate.Id == Id && (!shop.Fighting || !bag.Equipped(Id)):
                return new(bag with { Last = null, Items = Index == 1 ? bag.Items.Replace(current,candidate) : bag.Items });
            default: return null;
        }
    }

    private GearChange? Buy(Loadout bag, ShopContext shop, GearDice dice)
    {
        var offer = Stock(shop.Act).FirstOrDefault(o => o.Key == Key);
        if (offer == null) return null;
        var quote = offer.Quote(bag,shop);
        if (quote.Gold > shop.Gold) return null;
        int refund = 0;
        var next = bag with { Last = null, Orders = quote.First ? bag.Orders.Add(shop.Act) : bag.Orders };
        if (offer.Recipe is { } recipe)
        {
            bool first = !bag.Crafts.Contains(shop.Act);
            var transaction = new Reforge(bag.NextId,quote.Gold,shop.Tier,recipe,shop.Mari,quote.Slots > 0,
                first && shop.Mari && shop.Skills.Has(2));
            var item = dice.Craft(transaction);
            if (shop.Mari && shop.Skills.Has(4)) refund = quote.Refund(dice.Next(100)+1,shop.Skills);
            next = next.Add(item) with { Counter = dice.Count, Last = transaction,
                Crafts = first ? bag.Crafts.Add(shop.Act) : bag.Crafts };
        }
        else if (offer.Product is { } product) next = next.Add(new(0,product.Key,[],[]));
        else if (Key == "open") next = next with { Openers = bag.Openers + 1 };
        else next = next with { Stones = bag.Stones + 1 };
        return new(next,quote.Gold,refund);
    }
}
