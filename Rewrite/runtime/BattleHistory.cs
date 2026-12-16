using Godot;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using static HBRGOSakiMod.Runtime.BattleArt;

namespace HBRGOSakiMod.Runtime;

internal static class BattleTotal
{
    private const string Art = "card_damage_history/original/";

    private static Font Font(string kind)
    {
        var file = GD.Load<FontFile>(Root + Art + "hbr_total_damage_" + kind + ".fnt");
        file.FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled;
        file.ModulateColorGlyphs = true;
        return file;
    }

    internal static Label Display(Control parent, bool small = false)
    {
        float left = small ? 16 : 24;
        if (small)
        {
            Picture(parent, Art + "DotTotalDamage", 0, 20, 39.1f, 40.8f);
            Picture(parent, Art + "EffectLineTotalDamage", 28, 34, 260, 13.6f);
        }
        else
        {
            Picture(parent, Art + "DotTotalDamage", 8, 25, 46, 48);
            Picture(parent, Art + "EffectLineTotalDamage", 42, 41, 278, 16);
        }
        Print(parent, "TOTAL", left, 0, 96, 24, small ? 14 : 16, align: HorizontalAlignment.Left,
            outline: 0, font: Font("caption"));
        return Print(parent, "", left, small ? 22 : 23, small ? 280 : 292, small ? 48 : 52,
            small ? 28 : 34, align: HorizontalAlignment.Left, outline: 0, font: Font("numbers"));
    }

    internal static void Set(Label label, decimal damage, int size)
    {
        label.Text = damage.ToString("#,0.############################", System.Globalization.CultureInfo.InvariantCulture);
        float span = label.GetThemeFont("font").GetStringSize(label.Text, HorizontalAlignment.Left, -1, size).X;
        float scale = (label.Size.X - 6) / Math.Max(1, span);
        label.AddThemeFontSizeOverride("font_size", Math.Clamp((int)(scale * size), 1, size));
    }
}

public sealed partial class BattleHistoryTile : BattleTile
{
    internal bool Damage { get; init; }
    private Player? owner;
    private PlayHistory? log;
    private Label title = null!, count = null!, number = null!;
    private NinePatchRect? capsule;
    private readonly List<Texture2D> skins = [];
    private bool masked, settling;
    private int seen = -1, revision = -1;
    private float age;

    public override void _Ready()
    {
        if (Damage)
        {
            Setup(-380, 430, 330, 104);
            number = BattleTotal.Display(this);
            count = Print(this, "", 104, 2, 214, 22, 14, "ffccf5", HorizontalAlignment.Right);
            title = Print(this, "", 24, 78, 292, 24, 16, "fff1fa", HorizontalAlignment.Left);
            title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            Visible = false;
        }
        else
        {
            Setup(-272, 352, 222, 64);
            foreach (string variant in new[] { "", "_amnesia" })
                foreach (string state in new[] { "Default", "Active", "TempActive" })
                    skins.Add(Image("hbr_battle_hud/ButtonBattleAutoOnOff" + state + variant));
            const float scale = 64 / 84f;
            capsule = Add(this, new NinePatchRect
            {
                PatchMarginLeft = 80, PatchMarginRight = 80, Texture = skins[0], Scale = Vector2.One * scale,
                TextureFilter = TextureFilterEnum.LinearWithMipmaps
            }, 0, 0, 222 / scale, 84);
            title = Print(this, HudStyle.Tr("出目历史", "Roll history"), 0, 0, 115, 62, 20);
            count = Print(this, "", 0, 0, 50, 62, 26);
        }
    }

    internal void Refresh(Player player, PlayHistory history, bool fresh)
    {
        owner = player;
        log = history;
        if (Damage)
        {
            if (fresh) { seen = history.DamageCount; Visible = false; revision = history.Revision; }
            bool resolving = CombatManager.Instance.IsExecutingCardOrPotionEffect(player);
            if (history.DamageCount == 0 || revision == history.Revision && resolving == settling) return;
            settling = resolving;
            bool changed = revision != history.Revision;
            revision = history.Revision;
            if (seen == history.DamageCount && !Visible && !changed) return;
            seen = history.DamageCount;
            var current = history.DamagePage(0, 1).First();
            BattleTotal.Set(number, current.Damage, 34);
            title.Text = current.Title;
            count.Text = resolving ? "结算中" : $"第 {seen} 次打牌";
            TooltipText = $"{current.Title}\n总伤害 {number.Text}\n点击查看完整历史，拖动可移动。";
            age = 0;
            Visible = true;
            Modulate = Colors.White;
            return;
        }
        var hidden = RewardCatalog.HideRoll(player);
        if (!fresh && history.Count == seen && hidden == masked) return;
        masked = hidden;
        if (!hidden && !fresh && history.Count > seen) count.Scale = Vector2.One * 1.35f;
        seen = history.Count;
        count.Text = masked ? "？" : seen.ToString();
        TooltipText = masked ? "失忆\n无法查看掷骰出目。" : $"本场已掷骰 {seen} 次。\n点击查看，拖动可移动。";
        static float Span(Label label, int size) => label.GetThemeFont("font").GetStringSize(
            label.Text, HorizontalAlignment.Left, -1, size).X + 4;
        title.Size = new(Span(title, 20), 62);
        count.Size = new(Span(count, 26), 62);
        title.Position = new((210 - title.Size.X - count.Size.X) / 2, 0);
        count.Position = new(title.Position.X + title.Size.X + 12, 0);
        count.PivotOffset = count.Size / 2;
        Highlight();
    }

    protected override void Highlight()
    {
        if (capsule == null) return;
        capsule.Texture = skins[(masked ? 3 : 0) + (Pushed ? 2 : Hover ? 1 : 0)];
        var ink = masked ? new Color("9d9d9d") : Colors.White;
        title.AddThemeColorOverride("font_color", ink);
        count.AddThemeColorOverride("font_color", masked || Pushed || Hover ? ink : new Color("c4f0ff"));
    }

    protected override void Click(bool secondary)
    {
        if (owner != null && log != null && (Damage || !RewardCatalog.HideRoll(owner)))
            BattleHistory.Open(owner, log, Damage);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        if (!Damage)
        {
            if (count.Scale.X > 1) count.Scale = Vector2.One * Math.Max(1, count.Scale.X - (float)delta * 2);
            return;
        }
        if (settling || Pushed) return;
        age += (float)delta;
        Modulate = new(1, 1, 1, Math.Clamp((3.5f - age) * 2, 0, 1));
        if (age >= 3.5f) Visible = false;
    }
}

public sealed partial class BattleHistory : BattleOverlay
{
    private const int Batch = 50;
    private bool damage;
    private PlayHistory history = null!;
    private int revision = -1, page;
    private Label summary = null!, counter = null!;
    private Button previous = null!, next = null!, latest = null!, earliest = null!, close = null!;
    private ScrollContainer scroll = null!;
    private VBoxContainer rows = null!;
    protected override Vector2 Design => damage ? new(940, 760) : new(1180, 820);
    protected override string Shade => damage ? "080309D6" : "040509D1";
    public override Control DefaultFocusedControl => close ?? (Control)this;
    private int Count => damage ? history.DamageCount : history.Count;
    private int Last => Math.Max(0, (Count - 1) / Batch);

    internal static void Open(Player player, PlayHistory source, bool totals) =>
        NOverlayStack.Instance?.Push(new BattleHistory { Viewer = player, history = source, damage = totals });

    protected override void Build()
    {
        float width = Design.X, height = Design.Y;
        var panel = Add(Canvas, new Panel(), 0, 0, width, height);
        var box = HudStyle.Box(damage ? "160f1cf5" : "0e121afa", damage ? "c692bce6" : "61b8ebf2", 16);
        box.SetBorderWidthAll(2);
        panel.AddThemeStyleboxOverride("panel", box);
        Print(panel, damage ? "每张牌总伤害" : "出目历史", 20, 15, width - 40, 46, damage ? 28 : 30,
            damage ? "ffccf5" : "ffffff");
        summary = Print(panel, "", 20, 60, width - 40, 32, damage ? 17 : 19, damage ? "dec9df" : "b8d1e6");
        scroll = Add(panel, new ScrollContainer { FollowFocus = true }, 25, 99, width - 50, height - 243);
        scroll.MouseFilter = MouseFilterEnum.Stop;
        rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(rows);
        float y = height - 128;
        Button Nav(string text, float x, Action action)
        {
            var button = HudStyle.Action(text, action, damage ? new Color("ffccf5") : Colors.White);
            panel.AddChild(button);
            button.Position = new(x, y);
            button.Size = new(90, 42);
            if (damage)
                foreach (var state in new[] { "normal", "hover", "pressed" })
                    button.AddThemeStyleboxOverride(state, HudStyle.Box(state == "hover" ? "54324f" : "261b2b", "ab7ca4"));
            return button;
        }
        latest = Nav("最新页", 27, () => Render(0));
        previous = Nav("上一页", 127, () => Render(page - 1));
        counter = Print(panel, "", 227, y, width - 554, 42, 19, damage ? "ffccf5" : "b8d1e6");
        next = Nav("下一页", width - 317, () => Render(page + 1));
        earliest = Nav("最早页", width - 217, () => Render(Last));
        Nav("刷新", width - 117, () => Render(page));
        y = height - 70;
        close = Nav("关闭", width / 2 - 75, Close);
        close.Size = new(150, 48);
        if (!damage)
        {
            Nav("单卡总伤", 27, () => { Close(); Open(Viewer, history, true); });
            Nav("手册", width - 117, () => { Close(); ManualActions.Open(Viewer); });
        }
    }

    protected override void Refresh()
    {
        if (!damage && RewardCatalog.HideRoll(Viewer)) { Close(); return; }
        if (revision != history.Revision) Render(page, true);
    }

    protected override bool KeyPress(Key key)
    {
        if (key == Key.Pageup) Render(page - 1);
        else if (key == Key.Pagedown) Render(page + 1);
        else return false;
        return true;
    }

    private void Render(int index, bool preserve = false)
    {
        revision = history.Revision;
        page = Math.Clamp(index, 0, Last);
        summary.Text = damage ? $"本场共 {Count} 次打牌 · 包含 0 伤害记录 · 先显示最新记录" :
            $"本场战斗共 {Count} 次，按新到旧排列，每页 {Batch} 条";
        counter.Text = $"第 {page + 1} / {Last + 1} 页";
        latest.Disabled = previous.Disabled = page == 0;
        earliest.Disabled = next.Disabled = page == Last;
        foreach (Node child in rows.GetChildren()) { rows.RemoveChild(child); child.QueueFree(); }
        if (!preserve) scroll.ScrollVertical = 0;
        if (Count == 0) rows.AddChild(new Label { Text = damage ? "本场尚未打出卡牌" : "本场尚无掷骰记录",
            HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new(0, 72) });
        int offset = page * Batch;
        if (damage)
        {
            int sequence = Count - offset;
            foreach (var card in history.DamagePage(offset, Batch))
            {
                var row = Row(74);
                var title = Print(row, $"{sequence--}.  {card.Title}", 0, 0, 545, 74, 19, "fff1fa", HorizontalAlignment.Left);
                title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                title.MouseFilter = MouseFilterEnum.Pass;
                title.TooltipText = $"T{card.Turn}    {card.Title}";
                var group = Add(row, new Control(), 565, 0, 300, 74);
                BattleTotal.Set(BattleTotal.Display(group, true), card.Damage, 28);
            }
        }
        else foreach (var entry in history.Page(offset, Batch)) Roll(entry);
    }

    private Control Row(int height)
    {
        var row = new Control { CustomMinimumSize = new(Design.X - 76, height), MouseFilter = MouseFilterEnum.Pass };
        rows.AddChild(row);
        rows.AddChild(new HSeparator());
        return row;
    }

    private void Roll(PlayedCard entry)
    {
        var row = Row(64);
        string source = ThirtyOneOBinding.Models.TryGetValue(entry.Key, out var model)
            ? ModelDb.GetById<CardModel>(ModelDb.GetId(model)).Title
            : LocString.GetIfExists("cards", entry.Key + ".title")?.GetFormattedText() ?? entry.Key;
        var roll = entry.Roll;
        string[] ink = ["ffffff", "8cebA6", "66dbff", "eb8cff", "ffd147"];
        string modifiers = string.Join("\n", roll.Modifiers.Select(m =>
            $"{m.Source}  {m.Amount:+#;-#;0}{(m.Type == ModifierType.Percent ? "%" : "")}"));
        float x = 0;
        int remaining = roll.Pool.Count;
        foreach (var die in roll.Discarded.Append(roll.Best))
        {
            bool reject = --remaining > 0;
            int adjustment = die.Score - die.Raw;
            string change = adjustment == 0 ? "" : $" {(adjustment > 0 ? "+" : "-")} {Math.Abs(adjustment)} = {die.Score}";
            float width = Math.Max(174, (change.Length + die.Raw.ToString().Length) * 17);
            var label = new RichTextLabel { ScrollActive = false, HintUnderlined = false, Position = new(x, 12),
                Size = new(width, 42), MouseFilter = MouseFilterEnum.Pass };
            row.AddChild(label);
            label.AddThemeFontSizeOverride("normal_font_size", 26);
            label.AddThemeColorOverride("default_color", new Color(reject ? "8a8f99" : ink[(int)die.Grade]));
            label.PushParagraph(HorizontalAlignment.Center);
            if (reject) label.PushStrikethrough();
            label.PushHint($"触发来源  {source}\n大成功阈值  {roll.Threshold}");
            label.AddText(die.Raw.ToString());
            label.Pop();
            if (change.Length != 0)
            {
                label.PushHint(modifiers.Length > 0 ? modifiers : $"实际加成 {adjustment:+#;-#;0}");
                label.AddText(change);
                label.Pop();
            }
            if (reject) label.Pop();
            label.Pop();
            x += width + 14;
        }
        x = Math.Max(x, roll.Pool.Count > 1 ? 588 : 268);
        row.CustomMinimumSize = new(Math.Max(Design.X - 76, x + 405), 64);
        var name = Print(row, "来源：" + source, x, 0, row.CustomMinimumSize.X - x, 64, 21, align: HorizontalAlignment.Left);
        var amount = entry.Damage;
        name.MouseFilter = MouseFilterEnum.Pass;
        name.TooltipText = $"T{entry.Round}  {source}\n格挡 {amount.Block}    DP {amount.Dp}    HP {amount.Hp}    合计 {amount.Settled}";
    }
}
