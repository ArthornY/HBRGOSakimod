using Godot;
using HBRGOSakiMod.Equipment;
using static HBRGOSakiMod.Runtime.ManualStyle;
using static HBRGOSakiMod.Runtime.ManualArt;
using GearItem = HBRGOSakiMod.Equipment.Item;

namespace HBRGOSakiMod.Runtime;

public partial class ManualOverlay
{
    private int chosenSlot;
    private int sellConfirmation;
    private int shopGroup;
    private static readonly string[] Kinds = ["增幅器","戒指","耳饰","手环","项链","芯片","吊饰"];
    private static readonly string[] Labels =
    [
        "力量","敏捷","体力","精神","智力","幸运","DP","暴击率",
        "攻击牌出目","技能牌出目","能力牌出目","对 DP 伤害","对 HP 伤害","OD 获取","破坏率获取","技能伤害",
        "额外破坏率获取","伤害减免","首领伤害减免","每回合能量","打击转化为完美打击"
    ];

    private static string Describe(GearItem item)
    {
        var values = item.Stats().GroupBy(v => v.Id).Select(group =>
        {
            var key = group.Key;
            decimal amount = group.Sum(x => x.Value);
            if (key == AttributeId.PerfectStrike) return Labels[(int)key];
            if (key == AttributeId.EnergyPerTurn) return amount >= 2 ? "每回合能量 [EE]" : "每回合能量 [E]";
            string suffix = key >= AttributeId.CriticalRate ? "%" : "";
            return $"{Labels[(int)key]} +{amount:0.##}{suffix}";
        });
        return string.Join("    ", values);
    }

    private const string EquipmentArt = ManualArt.Equipment;
    private bool picking;
    private string? buying;
    private double tradeSeconds;

    private static void Thumbnail(Control parent,string icon,float x,float y,float side)
    {
        Art(parent,EquipmentArt+"itemBackground.png",x,y,side,side);
        string path = EquipmentArt+"icons/"+icon;
        if (ResourceLoader.Exists(path))
            Art(parent,path,x+side*.05f,y+side*.05f,side*.9f,side*.9f).StretchMode =
                TextureRect.StretchModeEnum.KeepAspectCentered;
    }

    private static string ItemTitle(GearItem item) =>
        $"★{item.Gear.Stars}  {item.Gear.Name}"+(item.Grade > 0 ? $" +{item.Grade}" : "");

    private void SubmitGear(GearRequest request)
    {
        sellConfirmation = 0;
        buying = null;
        if (EquipmentContent.Send(owner,request))
        {
            notice = request.Action == GearAction.Sell ? "出售完成。" : "操作已提交。";
            if (request.Action is GearAction.Equip or GearAction.Unequip) picking = false;
        }
        else notice = "未能执行操作，请检查金币、材料和装备栏。";
        Render();
    }

    private Button GearButton(Control parent,string name,string caption,float x,float y,float w,float h,
        Action action,bool disabled = false,bool active = false)
    {
        var button = Target(parent,name,x,y,w,h,action,disabled || !CanEdit,radius:16);
        button.AddThemeStyleboxOverride("normal",Shape(active ? Aqua : new("315463"),16,new("86cbd4")));
        button.AddThemeStyleboxOverride("hover",Shape(new("418798"),16,Ice));
        button.AddThemeStyleboxOverride("disabled",Shape(new("233444"),16));
        Caption(button,caption,18,button.Disabled ? Quiet : active ? Ink : Paper,0,0,w,h);
        return button;
    }

    private void Order(Control parent,string title,GearAction action,int id,int index,float x,float y,float width,
        bool locked = false)
    {
        var request = new GearRequest(action,manual.Inventory.Revision,id,index);
        GearButton(parent,"Gear"+action+id+"_"+index,title,x,y,width,42,() => SubmitGear(request),locked);
    }

    private void NewGearList(Control parent,float x,float y,float width,float height)
    {
        scroll = Scroller(parent,x,y,width,height);
        body = Column(scroll,9);
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    private Control Block(int height)
    {
        var part = new Control { MouseFilter = MouseFilterEnum.Ignore,CustomMinimumSize = new(0,height) };
        body.AddChild(part);
        return part;
    }

    private void Description(Control parent,string text,float x,float y,float w,float h,int size = 16)
    {
        var detail = Place(parent,new RichTextLabel
        {
            BbcodeEnabled = true, MouseFilter = MouseFilterEnum.Ignore, ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        },x,y,w,h);
        detail.AddThemeFontOverride("normal_font",Face);
        detail.AddThemeFontSizeOverride("normal_font_size",size);
        detail.AddThemeColorOverride("default_color",Paper);
        string icon = $"[img=20x20]res://images/packed/sprite_fonts/{owner.Character.CardPool.EnergyColorName}_energy_icon.png[/img]";
        detail.Text = text.Replace("[EE]",icon+icon).Replace("[E]",icon);
    }

    private void DrawEquipment()
    {
        var bag = manual.Inventory;
        if (CompareReforge()) return;
        if (!bag.Open(chosenSlot)) chosenSlot = 0;
        if (picking) { Picker(); return; }
        Caption(surface,"饰品装备",26,White,0,0,120,48,HorizontalAlignment.Left);
        Caption(surface,"Accessory Equipment",15,Quiet,122,2,175,48,HorizontalAlignment.Left);
        Caption(surface,$"饰品 Lv.{bag.Level}",21,Pink,305,0,148,48);
        Caption(surface,$"青绿琥珀之露 ×{bag.Openers}　阳石之露 ×{bag.Stones}",16,Quiet,453,0,383,48,HorizontalAlignment.Right);
        var stats = manual.EquippedBonuses;
        var left = Plate(surface,0,60,250,830,Sheet,16,new("84e9f047"));
        var statsList = Scroller(left,12,10,234,810);
        var values = Column(statsList,9);
        values.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Text(values,"能力",20,Ice);
        foreach (var id in Enum.GetValues<AttributeId>())
        {
            if (id > AttributeId.CriticalRate && stats[id] == 0) continue;
            var row = Row(values);
            Text(row,Labels[(int)id],16,Quiet,true,wrap:true);
            string amount = id == AttributeId.PerfectStrike ? "✓" : $"{stats[id]:0.##}" +
                (id >= AttributeId.CriticalRate && id != AttributeId.EnergyPerTurn ? "%" : "");
            Text(row,amount,17,Paper);
        }
        Text(values,$"开战力量 +{stats.Native(AttributeId.Strength)}　敏捷 +{stats.Native(AttributeId.Dexterity)}\n" +
            $"初始格挡 +{stats.Native(AttributeId.Vitality)}　充能 +{stats.Native(AttributeId.CriticalRate)}\n" +
            $"战后回复 {stats.Native(AttributeId.Spirit)} DP\nDP 上限 +{stats.Native(AttributeId.Dp)}\n" +
            $"破坏率上限 +{stats.Native(AttributeId.Intelligence)}%\n出目 +{stats.Native(AttributeId.Luck)}",16,Gold,wrap:true);
        Text(values,"幻影与浮游炮沿用本体属性，也会得到这些加成。",15,Quiet,wrap:true);
        Text(values,InFight ? "战斗中不能更换装备。商店仍可购买，战斗结束后再调整装备。" :
            "点击装备栏选择物品。「？」使用青绿琥珀之露解锁 + 栏，已解锁的 + 栏可以用阳石之露重新抽选。",15,Paper,wrap:true);
        Skin(values);
        NewGearList(surface,264,60,572,830);
        for (int i = 0; i < Loadout.Capacity; i++)
        {
            string? section = i switch
            {
                0 => "增幅器", 1 => "饰品", 5 => $"芯片   {bag.Chips} / 4", 9 => $"吊饰   {bag.Charms} / 6", _ => null
            };
            if (section != null) Caption(Block(30),section,19,Ice,0,0,540,30,HorizontalAlignment.Left);
            SlotRow(i);
        }
    }

    private void SlotRow(int index)
    {
        var bag = manual.Inventory;
        bool open = bag.Open(index);
        var item = bag.At(index);
        string name = Kinds[(int)Loadout.Kind(index)!.Value];
        bool sockets = item?.Gear.Sockets > 0;
        var group = Block(sockets ? 160 : 106);
        var slot = Target(group,"Slot"+index,0,0,545,106,() =>
        {
            chosenSlot = index;
            picking = true;
            sellConfirmation = 0;
            Render(true);
        },!open);
        slot.AddThemeStyleboxOverride("normal",Shape(Sheet,14,new("84e9f047")));
        slot.AddThemeStyleboxOverride("hover",Shape(new("376472"),14,Aqua));
        slot.AddThemeStyleboxOverride("disabled",Shape(new("0e1a26aa"),14));
        if (index == chosenSlot) defaultFocus = slot;
        Caption(slot,name,17,Quiet,8,4,76,27);
        if (item != null)
        {
            Thumbnail(slot,item.Gear.Icon,11,32,67);
            Caption(slot,ItemTitle(item),19,White,95,6,408,30,HorizontalAlignment.Left);
            Description(slot,Describe(item),95,39,404,64,15);
            slot.TooltipText = item.Gear.Original+"\n"+item.Gear.Flavor+"\n"+Describe(item);
            if (sockets) SocketButtons(group,item,0,111);
        }
        else
        {
            string reason = open ? "未装备" : index >= 9 ? $"饰品 Lv.{4*(index-8)} 解锁" : "需要更高容量的增幅器";
            Caption(slot,reason,18,Quiet,95,0,404,106,HorizontalAlignment.Left);
        }
        if (open) Caption(slot,"＞",22,Ice,500,0,40,106);
    }

    private void SocketButtons(Control parent,GearItem item,int x,int y)
    {
        bool locked = InFight && manual.Inventory.Equipped(item.Id);
        for (int i = 0; i < item.Gear.Sockets; i++)
        {
            bool filled = i < item.Gems.Length;
            bool disabled = locked || !CanEdit || (filled ? manual.Inventory.Stones < 1 :
                i != item.Gems.Length || manual.Inventory.Openers < 1);
            var request = new GearRequest(filled ? GearAction.Change : GearAction.Open,
                manual.Inventory.Revision,item.Id,filled ? i : 0);
            var button = Target(parent,"Gem"+item.Id+"_"+i,x+i*181,y,176,46,() => SubmitGear(request),disabled);
            Art(button,EquipmentArt+(filled ? "SelectFlameBaceOn.png" : "SelectFlameBaceOff.png"),0,0,176,46);
            button.TooltipText = filled ? "消耗 1 份阳石之露重置" : "消耗 1 份青绿琥珀之露开启";
            string label = filled ? $"{Labels[(int)item.Gems[i].Stat]} +{item.Gems[i].Level}" : "？";
            Caption(button,label,17,filled ? Ice : Paper,0,0,176,46,outline:true);
            if (disabled) button.Modulate = new(1,1,1,.62f);
            Highlight(button,hot => button.Modulate = hot ? new(1.4f,1.4f,1.4f) : Colors.White);
        }
    }

    private void Picker()
    {
        var bag = manual.Inventory;
        var kind = Loadout.Kind(chosenSlot)!.Value;
        Plate(surface,0,0,836,902,Sheet,18,Aqua);
        Caption(surface,"选择"+Kinds[(int)kind],23,Ice,22,10,540,50,HorizontalAlignment.Left);
        defaultFocus = Target(surface,"ClosePicker",700,10,110,48,Back);
        Caption(defaultFocus,"关闭  ×",21,Paper,0,0,110,48);
        NewGearList(surface,14,72,812,808);
        var items = bag.Items.Where(i => i.Gear.Slot == kind).OrderByDescending(i => i.Id == bag.Slots[chosenSlot])
            .ThenByDescending(i => i.Gear.Stars).ThenByDescending(i => i.Grade).ThenByDescending(i => i.Id).ToArray();
        if (items.Length == 0) Text(body,"背包里还没有此类装备。可在商店购买、炼金或通过战斗获取。",18,Quiet);
        foreach (var item in items)
        {
            bool sockets = item.Gear.Sockets > 0;
            var card = Plate(Block(sockets ? 186 : 126),0,0,790,sockets ? 186 : 126,new("193647dd"),12);
            int slot = bag.Slots.IndexOf(item.Id);
            Thumbnail(card,item.Gear.Icon,12,18,88);
            Caption(card,(slot >= 0 ? "已装备　" : "")+ItemTitle(item),21,slot >= 0 ? Aqua : White,116,6,460,32,HorizontalAlignment.Left);
            Description(card,Describe(item),116,44,474,78);
            if (slot == chosenSlot) Order(card,"卸下",GearAction.Unequip,item.Id,chosenSlot,612,13,160,InFight);
            else Order(card,slot >= 0 ? "移到此栏" : "装备",GearAction.Equip,item.Id,chosenSlot,612,13,160,InFight);
            if (slot < 0)
                GearButton(card,"Sell"+item.Id,sellConfirmation == item.Id ? "确认出售" : $"出售  {item.SellPrice} 金币",
                    612,68,160,42,() => Sell(item));
            if (sockets) SocketButtons(card,item,116,130);
        }
    }

    private void Sell(GearItem item)
    {
        if (sellConfirmation == item.Id)
            SubmitGear(new(GearAction.Sell,manual.Inventory.Revision,item.Id));
        else
        {
            sellConfirmation = item.Id;
            tradeSeconds = 3;
            Render();
        }
    }
}
