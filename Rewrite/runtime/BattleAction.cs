using Godot;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib.Interactions.RightClick;
using static HBRGOSakiMod.Runtime.BattleArt;

namespace HBRGOSakiMod.Runtime;

public sealed partial class BattleAction : BattleTile
{
    internal bool Cavalry { get; init; }
    protected override bool Movable => false;
    private Label amount = null!, uses = null!;
    private TextureRect art = null!;
    private Texture2D[] states = [];
    private ShaderMaterial? grey;
    private Player? player;
    private bool open, ready;
    private float age, pulse;

    public override void _Ready()
    {
        if (Cavalry)
        {
            Setup(326, -300, 110, 142);
            PivotOffset = new(55, 55);
            const string path = "thirty_one_c/";
            states = [Image(path + "machina_button_disabled"), Image(path + "machina_button_active"),
                Image(path + "machina_button_small")];
            art = Add(this, new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize }, 0, 0, 110, 110);
            uses = Print(this, "", 70, 78, 34, 30, 24, "FFF0BF", outline: 5);
            Picture(this, path + "yamawaki_servant_icon", 24, 114, 26, 26);
            amount = Print(this, "", 54, 114, 38, 28, 21, outline: 4);
        }
        else
        {
            Setup(212, -300, 96, 128);
            PivotOffset = new(48, 48);
            var mask = Picture(this, "hbr_phantom_roster/dimensionEnemyBg", 0, 0, 96, 96);
            mask.ClipChildren = ClipChildrenMode.Only;
            art = Picture(mask, "res://images/powers/magic_sword_mode_power", 0, 0, 96, 96);
            grey = Grey();
            var badge = Add(this, new Panel(), 0, 100, 96, 28);
            badge.AddThemeStyleboxOverride("panel", HudStyle.Box("180e21e8", "f8d36a73", 14));
            Picture(badge, "res://images/powers/swordheart_power", 4, 2, 24, 24);
            amount = Print(badge, "", 26, 0, 68, 28, 20, "F8D36A", outline: 4);
        }
    }

    private static ModRightClickContext Request(Player owner, Garden31C relic) =>
        new(owner, relic, new(false, "HbrMachina", ModRightClickSource.Relic, null));

    internal void Refresh(Player owner, CombatReadout readout)
    {
        player = owner;
        if (Cavalry)
        {
            var bond = owner.GetRelic<Garden31C>();
            int servants = bond?.DisplayAmount ?? 0;
            Visible = bond != null && servants >= 2 && bond.Available;
            if (!Visible || bond == null) return;
            ready = bond.CanHandleRightClickLocal(Request(owner, bond));
            int left = Math.Max(0, Math.Min(2, servants / 2) - GardenContent.State(owner).Charges);
            amount.Text = servants.ToString();
            uses.Text = left.ToString();
            Tip($"{servants}/{left}", () =>
            {
                var text = new LocString("relics", "THIRTY_ONE_C_COLLECTION.description");
                bond.Populate(text);
                return new HoverTip(Literal("title", "魔界骑兵启动！"), text);
            });
        }
        else
        {
            Visible = readout.Maximum > 0;
            if (!Visible) return;
            open = readout.Sword;
            ready = StarterHost.MaySwitch(owner, new(!open));
            amount.Text = $"{readout.Hearts}/{readout.Maximum}";
            art.Material = open || ready ? null : grey;
            art.Modulate = open || ready ? Colors.White : new(.78f, .78f, .78f, .9f);
            Tip($"{open}/{ready}/{amount.Text}/{readout.Spent}", () =>
            {
                var text = new LocString("powers", "MAGIC_SWORD_MODE_POWER.description");
                text.Add("hbrgoSakiEnergyPrefix", owner.Character.CardPool.EnergyColorName);
                var info = open ? $"已消耗 {readout.Spent} 层剑心。再次点击收招，打出魔剑幸运七并结束本回合。"
                    : text.GetFormattedText() + (readout.Hearts == 0 ? "\n至少需要 1 层剑心。" : "");
                return new HoverTip(Literal("title", "魔剑"), Literal("text", $"{info}\n剑心 {amount.Text}，跨战斗保留。"));
            });
        }
        Highlight();
    }

    protected override void Highlight()
    {
        if (Cavalry && art != null) art.Texture = states[ready ? Hover ? 2 : 1 : 0];
        QueueRedraw();
    }

    protected override void Click(bool secondary)
    {
        if (player == null || secondary || !ready) return;
        // Dispatch through RitsuLib's synced relic request, so HUD and relic
        // clicks consume the same charge and share the execution-time checks.
        bool accepted = Cavalry ? player.GetRelic<Garden31C>() is { } bond &&
            ModRightClickRegistry.TryDispatch(Request(player, bond)) : BattleControls.RequestSword(player, !open);
        if (accepted) pulse = .12f;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        age += (float)delta;
        pulse -= (float)delta;
        Scale = Vector2.One * (Pushed || pulse > 0 ? .94f : Hover && ready ? 1.04f : 1f);
        if (!Cavalry) QueueRedraw();
    }

    public override void _Draw()
    {
        if (Cavalry)
        {
            if (HasFocus()) DrawRect(new Rect2(-4, -4, 118, 118), new("fff0bf"), false, 2);
            return;
        }
        float wave = .5f - .5f * Mathf.Cos(age * Mathf.Tau / (open ? 1.1f : 2.2f));
        Color ring = new(open ? "D9343A" : ready ? "C9A8FF" : "786f86");
        var center = PivotOffset;
        if (open || ready)
            for (int i = 0; i < (open ? 3 : 4); i++)
                DrawCircle(center, (open ? 54 : 52) + i * 5, new Color(ring, (.12f + .2f * wave) / (1 + i)));
        DrawArc(center, open ? 50.5f : 49, 0, Mathf.Tau, 64, new Color(ring, !open && ready ? .55f + .35f * wave : 1), open ? 5 : 2.5f, true);
        if (HasFocus()) DrawArc(center, 58, 0, Mathf.Tau, 64, new("fff0bf"), 2, true);
    }
}
