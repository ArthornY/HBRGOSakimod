using System.Text.RegularExpressions;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes.Combat;
using static HBRGOSakiMod.Runtime.HudStyle;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NHealthBar), nameof(NHealthBar.SetCreature))]
internal static class StatusBinding
{
    private static void Postfix(NHealthBar __instance, Creature creature)
    {
        const string name = "HbrStatusStrip";
        var row = __instance.GetNodeOrNull<StatusStrip>(name);
        bool active = creature.CombatState is { } battle && battle.Players.Any(WorldBattle.IsHero) &&
            (creature.IsEnemy || creature.Player != null);
        if (row == null && active)
        {
            row = new StatusStrip { Name = name };
            __instance.AddChild(row);
        }
        row?.Bind(active ? creature : null);
    }
}

// A read-only secondary strip. It follows the HP bar and never claims mouse
// input from the native target hitbox, including when a card is being dragged.
public partial class StatusStrip : Control
{
    private Creature? unit;
    private readonly StatusReader reader = new();
    private readonly List<StatusMark> displayed = [];
    private readonly List<(Panel Panel, TextureRect Icon, Label Amount)> badges = [];
    private readonly StatusPresentation presentation = new();
    private Panel tip = null!;
    private RichTextLabel words = null!;
    private int columns, hovered = -1;
    private double cooldown;

    internal void Bind(Creature? value)
    {
        unit = value;
        cooldown = 0;
        Visible = false;
        SetProcess(value != null);
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 3;
        tip = new Panel { Visible = false, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 25 };
        tip.AddThemeStyleboxOverride("panel", Box("101e35fa", "65b9c8", 10));
        AddChild(tip);
        words = new RichTextLabel
        {
            Position = new Vector2(14, 12), Size = new Vector2(335, 40), BbcodeEnabled = true,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, ScrollActive = false, FitContent = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        if (FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Regular) is { } font)
            words.AddThemeFontOverride("normal_font", font);
        words.AddThemeFontSizeOverride("normal_font_size", 17);
        words.AddThemeColorOverride("default_color", White);
        tip.AddChild(words);
        Visible = false;
    }

    private void Grow()
    {
        var panel = new Panel { Size = new Vector2(30, 30), MouseFilter = MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", Box("102842df", "416081", 6));
        AddChild(panel);
        var icon = new TextureRect
        {
            Position = new(2, 2), Size = new(26, 26), MouseFilter = MouseFilterEnum.Ignore,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
        };
        var number = new Label
        {
            Position = new(-5, 12), Size = new(36, 18), MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        Text(number, 14, Gold);
        number.AddThemeConstantOverride("outline_size", 5);
        number.AddThemeColorOverride("font_outline_color", new Color("071125"));
        panel.AddChild(icon);
        panel.AddChild(number);
        badges.Add((panel, icon, number));
    }

    private void Refresh(Creature actor)
    {
        reader.Read(actor);
        displayed.Clear();
        foreach (var row in reader.Rows)
            if (StatusPresentation.Local(row, "title") != null) displayed.Add(row);
        while (badges.Count < displayed.Count) Grow();
        for (int i = 0; i < badges.Count; i++)
        {
            var (panel, icon, amount) = badges[i];
            panel.Visible = i < displayed.Count;
            if (!panel.Visible) continue;
            icon.Texture = presentation.Resolve(displayed[i]);
            amount.Text = displayed[i].Badge;
        }
        hovered = -1;
    }

    public override void _Process(double delta)
    {
        if (!HBRGOSakiConfig.ModUI || unit is not { IsAlive: true, CombatState: not null } actor ||
            GetParent() is not NHealthBar { HpBarContainer: { } hp } || !hp.IsVisibleInTree() || !BattleControls.Free)
        {
            Visible = false;
            return;
        }
        cooldown -= delta;
        if (cooldown <= 0)
        {
            cooldown = .18;
            Refresh(actor);
        }
        Visible = displayed.Count > 0;
        if (!Visible) return;
        columns = Math.Min(displayed.Count, StatusMark.Columns(hp.Size.X));
        float width = columns * 32;
        var floor = hp.GetGlobalRect();
        var view = GetViewportRect().Size;
        float x = Math.Clamp(floor.GetCenter().X - width / 2, 4, Math.Max(4, view.X - width - 4));
        float y = floor.End.Y + 8;
        // Other players and enemies still have a native row beneath their health.
        if (actor.Player != BattleControls.LocalPlayer() && actor.Powers.Count > 0) y += 37;
        float height = 32 * ((displayed.Count + columns - 1) / columns);
        if (y + height > view.Y - 8) y = floor.Position.Y - 22 - height;
        GlobalPosition = new(x, y);
        for (int i = 0; i < displayed.Count; i++)
            badges[i].Panel.Position = new(i % columns * 32, i / columns * 32);
        var pointer = GetLocalMousePosition();
        int index = StatusMark.Cell(pointer.X, pointer.Y, columns, displayed.Count);
        tip.Visible = index >= 0;
        if (hovered != index)
        {
            hovered = index;
            if (index >= 0) words.Text = StatusPresentation.Describe(displayed[index], unit);
        }
        if (index < 0) return;
        tip.Size = new Vector2(363, Math.Max(70, words.GetContentHeight() + 26));
        float left = x + width + 9;
        if (left + tip.Size.X > view.X - 6) left = Math.Max(6, x - tip.Size.X - 9);
        tip.GlobalPosition = new(left, Math.Clamp(y, 6, Math.Max(6, view.Y - tip.Size.Y - 6)));
    }
}

internal sealed class StatusPresentation
{
    private readonly Dictionary<string, Texture2D?> textures = [];

    internal Texture2D? Resolve(StatusMark line)
    {
        string key = line.Key.ToLowerInvariant() + "_power";
        if (textures.TryGetValue(key, out var texture)) return texture;
        string alias = line.Key switch
        {
            "WILD_DANCE_BOW" => "bow_counter", "WILD_DANCE_DUAL" => "dual_swords_counter",
            "TUNING_BOW" => "repture_bow", "TUNING_DUAL" => "repture_dual_swords",
            "CADENZA" or "IMPROVISATION" => "next_roll_bonus", "POLYPHONY" => "sing_together",
            "FERMATA" => "preparation", "FORTISSIMO" => "high_song", "HOKUTO" => "magic_sword_enhancement",
            "KIRIOTOSHI" => "feint_damage_redirect", "MUSOU" => "magic_sword_mode",
            "SOSTENUTO" => "shield_lock", "SYMPHONY" => "acceleration", "TRANSPOSE" => "quick_switch",
            "UNACCOMPANIED" => "normal_state", "DUET" => "moonlight_replay", "ACCENT" => "strongest_shield",
            "ACCOMPANIMENT" => "tiny_moments", "CHIBURI" => "swordheart", "HIGH_OCTAVE" => "permanent_break",
            "HBR_COMBO_SMALL" => "phantom_next_attack_bonus_segments", "SPIRIT_TALISMAN" => "extreme_dodge_roll_penalty",
            _ => ""
        };
        string other = line.Art.Contains('/') ? line.Art : "powers/" + line.Art;
        string[] paths = [$"res://images/atlases/power_atlas.sprites/{key}.tres",
            $"res://images/powers/{key}.png", $"res://images/atlases/power_atlas.sprites/{alias}_power.tres",
            $"res://images/powers/{alias}_power.png", line.Key.StartsWith("HOTARU_", StringComparison.Ordinal)
                ? "res://images/packed/card_portraits/hbrgo_hotaru/default_hotaru.jpg" : $"res://images/{other}.png",
            "res://images/powers/hbr_attack_up_power.png"];
        foreach (string path in paths)
        {
            if (!ResourceLoader.Exists(path)) continue;
            texture = ResourceLoader.Load<Texture2D>(path);
            if (texture != null) break;
        }
        return textures[key] = texture;
    }

    internal static LocString? Local(StatusMark mark, string suffix) =>
        LocString.GetIfExists("powers", mark.Key + "_POWER." + suffix) ??
        LocString.GetIfExists("powers", "HBRGOSAKIMOD-" + mark.Key + "_POWER." + suffix);

    internal static string Describe(StatusMark line, Creature? unit)
    {
        var title = Local(line, "title")?.GetRawText() ?? line.Key;
        var description = Local(line, "description");
        var owner = unit?.Player;
        var shared = SharedPlay.For(owner);
        var raw = description?.GetRawText() ?? "";
        string prefix = owner?.Character switch
        {
            HbrgoSaki30A => "hbrgosaki30a", HbrgoHotaru => "hbrgohotaru", _ => "hbrgosaki"
        };
        var formatted = Regex.Replace(raw, @"\{([^{}]+)\}", match => match.Groups[1].Value switch
        {
            "criticalThreshold" => Math.Max(1, 100 - line.Value).ToString(),
            "BowMultiplier" => owner != null && StarterHost.StatusOf(owner)?.Has(Card.DualSwordsEnhancement) == true ? "150" : "125",
            "ResourceFollowup" => "1",
            "ResourceLossPerStack" => "3",
            "BowCount" => shared?.BowCount.ToString() ?? "0",
            "DualSwordsCount" => shared?.DualCount.ToString() ?? "0",
            "IntelCap" => owner != null ? GardenContent.Team(owner).Count(Squad.D31).ToString() : "0",
            "Percent" or "DamagePercent" => (line.Value * 5).ToString(),
            "breakAmount" => unit != null && WorldBattle.Enemies(unit)?.Read(unit).Tier == EncounterTier.Normal ? "2" : "3",
            "Duration" => line.Detail,
            "SlotRule" or "LifetimeRule" or "UpgradeEffects" => "",
            var token when token.Contains("energyIcons") => string.Concat(Enumerable.Repeat(
                $"[img=21x21]res://images/packed/sprite_fonts/{prefix}_energy_icon.png[/img]", token.Contains("(2)") ? 2 : 1)),
            _ => line.Number
        });
        formatted = Regex.Replace(formatted, @"\[(gold|blue|red|green|purple)\]", m =>
            m.Groups[1].Value switch { "gold" => "[color=#ffda80]", "red" => "[color=#ff9590]", _ => "[color=#83e8fa]" });
        formatted = Regex.Replace(formatted, @"\[/(gold|blue|red|green|purple)\]", "[/color]");
        string hint = string.IsNullOrEmpty(line.Detail) ? "" : "    " + line.Detail;
        return $"[color=#86e9f2]{title}  ×{line.Number}[/color]{hint}\n{formatted.Replace("[NL]", "\n")}";
    }
}
