using Godot;
using HBRGOSakiMod.Fate;
using static HBRGOSakiMod.Runtime.ManualArt;
using static HBRGOSakiMod.Runtime.ManualStyle;

namespace HBRGOSakiMod.Runtime;

internal static class ManualFragmentArt
{
    internal const string GoldIcon = "res://images/atlases/ui_atlas.sprites/top_bar/top_bar_gold.tres";
    internal static string Currency => ResourceLoader.Exists(GoldIcon) ? GoldIcon : ManualArt.Equipment + "IconGP.png";
    internal static Control Token(Control parent,float size,Fragment? fragment = null,bool cracked = false,bool locked = false)
    {
        var token = Layer(parent,0,0,size,size);
        token.CustomMinimumSize = new(size,size);
        token.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        Color rim = fragment is { } id ? new Color(id.Info().Badge.Color) : cracked ? new("ff869f") : Quiet;
        float r = size * .46f;
        var center = new Vector2(size,size)/2;
        token.Draw += () =>
        {
            token.DrawCircle(center,r,new("091927ea"));
            if (fragment != null || cracked)
            {
                token.DrawArc(center,r,0,Mathf.Tau,64,new Color(rim,.35f),size*.1f,true);
                token.DrawArc(center,r,0,Mathf.Tau,64,rim,size*.045f,true);
            }
            else
                for (int i = 0; i < 16; i++)
                    token.DrawArc(center,r,i*Mathf.Pi/8,(i+.55f)*Mathf.Pi/8,8,rim,2,true);
            if (locked)
            {
                token.DrawRect(new Rect2(size*.35f,size*.45f,size*.3f,size*.28f),Quiet);
                token.DrawArc(center,size*.11f,Mathf.Pi,Mathf.Tau,18,Quiet,2,true);
            }
            if (cracked) Cracks(token,size,2);
        };
        if (fragment != null) Art(token,ManualFragmentReward.FragmentIconPath,size*.09f,size*.09f,size*.82f,size*.82f);
        return token;
    }

    internal static void Cracks(Control badge,float size,int count)
    {
        var center = Vector2.One * size/2;
        for (int i = 0; i < Math.Min(9,count); i++)
        {
            var dir = Vector2.Up.Rotated(i*2.4f+.24f);
            var side = dir.Orthogonal();
            badge.DrawPolyline([center+dir*size*.41f,center+(dir*.22f+side*.09f)*size,
                center+dir*size*.16f,center+(dir*.05f+side*.07f)*size],new Color("ff8598"),2,true);
        }
    }
}

public partial class ManualOverlay
{
    private Fragment? confirming;
    private double confirmTime;

    private void DrawFragments()
    {
        StartList();
        var state = manual.Fate;
        var header = Row(Panel(body,Sheet,14));
        var dice = Layer(header,0,0,148,148);
        dice.CustomMinimumSize = new(148,148);
        dice.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Art(dice,Dice+"fate_dice.png",0,0,148,148);
        var cracks = Layer(dice,0,0,148,148);
        cracks.Draw += () => ManualFragmentArt.Cracks(cracks,148,state.Cracks);
        var summary = Column(header,8);
        summary.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var counts = Row(summary);
        Text(counts,$"槽位   {state.Slots}/5",22,White);
        if (state.Cracks > 0) Text(counts,$"裂痕   {state.Cracks}",21,Pink);
        Text(counts,$"剑心   {state.Swordheart}/{7+HextechEffects.GetSwordheartMaximumBonus(owner)}",22,Gold,true);
        ActionButton(counts,"掷骰记录",() => SelectPage(ManualPage.Rolls)).Name = "ShowHistory";
        var strip = Row(summary);
        for (int i = 0; i < 5; i++)
            ManualFragmentArt.Token(strip,44,i < state.Equipped.Length ? state.Equipped[i] : null,
                i >= state.Capacity && i < state.Slots,i >= state.Slots);
        if (state.RawPenalty > 0) Text(summary,$"槽位被裂痕占满，原始出目 −{state.RawPenalty}。",17,Pink);
        Text(summary,"开局 2 个槽位，每打过一个首领多 1 个，最多 5 个。\n剑心跨战斗保留。" +
            (InFight ? "战斗中不能装卸碎片。" : ""),17,Paper,wrap:true);
        Text(body,$"已装备    {state.Equipped.Length} / {state.Capacity}",26,Ice);
        foreach (var id in state.Equipped)
            Item(id,"卸下",() => Send(new(FateOperation.Unequip,id)),!CanEdit || InFight);
        for (int i = state.Equipped.Length; i < state.Slots; i++)
        {
            bool blocked = i >= state.Capacity;
            var line = Row(Panel(body,Sheet,12));
            ManualFragmentArt.Token(line,64,cracked:blocked);
            var content = Column(line,5);
            Text(content,blocked ? "裂痕" : "空槽",21,blocked ? Pink : Quiet);
            Text(content,blocked ? "这一格被裂痕占住，不能装碎片。" :
                state.Bag.IsEmpty ? "精英战、首领战和商人会给碎片。" : "从下面的背包里选一片装上。",18,Paper);
        }
        Text(body,$"背包    {state.Bag.Length}",26,Ice);
        if (state.Bag.IsEmpty) Text(body,"槽位不足时，新获得的碎片放入背包。",18,Quiet);
        foreach (var id in state.Bag)
            Item(id,"装备",() => Send(new(FateOperation.Equip,id)),
                !CanEdit || InFight || state.Equipped.Length >= state.Capacity);
        if (merchantAvailable)
        {
            Text(body,"碎片商店",26,Ice);
            DrawStock();
        }
        Skin(body);
    }
}
