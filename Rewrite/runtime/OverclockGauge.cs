using Godot;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using static HBRGOSakiMod.Runtime.BattleArt;

namespace HBRGOSakiMod.Runtime;

internal sealed class BattleBudget
{
    private readonly Texture2D full = Image(OverclockGauge.Directory + "IconOverDriveToken");
    private readonly Texture2D empty = Image(OverclockGauge.Directory + "IconOverDriveTokenEmpty");
    private readonly TextureRect[] cells = new TextureRect[9];
    private int shown = -1;
    internal BattleBudget(Control parent, float x, float y)
    {
        for (int i = 0; i < cells.Length; i++)
            cells[i] = Add(parent, new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize },
                x + i * 27, y, 23.4f, 23.4f);
    }

    internal void Show(int remaining)
    {
        if (shown == remaining) return;
        shown = remaining;
        for (int i = 0; i < cells.Length; i++) cells[i].Texture = i < remaining ? full : empty;
    }
}

public sealed partial class OverclockGauge : BattleTile
{
    internal const string Directory = "overclock/original/";
    private sealed record Layer(Control Clip, TextureRect Fill, TextureRect Face, Texture2D Normal, Texture2D Active,
        TextureRect Digit, TextureRect Mark, TextureRect Burst);

    private readonly Layer[] layers = new Layer[3];
    private BattleBudget budget = null!;
    private Label amount = null!;
    private ShaderMaterial flash = null!, grey = null!;
    private OverclockAura aura = null!;
    private Player? local, owner;
    private int unit, before, active, burst;
    private float time, charge, target, burstAge;
    private bool ready;

    public override void _Ready()
    {
        Setup(-430, 236, 380, 102);
        var design = Add(this, new Control { Scale = Vector2.One * .53f }, 7, 0, 690.6f, 192);
        NinePatchRect Bar(string part) => Add(design, new NinePatchRect
        {
            Texture = Image(Directory + "GaugeOverdrive" + part), PatchMarginLeft = 20, PatchMarginRight = 20
        }, 29.93f, 78, 530, 36);
        Bar("Base");
        var mask = Bar("Base");
        mask.ClipChildren = ClipChildrenMode.Only;
        Bar("Frame");
        Picture(design, Directory + "FrameOverdriveGaugeL", 0, 67.4f, 60, 60);
        Picture(design, Directory + "FrameOverdriveGaugeR", 466.3f, 12, 212, 168);
        flash = new() { Shader = GD.Load<Shader>(Root + Directory + "od_fill_flash.gdshader") };
        grey = Grey();
        Vector2[] anchors = [new(583.4f, 54.5f), new(558.6f, 97), new(606.6f, 97)];
        for (int index = 0; index < layers.Length; index++)
        {
            int level = index + 1;
            var clip = Add(mask, new Control { ClipContents = true }, 5, 0, 520, 36);
            var fill = Picture(clip, Directory + "GaugeOverdrive" + level, 0, 0, 520, 36);
            fill.Material = flash;
            var face = Picture(design, Directory + $"ButtonOverdrive{level}Default", 498.6f, 0, 192, 192);
            var ring = Picture(design, Directory + "EffectOverdrive" + level, 498.6f, 0, 192, 192);
            ring.Visible = false;
            var at = anchors[index];
            layers[index] = new(clip, fill, face, face.Texture, Image(Directory + $"ButtonOverdrive{level}Active"),
                Picture(design, Directory + "NumberOverdrive" + level, 565, 66.2f, 56, 60),
                Picture(design, Directory + "MarkerOverdrive" + level, at.X, at.Y, 24, 24), ring);
        }
        aura = Add(design, new OverclockAura(), 594.6f, 96, 0, 0);
        budget = new(design, 29.93f, 43);
        amount = Print(this, "", 46, 66, 245, 24, 16, "F9EFFFD8");
    }

    internal void Refresh(Player player, Player? source)
    {
        bool fresh = source != owner || local != player;
        owner = source;
        local = player;
        if (source?.GetRelic<Overclock>() is not { } clock || clock.Drive.Unit < 1)
        {
            unit = 0;
            Visible = false;
            return;
        }
        var meter = clock.Drive;
        unit = meter.Unit;
        Visible = true;
        target = (float)meter.Charge;
        if (fresh)
        {
            charge = target;
            burst = 0;
            aura.Reset();
        }
        else if (active == 0 && meter.Active > 0)
        {
            aura.Activate();
            burst = 0;
        }
        else if (meter.Level > before)
        {
            burst = meter.Level;
            burstAge = 0;
        }
        before = meter.Level;
        active = meter.Active;
        int selected = active > 0 ? active : before;
        ready = selected > 0 && DriveHost.CanStart(source, selected);
        budget.Show(clock.Budget.Remaining);
        for (int i = 0; i < layers.Length; ++i)
        {
            var part = layers[i];
            part.Face.Visible = part.Digit.Visible = part.Mark.Visible = i + 1 == selected;
            if (!part.Face.Visible) continue;
            part.Face.Texture = active > 0 ? part.Active : part.Normal;
            part.Face.Material = part.Digit.Material = part.Mark.Material = active > 0 || ready ? null : grey;
        }
        amount.Text = $"{(int)(meter.Charge % unit)} / {unit}";
        amount.Visible = Hover && BattleControls.Free;
        Tip(unit.ToString(), () =>
        {
            var text = new LocString("relics", "OVERCLOCK.gaugeDescription");
            text.Add("chargePerLevel", unit);
            text.Add("energyPrefix", source.Character.CardPool.EnergyColorName);
            return new HoverTip(new LocString("relics", "OVERCLOCK.title"), text);
        });
    }

    protected override void Click(bool secondary)
    {
        if (local != null && owner != null && BattleControls.Free) OverclockMenu.Open(local, owner);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || unit <= 0) return;
        float step = (float)delta;
        time = (time + step) % .75f;
        burstAge += step;
        if (burstAge >= .5f) burst = 0;
        charge = Mathf.MoveToward(charge, target, step * Math.Max(90, Math.Abs(target - charge) * 6.5f));
        flash.SetShaderParameter("flash_amount", .5f * Mathf.SmoothStep(0, 1, Math.Min(time * 4, 1.5f - time * 2)));
        for (int i = 0; i < layers.Length; ++i)
        {
            var item = layers[i];
            // The visible area grows from the emblem to the left. Never
            // stretch the filled texture as its clipping boundary moves.
            float width = Math.Clamp(charge / unit - i, 0, 1) * 520;
            item.Clip.Position = new(525 - width, 0);
            item.Clip.Size = new(width, 36);
            item.Fill.Position = new(width - 520, 0);
            item.Clip.Visible = width > 0;
            float opacity = burst == i + 1 ? Math.Max(0, 1 - Math.Abs(12 * burstAge - 5)) : 0;
            item.Mark.Scale = Vector2.One * (1 + opacity);
            item.Burst.Visible = opacity > 0;
            if (opacity <= 0) continue;
            item.Burst.Modulate = new(1, 1, 1, opacity);
            item.Burst.Scale = Vector2.One * (1 + 2 * Math.Max(0, burstAge * 12 - 5));
        }
        aura.Update(step, ready && BattleControls.Free, Pushed);
    }
}

// Deterministic time samples keep the motion independent of the frame rate
// without introducing random calls into the game's combat stream.
public sealed partial class OverclockAura : Control
{
    private Texture2D circles = null!, sparks = null!, flash = null!;
    private float waiting = -1, pressing = -1, firing = -1;
    private readonly Gradient ramp = new()
    {
        Offsets = [0, .112f, .265f, .497f, 1],
        Colors = [new("8787003c"), new("31cc787f"), new("70b3ffff"), new("a472ffb0"), new("4d0a0f00")]
    };

    public override void _Ready()
    {
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        circles = Image(OverclockGauge.Directory + "particleAuraCircle");
        sparks = Image(OverclockGauge.Directory + "infoeffectParticle");
        flash = Image(OverclockGauge.Directory + "flasheffect");
    }

    internal void Reset() { waiting = pressing = firing = -1; QueueRedraw(); }
    internal void Activate() { Reset(); firing = 0; }
    internal void Update(float step, bool available, bool down)
    {
        bool clear = waiting >= 0 || pressing >= 0 || firing >= 0;
        if (firing >= 0 && (firing += step) > 1.25f) firing = -1;
        waiting = available && !down && firing < 0 ? Math.Max(0, waiting) + step : -1;
        pressing = down && firing < 0 ? Math.Max(0, pressing) + step : -1;
        if (clear || waiting >= 0 || pressing >= 0) QueueRedraw();
    }

    public override void _Draw()
    {
        void Ring(float phase, float size, bool shine = false, bool expand = false)
        {
            if (phase is < 0 or >= 1) return;
            var extent = Vector2.One * size * (expand ? 1 - Mathf.Pow(Math.Max(0, 1 - phase * 4), 2) : 1 - phase * phase);
            DrawTextureRect(shine ? flash : circles, new Rect2(-extent / 2, extent), false, ramp.Sample(phase));
        }
        if (waiting >= 0)
        {
            Ring(waiting % 1 / .6f, 140);
            if (waiting >= .35f) Ring((waiting - .35f) % 1 / .6f, 140);
            Spray(waiting, 30, 1.5f, waiting);
        }
        if (pressing >= 0)
        {
            Ring(pressing / .35f, 350);
            Spray(pressing, 150, .25f, .2f);
        }
        if (firing >= 0)
        {
            Ring(firing, 500, expand: true);
            Ring(firing * 2, 400, shine: true);
            Spray(firing, 150, 1, .25f);
        }
    }

    private void Spray(float age, int rate, float life, float end)
    {
        for (int n = Math.Max(1, (int)((age - life) * rate) + 1); n <= Math.Min(age, end) * rate; n++)
        {
            float t = (age - (float)n / rate) / life;
            float angle = n * 2.39996f + Mathf.Sin(n * 4.32f);
            float seed = .5f + .5f * Mathf.Sin(n * 76.127f);
            float speed = Mathf.Pow(1 - t, 5);
            float radius = firing >= 0 ? seed * (100 + 290 * (1 - speed)) :
                pressing >= 0 ? (110 + 40 * seed) * (1 - t) : 38 + seed * 12 + t * 46;
            float length = firing >= 0 ? 20 + 1500 * seed * speed : pressing >= 0 ? 195 - 175 * t * t : 30 * t;
            float width = waiting >= 0 ? 10 * t : 10;
            DrawSetTransform(Vector2.FromAngle(angle) * radius, angle);
            DrawTextureRect(sparks, new Rect2(-length / 2, -width / 2, length, width), false, ramp.Sample(t));
        }
        DrawSetTransform(Vector2.Zero);
    }
}
