using System.Globalization;
using System.Text.RegularExpressions;
using Godot;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Keywords;
using static HBRGOSakiMod.Runtime.ManualArt;

namespace HBRGOSakiMod.Runtime;

public partial class ManualOverlay
{
    private sealed record Term(string Key,string Title,string Category,string Content,string? Icon = null);
    private LineEdit search = null!;
    private Term[]? catalog;
    private string selectedTerm = "", query = "";
    private Gun? selectedGun;

    private static string Plain(string source) => Regex.Replace(source,@"\[[^\]\r\n]*\]","").TrimStart('#');

    private const string SensePrefix = "card_keywords:HBRGO_SIX_SENSE.";

    private static Texture2D TermIcon(Term term)
    {
        if (term.Key.StartsWith(SensePrefix,StringComparison.Ordinal) &&
            Enum.TryParse<Sense>(term.Key[SensePrefix.Length..],out var sense) && Enum.IsDefined(sense))
        {
            int row = Math.DivRem((int)sense,3,out int column);
            return new AtlasTexture
            {
                Atlas = Load("res://images/ui/six_sense_badges.png"),
                Region = new Rect2(160+448*column,104+450*row,316,362)
            };
        }
        return Load(term.Icon is { Length: > 0 } path && ResourceLoader.Exists(path) ? path : "icon_glossary");
    }

    private Term[] GlossaryTerms()
    {
        var entries = new Dictionary<string,Term>();
        void Add(string table,string key,string category,string? icon = null)
        {
            var loc = LocManager.Instance.GetTable(table);
            if (!loc.HasEntry(key+".title")) return;
            var title = Plain(loc.GetRawText(key+".title"));
            if (title.Length == 0) return;
            var description = new[] { ".hbrMenuDescription",".menuDescription",".hbrReferenceDescription",
                ".referenceDescription",".hbrDescription",".description",
                ".compactDescription" }.Select(tag => key+tag).FirstOrDefault(loc.HasEntry);
            var id = table+":"+key;
            if (id == "card_keywords:HBRGO_SIX_SENSE" || id.StartsWith(SensePrefix,StringComparison.Ordinal))
                category = "六感";
            string value = description == null ? "" : loc.GetRawText(description);
            foreach (var (suffix, heading) in new[]
            {
                ("attackSkillDescription","攻击牌与技能牌"), ("powerDescription","能力牌"),
                ("sakiDescription","祥子规则"), ("sakiAttackSkillDescription","祥子的攻击牌与技能牌"),
                ("sakiPowerDescription","祥子的能力牌"), ("hotaruDescription","小萤规则")
            })
            {
                var section = key + "." + suffix;
                if (loc.HasEntry(section)) value += $"\n\n[b]{heading}[/b]\n{loc.GetRawText(section)}";
            }
            entries[id] = new(id,title,category,value,icon);
        }
        foreach (var power in ModelDb.AllPowers)
        {
            bool mod = power.GetType().Assembly == typeof(ManualOverlay).Assembly;
            if (!mod && power.GetType().Assembly != typeof(PowerModel).Assembly) continue;
            string? path = null;
            try { path = power.IconPath; }
            catch (InvalidOperationException) { }
            catch (NullReferenceException) { }
            Add("powers",power.Id.Entry,mod ? "HBR 能力" : "通用能力",path);
        }
        var common = Enum.GetValues<CardKeyword>().Select(k => StringHelper.Slugify(k.ToString())).ToHashSet();
        foreach (var entry in LocManager.Instance.GetTable("card_keywords").GetLocStringsWithPrefix(""))
        {
            if (!entry.LocEntryKey.EndsWith(".title",StringComparison.Ordinal)) continue;
            string key = entry.LocEntryKey[..^6];
            if (key.StartsWith("HBRGO_",StringComparison.Ordinal) || common.Contains(key))
                Add("card_keywords",key,common.Contains(key) ? "通用词条" : "HBR 词条");
        }
        foreach (var word in ModKeywordRegistry.GetDefinitionsSnapshot().Where(w => w.ModId == "HBRGOSakiMod"))
        {
            if (!word.TitleKey.EndsWith(".title",StringComparison.Ordinal)) continue;
            string key = word.TitleKey[..^6];
            Add(word.TitleTable,key,"HBR 词条",word.IconPath);
            var description = LocManager.Instance.GetTable(word.DescriptionTable);
            var id = word.TitleTable+":"+key;
            if (entries.TryGetValue(id,out var existing) && description.HasEntry(word.DescriptionKey))
                entries[id] = existing with { Content = description.GetRawText(word.DescriptionKey) };
        }
        RelicModel[] relics = [ModelDb.Relic<Overclock>(),ModelDb.Relic<DeflectorProtection>(),ModelDb.Relic<MomentOfReign>(),
            ModelDb.Relic<Millsage>(),ModelDb.Relic<HotaruIridescence>()];
        foreach (var relic in relics) Add("relics",relic.Id.Entry,"HBR 机制",relic.PackedIconPath);
        foreach (string kind in new[] { "DP","SIX_SENSE","GARDEN","CRITICAL","ENDGAME" })
            Add("relics","HOTARU_MANUAL_"+kind+"_RULES","小萤手册",manual.PackedIconPath);
        Add("static_hover_tips","BLOCK","通用词条");
        return entries.Values.OrderBy(t => t.Title,StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"),true))
            .ThenBy(t => t.Key,StringComparer.Ordinal).ToArray();
    }

    private void DrawGlossary()
    {
        catalog ??= GlossaryTerms();
        search = Place(surface,new LineEdit
        {
            Name = "Search", Text = query, PlaceholderText = "搜索词条、类别或说明（Ctrl+F）", ClearButtonEnabled = true
        },0,0,836,56);
        search.AddThemeStyleboxOverride("normal",Shape(ManualArt.Sheet,15,Aqua));
        search.AddThemeFontOverride("font",Face);
        search.AddThemeFontSizeOverride("font_size",22);
        defaultFocus = search;
        var list = Place(surface,new ItemList
        {
            FixedIconSize = new(42,42), MaxColumns = 1, AllowReselect = true, AutoHeight = false
        },0,70,300,836);
        list.AddThemeStyleboxOverride("panel",Shape(ManualArt.Sheet,15,new("84e9f047")));
        list.AddThemeStyleboxOverride("selected",Shape(new("366170"),9,Aqua));
        list.AddThemeFontOverride("font",Face);
        list.AddThemeFontSizeOverride("font_size",20);
        list.AddThemeConstantOverride("v_separation",8);
        var detail = Plate(surface,316,70,520,836,ManualArt.Sheet,18,new("84e9f047"));
        var empty = Caption(surface,"没有匹配的词条",20,Quiet,0,85,300,40);
        Term[] shown = [];
        void Select(int index)
        {
            ManualStyle.Clear(detail);
            if (index < 0 || index >= shown.Length) return;
            selectedTerm = shown[index].Key;
            Reference(detail,shown[index]);
        }
        void Filter(string input)
        {
            query = input;
            var words = input.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            shown = catalog.Where(term => words.All(w =>
                (term.Title+" "+term.Category+" "+term.Key+" "+Plain(term.Content)).Contains(w,StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            info.Text = $"{shown.Length} / {catalog.Length} 条";
            list.Clear();
            empty.Visible = shown.Length == 0;
            foreach (var term in shown)
            {
                list.AddItem(term.Title,TermIcon(term));
            }
            int index = Math.Max(0,Array.FindIndex(shown,t => t.Key == selectedTerm));
            if (shown.Length > 0) { list.Select(index); list.EnsureCurrentIsVisible(); }
            Select(index);
        }
        search.TextChanged += Filter;
        list.ItemSelected += i => Select((int)i);
        Filter(query);
    }

    private void Reference(Control parent,Term entry)
    {
        float h = parent.Size.Y;
        Place(parent,new TextureRect
        {
            Texture = TermIcon(entry), MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        },20,21,78,78);
        Caption(parent,entry.Title,26,Ice,112,15,390,42,HorizontalAlignment.Left);
        var category = Caption(parent,entry.Category,18,Pink,112,58,390,54,HorizontalAlignment.Left);
        category.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var description = Place(parent,new RichTextLabel
        {
            BbcodeEnabled = true, AutowrapMode = TextServer.AutowrapMode.WordSmart, SelectionEnabled = true
        },20,122,480,h-145);
        description.AddThemeFontOverride("normal_font",Face);
        description.AddThemeFontSizeOverride("normal_font_size",20);
        description.AddThemeConstantOverride("line_separation",6);
        description.AddThemeColorOverride("default_color",Paper);
        string IconText(int count) => string.Concat(Enumerable.Repeat(
            $"[img=24x24]res://images/packed/sprite_fonts/{owner.Character.CardPool.EnergyColorName}_energy_icon.png[/img]",
            Math.Clamp(count,0,12)));
        string body = Regex.Replace(entry.Content.TrimStart('#'),@"\[(E+)\]",m => IconText(m.Groups[1].Length));
        body = Regex.Replace(body,@"\{[^{}]*:energyIcons\((\d{1,2})\)\}",m => IconText(int.Parse(m.Groups[1].Value)));
        body = Regex.Replace(body,@"\{([\w.]+)(:[^{}]+)?\}",m => m.Groups[1].Value switch
        {
            "criticalThreshold" => "100", "Amount" or "amount" => "X",
            "ResourceLossPerStack" => "3", "breakAmount" => "2（精英和 Boss 为 3）", _ => "N"
        });
        foreach (var (tag,color) in new[] { ("gold","ffd076"),("blue","84e9f0"),("red","ff8291"),("green","85eaa0") })
            body = body.Replace($"[{tag}]",$"[color=#{color}]").Replace($"[/{tag}]","[/color]");
        if (Regex.IsMatch(body, @"(?<![a-zA-Z])[NX](?![a-zA-Z])"))
            body += "\n\n[color=#9fc3c8]N、X 随层数或战斗状态变化，实际数值见战斗中的能力说明。[/color]";
        description.Text = body;
    }

    private void DrawCannons()
    {
        var battery = owner.GetRelic<Millsage>()?.Run ?? new Battery();
        static string Icon(Gun gun) => $"res://images/characters/hbrgo_hotaru/cannons/{gun.ToString().ToLowerInvariant()}.png";
        static string Title(Gun gun) => new LocString("monsters",$"HOTARU_{gun.ToString().ToUpperInvariant()}_CANNON.name")
            .GetFormattedText();
        var table = LocManager.Instance.GetTable("rest_site_ui");
        string Rule(string suffix) => table.GetRawText("HOTARU_CANNON_UPGRADE."+suffix);
        void Link(Gun? gun,int y)
        {
            var link = Target(surface,"Read"+(gun?.ToString() ?? "Rules"),0,y,300,gun == null ? 68 : 140,() =>
            {
                selectedGun = gun;
                Render();
            });
            bool active = gun == selectedGun;
            link.AddThemeStyleboxOverride("normal",Shape(active ? new("306575") : ManualArt.Sheet,14,active ? Aqua : Quiet));
            link.AddThemeStyleboxOverride("hover",Shape(new("407b87"),14,Ice));
            if (active) defaultFocus = link;
            if (gun is not { } id) { Caption(link,"通用规则",24,Ice,0,0,300,68); return; }
            bool lost = battery.Lost(id);
            Art(link,Icon(id),8,8,284,78,lost ? .4f : 1).StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            Caption(link,Title(id)+(lost ? "　已失去" : $"　Lv.{battery.Level(id)}"),21,lost ? Quiet : Paper,0,88,300,42);
        }
        Link(null,0);
        foreach (var gun in Battery.Originals) Link(gun,80+152*(int)gun);
        var detail = Plate(surface,316,0,520,906,ManualArt.Sheet,18,new("84e9f047"));
        if (selectedGun is not { } selected)
        {
            Reference(detail,new("rules","浮游炮 · 通用规则","灵魂之力、磨损与恢复、升级、活力及五门炮的基础效果",
                Rule("manualRules"),"res://images/relics/millsage.webp"));
            return;
        }
        int level = battery.Levels[(int)selected];
        bool retired = battery.Lost(selected);
        string key = selected.ToString().ToLowerInvariant();
        string text = $"灵魂之力　{battery.Soul(selected)}% / {battery.Max(selected)}%\n\n[blue]基础效果[/blue]\n"+Rule(key+".base");
        for (int tier = 1; tier <= 7; tier++)
        {
            string status = tier <= level ? "已获得" : tier == level+1 ? "未解锁 · 下一项" : "未解锁";
            var color = tier <= level && !retired ? "84e9f0" : "9fc3c8";
            text += $"\n\n[color=#{color}]第 {tier} 级 · {status}[/color]\n"+Rule($"{key}.{tier}");
        }
        string statusLine = retired ? "已永久失去此浮游炮" : level == 7 ? "已获得全部升级" : "以下显示全部升级效果";
        Reference(detail,new(key,Title(selected),$"当前升级 {level}/7 · {statusLine}",text,Icon(selected)));
    }
}
