using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HBRGOSakiMod.Story;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    [SavedProperty] public string StoryPoints { get; internal set; } = "";
    [SavedProperty] public string StoryHistory { get; internal set; } = "";
}

internal static class Memories
{
    private static readonly ConditionalWeakTable<ActMap, object> Configured = new();

    private static IEnumerable<ElectronicSoldierManual31O> Manuals(IRunState state) =>
        state.Players.Select(ManualActions.Find).OfType<ElectronicSoldierManual31O>();
    private static string Stamp(int act, MapCoord point) => $"{act}/{point.col}/{point.row}";
    internal static bool Native(IRunState run, ActMap? map, int act) =>
        act is >= 0 and < 3 && act < run.Acts.Count && run.Acts[act].GetType().Assembly == typeof(ActModel).Assembly &&
        (map == null || map.GetType().Assembly == typeof(ActMap).Assembly);
    internal static StoryPoint Kind(IRunState run, MapPoint? point)
    {
        if (point is not { PointType: MapPointType.Unknown } || point.Quests.Count != 0 ||
            !Native(run, run.Map, run.CurrentActIndex) || !run.Players.Any(WorldBattle.IsHero))
            return StoryPoint.Ordinary;
        string stamp = Stamp(run.CurrentActIndex, point.coord);
        return MemoryDraw.Classify(run.CurrentActIndex, point.coord.row,
            Manuals(run).Any(m => m.StoryPoints.Split(',').Contains(stamp)));
    }

    internal static void FilterQueue(RoomSet queue)
    {
        if (queue.events.Any(e => e is StoryEvent))
            queue.eventsVisited = MemoryDraw.FilterQueue(queue.events, queue.eventsVisited, e => e is StoryEvent);
    }

    internal static void Mark(IRunState run, ActMap map, int act)
    {
        if (!Native(run, map, act) || !run.Players.Any(WorldBattle.IsHero) || map is SavedActMap ||
            Configured.TryGetValue(map, out _) || !Manuals(run).Any()) return;
        Configured.Add(map, new object());
        var points = map.GetAllMapPoints().Where(p => p.CanBeModified && p.Quests.Count == 0 &&
            p != map.StartingMapPoint && p != map.BossMapPoint && p != map.SecondBossMapPoint &&
            !(run is RunState state && state.VisitedMapCoords.Contains(p.coord)))
            .OrderBy(p => p.coord.row).ThenBy(p => p.coord.col).ToArray();
        var selected = new HashSet<MapPoint>();
        var gateways = points.Where(p => MemoryDraw.Classify(act, p.coord.row, true) == StoryPoint.Ceremony).ToArray();
        foreach (var point in gateways) point.PointType = MapPointType.Unknown;
        int last = map.GetRowCount() - 1;
        int limit = points.Count(p => p.coord.row < last && p.PointType == MapPointType.RestSite);
        var candidates = points.Where(p => p.coord.row >= 3 && p.coord.row < last &&
            p.PointType is MapPointType.Monster or MapPointType.Unknown).ToArray();
        var random = new Rng(run.Rng.Seed, $"hbrgo_memory_fragment_map_v1_act_{act + 1}");
        for (int i = candidates.Length - 1; i > 0; i--)
        {
            int swap = random.NextInt(0, i + 1);
            (candidates[swap], candidates[i]) = (candidates[i], candidates[swap]);
        }
        var sorted = candidates.OrderBy(p => p.PointType != MapPointType.Monster).ToArray();
        foreach (bool adjacent in new[] { false, true })
            foreach (var p in sorted)
            {
                if (selected.Count >= limit) break;
                if (adjacent || !p.parents.Concat(p.Children).Any(selected.Contains)) selected.Add(p);
            }
        selected.UnionWith(gateways);
        foreach (var point in selected)
        {
            point.PointType = MapPointType.Unknown;
            point.CanBeModified = false;
        }
        foreach (var manual in Manuals(run))
        {
            var otherActs = manual.StoryPoints.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Where(key => !key.StartsWith($"{act}/", StringComparison.Ordinal));
            manual.StoryPoints = string.Join(',', otherActs.Concat(selected.Select(p => Stamp(act, p.coord)))
                .Order(StringComparer.Ordinal));
        }
    }

    internal static EventModel? Draw(RunState run, bool guaranteed, Func<float>? random = null,
        IEnumerable<string>? history = null, bool allowCeremony = true)
    {
        if (!run.Players.Any(WorldBattle.IsHero) || Manuals(run).FirstOrDefault() is not { } ledger) return null;
        if (guaranteed && allowCeremony && Ceremony(run) is { } intro) return intro;
        var options = StoryContent.MemoryRooms.Select(t => (StoryEvent)ModelDb.GetById<EventModel>(ModelDb.GetId(t)))
            .ToDictionary(s => s.Book.Id);
        string? choice = MemoryDraw.Choose(options.Keys.ToArray(), history ?? ledger.StoryHistory.Split(','),
            key => StoryContent.CanRead(options[key].Book, run, true), guaranteed, random ?? (() => run.Rng.Niche.NextFloat()));
        return choice == null ? null : options[choice];
    }

    internal static EventModel? Ceremony(RunState run)
    {
        if (run.CurrentActIndex != 0 || !run.Players.Any(WorldBattle.IsHero) || !Manuals(run).Any()) return null;
        var intro = ModelDb.Event<JoiningCeremonyHbrgoSaki>();
        return intro.IsAllowed(run) ? intro : null;
    }

    internal static void Visit(RunState run, StoryEvent story)
    {
        if (!story.Book.IsMemory) return;
        foreach (var manual in Manuals(run))
            manual.StoryHistory = string.IsNullOrEmpty(manual.StoryHistory) ?
                story.Book.Id : manual.StoryHistory + "," + story.Book.Id;
    }
}

[HarmonyPatch(typeof(ActModel), nameof(ActModel.CreateMap))]
internal static class StoryMapScope
{
    private static readonly AsyncLocal<ActModel?> Current = new();
    private static void Prefix(ActModel __instance, RunState runState, out ActModel? __state)
    {
        __state = Current.Value;
        Current.Value = __instance.GetType().Assembly == typeof(ActModel).Assembly && __instance.Index is >= 0 and < 3
            && runState.Players.Any(WorldBattle.IsHero) ? __instance : null;
    }
    private static void Finalizer(ActModel? __state) => Current.Value = __state;
    internal static bool Active(ActModel act) => Current.Value == act;
}

[HarmonyPatch(typeof(ActModel), nameof(ActModel.GetNumberOfRooms))]
internal static class StoryRows
{
    private static void Postfix(ActModel __instance, ref int __result)
    {
        if (StoryMapScope.Active(__instance)) __result += 2;
    }
}

// Golden Path builds a fixed route instead of asking GetNumberOfRooms.
// Keep the first three rooms and the last room at their original ends.
[HarmonyPatch]
internal static class StoryGoldenPath
{
    private static MethodBase TargetMethod() => AccessTools.Constructor(typeof(GoldenPathActMap), [typeof(IRunState)]);

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var toList = ((Func<IEnumerable<MapPointType>, List<MapPointType>>)Enumerable.ToList).Method;
        var extend = ((Func<List<MapPointType>, IRunState, List<MapPointType>>)Extend).Method;
        var route = new CodeMatcher(instructions).MatchEndForward(new CodeMatch(i => i.Calls(toList)));
        if (route.IsValid)
            route.Advance(1).Insert(new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, extend));
        return route.InstructionEnumeration();
    }

    private static List<MapPointType> Extend(List<MapPointType> path, IRunState run)
    {
        if (Memories.Native(run, null, run.CurrentActIndex) && run.Players.Any(WorldBattle.IsHero))
        {
            path.Insert(Math.Min(path.Count, 3), MapPointType.Unknown);
            path.Insert(Math.Max(path.Count - 1, 0), MapPointType.Monster);
        }
        return path;
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterMapGenerated))]
internal static class StoryMapPoints
{
    private static void Postfix(IRunState runState, ActMap map, int actIndex, ref Task __result) =>
        __result = Complete(__result, runState, map, actIndex);
    private static async Task Complete(Task generation, IRunState run, ActMap map, int act)
    {
        await generation;
        Memories.Mark(run, map, act);
        if (run is RunState state) GardenScout.Prepare(state, map, act);
    }
}

[HarmonyPatch(typeof(RunManager), "RollRoomTypeFor")]
internal static class MemoryRoomType
{
    private static bool Prefix(RunManager __instance, MapPointType pointType, IEnumerable<RoomType> blacklist, ref RoomType __result)
    {
        if (pointType != MapPointType.Unknown || __instance.DebugOnlyGetState() is not { } run) return true;
        if (Memories.Kind(run, run.CurrentMapPoint) != StoryPoint.Ordinary)
            __result = RoomType.Event;
        else if (GardenScout.Here(run) is { } scout && !blacklist.Contains(scout.Room))
            __result = scout.Room;
        else return true;
        return false;
    }
}

[HarmonyPatch(typeof(RoomSet), nameof(RoomSet.EnsureNextEventIsValid))]
internal static class OrdinaryStoryQueue
{
    private static void Prefix(RoomSet __instance) => Memories.FilterQueue(__instance);
}

[HarmonyPatch(typeof(RunManager), "CreateRoom")]
internal static class StoryMapRoom
{
    private static bool Prefix(RunManager __instance, RoomType roomType, MapPointType mapPointType,
        AbstractModel? model, ref AbstractRoom __result)
    {
        if (model != null || roomType != RoomType.Event || mapPointType != MapPointType.Unknown ||
            __instance.DebugOnlyGetState() is not { } run) return true;
        var kind = Memories.Kind(run, run.CurrentMapPoint);
        // A ceremony replaces an ordinary event through ModifyNextEvent. Let the
        // host draw and advance its queue, just as the scouting preview does.
        if (kind == StoryPoint.Ceremony) return true;
        var story = GardenScout.Here(run)?.EventModel;
        if (kind == StoryPoint.Memory && story is not StoryEvent { Book.IsMemory: true })
            story = Memories.Draw(run, true, allowCeremony: false);
        if (story == null) return true;
        run.AddVisitedEvent(story);
        __result = new EventRoom(story);
        return false;
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyNextEvent))]
internal static class OrdinaryMemory
{
    private static void Postfix(IRunState runState, EventModel currentEvent, ref EventModel __result)
    {
        if (__result == null || currentEvent == null || currentEvent.Id != __result.Id ||
            __result is AncientEventModel or StoryEvent || runState is not RunState run ||
            !Memories.Native(run, run.Map, run.CurrentActIndex) || run.CurrentMapPoint?.Quests.Count > 0 ||
            Memories.Kind(run, run.CurrentMapPoint) == StoryPoint.Memory) return;
        __result = Memories.Ceremony(run) ?? Memories.Draw(run, false) ?? __result;
    }
}

[HarmonyPatch(typeof(RunState), nameof(RunState.AddVisitedEvent))]
internal static class StoryVisited
{
    private static void Postfix(RunState __instance, EventModel eventModel)
    {
        if (eventModel is StoryEvent story) Memories.Visit(__instance, story);
    }
}

[HarmonyPatch(typeof(ActModel), nameof(ActModel.MarkRoomVisited))]
internal static class StoryQueue
{
    private static bool Prefix(ActModel __instance, RoomType roomType) =>
        roomType != RoomType.Event || RunManager.Instance.DebugOnlyGetState() is not { } run ||
        run.Act != __instance || Memories.Kind(run, run.CurrentMapPoint) != StoryPoint.Memory ||
        run.CurrentRoom is not EventRoom { CanonicalEvent: StoryEvent { Book.IsMemory: true } };
}
