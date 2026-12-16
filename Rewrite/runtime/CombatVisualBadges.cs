using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Cards;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using STS2RitsuLib.Scaffolding.Cards.HandOutline;

namespace HBRGOSakiMod.Runtime;

public sealed partial class StarterHost
{
    internal static CostBadge? PreviewCost(CardModel card)
    {
        if (!card.IsMutable || card.HasBeenRemovedFromState || card.Pile?.Type != PileType.Hand ||
            card.Owner is not { Character: Hero31O, PlayerCombatState: { } resources } player ||
            !LocalContext.IsMe(player) || !Sessions.TryGetValue(player, out var host) ||
            !host.Active || host.board.Battle != card.CombatState) return null;
        bool replacing = host.fighter.MagicMode || host.fighter.Power(Card.MagicSwordUniversality) > 0;
        int cost = replacing && !card.EnergyCost.CostsX ? card.EnergyCost.GetWithModifiers(CostModifiers.All) : -1;
        return CostBadge.Read(host.fighter, resources.Energy, cost, card.Type == CardType.Attack,
            card is OverclockUpgradeHbrgoSaki);
    }
}

[HarmonyPatch]
internal static class CombatBadges
{
    internal static void Register()
    {
        var gold = new Color(1, .86f, .32f, .98f);
        ModCardHandOutlineRegistry.Register(typeof(CardModel),
            ModCardHandOutlineRules.Fixed(SupplementsEnergy, gold, 0, visibleWhenUnplayable: true));
    }

    private static bool SupplementsEnergy(CardModel card)
    {
        if (StarterHost.PreviewCost(card) is not { Enough: true, Hearts: > 0 }) return false;
        return card.CanPlay(out var reason, out _) || (reason & ~UnplayableReason.EnergyCostTooHigh) == 0;
    }


    [HarmonyPatch(typeof(NCard), "UpdateEnergyCostVisuals"), HarmonyPostfix]
    private static void Energy(NCard __instance, PileType __0)
    {
        var old = __instance.GetNodeOrNull<CombatPrice>("HbrgoPrice");
        if (__0 != PileType.Hand || __instance.Visibility != ModelVisibility.Visible ||
            __instance.Model is not { } card || StarterHost.PreviewCost(card) is not { } price)
        {
            old?.Clear();
            return;
        }
        if (old == null) __instance.AddChild(old = new CombatPrice { Name = "HbrgoPrice" });
        old.Bind(__instance, card, price);
    }

    [HarmonyPatch(typeof(NCard), "UpdateStarCostVisuals"), HarmonyPostfix]
    private static void Stars(NCard __instance) => __instance.GetNodeOrNull<CombatPrice>("HbrgoPrice")?.Layout();
}

/// <summary>The same pooled NCard can be a hand card and later a library preview.
/// Never mutate the native star icon or carry the discounted price across models.</summary>
public sealed partial class CombatPrice : Node
{
    private NCard? host;
    private CardModel? model;
    private TextureRect? star, token;
    private Label? count, chase;
    private MegaLabel? energy;
    private double delay;
    private CostBadge last;

    internal void Clear()
    {
        host = null;
        model = null;
        chase?.Hide();
        token?.Hide();
        SetProcess(false);
    }

    internal void Bind(NCard view, CardModel card, CostBadge quote)
    {
        host = view;
        model = card;
        energy ??= view.GetNodeOrNull<MegaLabel>("%EnergyLabel");
        star ??= view.GetNodeOrNull<TextureRect>("%StarIcon");
        delay = .08;
        SetProcess(true);
        ShowQuote(quote);
    }

    public override void _Process(double delta)
    {
        if ((delay -= delta) > 0) return;
        delay = .08;
        if (model == null || host?.Model != model || host.DisplayingPile != PileType.Hand ||
            host.Visibility != ModelVisibility.Visible)
        {
            Clear();
            return;
        }
        if (!host.IsVisibleInTree()) return;
        if (StarterHost.PreviewCost(model) is not { } current)
        {
            if (last.Hearts > 0 && !model.HasBeenRemovedFromState && !model.EnergyCost.CostsX)
                energy?.SetTextAutoSize(model.EnergyCost.GetWithModifiers(CostModifiers.All).ToString());
            Clear();
        }
        else if (last != current) ShowQuote(current);
    }

    private static Label NewLabel(int size, Color color)
    {
        var label = new Label { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        HudStyle.Text(label, size, color);
        label.AddThemeColorOverride("font_outline_color", new Color("271b39"));
        label.AddThemeConstantOverride("outline_size", 6);
        return label;
    }

    private void ShowQuote(CostBadge price)
    {
        if (chase == null && price.Chase && host?.GetNodeOrNull<Control>("%TypePlaque") is { } type)
        {
            chase = NewLabel(22, new Color("f8d36a"));
            chase.Text = HudStyle.Tr("追击", "Chase");
            type.GetParent().AddChild(chase);
            chase.HorizontalAlignment = HorizontalAlignment.Right;
            chase.SetAnchorsPreset(Control.LayoutPreset.Center);
            chase.OffsetTop = 28;
            chase.OffsetBottom = 58;
            chase.OffsetLeft = 62;
            chase.OffsetRight = 136;
        }
        if (chase != null) chase.Visible = price.Chase;
        if (price.Hearts > 0 && star != null && energy != null && ResourceLoader.Exists(CostBadge.Icon))
        {
            if (token == null)
            {
                token = new TextureRect { MouseFilter = Control.MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Texture = GD.Load<Texture2D>(CostBadge.Icon) };
                star.GetParent().AddChild(token);
                count = NewLabel(38, Colors.White);
                token.AddChild(count);
                count.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            }
            energy.SetTextAutoSize(price.Energy.ToString());
            token.SelfModulate = price.Enough ? Colors.White : new Color("ff8888");
            count!.Text = price.Hearts.ToString();
            count.AddThemeColorOverride("font_color", price.Enough ? new Color("fff4d5") : new Color("ff7777"));
            token.Show();
            Layout();
        }
        else
        {
            if (token?.Visible == true && model is { EnergyCost.CostsX: false })
                energy?.SetTextAutoSize(model.EnergyCost.GetWithModifiers(CostModifiers.All).ToString());
            token?.Hide();
        }
        last = price;
    }

    internal void Layout()
    {
        if (token is not { Visible: true } || star == null) return;
        token.Size = star.Size;
        token.Position = star.Position + Vector2.Down * (star.Visible ? .78f * star.Size.Y : 0);
    }
}
