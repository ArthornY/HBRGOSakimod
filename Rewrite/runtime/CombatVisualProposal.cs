using Godot;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace HBRGOSakiMod.Runtime;

internal static partial class GardenContent
{
    internal static int Reaction(GardenCard card) =>
        card.Owner is { } owner && owner.Creature.CombatState is { } board &&
        Battles.TryGetValue(board, out var players) && players.TryGetValue(owner, out var battle)
            ? battle.Reactions.GetValueOrDefault(card) : 0;
}

/// <summary>Only cards with an active proposal allocate graphics. An idle observer
/// also runs in the hand so a newly chosen card need not leave its pile to update.</summary>
public sealed partial class ProposalDecoration : Control
{
    private NCard? host;
    private GardenCard? memory;
    private ProposalSeal shown;
    private float elapsed, entered, revival = Revival.End;
    private double refresh;
    private BackBufferCopy? copy;
    private TextureRect glow = null!, grey = null!, rim = null!, charred = null!, flash = null!, stamp = null!, spirit = null!;
    private TextureRect[] marks = [], motes = [];
    private Label tag = null!, result = null!;
    private static Shader? shader;
    private const string Greyscale = """
        shader_type canvas_item;
        uniform sampler2D backdrop : hint_screen_texture, repeat_disable, filter_linear;
        void fragment() {
            vec3 sample_rgb = texture(backdrop, SCREEN_UV).rgb;
            float light = dot(sample_rgb, vec3(0.2126, 0.7152, 0.0722));
            COLOR.rgb = vec3(light) * vec3(0.80, 0.77, 0.83);
        }
        """;

    internal static void Bind(NCard view)
    {
        if (view.Body is not { } body) return;
        var observer = body.GetNodeOrNull<ProposalDecoration>("HbrgoProposal");
        if (view.Model is not GardenCard { IsMutable: true, HasBeenRemovedFromState: false } card ||
            view.Visibility != ModelVisibility.Visible || card.LastingPlays <= 0 && card.Owner?.Creature.CombatState == null)
        {
            observer?.Release();
            return;
        }
        if (observer == null)
            body.AddChild(observer = new ProposalDecoration { Name = "HbrgoProposal", MouseFilter = MouseFilterEnum.Ignore });
        if (observer.memory != card) observer.Release();
        observer.host = view;
        observer.memory = card;
        observer.SetProcess(true);
        observer.Sync();
    }

    internal void Stage(ProposalClock cue, bool discharge)
    {
        SetProcess(false);
        if (copy == null) return;
        Visible = cue.Burned;
        if (!Visible) return;
        float lift = cue.Ramp(cue.Soul, .6f);
        spirit.Position = new Vector2(0, -217 - 95 * (1 - MathF.Pow(1-lift, 3))) - spirit.PivotOffset;
        Tint(spirit, cue.Ramp(cue.Soul, .25f));
        stamp.Scale = Vector2.One * (1 + 1.1f * MathF.Pow(1 - cue.Ramp(cue.Stamp, .16f), 3));
        Tint(stamp, cue.Ramp(cue.Stamp, .06f));
        if (discharge) tag.Text = HudStyle.Tr("放电！", "Discharge!");
        Tint(tag, cue.Ramp(cue.Stamp + .25f, .15f));
    }

    internal void Release()
    {
        SetProcess(false);
        host = null;
        memory = null;
        shown = default;
        revival = Revival.End;
        entered = elapsed = 0;
        Hide();
        glow?.Hide();
    }

    private static Texture2D? Texture(string key)
    {
        var path = ProposalSeal.Picture(key);
        return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
    }

    private TextureRect Picture(string key, Vector2 size, bool behind = false)
    {
        var image = new TextureRect { Texture = Texture(key), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Size = size, PivotOffset = size / 2, Position = -size / 2, ShowBehindParent = behind,
            MouseFilter = MouseFilterEnum.Ignore };
        (behind ? GetParent() : this).AddChild(image);
        return image;
    }

    private Label Banner(float y, int size)
    {
        var label = new Label { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(label);
        HudStyle.Text(label, size);
        label.AddThemeConstantOverride("outline_size", 4);
        label.AddThemeColorOverride("font_outline_color", new Color("1c122a"));
        label.Size = new(214, 32);
        label.Position = new(-107, y - 16);
        return label;
    }

    private void CreateArt()
    {
        Vector2 sheet = new(370, 492);
        glow = Picture("glow", sheet * 1.04f, true);
        copy = new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Rect, Rect = new(-200, -262, 400, 524) };
        AddChild(copy);
        grey = Picture("mask", sheet);
        shader ??= new Shader { Code = Greyscale };
        grey.Material = new ShaderMaterial { Shader = shader };
        charred = Picture("scorch", sheet);
        stamp = Picture("stamp", new(208, 208));
        stamp.RotationDegrees = 14;
        stamp.Position += new Vector2(0, -35);
        spirit = Picture("soul", new(142.5f, 178.1f));
        flash = Picture("mask", sheet);
        rim = Picture("rim", sheet);
        marks = [Picture("heart", new(27, 27)), Picture("heart", new(27, 27))];
        motes = Enumerable.Range(0, 3).Select(_ => Picture("heart", new(20, 20))).ToArray();
        tag = Banner(187, 17);
        result = Banner(-251, 31);
        result.Text = HudStyle.Tr("吐槽！回魂了", "Retort! Revived");
    }

    private void Sync()
    {
        if (memory == null || host?.Model != memory || host.Visibility != ModelVisibility.Visible ||
            memory.HasBeenRemovedFromState)
        {
            Release();
            return;
        }
        bool inBattle = memory.Owner?.Creature.CombatState != null;
        var next = ProposalSeal.Read(inBattle ? memory.ProposalStage : 0, memory.LastingPlays, memory.Actor == Member.Miya);
        if (shown == next) return;
        if (shown.Revives(next)) revival = 0;
        if (next.Sealed) revival = Revival.End;
        if (next.Hearts > shown.Hearts) entered = elapsed;
        shown = next;
        if (next != default && copy == null) CreateArt();
        if (next.Sealed)
        {
            spirit.Texture = Texture(GardenContent.Reaction(memory) == 3 ? "soul_pink" : "soul");
            tag.Text = next.WholeBattle ? HudStyle.Tr("本场无效", "Nullified this battle") :
                HudStyle.Tr("下次打出无效", "Next play nullified");
            tag.AddThemeStyleboxOverride("normal", HudStyle.Box(next.WholeBattle ? "572066eb" : "702a38eb", "dc99aa", 12));
        }
        Render();
    }

    public override void _Process(double delta)
    {
        if (host?.IsVisibleInTree() != true) return;
        if ((refresh -= delta) <= 0)
        {
            refresh = .08;
            Sync();
        }
        if (shown == default && revival >= Revival.End) return;
        elapsed += (float)delta;
        if (revival < Revival.End) revival += (float)delta;
        Render();
    }

    private static void Tint(CanvasItem item, float alpha)
    {
        item.Visible = alpha > 0;
        item.Modulate = new Color(1, 1, 1, Math.Clamp(alpha, 0, 1));
    }

    private void Render()
    {
        if (copy == null) return;
        Visible = shown != default || revival < Revival.End;
        if (!Visible)
        {
            glow.Hide();
            return;
        }
        var frame = shown.Sealed ? Revival.At(0) : Revival.At(revival);
        copy.Visible = frame.Grey > 0;
        Tint(grey, frame.Grey);
        Tint(charred, frame.Grey);
        Tint(flash, frame.Flash);
        Tint(stamp, frame.Stamp);
        stamp.Scale = Vector2.One * (1.25f - .25f * frame.Stamp);
        spirit.Position = new Vector2(0, -217 - frame.Rise * 85 + 3 * MathF.Sin(elapsed * 5)) - spirit.PivotOffset;
        spirit.RotationDegrees = 6 * MathF.Cos(elapsed * 3);
        Tint(spirit, frame.Spirit);
        tag.Visible = shown.Sealed;
        Tint(result, frame.Tag);
        result.PivotOffset = result.Size / 2;
        result.Position = new Vector2(0, -251) - result.PivotOffset;
        result.Scale = Vector2.One * (1.4f - .4f * frame.Tag);
        float intensity = shown.Hearts > 0 ? Math.Clamp((elapsed - entered) * 2, 0, 1) : 0;
        Tint(glow, intensity * (.85f + .15f * MathF.Sin(elapsed * 2.5f)) * (shown.Hearts > 1 ? 1 : .75f));
        Tint(rim, intensity * (shown.Hearts > 1 ? 1 : .8f));
        for (int i = 0; i < marks.Length; i++)
        {
            var icon = marks[i];
            icon.Visible = i < shown.Hearts;
            if (!icon.Visible) continue;
            float t = Math.Clamp((intensity - .3f - .15f * i) * 2, 0, 1) - 1;
            icon.Position = new Vector2(-138 + 20 * i, -141 - 4 * i) - icon.PivotOffset;
            icon.Scale = Vector2.One * (1 + t * t * (2.4f + 3.4f * t));
        }
        for (int i = 0; i < motes.Length; i++)
        {
            var mote = motes[i];
            float t = (elapsed * .6f + i / 3f) % 1;
            mote.Position = new Vector2(90 * (i - 1), -221 - 80 * t) - mote.PivotOffset;
            Tint(mote, (1 - t) * intensity * .8f);
        }
    }
}
