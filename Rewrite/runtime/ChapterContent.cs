using BaseLib.Utils.Attributes;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Chapter;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
#if !STS2_0115
using MegaCrit.Sts2.Core.Models.Singleton;
#endif
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Utils.Persistence;

namespace HBRGOSakiMod.Runtime;

internal static class ChapterContent
{
    public sealed class Profile
    {
        public bool FlatHand { get; set; }
        public bool ForceSkull { get; set; }
        public bool ThirtyA { get; set; }
        public bool Narara { get; set; }
        public int NararaFloor { get; set; } = 53997;
        public Progress Read() => new(FlatHand, ForceSkull, ThirtyA, Narara);
        public void Write(Progress state) => (FlatHand, ForceSkull, ThirtyA, Narara) =
            (state.FlatHand, state.ForceSkull, state.ThirtyA, state.Narara);
    }
    private const string Slot = "chapter_progress";
    private static ModDataStore? store;
    private static Profile? Current => store?.IsProfileInitialized == true ? store.Get<Profile>(Slot) : null;
    internal static Progress Progress => Current?.Read() ?? default;
    internal static bool ThirtyAUnlocked => !Journey.RedesignLocked && Progress.ThirtyA;
    internal static bool NararaUnlocked => Progress.Narara;
    internal static int NararaFloor => Current?.NararaFloor ?? 53997;

    internal static void Cache(int value)
    {
        if (value <= 0 || store == null || Current == null || value == NararaFloor) return;
        store.Modify<Profile>(Slot, data => data.NararaFloor = value);
        store.Save(Slot);
    }

    internal static void Save(Progress state)
    {
        if (store == null || Current is not { } profile || profile.Read() == state) return;
        store.Modify<Profile>(Slot, data => data.Write(state));
        store.Save(Slot);
    }

    internal static void Register()
    {
        ChapterNarara.Register();
        store = RitsuLibFramework.GetDataStore("HBRGOSakiMod");
        store.Register(Slot, "chapter_progress.json", SaveScope.Profile, () => new Profile(), autoCreateIfMissing:true);
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        registry.RegisterActAncient<HbrgoActFour, ChihayaAnonTogawaSakiko>();
    }
}

[CustomID("HBRGO_ACT_FOUR")]
public sealed class HbrgoActFour : ActModel
{
    public override int Index => 3;
    public override bool IsDefault => false;
    protected override int NumberOfWeakEncounters => 0;
    protected override int BaseNumberOfRooms => Journey.Path.Length - 2;
    private static ActModel Glory => ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Glory>();
    public override string[] BgMusicOptions => Glory.BgMusicOptions;
    public override string[] MusicBankPaths => Glory.MusicBankPaths;
    public override string AmbientSfx => Glory.AmbientSfx;
    public override string ChestSpineResourcePath => Glory.ChestSpineResourcePath;
    public override string ChestSpineSkinNameNormal => Glory.ChestSpineSkinNameNormal;
    public override string ChestSpineSkinNameStroke => Glory.ChestSpineSkinNameStroke;
    public override string ChestOpenSfx => Glory.ChestOpenSfx;
    public override Color MapTraveledColor => new("1D1E2F");
    public override Color MapUntraveledColor => new("60717C");
    public override Color MapBgColor => new("819A97");
    public override IEnumerable<AncientEventModel> AllAncients => [ModelDb.AncientEvent<ChihayaAnonTogawaSakiko>()];
    public override IEnumerable<EventModel> AllEvents => [];
    public override IEnumerable<EncounterModel> BossDiscoveryOrder => GenerateAllEncounters();
    public override IEnumerable<EncounterModel> GenerateAllEncounters()
    {
        yield return WorldContent.Encounter(Journey.Hand);
        if (ChapterContent.Progress.FlatHand) yield return WorldContent.Encounter(Journey.Skull);
    }
    public override IEnumerable<AncientEventModel> GetUnlockedAncients(UnlockState unlockState) => AllAncients;
    protected override void ApplyActDiscoveryOrderModifications(UnlockState unlockState) { }
    public override bool IsUnlocked(UnlockState unlockState) => true;
    public override MapPointTypeCounts GetMapPointTypes(Rng mapRng) => new(0, Journey.Path.Count(s => s == Stop.RestSite));
    internal void SetAncient() => _rooms.Ancient = ModelDb.AncientEvent<ChihayaAnonTogawaSakiko>();
}

internal sealed class ChapterMap : ActMap
{
    public override MapPoint BossMapPoint { get; }
    public override MapPoint StartingMapPoint { get; }
    protected override MapPoint?[,] Grid { get; } = new MapPoint[7, Journey.Path.Length - 1];

    internal ChapterMap()
    {
        int center = Grid.GetLength(0) / 2;
        var path = Journey.Path.Select((stop, y) => new MapPoint(center, y) {
            PointType=Enum.Parse<MapPointType>(stop.ToString()), CanBeModified=false }).ToArray();
        StartingMapPoint = path[0];
        BossMapPoint = path[^1];
        startMapPoints.Add(path[1]);
        for (int y = 1; y < path.Length; ++y)
        {
            path[y-1].AddChildPoint(path[y]);
            if (y < path.Length - 1) Grid[center,y] = path[y];
        }
    }
}

[HarmonyPatch]
internal static class ChapterHost
{
    [HarmonyPatch(typeof(ActModel), nameof(ActModel.CreateMap)), HarmonyPrefix]
    private static bool Map(ActModel __instance, ref ActMap __result)
    {
        if (__instance is not HbrgoActFour) return true;
        __result = new ChapterMap();
        return false;
    }

    [HarmonyPatch(typeof(ModelDb), "get_Acts"), HarmonyPostfix]
    private static void Include(ref IEnumerable<ActModel> __result)
    {
        if (!__result.OfType<HbrgoActFour>().Any()) __result = __result.Append(ModelDb.Act<HbrgoActFour>()).ToArray();
    }

    [HarmonyPatch(typeof(ModelDb), "get_ActsByIndex"), HarmonyPostfix]
    private static void Index(ref IReadOnlyList<IReadOnlyList<ActModel>> __result)
    {
        var act = ModelDb.Act<HbrgoActFour>();
        if (__result.Count > act.Index && __result[act.Index].Contains(act)) return;
        var groups = __result.ToList();
        while (groups.Count <= act.Index) groups.Add([]);
        groups[act.Index] = [.. groups[act.Index], act];
        __result = groups;
    }

    [HarmonyPatch(typeof(ActModel), nameof(ActModel.FromSave)), HarmonyPrefix]
    private static void RestoreRooms(SerializableActModel save)
    {
        // Every act is restored even on floor one. Empty queues are omitted from
        // the save, but RoomSet.FromSave enumerates all three without null checks.
        if (save.Id != ModelDb.GetId<HbrgoActFour>() || save.SerializableRooms is not { } rooms) return;
        rooms.EventIds ??= [];
        rooms.NormalEncounterIds ??= [];
        rooms.EliteEncounterIds ??= [];
    }

    [HarmonyPatch(typeof(ActModel), "get_Ancient"), HarmonyPrefix]
    private static void Ancient(ActModel __instance)
    {
        if (__instance is HbrgoActFour { IsMutable:true } chapter) chapter.SetAncient();
    }

    [HarmonyPatch(typeof(ActModel), "get_Title"), HarmonyPostfix]
    private static void Title(ActModel __instance, ref LocString __result)
    {
        if (__instance is HbrgoActFour) __result = new("acts", "HBRGO_ACT_FOUR.title");
        else if (RunManager.Instance?.DebugOnlyGetState() is { GameMode: GameMode.Standard } run &&
            run.Players.Any(WorldBattle.IsHero) && __instance.Index is >=0 and <3 &&
            __instance.GetType().Assembly == typeof(ActModel).Assembly)
            __result = new("acts", "HBRGO_ACT_" + new[] { "ONE", "TWO", "THREE" }[__instance.Index] + ".title");
    }

    [HarmonyPatch(typeof(MultiplayerScalingModel), nameof(MultiplayerScalingModel.GetMultiplayerScaling)), HarmonyPrefix]
    private static bool Scaling(EncounterModel encounter, int actIndex, ref decimal __result)
    {
        if (RunManager.Instance?.DebugOnlyGetState()?.Acts.ElementAtOrDefault(actIndex) is not HbrgoActFour) return true;
        __result = encounter.RoomType == RoomType.Boss ? 1.3m : 1.2m;
        return false;
    }

    [HarmonyPatch(typeof(ActModel), nameof(ActModel.GenerateBackgroundAssets)), HarmonyPrefix]
    private static bool Background(ActModel __instance, Rng rng, ref BackgroundAssets __result)
    {
        if (__instance is not HbrgoActFour) return true;
        __result = new BackgroundAssets("glory", rng);
        return false;
    }

    [HarmonyPatch(typeof(ActModel), "get_RestSiteBackgroundPath"), HarmonyPostfix]
    private static void Camp(ActModel __instance, ref string __result)
    {
        if (__instance is HbrgoActFour) __result = SceneHelper.GetScenePath("rest_site/glory_rest_site");
    }
    [HarmonyPatch(typeof(ActModel), "get_BackgroundScenePath"), HarmonyPostfix]
    private static void Arena(ActModel __instance, ref string __result)
    {
        if (__instance is HbrgoActFour) __result = SceneHelper.GetScenePath("backgrounds/glory/glory_background");
    }
    [HarmonyPatch(typeof(ActModel), "get_MapTopBgPath"), HarmonyPostfix]
    private static void Top(ActModel __instance, ref string __result)
    {
        if (__instance is HbrgoActFour) __result = MapPath("top");
    }
    [HarmonyPatch(typeof(ActModel), "get_MapMidBgPath"), HarmonyPostfix]
    private static void Middle(ActModel __instance, ref string __result)
    {
        if (__instance is HbrgoActFour) __result = MapPath("middle");
    }
    [HarmonyPatch(typeof(ActModel), "get_MapBotBgPath"), HarmonyPostfix]
    private static void Bottom(ActModel __instance, ref string __result)
    {
        if (__instance is HbrgoActFour) __result = MapPath("bottom");
    }
    private static string MapPath(string part) => ImageHelper.GetImagePath($"packed/map/map_bgs/glory/map_{part}_glory.png");
}
