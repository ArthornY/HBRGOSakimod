using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

// Keep the native clickable controls, tooltips and event connections. No
// reparenting, so disabling the option can restore the live run immediately.
[HarmonyPatch(typeof(NGlobalUi), nameof(NGlobalUi.Initialize))]
public partial class SettingsHud : Node
{
    private NGlobalUi ui = null!;
    private Player player = null!;
    private NTopBar Bar => ui.TopBar;
    private readonly Dictionary<Control, Action> restore = new();
    private readonly Dictionary<Control, Action> battle = new();
    private NPowerContainer? powers;
    private Control? meters;
    private TextureRect plate = null!;
    private GaugePool hp = null!, dp = null!;
    private Label number = null!, tag = null!, block = null!, life = null!;
    private double delay;
    private readonly Dictionary<Control, Control.MouseFilterEnum> filters = [];
    private bool potionWasVisible;
    private Control? potionOwner;
    private Control? potionAnchor;
    private readonly Dictionary<Control, Action> navigation = [];
    private readonly Dictionary<NPotionPopup, Vector2> popups = [];

    private void SaveLinks(Control item)
    {
        if (navigation.ContainsKey(item)) return;
        var up = item.FocusNeighborTop;
        var down = item.FocusNeighborBottom;
        var left = item.FocusNeighborLeft;
        var right = item.FocusNeighborRight;
        navigation[item] = () =>
        {
            item.FocusNeighborTop = up;
            item.FocusNeighborBottom = down;
            item.FocusNeighborLeft = left;
            item.FocusNeighborRight = right;
        };
    }
    private static SettingsHud? currentLayout;
    internal static readonly Action<NPowerContainer> ResetPowerPositions =
        AccessTools.Method(typeof(NPowerContainer), "UpdatePositions").CreateDelegate<Action<NPowerContainer>>();

    internal static void BeforeBounds(NPowerContainer current)
    {
        if (currentLayout is { } hud && hud.powers == current) Restore(hud.battle);
    }

    internal static void AfterPositions(NPowerContainer current, Vector2? original)
    {
        var strip = current.GetNodeOrNull<StatusStrip>(StatusStrip.Key);
        strip?.UnderHealth(original);
        if (currentLayout is not { } hud || hud.powers != current || !HBRGOSakiConfig.ModUI ||
            !hud.IsInsideTree() || !hud.Bar.IsVisibleInTree()) return;
        hud.Powers(hud.Information());
    }

    private static void Postfix(NGlobalUi __instance, RunState __0)
    {
        const string key = "HbrHudLayout";
        if (LocalContext.GetMe(__0) is not { } local || __instance.TopBar.HasNode(key)) return;
        __instance.TopBar.AddChild(new SettingsHud { Name = key, player = local, ui = __instance });
    }

    private static void Remember(Control control, Dictionary<Control, Action> group)
    {
        if (group.ContainsKey(control)) return;
        var position = control.Position;
        var top = control.TopLevel;
        var level = control.ZIndex;
        var relative = control.ZAsRelative;
        var size = control.Size;
        var min = control.CustomMinimumSize;
        var scale = control.Scale;
        var visible = control.Visible;
        group[control] = () =>
        {
            control.TopLevel = top;
            control.ZIndex = level;
            control.ZAsRelative = relative;
            control.Scale = scale;
            control.CustomMinimumSize = min;
            control.Size = size;
            control.Position = position;
            control.Visible = visible;
            if (control.GetParent() is Container owner) owner.QueueSort();
        };
    }

    private static void Restore(Dictionary<Control, Action> group)
    {
        foreach (var (node, undo) in group.ToArray())
            if (IsInstanceValid(node) && !node.IsQueuedForDeletion()) undo();
        group.Clear();
    }

    private void Reset()
    {
        currentLayout = null;
        Restore(battle);
        if (IsInstanceValid(powers) && powers!.IsInsideTree()) ResetPowerPositions(powers);
        Restore(restore);
        foreach (var (element, filter) in filters)
            if (IsInstanceValid(element)) element.MouseFilter = filter;
        filters.Clear();
        Restore(navigation);
        potionAnchor = null;
        foreach (var (popup, position) in popups)
            if (IsInstanceValid(popup) && !popup.IsQueuedForDeletion()) popup.Position = position;
        popups.Clear();
        potionOwner = null;
        powers = null;
        if (IsInstanceValid(meters)) meters!.Hide();
    }

    public override void _ExitTree() => Reset();

    public override void _Process(double delta)
    {
        if (!HBRGOSakiConfig.ModUI)
        {
            if (restore.Count > 0) Reset();
            return;
        }
        delay -= delta;
        if (delay > 0 || !Bar.IsVisibleInTree()) return;
        delay = .05;
        currentLayout = this;
        Vitals();
        Potions();
        Powers(Information());
    }

    private void Vitals()
    {
        Remember(Bar.Hp, restore);
        foreach (string id in new[] { "HpIcon", "HpLabel" })
            if (Bar.Hp.GetNodeOrNull<Control>(id) is { } child)
            {
                Remember(child, restore);
                child.Hide();
            }
        var unit = player.Creature;
        var source = NCombatRoom.Instance?.GetCreatureNode(unit)?
            .GetNodeOrNull<NHealthBar>("HealthBar/HealthBar")?.HpBarContainer;
        var transform = Bar.Hp.GetGlobalTransform();
        var size = source is { Size.X: > 0, Size.Y: > 0 } ? source.Size : new Vector2(250, 16);
        var scale = source?.GetGlobalTransform().Scale ?? Vector2.One;
        Bar.Hp.CustomMinimumSize = new(size.X * scale.X / Math.Max(.001f, Math.Abs(transform.Scale.X)), 80);
        if (meters == null)
        {
            // The native HP control is a container. It would move a regular child
            // to its top edge and crop the entire DP readout above the window.
            meters = HudArt.Put(Bar.Hp, new Control { Name = "SakiVitals", TopLevel = true }, default);
            plate = GaugeSurface.Plate(meters);
            hp = GaugePool.Add(meters, false);
            dp = GaugePool.Add(meters, true);
            number = HudArt.Text(meters, "", default, 26);
            tag = HudArt.Text(meters, "", default, 18);
            life = HudArt.Text(meters, "", new(0, -5, 250, 26), 18);
            block = HudArt.Text(meters, "", new(-21, -9, 44, 30), 18, "b5eafc");
            GaugeSurface.Digits(number, 26, "ffffff");
            GaugeSurface.Digits(tag, 18, "ffffff");
            GaugeSurface.Digits(life, 18, "68bcd8");
        }
        meters.ZIndex = Bar.ZIndex;
        meters.Size = size;
        meters.Scale = scale;
        meters.Rotation = transform.Rotation;
        meters.GlobalPosition = transform * new Vector2(0, 54);
        life.Size = new(size.X, size.Y + 10);
        meters.Show();
        var shield = player.GetRelic<DeflectorProtection>();
        int max = shield?.MaxDp ?? 0;
        int current = shield is { HasInitializedDp: true } ? shield.Dp : max;
        hp.SetPool(default, meters.Size, unit.CurrentHp / (float)Math.Max(1, unit.MaxHp));
        dp.Visible = plate.Visible = tag.Visible = number.Visible = current > 0 && max > 0;
        if (dp.Visible) dp.SetPool(new(-.26f, -8.699f), new(size.X * .48043972f, size.Y), current / (float)max);
        GaugeSurface.Overlap(hp.Rim, dp);
        if (dp.Visible) GaugeSurface.Overlap(dp.Rim, hp);
        GaugeSurface.ReadValue(tag, number, unit.CurrentHp, current, meters.Size.X);
        life.Text = $"{unit.CurrentHp}/{unit.MaxHp}";
        block.Text = unit.Block > 0 ? unit.Block.ToString() : "";
    }

    private void Dock(Control item, Transform2D basis, Vector2 point, bool temporary = false)
    {
        Remember(item, temporary ? battle : restore);
        item.TopLevel = true;
        item.ZAsRelative = false;
        item.ZIndex = Math.Min(4096, Bar.ZIndex + 1);
        item.Scale = basis.Scale;
        item.GlobalPosition = basis * point;
    }

    private float Information()
    {
        var right = Bar.Map.GetParent() as Control;
        var anchor = right?.GetNodeOrNull<Control>("CharacterStatusButton") ?? Bar.Map;
        var basis = Bar.GetGlobalTransform();
        float edge = (basis.AffineInverse() * anchor.GlobalPosition).X;
        foreach (Control? slot in new Control?[]
            { Bar.GetNodeOrNull<Control>("LeftAlignedStuff/RoomIcons"), Bar.Timer, Bar.Gold })
        {
            if (slot == null || !slot.Visible) continue;
            var size = slot.GetCombinedMinimumSize().Max(slot.Size);
            edge -= size.X + 12;
            Dock(slot, basis, new(edge, (80 - size.Y) / 2));
        }
        return edge;
    }

    private void Potions()
    {
        var potions = Bar.PotionContainer;
        if (potions?.GetParent() is not Control wrap || wrap == Bar ||
            potions.GetNodeOrNull<Control>("MarginContainer/PotionHolders") is not { } holder ||
            ui.RelicInventory is not { } relics) return;
        var origin = relics.GetGlobalTransform();
        var anchor = relics.RelicNodes.Where(x => x.Visible).OrderByDescending(x => x.Position.Y)
            .ThenBy(x => x.Position.X).FirstOrDefault();
        var at = anchor == null ? new Vector2(-11, relics.Size.Y) :
            anchor.Position + new Vector2(anchor.Size.X / 2 - 45, anchor.Size.Y);
        if (potionOwner != wrap)
        {
            potionOwner = wrap;
            potionWasVisible = wrap.Visible;
        }
        Dock(wrap, origin, at + new Vector2(0, 8));
        wrap.Visible = potionWasVisible && relics.IsVisibleInTree() &&
            Bar.FocusBehaviorRecursive != Control.FocusBehaviorRecursiveEnum.Disabled &&
            relics.FocusBehaviorRecursive != Control.FocusBehaviorRecursiveEnum.Disabled;
        foreach (var element in new[] { wrap, potions, holder.GetParent<Control>(), holder,
            potions.GetNodeOrNull<Control>("PotionBg"), potions.GetNodeOrNull<Control>("PotionErrorBg") })
        {
            if (element == null) continue;
            filters.TryAdd(element, element.MouseFilter);
            element.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
        var slots = holder.GetChildren().OfType<NPotionHolder>().Where(c => c.IsInsideTree()).ToArray();
        int count = slots.Length;
        if (potionAnchor != anchor || count == 0)
        {
            Restore(navigation);
            potionAnchor = anchor;
        }
        if (anchor != null && count > 0)
        {
            SaveLinks(anchor);
            anchor.FocusNeighborBottom = slots[0].GetPath();
        }
        foreach (var relic in relics.RelicNodes)
        {
            SaveLinks(relic);
            relic.FocusNeighborTop = Bar.Gold.GetPath();
        }
        var originSlot = potions.GetGlobalTransform();
        for (int i = 0; i < count; i++)
        {
            var slot = slots[i];
            Remember(slot, restore);
            SaveLinks(slot);
            slot.GlobalPosition = originSlot * new Vector2(15, 8 + 62 * i);
            slot.FocusNeighborTop = i > 0 ? slots[i-1].GetPath() : anchor?.GetPath() ?? Bar.Gold.GetPath();
            slot.FocusNeighborBottom = i + 1 < count ? slots[i+1].GetPath() : Bar.ActiveScreenProxy.GetPath();
            slot.FocusNeighborLeft = Bar.Gold.GetPath();
            slot.FocusNeighborRight = Bar.RoomIcon.GetPath();
            foreach (var popup in slot.GetChildren().OfType<NPotionPopup>())
            {
                if (!popup.IsVisibleInTree() || popup.IsQueuedForDeletion()) continue;
                popups.TryAdd(popup, popup.Position);
                var target = new Vector2((originSlot * new Vector2(98, 8)).X, slot.GlobalPosition.Y);
                var bounds = popup.GetViewportRect().Grow(-8);
                popup.GlobalPosition = target.Clamp(bounds.Position,
                    (bounds.End - popup.GetGlobalRect().Size).Max(bounds.Position));
            }
        }
        foreach (string id in new[] { "PotionBg", "PotionErrorBg", "PotionShortcutButton" })
            if (potions.GetNodeOrNull<Control>(id) is { } panel)
            {
                Remember(panel, restore);
                panel.Position = Vector2.Zero;
                panel.Size = new(90, 14 + 62 * Math.Max(count, 1));
            }
    }

    private void Powers(float edge)
    {
        var current = NCombatRoom.Instance?.GetCreatureNode(player.Creature)?
            .GetNodeOrNull<NPowerContainer>("HealthBar/PowerContainer");
        if (current != powers)
        {
            Restore(battle);
            powers = current;
        }
        if (current == null) return;
        var basis = Bar.GetGlobalTransform();
        var hp = meters ?? Bar.Hp;
        var right = hp.GetGlobalTransform() * new Vector2(hp.Size.X, 0);
        float left = (basis.AffineInverse() * right).X + 10;
        if (StatusLayout.TopBar(edge - left) is not { } layout) { Restore(battle); return; }
        Dock(current, basis, new(left, 6), true);
        if (current.GetNodeOrNull<StatusStrip>(StatusStrip.Key) is { } strip)
        {
            strip.Arrange(layout, icon => Remember(icon, battle));
            return;
        }
        int n = 0;
        foreach (var icon in current.GetChildren().OfType<NPower>().Where(icon => icon.Visible && !icon.IsQueuedForDeletion()))
        {
            Remember(icon, battle);
            icon.Position = new(layout.X(n), layout.Y(n));
            n++;
        }
    }
}

[HarmonyPatch(typeof(NPowerContainer), nameof(NPowerContainer.SetCreatureBounds))]
internal static class HudPowerBounds
{
    // Let the game cache offsets in the creature's coordinate space.
    private static void Prefix(NPowerContainer __instance) => SettingsHud.BeforeBounds(__instance);
}

[HarmonyPatch(typeof(NPowerContainer), "UpdatePositions")]
internal static class HudPowerPositions
{
    private static void Postfix(NPowerContainer __instance, Vector2? ____originalPosition) =>
        SettingsHud.AfterPositions(__instance, ____originalPosition);
}
