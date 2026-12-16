using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
internal static class RestoreCardSkin
{
    [HarmonyPatch(typeof(NCard), "Reload"), HarmonyPrefix]
    private static void Reset(NCard __instance)
    {
        __instance.GetNodeOrNull<CombatPrice>("HbrgoPrice")?.Clear();
        __instance.GetNodeOrNull<CombatCardArt>("HbrgoCardArt")?.Restore();
        ThemedCard.Of(__instance)?.Undo();
    }

    [HarmonyPatch(typeof(NCard), nameof(NCard.OnFreedToPool)), HarmonyPrefix]
    private static void Clear(NCard __instance)
    {
        Reset(__instance);
        __instance.Body?.GetNodeOrNull<ProposalDecoration>("HbrgoProposal")?.Release();
    }

    [HarmonyPatch(typeof(NCard), "UpdateTypePlaqueSizeAndPosition"), HarmonyPostfix]
    private static void Layout(NCard __instance) => ThemedCard.Of(__instance)?.Plate();

    [HarmonyPatch(typeof(NCard), "UpdateTitleLabel"), HarmonyPostfix]
    private static void Title(NCard __instance) => ThemedCard.Of(__instance)?.Title();
}

// A pooled NCard can change between any two card pools. Undo custom geometry
// before the host populates the next model, including when leaving the mod.
public sealed partial class ThemedCard : Node
{
    private const string NodeKey = "HbrgoFrame";
    private readonly Stack<Action> restore = [];
    private NCard? host;
    private TextureRect? frame;
    private Texture2D? skin;
    private MegaLabel? title;
    private NinePatchRect? plaque;
    private Label? kind;
    private Polygon2D? background;
    private ColorRect? edge;
    private TextureRect? aura;
    private GardenCard? memory;
    private int degree, from;
    private double seconds;
    private bool active;

    internal static ThemedCard? Of(NCard card) => card.GetNodeOrNull<ThemedCard>(NodeKey);
    internal static void Set(NCard card)
    {
        if (card.Model is not { } model || model.GetType().Assembly != typeof(ThemedCard).Assembly ||
            model.Rarity == CardRarity.Ancient || !card.IsNodeReady()) return;
        var family = model switch
        {
            PhantomOption => FrameStyle.Phantom,
            GardenCard => FrameStyle.Garden,
            HotaruCard => FrameStyle.Hotaru,
            _ when model.IsMutable && model.Owner?.Character is HbrgoSaki30A => FrameStyle.Saki30A,
            _ when model.IsMutable && model.Owner?.Character is Hero31O => FrameStyle.Saki31O,
            PhantomCard => FrameStyle.Saki30A,
            _ => FrameStyle.Saki31O
        };
        var path = CardFrame.Path(family, model.Rarity.ToString());
        if (!ResourceLoader.Exists(path) || GD.Load<Texture2D>(path) is not { } frame) return;
        var node = Of(card);
        if (node == null) card.AddChild(node = new ThemedCard { Name = NodeKey });
        node.Setup(card, family, frame);
    }

    private static void Place(Control control, float l, float t, float r, float b)
    {
        control.OffsetLeft = l;
        control.OffsetTop = t;
        control.OffsetRight = r;
        control.OffsetBottom = b;
    }

    private void Save(Control item)
    {
        float left = item.OffsetLeft, top = item.OffsetTop, right = item.OffsetRight, bottom = item.OffsetBottom;
        restore.Push(() => Place(item, left, top, right, bottom));
    }

    internal void Undo()
    {
        SetProcess(false);
        active = false;
        if (host == null || host.Model != memory || !host.IsInsideTree()) memory = null;
        while (restore.TryPop(out var undo)) undo();
        aura?.Hide();
        background?.Hide();
        edge?.Hide();
    }

    private void Setup(NCard card, FrameStyle family, Texture2D skin)
    {
        Undo();
        if (card.GetNodeOrNull<TextureRect>("%Frame") is not { } border ||
            card.GetNodeOrNull<TextureRect>("%Portrait") is not { } portrait ||
            card.GetNodeOrNull<RichTextLabel>("%DescriptionLabel") is not { } description ||
            card.GetNodeOrNull<MegaLabel>("%TitleLabel") is not { } text ||
            card.GetNodeOrNull<NinePatchRect>("%TypePlaque") is not { } plate ||
            card.GetNodeOrNull<Label>("%TypeLabel") is not { } label) return;

        (host, title, plaque, kind) = (card, text, plate, label);
        foreach (Control part in new Control[] { text, portrait, description, plate, label }) Save(part);
        var oldFrame = border.Texture;
        var oldMaterial = border.Material;
        var oldStretch = portrait.StretchMode;
        var oldPattern = plate.Texture;
        var oldInk = plate.Material;
        var oldColor = description.GetThemeColor("default_color");
        var oldFont = label.GetThemeColor("font_color");
        restore.Push(() =>
        {
            border.Texture = oldFrame;
            border.Material = oldMaterial;
            portrait.StretchMode = oldStretch;
            plate.Texture = oldPattern;
            plate.Material = oldInk;
            description.AddThemeColorOverride("default_color", oldColor);
            label.AddThemeColorOverride("font_color", oldFont);
        });
        foreach (string name in new[] { "%TitleBanner", "%PortraitBorder" })
            if (card.GetNodeOrNull<TextureRect>(name) is { Visible: true } ornament)
            {
                ornament.Hide();
                restore.Push(ornament.Show);
            }
        this.skin = skin;
        frame = border;
        border.Texture = skin;
        border.Material = null;
        portrait.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        Place(portrait, -138, -154, 138, 56);
        Place(text, -88, -204, 124, -150);
        Place(description, -128, 62, 128, 184);
        description.AddThemeColorOverride("default_color", new Color("f2ebf7"));
        label.AddThemeColorOverride("font_color", Colors.White);
        if (family == FrameStyle.Phantom && card.GetNodeOrNull<Control>("%CardContainer") is { } parent &&
            ResourceLoader.Exists(CardFrame.Halo))
        {
            if (aura == null)
            {
                aura = new TextureRect { MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = GD.Load<Texture2D>(CardFrame.Halo), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize };
                parent.AddChild(aura);
                parent.MoveChild(aura, Math.Min(1, parent.GetChildCount() - 1));
                Place(aura, -174, -235, 174, 235);
            }
            aura.Show();
        }
        active = true;
        Plate();
        Title();
    }

    internal void Repaint()
    {
        if (!active || frame == null) return;
        frame.Texture = skin;
        frame.Material = null;
    }

    internal void Plate()
    {
        if (!active || plaque == null || kind == null || host?.Model == null) return;
        if (background == null)
        {
            background = new Polygon2D { Color = new Color("0a0614e0") };
            edge = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore, Size = new(2,30) };
            plaque.AddChild(background);
            plaque.AddChild(edge);
            plaque.MoveChild(background, 0);
        }
        float w = kind.GetThemeFont("font").GetStringSize(kind.Text, fontSize: kind.GetThemeFontSize("font_size")).X + 26;
        plaque.Texture = null;
        plaque.Material = null;
        Place(plaque, -136, 28, w - 136, 58);
        kind.OffsetLeft = 12 - w / 2;
        kind.OffsetRight = w / 2 - 12;
        background.Polygon = [Vector2.Zero, new(w,0), new(w-10,30), new(0,30)];
        background.Show();
        edge!.Color = new Color(host.Model.Type switch { CardType.Attack => "ff7a92", CardType.Power => "d39bff", _ => "6fc1ff" });
        edge.Show();
    }

    internal void Title()
    {
        if (!active || title == null || host?.Model is not GardenCard card || host.Visibility != ModelVisibility.Visible)
        {
            SetProcess(false);
            return;
        }
        int level = card.IsMutable ? card.CurrentUpgradeLevel : -1;
        if (memory != card || level != degree)
        {
            from = memory == card && level > degree ? degree : level;
            memory = card;
            degree = level;
            seconds = degree == from ? double.PositiveInfinity : 0;
        }
        string full = card.Title;
        string raw = card.TitleLocString.GetFormattedText();
        if (raw.Length == 0 || !full.StartsWith(raw, StringComparison.Ordinal)) raw = full;
        string visible = RunManager.Instance?.IsInProgress == true
            ? CardFrame.Reveal(card.Id.Entry, raw, degree, card.MaxUpgradeLevel, from, seconds) + full[raw.Length..]
            : full;
        string decorated = $"「{visible}」";
        if (title.Text != decorated) title.SetTextAutoSize(decorated);
        SetProcess(seconds < .77 + raw.Length * .14);
    }

    public override void _Process(double delta)
    {
        double tick = Math.Floor(seconds / .045);
        seconds += delta;
        if (Math.Floor(seconds / .045) > tick) Title();
    }
}
