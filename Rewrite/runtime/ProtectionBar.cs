using Godot;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HBRGOSakiMod.Runtime;

public partial class ProtectionBar : Control
{
    private NHealthBar? health;
    private Creature? subject;
    internal bool Bound => subject is { IsAlive: true };
    private Control? skinned;
    private Action<Control?>? sync;
    private GaugePool shield = null!;
    private readonly List<GaugePool> spareHp = [], spareDp = [];
    private Control reserves = null!;
    private TextureRect front = null!;
    private Label tag = null!, number = null!, enemyDp = null!, roll = null!, petLevel = null!;
    private Label destruction = null!;
    private GaugePool action = null!;
    private Label actionText = null!;
    private double remaining;

    internal void Bind(NHealthBar parent, Creature creature)
    {
        health = parent;
        subject = creature;
        remaining = 0;
        Visible = false;
        SetProcess(true);
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        front = GaugeSurface.Plate(this);
        shield = GaugePool.Add(this, true);
        tag = HudArt.Text(this, "", default, 18);
        number = HudArt.Text(this, "", default, 26);
        enemyDp = HudArt.Text(this, "", default, 12);
        GaugeSurface.Digits(tag, 18, "ffffff");
        GaugeSurface.Digits(number, 26, "ffffff");
        GaugeSurface.Digits(enemyDp, 12, "d45bd4");
        enemyDp.ClipText = true;
        destruction = HudArt.Text(this, "", default, 28, "f6e5e5", 2);
        destruction.AddThemeFontOverride("font", GD.Load<Font>("res://fonts/kreon_bold.ttf"));
        destruction.AddThemeColorOverride("font_outline_color", new Color("512939"));
        roll = HudArt.Text(this, "", default, 18);
        petLevel = HudArt.Text(this, "", default, 18);
        action = GaugePool.Add(this, false);
        action.SelfModulate = new Color("e53a3a");
        actionText = HudArt.Text(this, "", default, 18, "ffe9d9");
    }

    public override void _Process(double delta)
    {
        remaining -= delta;
        if (remaining > 0) return;
        remaining = .05;
        if (health?.HpBarContainer is not { } host || !IsInstanceValid(host) || !host.IsVisibleInTree() ||
            subject is not { IsAlive: true } actor || host.Size.X <= 0)
        {
            Visible = false;
            if (IsInstanceValid(reserves)) reserves.Hide();
            return;
        }
        if (host != skinned)
        {
            skinned = host;
            sync = GaugeSurface.Skin(health, actor);
            reserves = HudArt.Put(host, new Control { Name = "HbrHpReserveLayers" }, default);
            host.MoveChild(reserves, 0);
            spareHp.Clear();
        }
        reserves.Show();
        Visible = true;
        var view = StarterHost.Protection(actor) ?? default;
        var size = host.Size;
        float scale = size.Y / 16;
        bool player = actor.IsPlayer;
        int hpCount = Math.Clamp(actor.GetPower<NararaLayeredHpPower>()?.Amount ??
            (actor.Monster as WorldMonster)?.VisibleLives ?? 1, 1, 4);
        int dpCount = Math.Clamp(actor.GetPower<NararaLayeredDpPower>()?.Amount ?? 1, 0, 3);
        Vector2 shift = Offset(hpCount - 1, scale);
        Position = health.GetGlobalTransform().AffineInverse() * host.GlobalPosition;
        Size = size;
        for (int i = 0; i < Math.Max(spareHp.Count, hpCount - 1); i++)
        {
            if (i == spareHp.Count) spareHp.Add(GaugePool.Add(reserves, false));
            var layer = spareHp[i];
            layer.Visible = i < hpCount - 1;
            if (layer.Visible) layer.SetPool(Offset(i, scale) - shift, size, 1);
        }
        Vector2 dpSize = new(size.X * (player ? .48043972f : .5f), size.Y);
        Vector2 origin = new(player ? -.26f : .9f, (player ? -8.699f : -6.4f) * scale - shift.Y);
        Vector2 step = new(9, 10 * scale);
        shield.Visible = view.Visible && dpCount > 0;
        for (int i = 0; i < Math.Max(spareDp.Count, dpCount - 1); i++)
        {
            if (i == spareDp.Count)
            {
                var layer = GaugePool.Add(this, true);
                spareDp.Add(layer);
                MoveChild(layer, shield.GetIndex());
            }
            var reserve = spareDp[i];
            reserve.Visible = shield.Visible && i < dpCount - 1;
            if (reserve.Visible) reserve.SetPool(origin - i * step, dpSize, 1);
        }
        shield.SetPool(origin - (dpCount - 1) * step, dpSize, (float)view.Fill);
        var lower = hpCount > 1 ? spareHp[0] : host;
        var upper = dpCount > 1 ? spareDp[0] : shield;
        sync?.Invoke(hpCount == 1 && shield.Visible ? upper : null);
        if (hpCount > 1) GaugeSurface.Overlap(spareHp[0].Rim, shield.Visible ? upper : null);
        if (shield.Visible)
        {
            GaugeSurface.Overlap(upper.Rim, lower);
            if (upper != shield) GaugeSurface.Overlap(shield.Rim, null);
        }
        front.Visible = player && shield.Visible;
        tag.Visible = number.Visible = front.Visible && !actor.HpDisplay.IsInfinite();
        enemyDp.Visible = !player && shield.Visible;
        if (number.Visible) GaugeSurface.ReadValue(tag, number, actor.CurrentHp, view.Current, size.X);
        else if (enemyDp.Visible)
        {
            enemyDp.Text = $"{view.Current:0}/{view.Max:0}";
            int pixels = Math.Max(1, Mathf.RoundToInt(12 * scale));
            var font = enemyDp.GetThemeFont("font");
            while (pixels > 1 && font.GetStringSize(enemyDp.Text, fontSize: pixels).X > dpSize.X - 6) pixels--;
            if (enemyDp.GetThemeFontSize("font_size") != pixels)
                enemyDp.AddThemeFontSizeOverride("font_size", pixels);
            enemyDp.Size = dpSize;
            enemyDp.Position = shield.Position + (dpSize - enemyDp.Size) / 2;
        }
        float top = shield.Visible ? shield.Position.Y : -shift.Y;
        if (actor.IsEnemy && view.DestructionCaption is { } caption)
        {
            destruction.Text = caption;
            destruction.Size = new(size.X, 36);
            destruction.Position = new((size.X - destruction.Size.X) / 2, top - destruction.Size.Y - 3);
            destruction.Show();
        }
        else destruction.Hide();
        roll.Visible = false;
        if (actor.Player?.GetRelic<SoulOfAnchor>() is { } dice)
        {
            roll.Visible = true;
            string value = RewardCatalog.HideRoll(actor.Player) ? "？？？" : dice.LastRoll > 0 ? dice.LastRoll.ToString() : "—";
            roll.Text = "当前出目：" + value;
            roll.Position = new(0, -59);
            roll.Size = new(size.X, 26);
        }
        petLevel.Visible = action.Visible = actionText.Visible = actor.Monster is RedCrimson;
        if (actor.Monster is RedCrimson pet)
        {
            petLevel.Text = $"LV.{pet.Level}";
            petLevel.Position = new(0, top - 28);
            petLevel.Size = new(80, 25);
            action.SetPool(new(Math.Max(0, size.X - 104), -58), new(104, 14), pet.ActionGauge / 7f);
            actionText.Text = $"{pet.ActionGauge}/7";
            actionText.Size = new(104, 26);
            actionText.Position = action.Position - new Vector2(0, 6);
        }
    }

    private static Vector2 Offset(int index, float scale) => index switch
    {
        1 => new(8, 9.7f * scale), 2 => new(15, 19.8f * scale), 3 => new(22, 30.5f * scale),
        _ => default
    };

    internal bool ContainsGauge(Vector2 mouse)
    {
        if (!IsVisibleInTree()) return false;
        if (shield.Visible && shield.GetGlobalRect().HasPoint(mouse)) return true;
        return spareDp.Any(item => item.Visible && item.GetGlobalRect().HasPoint(mouse));
    }

    internal void Unbind()
    {
        Visible = false;
        if (IsInstanceValid(reserves)) reserves.Hide();
        sync?.Invoke(null);
        subject = null;
        health = null;
        SetProcess(false);
    }
}
