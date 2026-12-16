using Godot;
using HarmonyLib;
using HBRGOSakiMod.Story;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.sts2.Core.Nodes.TopBar;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
internal static class StoryMapUi
{
    private const string Legend = "SakiMemoryLegend";
    private const string Text = "HBRGO_MEMORY_FRAGMENT";
    // Only the legend uses this signal. The underlying map and saves stay native.
    private const MapPointType Highlight = (MapPointType)(-3140);

    private static HoverTip Tip() => new(new LocString("static_hover_tips", Text + ".title"),
        new LocString("static_hover_tips", Text + ".description"));

    internal static void Icon(TextureRect? icon, TextureRect? outline)
    {
        if (icon == null || GardenArt.Load("res://images/ui/memory_garden.png") is not { } texture) return;
        icon.Texture = texture;
        icon.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        icon.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
        outline?.Hide();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.SetMap))]
    private static void LegendRow(NMapScreen __instance, RunState ____runState, ActMap map)
    {
        if (__instance.GetNodeOrNull<Control>("MapLegend/LegendItems") is not { } list) return;
        var row = list.GetNodeOrNull<NMapLegendItem>(Legend);
        bool show = ____runState.Players.Any(WorldBattle.IsHero) &&
            Memories.Native(____runState, map, ____runState.CurrentActIndex);
        if (show == (row != null)) return;
        if (row != null)
        {
            list.RemoveChild(row);
            row.QueueFree();
        }
        else
        {
            const int flags = (int)(Node.DuplicateFlags.Groups | Node.DuplicateFlags.Scripts);
            if (list.GetNodeOrNull<NMapLegendItem>("UnknownLegendItem")?.Duplicate(flags) is not NMapLegendItem copy) return;
            copy.Name = Legend;
            if (list is not Container && list.GetChildren().OfType<NMapLegendItem>().LastOrDefault() is { } last)
            {
                float height = Math.Max(last.Size.Y, last.CustomMinimumSize.Y);
                copy.Position = last.Position + Vector2.Down * (height + 8);
            }
            list.AddChild(copy);
        }
        var entries = list.GetChildren().OfType<NMapLegendItem>().ToArray();
        for (int i = 0; i < entries.Length; i++)
        {
            entries[i].FocusNeighborTop = entries[Math.Max(0, i - 1)].GetPath();
            entries[i].FocusNeighborBottom = entries[Math.Min(entries.Length - 1, i + 1)].GetPath();
            entries[i].FocusNeighborRight = entries[i].GetPath();
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NMapLegendItem), "SetLocalizedFields")]
    private static bool LegendText(NMapLegendItem __instance, string name, ref HoverTip ____hoverTip)
    {
        if (name != Legend) return true;
        ____hoverTip = Tip();
        __instance.GetNodeOrNull<MegaLabel>("MegaLabel")?.SetTextAutoSize(
            new LocString("static_hover_tips", Text + ".title").GetFormattedText());
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NMapLegendItem), "SetMapPointType")]
    private static bool LegendType(string name, ref MapPointType ____pointType)
    {
        if (name != Legend) return true;
        ____pointType = Highlight;
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NMapLegendItem), "_Ready")]
    private static void LegendIcon(NMapLegendItem __instance)
    {
        if (__instance.Name == Legend) Icon(__instance.GetNodeOrNull<TextureRect>("Icon"), null);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NNormalMapPoint), "OnHighlightPointType")]
    private static void HighlightPoint(NNormalMapPoint __instance, IRunState ____runState, ref MapPointType pointType)
    {
        if (Memories.Kind(____runState, __instance.Point) != StoryPoint.Memory) return;
        pointType = pointType == Highlight ? MapPointType.Unknown : Highlight;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NNormalMapPoint), "OnFocus")]
    private static void Hover(NNormalMapPoint __instance, IRunState ____runState)
    {
        if (__instance.State != MapPointState.Traveled && Memories.Kind(____runState, __instance.Point) == StoryPoint.Memory)
            NHoverTipSet.CreateAndShow(__instance, Tip());
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NTopBarRoomIcon), "UpdateIcon")]
    private static void CurrentRoom(IRunState? ____runState, TextureRect? ____roomIcon, TextureRect? ____roomIconOutline)
    {
        if (____runState != null && ____runState.BaseRoom?.IsVictoryRoom != true &&
            Memories.Kind(____runState, ____runState.CurrentMapPoint) == StoryPoint.Memory)
            Icon(____roomIcon, ____roomIconOutline);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NTopBarRoomIcon), "GetHoverTipPrefixForRoomType")]
    private static bool CurrentTip(IRunState? ____runState, ref string __result)
    {
        if (____runState == null || Memories.Kind(____runState, ____runState.CurrentMapPoint) != StoryPoint.Memory)
            return true;
        __result = Text;
        return false;
    }
}
