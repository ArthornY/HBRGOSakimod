using System.Text.RegularExpressions;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NPowerContainer), nameof(NPowerContainer.SetCreature))]
internal static class StatusBinding
{
    private static void Postfix(NPowerContainer __instance, Creature creature, List<NPower> ____powerNodes)
    {
        if (creature.CombatState is not { } battle || !battle.Players.Any(WorldBattle.IsHero) ||
            (!creature.IsEnemy && creature.Player == null)) return;
        var row = new StatusStrip { Name = StatusStrip.Key, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.Bind(__instance, creature, ____powerNodes);
        __instance.AddChild(row);
    }
}

// Read-only statuses share the native power container without becoming
// combat powers or subscribing to model events.
public partial class StatusStrip : Control
{
    internal const string Key = "HbrStatusStrip";
    private NPowerContainer host = null!;
    private Creature unit = null!;
    private IReadOnlyList<NPower> powers = null!;
    private readonly StatusReader reader = new();
    private readonly StatusPresentation presentation = new();
    private readonly List<StatusMark> displayed = [];
    private readonly List<(Control Cell, TextureRect Icon, MegaLabel Amount)> slots = [];
    private (int Index, StatusMark Mark)? hovered;
    private double cooldown;

    internal void Bind(NPowerContainer parent, Creature actor, IReadOnlyList<NPower> native)
    {
        host = parent;
        unit = actor;
        powers = native;
    }

    private void Grow()
    {
        // Use the actual icon material, offsets and amount typography. NPower
        // itself needs a mutable PowerModel, so only mount its visual children.
        var template = PreloadManager.Cache.GetScene(SceneHelper.GetScenePath("combat/power")).Instantiate<NPower>();
        var cell = new Control { Size = template.Size, MouseFilter = MouseFilterEnum.Ignore };
        var icon = template.GetNode<TextureRect>("Icon");
        var amount = template.GetNode<MegaLabel>("AmountLabel");
        template.RemoveChild(icon);
        template.RemoveChild(amount);
        template.Free();
        icon.MouseFilter = amount.MouseFilter = MouseFilterEnum.Ignore;
        cell.AddChild(icon);
        cell.AddChild(amount);
        AddChild(cell);
        slots.Add((cell, icon, amount));
    }

    private void Refresh()
    {
        int before = displayed.Count;
        displayed.Clear();
        if (HBRGOSakiConfig.ModUI && unit is { IsAlive: true, CombatState: not null })
        {
            reader.Read(unit);
            foreach (var row in reader.Rows)
                if (StatusPresentation.Local(row, "title") != null) displayed.Add(row);
        }
        while (slots.Count < displayed.Count) Grow();
        for (int i = 0; i < slots.Count; ++i)
        {
            var (cell, icon, amount) = slots[i];
            cell.Visible = i < displayed.Count;
            if (!cell.Visible) continue;
            var mark = displayed[i];
            icon.Texture = presentation.Resolve(mark);
            amount.AddThemeColorOverride("font_color", mark.IsDebuff ? StsColors.red : StsColors.cream);
            amount.SetTextAutoSize(mark.Badge);
        }
        if (before != displayed.Count) SettingsHud.ResetPowerPositions(host);
    }

    internal void Arrange(StatusLayout layout, Action<Control>? remember = null)
    {
        int index = 0;
        foreach (var node in powers)
        {
            if (!node.Visible || node.IsQueuedForDeletion()) continue;
            remember?.Invoke(node);
            node.Position = new(layout.X(index), layout.Y(index));
            index++;
        }
        for (int i = 0; i < displayed.Count; ++i, ++index)
            slots[i].Cell.Position = new(layout.X(index), layout.Y(index));
    }

    internal void UnderHealth(Vector2? original)
    {
        if (!HBRGOSakiConfig.ModUI || displayed.Count == 0)
        {
            if (powers.Count == 0 && original.HasValue) host.Position = original.Value;
            return;
        }
        int count = powers.Count(n => n.Visible && !n.IsQueuedForDeletion()) + displayed.Count;
        var layout = StatusLayout.UnderHealth(host.Size.X, slots[0].Cell.Size.X, count);
        if (original.HasValue) host.Position = original.Value + Vector2.Right * layout.Offset;
        Arrange(layout);
    }

    public override void _Process(double delta)
    {
        cooldown -= delta;
        if (cooldown <= 0)
        {
            cooldown = .15;
            Refresh();
        }
        int next = -1;
        if (IsVisibleInTree() && BattleControls.Free && HBRGOSakiConfig.ModUI)
        {
            var pointer = GetLocalMousePosition();
            for (int i = 0; i < displayed.Count; ++i)
                if (slots[i].Cell.GetRect().HasPoint(pointer)) { next = i; break; }
        }
        if (next < 0)
        {
            if (hovered != null) NCombatRoom.Instance?.GetCreatureNode(unit)?.HideHoverTips();
            hovered = null;
            return;
        }
        var mark = displayed[next];
        if (hovered == (next, mark)) return;
        hovered = (next, mark);
        var title = StatusPresentation.Local(mark, "title")!;
        string text = StatusPresentation.Describe(mark, unit, includeTitle: false);
        NCombatRoom.Instance?.GetCreatureNode(unit)?.ShowHoverTips(
            [new HoverTip(title, text, slots[next].Icon.Texture)]);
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

    internal static string Describe(StatusMark line, Creature? unit, bool includeTitle = true)
    {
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
        string title = includeTitle ? (Local(line, "title")?.GetRawText() ?? line.Key) + "  " : "";
        string hint = string.IsNullOrEmpty(line.Detail) ? "" : "    " + line.Detail;
        return $"[color=#86e9f2]{title}×{line.Number}[/color]{hint}\n{formatted.Replace("[NL]", "\n")}";
    }
}
