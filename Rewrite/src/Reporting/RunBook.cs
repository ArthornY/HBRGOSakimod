using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBRGOSakiMod.Reporting;

// Only game model identifiers, positions, public game mechanics and local
// seat numbers belong in this document. Never serialize a live host object.
public sealed class RunBook
{
    public JsonObject Data { get; }
    public JsonObject? Floor { get; private set; }
    public JsonObject? Room { get; private set; }
    public JsonObject? Fight { get; private set; }
    private JsonObject? chapter, round;
    private int eventCount;

    public static JsonObject Json<T>(T value) => JsonSerializer.SerializeToNode(value)!.AsObject();

    public RunBook(JsonObject header, bool resume = false)
    {
        Data = header;
        if (!resume)
        {
            Data["recorder"] = Json(new { version = 1, features = new[] { "map", "floors", "combat", "hbr", "names", "integrity" },
                partial = false, fromFloor = 1, sessions = 1, notes = Array.Empty<string>() });
            Data["acts"] = new JsonArray();
            Data["names"] = new JsonObject();
            Data["floorReached"] = 0;
            return;
        }
        var record = Data["recorder"]!.AsObject();
        record["sessions"] = (record["sessions"]?.GetValue<int>() ?? 1) + 1;
        chapter = Data["acts"]!.AsArray().LastOrDefault() as JsonObject;
        Floor = chapter?["floors"]?.AsArray().LastOrDefault() as JsonObject;
        Room = Floor?["rooms"]?.AsArray().LastOrDefault() as JsonObject;
    }

    public void Act(int index, string model, JsonObject? map)
    {
        if (chapter?["index"]?.GetValue<int>() != index)
        {
            chapter = new JsonObject { ["index"] = index, ["id"] = model, ["path"] = new JsonArray(), ["floors"] = new JsonArray() };
            Data["acts"]!.AsArray().Add(chapter);
            Floor = Room = Fight = round = null;
        }
        if (map != null && chapter["map"] == null) chapter["map"] = map;
    }

    public void Enter(int floor, int actFloor, int[]? position, string? point, string type, string? model, bool resumed)
    {
        if (chapter == null) throw new InvalidOperationException("Room with no act.");
        if (Floor?["floor"]?.GetValue<int>() != floor)
        {
            Floor = Json(new { floor, actFloor, at = position, pointType = point });
            Floor["rooms"] = new JsonArray();
            chapter["floors"]!.AsArray().Add(Floor);
            if (position != null) chapter["path"]!.AsArray().Add(JsonSerializer.SerializeToNode(position));
            Data["floorReached"] = floor;
            Room = null;
        }
        if (resumed && Room?["type"]?.ToString() == type && Room["model"]?.ToString() == model) return;
        Room = Json(new { type, model });
        Floor["rooms"]!.AsArray().Add(Room);
        Fight = round = null;
    }

    public void BeginFight()
    {
        if (Room == null) return;
        int attempt = 1;
        if (Room["combat"] is JsonObject prior)
        {
            attempt += prior["attempt"]?.GetValue<int>() ?? 1;
            var earlier = Room["earlierAttempts"] ??= new JsonArray();
            earlier.AsArray().Add(prior.DeepClone());
        }
        Room["combat"] = Fight = new JsonObject { ["attempt"] = attempt, ["creatures"] = new JsonObject(),
            ["rounds"] = new JsonArray() };
        eventCount = 0;
        round = null;
    }

    public void Event(int turn, JsonObject item, Func<JsonObject> snapshot)
    {
        if (Fight == null) return;
        if (++eventCount > 20000) { Fight["truncated"] = true; return; }
        turn = Math.Max(1, turn);
        if (round?["round"]?.GetValue<int>() != turn)
        {
            var state = snapshot();
            if (round != null) round["end"] = state.DeepClone();
            round = new JsonObject { ["round"] = turn, ["start"] = state, ["events"] = new JsonArray() };
            Fight["rounds"]!.AsArray().Add(round);
        }
        round["events"]!.AsArray().Add(item);
    }

    public void EndFight(string outcome, JsonObject end, JsonObject result)
    {
        if (Fight == null) return;
        if (round != null) round["end"] = end;
        result["outcome"] = outcome;
        result["rounds"] = Fight["rounds"]!.AsArray().Count;
        Fight["result"] = result;
        round = Fight = null;
    }

    public void Finish(string outcome, DateTimeOffset now, long seconds, JsonObject? killer, JsonObject final)
    {
        Data["outcome"] = outcome;
        Data["endedAt"] = ShareStore.Stamp(now);
        Data["playSeconds"] = Math.Max(0, seconds);
        Data["killedBy"] = killer;
        Data["final"] = final;
    }
}
