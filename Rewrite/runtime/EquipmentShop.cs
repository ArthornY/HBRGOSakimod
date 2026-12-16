using Godot;
using HBRGOSakiMod.Equipment;
using static HBRGOSakiMod.Runtime.ManualArt;
using static HBRGOSakiMod.Runtime.ManualStyle;
using GearItem = HBRGOSakiMod.Equipment.Item;

namespace HBRGOSakiMod.Runtime;

public partial class ManualOverlay
{
    private void DrawWorkshop()
    {
        var bag = manual.Inventory;
        var context = EquipmentContent.Context(owner);
        Art(surface,EquipmentArt+"FriendStreetShop.png",0,0,836,912).StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        Plate(surface,0,0,836,912,new("08112160"),0);
        Art(surface,EquipmentArt+"MSatsukiDefault.png",0,182.4f,407,729.6f);
        var bubble = Plate(surface,16,68,302,108,new("eefbfff5"),18,new("c1eeee"));
        string speech = shopGroup switch
        {
            1 => context.Mari ? "今天有我在，炼金时获得高级吊饰的概率会提高哦。" : "要试试炼金吗？饰品的品质和词条会在炼金时确定。",
            2 => "用不到的装备可以卖给我。正在使用的装备要先卸下来哦。",
            _ => "欢迎光临！增幅器、芯片和饰品强化材料都在这里。"
        };
        var message = Caption(bubble,speech,18,Ink,16,8,270,92,HorizontalAlignment.Left);
        message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (CompareReforge()) return;
        string[] tabs = ["商店","炼金","出售"];
        string[] icons = [EquipmentArt+"IconHomeShopDefault.png",EquipmentArt+"IconHomeCatShopDefault.png",
            ManualFragmentArt.Currency];
        for (int i = 0; i < tabs.Length; i++)
        {
            int tab = i;
            var button = Target(surface,"ShopTab"+i,12+i*142,8,132,48,() =>
            {
                shopGroup = tab;
                buying = null;
                sellConfirmation = 0;
                Render(true);
            });
            bool selected = i == shopGroup;
            if (selected) defaultFocus = button;
            button.AddThemeStyleboxOverride("normal",Shape(selected ? Aqua : Sheet,14,Ice));
            button.AddThemeStyleboxOverride("hover",Shape(selected ? Ice : new("39698a"),14,Ice));
            Art(button,icons[i],10,3,42,42).StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            Caption(button,tabs[i],22,selected ? Ink : Ice,55,0,66,48);
        }
        var wallet = Plate(surface,654,10,170,44,Sheet,18,new("84e9f047"));
        Art(wallet,ManualFragmentArt.Currency,18,9,26,26);
        Caption(wallet,owner.Gold.ToString(),22,Gold,52,0,103,44,HorizontalAlignment.Right);
        Plate(surface,334,64,490,836,new("0c1929dc"),18,new("84e9f047"));
        Caption(surface,$"持有　青绿琥珀之露 ×{bag.Openers}　阳石之露 ×{bag.Stones}",16,Ice,350,71,452,38);
        NewGearList(surface,345,117,470,711);
        var status = Caption(surface,InFight ? "战斗中可以购买和炼金，战斗结束后再调整装备。" :
            $"第 {context.Act+1} 幕　选择商品后再次点击确认交易。",15,Quiet,350,838,452,50,HorizontalAlignment.Left);
        status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (shopGroup == 2)
        {
            foreach (var item in bag.Items.Where(i => !bag.Equipped(i.Id)).OrderByDescending(i => i.Id))
                TradeRow("Sell"+item.Id,item.Gear.Icon,ItemTitle(item),Describe(item),item.SellPrice,
                    sellConfirmation == item.Id ? "确认出售" : "出售",false,() => Sell(item));
            if (body.GetChildCount() == 0)
            {
                var note = Caption(Block(95),"没有可以出售的装备。已装备的物品要先在「装备」页卸下。",17,Quiet,8,0,432,95);
                note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            }
            return;
        }
        if (shopGroup == 1 && bag.Last is { } last && bag.Get(last.Original) is { } original)
        {
            int due = Math.Max(1,last.Paid/2);
            bool allowed = context.Skills.Has(6);
            TradeRow("Reroll",original.Gear.Icon,"上次炼金 · "+ItemTitle(original),Describe(original),due,
                allowed ? "重炼" : "未解锁",!allowed || owner.Gold < due || InFight && bag.Equipped(original.Id),
                () => SubmitGear(new(GearAction.Reroll,bag.Revision,original.Id)));
        }
        foreach (var offer in GearRequest.Stock(context.Act))
        {
            if ((offer.Recipe != null) != (shopGroup == 1)) continue;
            string icon,title,detail;
            if (offer.Product is { } product)
            {
                icon = product.Icon;
                title = product.Name;
                detail = (product.Chips > 0 ? $"芯片栏 ×{product.Chips}　" : "") + Describe(new(0,product.Key,[],[]));
            }
            else if (offer.Recipe is { } kind)
            {
                title = "炼金 · "+Kinds[(int)kind];
                icon = Catalog.Inventory.LastOrDefault(g => g.Slot == kind && g.Eligible(context.Tier,Supply.Alchemy))?.Icon
                    ?? Catalog.Inventory.First(g => g.Slot == kind).Icon;
                int chance = (context.Tier switch { 0 => 0, 1 => 10, _ => 25 }) + (context.Mari ? 30 : 0);
                detail = context.Skills.Has(2) && !bag.Crafts.Contains(context.Act) ? "本幕首次炼金，优先获得最高星级。" :
                    kind == Slot.Charm ? $"高级吊饰概率 {chance}%" : "随机获得一件饰品，可能自带已解锁的 + 栏。";
            }
            else
            {
                bool open = offer.Key == "open";
                icon = open ? "ThumbnailPlusReleaseMaterial.png" : "ThumbnailPlusChangeMaterial.png";
                title = open ? "青绿琥珀之露" : "阳石之露";
                detail = open ? $"开启饰品 + 栏　持有 {bag.Openers}" : $"变更饰品 + 栏　持有 {bag.Stones}";
            }
            int due = offer.Quote(bag,context).Gold;
            string verb = offer.Recipe != null ? "炼金" : "购买";
            TradeRow("Trade"+offer.Key.Replace('.','_'),icon,title,detail,due,buying == offer.Key ? "确认"+verb : verb,
                owner.Gold < due,() =>
                {
                    if (buying == offer.Key) SubmitGear(new(GearAction.Buy,bag.Revision,Key:offer.Key));
                    else { buying = offer.Key; tradeSeconds = 3; Render(); }
                },offer.Price);
        }
    }

    private void TradeRow(string id,string icon,string title,string text,int price,string verb,bool locked,
        Action action,int? listPrice = null)
    {
        int height = Math.Max(130,80+(int)Math.Ceiling(Face.GetStringSize(text,fontSize:15).X/205)*23);
        var row = Target(Block(height),id,0,0,448,height,action,!CanEdit || locked);
        const string root = EquipmentArt+"btnExchangeShopList";
        var background = Art(row,root+(row.Disabled ? "Disable.png" : "Nomal.png"),0,0,448,height);
        Highlight(row,on => background.Texture = Load(root+(on ? "Active.png" : "Nomal.png")));
        Plate(row,5,5,438,height-10,new("0b182ac9"),10);
        Thumbnail(row,icon,14,(height-64)/2,64);
        var name = Caption(row,title,19,White,88,7,232,54,HorizontalAlignment.Left);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Description(row,text,88,62,232,height-66,15);
        row.TooltipText = title+"\n"+text;
        if (listPrice.HasValue && listPrice.Value != price)
        {
            Caption(row,listPrice.Value.ToString(),16,Quiet,330,7,106,26);
            Art(row,"LineSlash",354,10,58,20);
        }
        Art(row,ManualFragmentArt.Currency,336,41,25,25);
        Caption(row,price.ToString(),19,Gold,364,34,70,38);
        Caption(row,verb,18,row.Disabled ? Quiet : Aqua,326,77,116,40);
    }

    private bool CompareReforge()
    {
        var bag = manual.Inventory;
        if (bag.Last is not { Candidate: { } candidate } last || bag.Get(last.Original) is not { } original) return false;
        Plate(surface,0,0,836,904,new("091e2df8"),18,Aqua);
        Caption(surface,"重炼结果",27,Ice,0,26,836,52);
        Caption(surface,$"已支付 {Math.Max(1,last.Paid/2)} 金币重炼。选择保留一件，另一件将舍弃。",19,Gold,0,82,836,46);
        for (int i = 0; i < 2; i++)
        {
            var item = i == 0 ? original : candidate;
            var card = Plate(surface,18+i*406,150,392,715,new("183449"),16,new("84e9f047"));
            Caption(card,i == 0 ? "原装备" : "重炼装备",23,Ice,0,14,392,46);
            Thumbnail(card,item.Gear.Icon,117,72,158);
            Caption(card,ItemTitle(item),21,White,8,246,376,45);
            Description(card,Describe(item).Replace("    ","\n"),24,304,344,302,19);
            Order(card,i == 0 ? "保留原装备" : "保留重炼装备",GearAction.Keep,original.Id,i,46,634,300,
                InFight && bag.Equipped(original.Id));
        }
        return true;
    }
}
