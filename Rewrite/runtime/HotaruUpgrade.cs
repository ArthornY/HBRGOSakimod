using Godot;
using HBRGOSakiMod.Hotaru;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

internal static class HotaruUpgrade
{
    private static LocString Key(string name) => new("rest_site_ui","HOTARU_CANNON_UPGRADE."+name);
    private static string Word(string name) => Key(name).GetFormattedText();

    internal static GardenOption Option(Player player, Battery battery, Gun gun)
    {
        string id = gun.ToString().ToLowerInvariant();
        string name = new LocString("monsters","HOTARU_"+id.ToUpperInvariant()+"_CANNON.name").GetFormattedText();
        int level = battery.Level(gun);
        string Describe(int index)
        {
            var effect = Key(id+"."+(index == 0 ? "base" : index.ToString()));
            if (gun == Gun.Absolution && index == 4) effect.Add("energyPrefix",player.Character.CardPool.EnergyColorName);
            return (index == 0 ? "" : $"[gold]Lv.{index}[/gold]  ") + effect.GetFormattedText();
        }
        var soul = Key("damageMultiplier");
        soul.Add("current",battery.Soul(gun));
        soul.Add("maximum",battery.Max(gun));
        string current = battery.Lost(gun) ? Word("locked") : soul.GetFormattedText()+"\n\n"+
            string.Join("\n",Enumerable.Range(0,level+1).Select(Describe));
        string next = battery.Lost(gun) ? Word("locked") : level >= 7 ? Word("complete")
            : $"[blue]{battery.Soul(gun)+10}% / {battery.Max(gun)+10}%[/blue]\n\n"+Describe(level+1);
        return new((int)gun,$"{name}  Lv.{level}",current,$"res://images/characters/hbrgo_hotaru/cannons/{id}.png",
            Enabled:!battery.Lost(gun) && level < 7,Next:next);
    }

    internal static Control Draw(Control root, IReadOnlyList<GardenOption> choices, int points, Action<int?> done)
    {
        var panel = Plate(root,new(370,145,1180,790),new("281626fc"),new("e399bd"),14);
        var subtitle = Key("subtitle");
        subtitle.Add("points",points);
        Color pink = new("f0d8e9");
        Line(panel,Word("title"),new(25,18,1130,40),30,pink,true,true);
        Line(panel,subtitle.GetFormattedText(),new(25,62,1130,34),21,pink,true);
        Line(panel,Word("currentEffect"),new(30,334,546,30),20,pink,true,true);
        Line(panel,Word("nextEffect"),new(600,334,546,30),20,pink,true,true);
        Line(panel,Word("notice"),new(30,688,1120,28),17,pink,true);
        var body = At(panel,new Control(),new(0,0,1180,790));
        var tiles = new List<Panel>();
        void ShowChoice(GardenOption? option)
        {
            GardenArt.Clear(body);
            for (int i=0;i<tiles.Count;i++)
                tiles[i].AddThemeStyleboxOverride("panel", Fill(choices[i] == option ? new("682d54") : new("361d36"),
                    choices[i] == option ? new("ff8fcb") : new("845b7d"),10));
            Line(body,option?.Title ?? Word("choosePrompt"),new(30,295,1120,32),22,Blush,true,true);
            Body(body,option?.Detail ?? "",new(34,374,542,265),18,pink,true);
            Body(body,option?.Next ?? "",new(604,374,542,265),18,pink,true);
            string message = option == null ? Word("choosePrompt") : option.Enabled ? "" : option.Next ?? "";
            Line(body,message,new(30,650,1120,30),19,Blush,true);
            var submit = Hit(body,new(838,727,150,42),() => done(option?.Id));
            submit.Disabled = option?.Enabled != true;
            Plate(submit,new(0,0,150,42),submit.Disabled ? new("56394b") : new("902f64"),Rim,9);
            Line(submit,Word("confirm"),new(0,0,150,42),20,pink,true);
        }
        Button? focus = null;
        for (int i=0;i<choices.Count;i++)
        {
            var item = choices[i];
            var tile = Plate(panel,new(30+i*226,106,214,178),Dusk,Rim,10);
            tiles.Add(tile);
            Image(tile,item.Icon!,new(6,6,202,138),item.Enabled ? 1 : .36f,true);
            Line(tile,item.Title,new(4,146,206,24),17,pink,true);
            var pick = Hit(tile,new(0,0,214,178),() => ShowChoice(item));
            focus ??= pick;
        }
        var back = Hit(panel,new(1000,727,150,42),() => done(null));
        Plate(back,new(0,0,150,42),Dusk,Rim,9);
        Line(back,Word("cancel"),new(0,0,150,42),20,pink,true);
        ShowChoice(null);
        return focus ?? back;
    }
}
