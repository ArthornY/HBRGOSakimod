using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Story;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Odds;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using static HBRGOSakiMod.Runtime.ManualStyle;

namespace HBRGOSakiMod.Runtime;

internal sealed record Forecast(int Col, int Row, MapPointType Original, RoomType Room, string? Event, string[] Loot)
{
    [JsonIgnore] internal EventModel? EventModel => string.IsNullOrEmpty(Event) ? null :
        ModelDb.GetByIdOrNull<EventModel>(new ModelId("EVENT", Event));
    internal bool Matches(MapPoint point) => point.coord.col == Col && point.coord.row == Row &&
        point.PointType == Original && point.Quests.Count == 0;
    internal string Label()
    {
        if (EventModel is StoryEvent { Book.IsMemory:true } memory)
        {
            var people = memory.Book.Pages.SelectMany(page => page.MetCharacters ?? []).Distinct()
                .Select(actor => Garden.Gallery.ByActor.GetValueOrDefault(actor)?.Name ?? actor);
            return memory.Book.Title+" · "+string.Join(" / ",people);
        }
        if (EventModel is { } story) return story.Title.GetFormattedText();
        if (Room == RoomType.Treasure && Loot.Length > 0)
            return string.Join(" · ", Loot.Select(key => GardenScout.Relic(key)?.Title.GetFormattedText() ?? key));
        return Room switch
        {
            RoomType.Treasure => "宝箱", RoomType.Monster => "战斗", RoomType.Elite => "精英",
            RoomType.Shop => "商店", RoomType.Event => "事件", _ => Room.ToString()
        };
    }
}

internal static class GardenScout
{
    internal sealed record Report(int Act, Forecast[] Points);
    private sealed class Cache
    {
        internal string? Source;
        internal Report? Plan;
    }
    private static readonly ConditionalWeakTable<RunState, Cache> CacheByRun = new();
    private static IEnumerable<Garden31D> Owners(RunState run) => run.Players.SelectMany(p => p.Relics.OfType<Garden31D>());
    internal static RelicModel? Relic(string entry) => ModelDb.GetByIdOrNull<RelicModel>(new ModelId("RELIC", entry));
    private static Report? Read(RunState run, int act)
    {
        var cache = CacheByRun.GetOrCreateValue(run);
        string? saved = Owners(run).Select(b => b.ScoutingData).FirstOrDefault(s => !string.IsNullOrEmpty(s));
        if (cache.Source != saved)
        {
            cache.Source = saved;
            try { cache.Plan = string.IsNullOrEmpty(saved) ? null : JsonSerializer.Deserialize<Report>(saved); }
            catch (JsonException) { cache.Plan = null; }
        }
        return cache.Plan?.Act == act ? cache.Plan : null;
    }
    internal static Forecast? Here(RunState run)
    {
        if (run.CurrentMapPoint is not { } point) return null;
        var forecast = Read(run, run.CurrentActIndex)?.Points.FirstOrDefault(p => p.Matches(point));
        if (forecast?.Room != RoomType.Event) return forecast;
        // An event might have been visited or become ineligible since the map was generated.
        return forecast.EventModel switch
        {
            StoryEvent { Book.IsMemory: true } story when StoryContent.CanRead(story.Book, run, true) => forecast,
            { } model when !run.VisitedEventIds.Contains(model.Id) && model.IsAllowed(run) => forecast,
            _ => null
        };
    }
    internal static bool Reserved(RunState run, string entry) => Read(run, run.CurrentActIndex)?.Points
        .Any(p => p.Row > (run.CurrentMapCoord?.row ?? -1) && p.Loot.Contains(entry)) == true;

    internal static void Prepare(RunState run, ActMap map, int act)
    {
        if (!Memories.Native(run, map, act)) return;
        var viewers = Owners(run).Where(r => r.DisplayAmount >= 4).ToArray();
        if (viewers.Length == 0) return;
        var old = Read(run, act);
        var plan = old ?? Preview(run, map, act);
        string json = JsonSerializer.Serialize(plan);
        foreach (var viewer in viewers) viewer.ScoutingData = json;
    }

    private static RoomSet EventQueue(RunState run)
    {
        var queue = RoomSet.FromSave(run.Act.ToSave().SerializableRooms);
        Memories.FilterQueue(queue);
        return queue;
    }

    private sealed class RoomOdds(UnknownMapPointOdds source)
    {
        // Keep the native dictionary order, including rooms added by other mods.
        private static Dictionary<RoomType, float> Copy(UnknownMapPointOdds odds, string name)
        {
            var snapshot = (IReadOnlyDictionary<RoomType, float>)AccessTools.Field(typeof(UnknownMapPointOdds), name)
                .GetValue(odds)!;
            return new(snapshot);
        }

        private readonly Dictionary<RoomType, float> weights = Copy(source, "_nonEventOdds");
        private readonly Dictionary<RoomType, float> increments = Copy(source, "_baseOdds");

        internal RoomType Pick(RunState run, Rng random, int seen, bool forbidShop)
        {
            if (run.UnlockState.NumberOfRuns == 0 && seen < 3)
                return seen == 2 ? RoomType.Monster : RoomType.Event;

            var candidates = weights.Keys.ToHashSet();
            candidates.Add(RoomType.Event);
            if (forbidShop) candidates.Remove(RoomType.Shop);
            var available = Hook.ModifyUnknownMapPointRoomTypes(run, candidates);
            var room = available.Contains(RoomType.Event) || available.Count == 0 ? RoomType.Event : available.Min();
            float roll = random.NextFloat(), cumulative = 0;
            foreach (var (type, chance) in weights)
            {
                if (!available.Contains(type) || chance < 0) continue;
                cumulative += chance;
                if (cumulative < roll) continue;
                room = type;
                break;
            }
            foreach (var (type, basis) in increments)
                if (type == room) weights[type] = basis;
                else if (available.Contains(type))
                    weights[type] += Hook.ModifyOddsIncreaseForUnrolledRoomType(run, type, basis);
            return room;
        }
    }

    private static Report Preview(RunState run, ActMap map, int act)
    {
        // Map odds, story selection and treasure share one dedicated stream per act.
        var rng = new Rng(run.Rng.Seed, $"hbrgo_31d_scout_v1_act_{act + 1}");
        var odds = new RoomOdds(run.Odds.UnknownMapPoint);
        var bag = RelicGrabBag.FromSerializable(run.SharedRelicGrabBag.ToSerializable());
        var points = new List<Forecast>();
        var manuals = run.Players.Select(ManualActions.Find).OfType<ElectronicSoldierManual31O>().ToArray();
        var marked = manuals.SelectMany(m => m.StoryPoints.Split(',', StringSplitOptions.RemoveEmptyEntries)).ToHashSet();
        var encounters = run.MapPointHistory.SelectMany(chapter => chapter).ToArray();
        int unknown = encounters.Count(entry => entry.MapPointType == MapPointType.Unknown);
        var history = encounters.SelectMany(entry => entry.Rooms.Where(room => room.RoomType == RoomType.Event &&
            room.ModelId != null).Select(room => room.ModelId!.Entry).Distinct(StringComparer.Ordinal))
            .Select(id => id.StartsWith(StoryBook.Prefix, StringComparison.Ordinal) ? id[StoryBook.Prefix.Length..] : id)
            .ToList();
        var queue = EventQueue(run);
        var reserved = new HashSet<ModelId>();
        int start = run.CurrentActIndex == act ? run.CurrentMapCoord?.row ?? -1 : -1;
        var ordered = map.GetAllMapPoints().OrderBy(p => p.coord.row).ThenBy(p => p.coord.col).ToArray();
        StoryPoint Kind(MapPoint p) => MemoryDraw.Classify(act, p.coord.row,
            p.PointType == MapPointType.Unknown && p.Quests.Count == 0 &&
            marked.Contains($"{act}/{p.coord.col}/{p.coord.row}"));
        bool Gateway(MapPoint p) => Kind(p) == StoryPoint.Ceremony;
        bool ceremony = start < 2 && ordered.Any(Gateway) && ordered.Where(p => p.coord.row == 2).All(Gateway);
        if (ceremony)
        {
            unknown++;
            queue.eventsVisited++;
        }

        var memories = StoryBook.Names.Where(id => id is not (StoryBook.Ceremony or StoryBook.Rest or StoryBook.Door))
            .Order(StringComparer.Ordinal).ToArray();
        var party = run.Players.Select(p => p.Character switch
        {
            Hero31O => "HbrgoSaki31O", HbrgoSaki30A => "HbrgoSaki30A", HbrgoHotaru => "HbrgoHotaru", _ => ""
        }).ToArray();
        var visited = run.VisitedEventIds.Select(id => id.Entry).ToArray();
        foreach (var point in ordered)
        {
            int col = point.coord.col, row = point.coord.row;
            if (row <= start || point.Quests.Count != 0 || Gateway(point) || run.VisitedMapCoords.Contains(point.coord) ||
                point.PointType is not (MapPointType.Unknown or MapPointType.Treasure)) continue;
            bool memory = Kind(point) == StoryPoint.Memory;
            bool forbidShop = point.parents.Any(parent => parent.PointType == MapPointType.Shop ||
                points.Any(p => p.Matches(parent) && p.Room == RoomType.Shop)) ||
                point.Children.Count > 0 && point.Children.All(c => c.PointType == MapPointType.Shop);
            var room = point.PointType == MapPointType.Treasure ? RoomType.Treasure : memory ? RoomType.Event :
                odds.Pick(run, rng, unknown, forbidShop);
            if (point.PointType == MapPointType.Unknown) unknown++;
            EventModel? selected = null;
            var loot = new List<string>();
            if (room == RoomType.Event)
            {
                var completed = ceremony && row > 2 ? visited.Append(StoryBook.Ceremony) : visited;
                string? story = MemoryDraw.Choose(memories, history,
                    id => StoryContent.Get(id).Eligible(act + 1, party, completed, true),
                    memory, () => rng.NextFloat());

                // Even a random memory replacement consumes the ordinary event slot.
                // A dedicated memory node does not touch the queue.
                if (!memory)
                    for (int remaining = queue.events.Count; remaining > 0; remaining--)
                    {
                        var candidate = queue.NextEvent;
                        queue.eventsVisited++;
                        if (run.VisitedEventIds.Contains(candidate.Id) || reserved.Contains(candidate.Id) ||
                            !candidate.IsAllowed(run)) continue;
                        selected = candidate;
                        break;
                    }
                if (story != null)
                {
                    history.Add(story);
                    selected = ModelDb.GetByIdOrNull<EventModel>(new ModelId("EVENT", StoryBook.Prefix + story));
                }
                else if (selected != null) reserved.Add(selected.Id);
            }
            if (room == RoomType.Treasure)
                foreach (var player in run.Players.Where(p => Hook.ShouldGenerateTreasure(run, p)))
                {
                    var rarity = RelicFactory.RollRarity(rng);
                    var draw = bag.PullFromFront(rarity, run);
                    if (draw != null) loot.Add(draw.Id.Entry);
                }
            points.Add(new(col, row, point.PointType, room, selected?.Id.Entry, [..loot]));
        }
        return new(act, [..points]);
    }

    // Rendering is deliberately read-only, including in multiplayer.
    [HarmonyPatch(typeof(NNormalMapPoint), "UpdateIcon")]
    private static class RoomIcon
    {
        private static void Postfix(NNormalMapPoint __instance, IRunState ____runState,
            TextureRect? ____icon, TextureRect? ____outline)
        {
            if (____runState is not RunState run || ____icon == null ||
                __instance.Point is not { PointType:MapPointType.Unknown } point || point.Quests.Count != 0) return;
            var kind = Memories.Kind(run, point);
            if (kind == StoryPoint.Ceremony) return;
            if (kind == StoryPoint.Memory)
            {
                StoryMapUi.Icon(____icon, ____outline);
                return;
            }
            if (run.VisitedMapCoords.Contains(point.coord) ||
                LocalContext.GetMe(run.Players)?.GetRelic<Garden31D>() is not { ScoutingData.Length:>0 }) return;
            var forecast = Read(run,run.CurrentActIndex)?.Points.FirstOrDefault(p => p.Matches(point));
            if (forecast?.EventModel is StoryEvent { Book.IsMemory: true })
            {
                StoryMapUi.Icon(____icon, ____outline);
                return;
            }
            string? art = forecast?.Room switch
            {
                RoomType.Monster => "map_monster", RoomType.Shop => "map_shop",
                RoomType.Treasure => "map_chest", _ => null
            };
            if (art == null) return;
            if (GardenArt.Load($"res://images/atlases/ui_atlas.sprites/map/icons/{art}.tres") is { } icon)
                ____icon.Texture = icon;
            if (____outline != null && GardenArt.Load($"res://images/atlases/compressed.sprites/map/{art}_outline.tres") is { } edge)
            {
                ____outline.Texture = edge;
                ____outline.Show();
            }
        }
    }

    [HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.Open))]
    private static class Markers
    {
        private static readonly System.Reflection.MethodInfo RefreshIcon = AccessTools.Method(typeof(NNormalMapPoint), "UpdateIcon");

        private static void Postfix(NMapScreen __instance)
        {
            if (RunManager.Instance?.DebugOnlyGetState() is not { } run ||
                LocalContext.GetMe(run.Players)?.GetRelic<Garden31D>() is not { ScoutingData.Length: > 0 } ||
                Read(run, run.CurrentActIndex) is not { } report) return;
            if (__instance.GetNodeOrNull<Control>("MapLegend/LegendItems") is { } legend &&
                legend.GetNodeOrNull("ScoutLegend") == null)
            {
                var row = new Control { Name = "ScoutLegend", CustomMinimumSize = new(154,44),
                    Position = new(0,legend.Size.Y+5), TooltipText =
                        new MegaCrit.Sts2.Core.Localization.LocString("static_hover_tips","HBRGO_THIRTY_ONE_D_SCOUTING.description").GetFormattedText() };
                legend.AddChild(row);
                GardenArt.Image(row,"res://images/ui/thirty_one_d/scout_badge.png",new(4,1,42,42),1,true);
                GardenArt.Line(row,GardenArt.Tr("31D 侦察","31D Scout"),new(54,0,152,44),20,Gold);
            }
            foreach (var node in __instance.FindChildren("*", "", true, false).OfType<NMapPoint>())
            {
                var point = node.Point;
                var existing = node.GetNodeOrNull<Control>("Scouted");
                if (point == null || run.VisitedMapCoords.Contains(point.coord) ||
                    Memories.Kind(run, point) == StoryPoint.Ceremony ||
                    report.Points.FirstOrDefault(p => p.Matches(point)) is not { } info)
                {
                    existing?.Hide();
                    continue;
                }
                if (existing != null)
                {
                    existing.Show();
                    continue;
                }
                // The player can unlock scouting at a camp after map nodes are already mounted.
                if (node is NNormalMapPoint normal) RefreshIcon.Invoke(normal, null);
                var marker = new Control { Name = "Scouted", Position = new(-28, -47), MouseFilter = Control.MouseFilterEnum.Ignore };
                node.AddChild(marker);
                var badge = GardenArt.Image(marker, "res://images/ui/thirty_one_d/scout_badge.png",
                    new(47,19,31,31),1,true);
                badge.ZIndex = 5;
                var label = Text(marker, info.Label(), 16, Gold);
                label.AddThemeConstantOverride("outline_size", 5);
                label.AddThemeColorOverride("font_outline_color", Navy);
                label.ZIndex = 6;
                label.Hide();
                label.Position = new(-label.GetMinimumSize().X/2+28,-10);
                node.MouseEntered += label.Show;
                node.MouseExited += label.Hide;
                node.FocusEntered += label.Show;
                node.FocusExited += label.Hide;
            }
        }
    }
}
