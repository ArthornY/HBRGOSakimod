using Godot;
using HarmonyLib;
using HBRGOSakiMod.Fate;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Rooms;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Initialize))]
internal static class AddManualShelf
{
    private static void Postfix(NMerchantInventory __instance)
    {
        if (__instance is NFakeMerchantInventory || __instance.Inventory?.Player is not { } buyer ||
            !LocalContext.IsMe(buyer) || ManualActions.Find(buyer) == null ||
            __instance.GetNodeOrNull<Control>("%SlotsContainer") is not { } rug ||
            rug.GetNodeOrNull("ManualShelf") != null) return;
        rug.AddChild(new ManualShelf
        {
            Name = "ManualShelf", Buyer = buyer, Shop = __instance,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }
}

/// <summary>Shop buttons occupy the free space to the right of the ordinary shop inventory.
/// All purchases use the same validation and game action as the manual's shop page.</summary>
public partial class ManualShelf : Control
{
    internal Player Buyer = null!;
    internal NMerchantInventory Shop = null!;
    private double elapsed;
    private (string Room, string Stock, int Gold, bool Editable)? stamp;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Shop.IsOpen || !IsVisibleInTree() || (elapsed -= delta) > 0) return;
        elapsed = .2;
        Refresh();
    }

    private void Refresh()
    {
        if (Buyer.RunState.CurrentRoom is not MerchantRoom || HostSession.CurrentRoom(Buyer) is not { } room ||
            ManualActions.Find(Buyer) is not { } manual)
        {
            if (stamp.HasValue) ManualStyle.Clear(this);
            stamp = null;
            return;
        }
        bool editable = ManualActions.Writable(Buyer) && !ManualActions.Waiting(Buyer);
        var state = (room.Identifier, manual.HbrFateDiceData, Buyer.Gold, editable);
        if (stamp == state) return;
        stamp = state;
        ManualStyle.Clear(this);
        var stock = room.Stock(manual.Fate);
        for (int i = 0; i < stock.Length; i++)
        {
            var offer = stock[i];
            var entry = offer.Id.Info();
            var request = new FateRequest(FateOperation.Buy, offer.Id, ShopKey: room.Identifier);
            bool available = editable && !offer.Sold && Buyer.Gold >= offer.Price;
            if (offer.Sold) continue;
            var button = ManualArt.Target(this,"Offer"+i,1498,634+180*(i-(stock.Length-1)*.5f),100,130,() =>
            {
                if (Shop.IsOpen && ManualActions.Change(Buyer,request)) Refresh();
            },!available);
            button.TooltipText = $"{entry.Name} · {entry.Badge.Label}\n{entry.Effect}";
            button.PivotOffset = new(50,46);
            ManualFragmentArt.Token(button,92,offer.Id).Position = new(4,0);
            ManualArt.Art(button,ManualFragmentArt.Currency,4,96,34,34);
            var price = ManualArt.Caption(button,offer.Price.ToString(),25,
                Buyer.Gold >= offer.Price ? new("fff3cb") : new("fa7760"),38,96,62,34,outline:true);
            const string font = "res://themes/kreon_bold_glyph_space_two.tres";
            if (ResourceLoader.Exists(font)) price.AddThemeFontOverride("font",GD.Load<Font>(font));
            price.AddThemeConstantOverride("outline_size",10);
            price.AddThemeColorOverride("font_outline_color",new Color("1100006e"));
            ManualArt.Highlight(button,hot => button.Scale = Vector2.One * (hot ? 1.2f : 1));
            if (available)
            {
                button.AddThemeColorOverride("font_color", ManualStyle.Gold);
                button.MouseEntered += () => Shop.MerchantHand?.PointAtTarget(button, Vector2.Zero);
                button.MouseExited += () => Shop.MerchantHand?.StopPointing(2);
                button.TreeExiting += () =>
                {
                    if (button.IsHovered() && GodotObject.IsInstanceValid(Shop.MerchantHand))
                        Shop.MerchantHand.StopPointing(2);
                };
            }
        }
    }
}
