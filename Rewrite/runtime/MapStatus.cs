using Godot;
using HarmonyLib;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NGlobalUi), nameof(NGlobalUi.Initialize))]
public sealed partial class MapStatus : Control
{
    private static readonly (string Caption, string Color)[] Fields =
    [
        ("总伤害倍率", "ffa880"), ("承伤倍率", "7ad1ff"), ("格挡倍率", "7ae6a8"),
        ("破坏率", "ff9e6b"), ("OD倍率", "f294d1"), ("出目修正", "ffd161")
    ];

    private readonly Label[] amounts = new Label[Fields.Length];
    private readonly StatusPresentation art = new();
    private readonly StatusReader statuses = new();
    private Player player = null!;
    private NGlobalUi ui = null!;
    private Button portrait = null!, exit = null!;
    private Control popup = null!;
    private ScrollContainer scroll = null!;
    private VBoxContainer powers = null!;
    private Label heading = null!;
    private static MapStatus? opened;
    internal static bool Showing => IsInstanceValid(opened) && opened!.IsVisibleInTree() && opened.popup.Visible;

    private static void Postfix(NGlobalUi __instance, RunState __0)
    {
        const string key = "HBRGOCharacterStatusWidget";
        if (LocalContext.GetMe(__0) is not { } player) return;
        if (__instance.GetNodeOrNull<MapStatus>(key) is { } widget)
        {
            widget.player = player;
            widget.Close();
            widget.MapChanged();
            return;
        }
        __instance.AddChild(new MapStatus { Name = key, player = player, ui = __instance });
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 100;
        if (ui.TopBar.Map.GetParent() is not Container toolbar) return;
        portrait = Child(toolbar, new Button
        {
            Name = "CharacterStatusButton", CustomMinimumSize = new(80, 80),
            SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true, TooltipText = "查看角色状态",
            MouseDefaultCursorShape = CursorShape.PointingHand, FocusMode = FocusModeEnum.All
        });
        toolbar.MoveChild(portrait, ui.TopBar.Map.GetIndex());
        foreach (string state in new[] { "normal", "hover", "pressed", "focus" })
        {
            Color face = new("141a21fa");
            var style = Box(state switch { "hover" => face.Lightened(.12f), "pressed" => face.Darkened(.1f), _ => face },
                state == "normal" ? new("f294bdf2") : Colors.White, 3, 7);
            portrait.AddThemeStyleboxOverride(state, style);
        }
        Child(portrait, new TextureRect
        {
            Texture = GD.Load<Texture2D>(WorkshopHud.MapPortrait), AnchorRight = 1, AnchorBottom = 1,
            OffsetLeft = 5, OffsetTop = 5, OffsetRight = -5, OffsetBottom = -5,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        });
        portrait.Pressed += Open;
        Dialog();
        if (ui.MapScreen != null) ui.MapScreen.VisibilityChanged += MapChanged;
        MapChanged();
    }

    private void MapChanged()
    {
        if (!IsInstanceValid(portrait)) return;
        portrait.Visible = ui.MapScreen?.Visible != true;
        if (!portrait.Visible) Close();
    }

    public override void _ExitTree()
    {
        if (opened == this) opened = null;
        if (IsInstanceValid(ui) && IsInstanceValid(ui.MapScreen)) ui.MapScreen.VisibilityChanged -= MapChanged;
        if (IsInstanceValid(portrait)) portrait.QueueFree();
    }

    private static T Child<T>(Node parent, T control) where T : Control
    {
        parent.AddChild(control);
        return control;
    }

    private static StyleBoxFlat Box(Color fill, Color edge, int stroke = 1, int radius = 6)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = edge };
        style.SetCornerRadiusAll(radius);
        style.SetBorderWidthAll(stroke);
        return style;
    }

    private static MarginContainer Margin(Node parent, int left, int top, int right, int bottom)
    {
        var frame = Child(parent, new MarginContainer());
        frame.AddThemeConstantOverride("margin_left", left);
        frame.AddThemeConstantOverride("margin_top", top);
        frame.AddThemeConstantOverride("margin_right", right);
        frame.AddThemeConstantOverride("margin_bottom", bottom);
        return frame;
    }

    private static Label Text(Node parent, string text, int pixels, Color color, bool centered = false)
    {
        var label = Child(parent, new Label
        {
            Text = text, MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left
        });
        HudStyle.Text(label, pixels, color);
        return label;
    }

    private void Dialog()
    {
        popup = Child(this, new Control { Name = "CharacterStatusPopup", Visible = false, MouseFilter = MouseFilterEnum.Stop });
        popup.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var backdrop = Child(popup, new Button { FocusMode = FocusModeEnum.None });
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shade = new StyleBoxFlat { BgColor = new("030304e0") };
        foreach (string state in new[] { "normal", "hover", "pressed" }) backdrop.AddThemeStyleboxOverride(state, shade);
        backdrop.Pressed += Close;
        var frame = Child(popup, new PanelContainer
        {
            Name = "CharacterStatusDialog", AnchorLeft = .19f, AnchorRight = .81f,
            AnchorTop = .08f, AnchorBottom = .92f, MouseFilter = MouseFilterEnum.Stop
        });
        frame.AddThemeStyleboxOverride("panel", Box(new("0e1114fc"), new("dba3bff2"), 2, 8));
        var body = Child(Margin(frame, 28, 22, 28, 24), new VBoxContainer());
        body.AddThemeConstantOverride("separation", 14);
        var header = Child(body, new HBoxContainer());
        Text(header, "角色状态", 32, Colors.White);
        exit = Child(header, new Button { Text = "×", TooltipText = "关闭", CustomMinimumSize = new(52, 52),
            FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand });
        HudStyle.Text(exit, 30, Colors.White);
        exit.AddThemeStyleboxOverride("normal", Box(new("21262e"), new("666e78")));
        exit.AddThemeStyleboxOverride("hover", Box(new("4d1f2e"), new("ff9eb8")));
        exit.Pressed += Close;
        var stats = Child(body, new GridContainer { Columns = 3 });
        stats.AddThemeConstantOverride("h_separation", 26);
        stats.AddThemeConstantOverride("v_separation", 12);
        for (int i = 0; i < Fields.Length; i++)
        {
            var tile = Child(stats, new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            tile.AddThemeConstantOverride("separation", 3);
            Text(tile, Fields[i].Caption, 19, new("b8bfc9"), true);
            amounts[i] = Text(tile, "", 28, new(Fields[i].Color), true);
        }
        Child(body, new HSeparator()).AddThemeConstantOverride("separation", 2);
        heading = Text(body, "", 24, new("ffd173"));
        scroll = Child(body, new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill, FollowFocus = true
        });
        powers = Child(scroll, new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        powers.AddThemeConstantOverride("separation", 9);
    }

    private void Open()
    {
        if (!BattleControls.Free || !portrait.Visible) return;
        var values = MapProjection.Read(player);
        for (int i = 0; i < amounts.Length; i++)
        {
            amounts[i].Text = values[i];
            amounts[i].MouseFilter = MouseFilterEnum.Pass;
            amounts[i].TooltipText = i switch
            {
                0 or 3 => "按当前形态的一段普通攻击估算。战斗中以首个可攻击目标为准。",
                1 => "显示当前持续减伤，临时格挡、护盾与闪避另行结算。",
                4 => "按一段攻击的结算伤害计算。多段攻击的装备加成可能不同。",
                5 => "显示下一张攻击牌的出目修正。查看不会消耗次数。",
                _ => "只统计格挡倍率，不含固定格挡值。"
            };
        }
        foreach (var child in powers.GetChildren()) { powers.RemoveChild(child); child.QueueFree(); }
        var unit = player.Creature;
        foreach (var power in unit.Powers.Where(p => p.IsVisible)) Power(power);
        if (WorldBattle.IsHero(player) && unit.CombatState != null)
        {
            statuses.Read(unit);
            foreach (var mark in statuses.Rows)
            {
                if (StatusPresentation.Local(mark, "title") is not { } title) continue;
                var text = StatusPresentation.Describe(mark, unit);
                var split = text.IndexOf('\n');
                Ability(art.Resolve(mark), $"{title.GetRawText()}  {mark.Number}   {mark.Detail}",
                    split < 0 ? "" : text[(split + 1)..], new("5cd1b8"), native: false);
            }
        }
        int count = powers.GetChildCount();
        heading.Text = $"可视能力（{count}）";
        if (count == 0) Text(powers, "当前没有可视能力", 20, new("a8b0ba"), true).CustomMinimumSize = new(0, 90);
        scroll.ScrollVertical = 0;
        opened = this;
        popup.Visible = true;
        exit.GrabFocus();
    }

    private void Power(PowerModel power)
    {
        var color = power.Type switch
        {
            PowerType.Buff => new Color("5cd1b8"), PowerType.Debuff => new Color("ff6b6b"), _ => new Color("e0b86b")
        };
        Texture2D? icon = null;
        string title = power.Id.Entry, description = "";
        try { icon = power.Icon; }
        catch (Exception error) { GD.PushWarning($"[HBRGOSakiMod] {title} icon: {error.Message}"); }
        try
        {
            title = power.Title.GetFormattedText();
            if (power.StackType == PowerStackType.Counter) title += $"  {power.DisplayAmount}";
            description = power.HoverTips.OfType<HoverTip>().FirstOrDefault().Description;
        }
        catch (Exception error) { GD.PushWarning($"[HBRGOSakiMod] {title} tooltip: {error.Message}"); }
        if (string.IsNullOrWhiteSpace(description))
        {
            try { description = power.Description.GetFormattedText(); }
            catch (Exception) { description = power.Description.GetRawText(); }
        }
        Ability(icon, title, description, color, native: true);
    }

    private void Ability(Texture2D? icon, string title, string text, Color accent, bool native)
    {
        var panel = Child(powers, new PanelContainer { CustomMinimumSize = new(0, 92), SizeFlagsHorizontal = SizeFlags.ExpandFill });
        panel.AddThemeStyleboxOverride("panel", Box(new("171b20fa"), accent.Darkened(.25f)));
        var line = Child(Margin(panel, 14, 10, 16, 10), new HBoxContainer());
        line.AddThemeConstantOverride("separation", 14);
        Child(line, new TextureRect
        {
            Texture = icon, CustomMinimumSize = new(62, 62), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        });
        var words = Child(line, new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        words.AddThemeConstantOverride("separation", 3);
        Text(words, title, 22, accent);
        RichTextLabel detail = native ? new MegaRichTextLabel { AutoSizeEnabled = false } : new RichTextLabel();
        detail.BbcodeEnabled = detail.FitContent = true;
        detail.ScrollActive = false;
        detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        detail.MouseFilter = MouseFilterEnum.Ignore;
        detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (string font in new[] { "normal_font", "bold_font", "italics_font", "bold_italics_font", "mono_font" })
        {
            detail.AddThemeFontOverride(font, GetThemeFont(font, "RichTextLabel"));
            detail.AddThemeFontSizeOverride(font + "_size", 17);
        }
        detail.AddThemeColorOverride("default_color", new("dbdee3"));
        Child(words, detail);
        if (detail is MegaRichTextLabel nativeLabel) nativeLabel.Text = text;
        else detail.Text = text;
    }

    private void Close()
    {
        if (opened == this) opened = null;
        if (popup?.Visible != true) return;
        popup.Visible = false;
        if (portrait.IsVisibleInTree()) portrait.GrabFocus();
    }

    public override void _Input(InputEvent input)
    {
        if (opened != this || !IsVisibleInTree()) return;
        if (input.IsActionPressed("ui_cancel") || input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
            Close();
        else if (input is InputEventKey { Pressed: true, Keycode: Key.Pageup or Key.Pagedown } key)
            scroll.ScrollVertical += (int)scroll.Size.Y * (key.Keycode == Key.Pageup ? -1 : 1);
        else return;
        GetViewport().SetInputAsHandled();
    }
}

// Read the current turn without dispatching a play, spending a roll modifier,
// applying an incoming hit, entering the defense hooks or advancing any RNG.
internal static class MapProjection
{
    private const decimal Reference = 100;
    private static string Format(decimal factor) =>
        $"×{factor:0.##}  ({Numbers.Multiply(factor, 100):0.##}%)";

    internal static string[] Read(Player player)
    {
        var self = player.Creature;
        var battle = self.CombatState;
        var foe = battle?.HittableEnemies.FirstOrDefault();
        bool custom = WorldBattle.IsHero(player);
        var gear = EquipmentContent.Stats(player);
        decimal incoming = 1, outgoing = 1, block = 1;
        // Use the game's multiplicative queries only. Flat Strength and
        // Dexterity do not belong in coefficients shown as percentages.
        foreach (var model in player.RunState.IterateHookListeners(battle))
        {
            decimal ReadFactor(Func<decimal> read)
            {
                try { return Math.Max(0, read()); }
                catch (Exception error)
                {
                    GD.PushWarning($"[HBRGOSakiMod] Skipped status modifier {model.Id}: {error.Message}");
                    return 1;
                }
            }
            block = Numbers.Multiply(block, ReadFactor(() => model.ModifyBlockMultiplicative(
                self, Numbers.Multiply(Reference, block), ValueProp.Move, null, null)));
            incoming = Numbers.Multiply(incoming, ReadFactor(() => model.ModifyDamageMultiplicative(
                self, Numbers.Multiply(Reference, incoming), ValueProp.Move, foe, null)));
            if (!custom)
                outgoing = Numbers.Multiply(outgoing, ReadFactor(() => model.ModifyDamageMultiplicative(
                    foe, Numbers.Multiply(Reference, outgoing), ValueProp.Move, self, null)));
        }

        var hit = new Hit(Reference);
        if (custom)
        {
            // The rewritten mod uses its own Hit pipeline for player cards.
            // The manual and OD relic hooks are for native hits. Applying
            // those here as well would count both bonuses twice.
            hit = gear.Boost(Attack(player, foe), 1);
            hit = SharedPlay.Boost(player, hit);
            outgoing = Numbers.Multiply(hit.AttackMultiplier, hit.FinalMultiplier);
            if (battle != null)
            {
                incoming = Numbers.Multiply(incoming, GardenDefense(player));
                if (foe != null)
                {
                    var board = WorldBattle.For(battle);
                    var target = board.Read(foe);
                    hit = FragilePower.ModifyHit(foe, hit, target.BreakTurns > 0);
                    hit = StormGuard.Adjust(foe, hit);
                    hit = GhostPhase.Incoming(hit, board.PermanentBreak(foe));
                    hit = GardenContent.Amplify(player, foe, null, hit);
                    // Evaluate the coefficient before flat additions and hit
                    // caps. A low-HP target should not truncate this display.
                    decimal defense = 1 + (hit.DefenseDownPercent + (target.Dp > 0 ? hit.DpDefenseDownPercent : 0)) / 100;
                    outgoing = Numbers.Multiply(hit.AttackMultiplier, hit.FinalMultiplier);
                    outgoing = Numbers.Multiply(outgoing, Math.Max(0, defense));
                    outgoing = Numbers.Multiply(outgoing, target.Dp > 0 ? hit.DpMultiplier : hit.HpMultiplier);
                    outgoing = Numbers.Multiply(outgoing, target.DestructionFactor(hit.DestructionThroughDp));
                }
            }
        }
        var (flat, percent) = Roll(player);
        return [Format(outgoing), Format(incoming), Format(block), Format(hit.DestructionGainMultiplier),
            Format(gear.Drive(1)), $"固定 {flat:+0;-0;+0}  /  {percent:+0;-0;+0}%"];
    }

    private static Hit Attack(Player player, Creature? foe)
    {
        var extra = DriveHost.DamageFactor(player);
        var self = player.Creature;
        var baseHit = new Hit(Reference);
        if (player.GetRelic<Millsage>()?.Live is { } hotaru && foe != null)
            return hotaru.StatusHit(foe);
        if (ThirtyABridge.Battle(player) is { } phantom && foe != null)
            return phantom.StatusHit(foe);
        var state = StarterHost.StatusOf(player);
        decimal sword = state?.MagicMode == true ? player.Deck.Cards.Count : 0;
        var stance = state?.Stance.Current == Form.Normal ? .5m :
            StarterHost.BowPlan(player, false, self.CombatState?.HittableEnemies.Count ?? 0).Multiplier;
        decimal weak = self.GetPower<WeakPower>()?.ModifyDamageMultiplicative(foe, Reference, ValueProp.Move, self, null) ?? 1;
        decimal vulnerable = foe?.GetPower<VulnerablePower>()?.ModifyDamageMultiplicative(foe, Reference, ValueProp.Move, self, null) ?? 1;
        return baseHit.WithNativeModifiers(0, weak, vulnerable) with
        {
            ManualPercent = sword, DestructionGainMultiplier = 1 + sword / 100,
            FormMultiplier = stance, TemporaryPercent = (extra - 1) * 100
        };
    }

    // Only ongoing mitigation is a multiplier. Do not predict a random
    // shield check or consume the next parry, amulet or damage prevention.
    private static decimal GardenDefense(Player player)
    {
        var state = GardenContent.State(player);
        decimal reduction = state.Protection + (state.Makeup ? 10 : 0);
        if (GardenContent.Team(player).Count(Squad.B31) >= 4) reduction += 3m * state.Amulets;
        return Math.Max(0, 1 - reduction / 100);
    }

    private static (long Flat, long Percent) Roll(Player player)
    {
        var state = SharedPlay.For(player);
        var (echo, guns) = player.GetRelic<Millsage>()?.Live?.StatusRoll() ?? (0, 0);
        if (state?.Guaranteed == true) return (echo, state.Rolls.Percent);
        long flat = echo + (long)(ThirtyABridge.Battle(player)?.RollFlat ?? 0);
        long percent = (long)guns + GardenContent.RollBonus(player);
        foreach (var modifier in EquipmentContent.Roll(player, CardType.Attack))
        {
            if (modifier.Type == ModifierType.Percent) percent += modifier.Amount;
            else flat += modifier.Amount;
        }
        if (state != null)
            percent += (long)state.Acceleration - state.Penalty + state.Rolls.Percent;
        if (ManualActions.Find(player) is { } book) percent += new FateCombat(book.Fate).PercentBonus;
        if (StarterHost.StatusOf(player) is { } hero)
        {
            if (hero.MagicMode) percent += 77;
            percent += StarterHost.StatusSharing(player);
        }
        return (flat, percent);
    }
}

public sealed partial class StarterHost
{
    internal static int StatusSharing(Player player)
    {
        if (!Sessions.TryGetValue(player, out var host) || !host.Active) return 0;
        return host.fighter.SharedSwordBonus(host.board.Battle.Players
            .Where(p => p.Creature.Side == player.Creature.Side)
            .Select(p => Sessions.TryGetValue(p, out var ally) && ally.Active && ally.board == host.board ? ally.fighter : null)
            .OfType<HBRGOSakiMod.Runs.Fighter>());
    }
}

internal sealed partial class PhantomBattle
{
    internal Hit StatusHit(Creature target)
    {
        var hit = new Hit(100)
        {
            AttackPercent = ownerDamage + (Main == null && Power(HBRGOSakiMod.ThirtyA.Song.LetMeBearIt) > 0 ? inheritDamage : 0),
            FinalMultiplier = DriveHost.DamageFactor(owner)
        };
        return Modifiers(Self, target, null, hit);
    }
}

internal sealed partial class HotaruCombat
{
    internal Hit StatusHit(Creature target) => Attack(target, 100, 1, null, null);

    internal (int Flat, int Percent) StatusRoll()
    {
        // AdjustRoll clears Echo and Lingering. Reading their current values
        // keeps both bonuses reserved for the next actual card.
        return (rhythm.Echo + rhythm.Lingering, rhythm.RollPercent + Run.Rainbow * 30 +
            (Level(Gun.Longing) >= 3 ? 20 : 0) + (Level(Gun.Absolution) >= 2 ? 30 : 0));
    }
}
