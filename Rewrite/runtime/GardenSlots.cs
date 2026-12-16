using Godot;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

public partial class GardenSlots : Control
{
    private NCardGrid? grid;
    private Dictionary<GardenCard,GardenOption> met = [];
    private readonly Dictionary<GardenCard,Control> badges = [];
    internal void Bind(NCardGrid source,IReadOnlyList<GardenOption> entries)
    {
        grid = source;
        met = entries.ToDictionary(item => item.Card!);
    }
    public override void _Process(double delta)
    {
        if (!GodotObject.IsInstanceValid(grid) || !IsVisibleInTree()) return;
        foreach (var badge in badges.Values) badge.Hide();
        var local = GetGlobalTransform().AffineInverse();
        foreach (var holder in grid!.CurrentlyDisplayedCardHolders)
        {
            if (holder.CardModel is not GardenCard card || holder.CardNode is not { } node || !holder.Visible) continue;
            if (!badges.TryGetValue(card,out var mark)) badges[card] = mark = Create(met.GetValueOrDefault(card));
            var transform = local * node.GetGlobalTransform();
            mark.Position = transform.Origin;
            mark.Scale = transform.Scale;
            mark.Show();
        }
    }
    private Control Create(GardenOption? item)
    {
        var group = At(this,new Control(),default);
        var dimensions = NCard.defaultSize;
        if (item?.Enabled != true)
        {
            var seal = At(group,new ColorRect(),new(-dimensions/2,dimensions));
            if (GardenPetals.MaterialFor("seal") is { } material)
            {
                material.SetShaderParameter("ghost",item == null);
                seal.Material = material;
            }
            else seal.Color = new("b2abb9cc");
        }
        string label = item switch
        {
            null => Tr("尚未遇见","Undiscovered"),
            { Enabled:false } => Tr("已全部升级","Max level"),
            { Owned:true } => Tr("可升级","Upgrade"),
            _ => Tr("可获得","Obtain")
        };
        var color = item == null ? Grey : item.Enabled ? item.Owned ? Rose : new Color("23946f") : new("ad7520");
        var tag = Plate(group,new(-88,dimensions.Y/2-28,176,40),Glass,color,20);
        Line(tag,label,new(0,0,176,40),21,color,true,true);
        return group;
    }
}
