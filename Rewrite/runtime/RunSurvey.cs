using System.Text.Json;
using System.Text.Json.Nodes;
using HBRGOSakiMod.Reporting;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using static HBRGOSakiMod.Reporting.RunBook;

namespace HBRGOSakiMod.Runtime;

// Opt-in statistics. The mutable journal stays on the game thread. The
// sender only receives complete files, never the game state or a save.
internal sealed partial class RunSurvey(RunState run, Player me, string key, RunBook book)
{
    private static readonly List<IDisposable> Links = [];
    private static RunSurvey? active;
    private static string Snake(object? value) => JsonNamingPolicy.SnakeCaseLower.ConvertName(value?.ToString() ?? "");
    private static void Guard(Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            active = null;
            System.Diagnostics.Trace.WriteLine("HBRGO recording stopped " + e.GetType().Name);
        }
    }
    internal static void Stop() => active = null;
    internal static void Register()
    {
        if (Links.Count > 0) return;
        Links.Add(RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(e => Guard(() => Open(e.RunState, e.OccurredAtUtc, false)), false));
        Links.Add(RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(e => Guard(() => Open(e.RunState, e.OccurredAtUtc, true)), false));
        Links.Add(RitsuLibFramework.SubscribeLifecycle<RoomEnteredEvent>(e => Guard(() => active?.Visit(e.Room)), false));
        Links.Add(RitsuLibFramework.SubscribeLifecycle<CombatStartingEvent>(e => Guard(() => active?.Begin(e.CombatState)), false));
        Links.Add(RitsuLibFramework.SubscribeLifecycle<CombatVictoryEvent>(_ => Guard(() => active?.Victory()), false));
        Links.Add(RitsuLibFramework.SubscribeLifecycle<CombatEndedEvent>(e => Guard(() => active?.CloseFight(e.CombatState)), false));
        Links.Add(RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(e => Guard(() =>
        {
            var recorder = active;
            Stop();
            recorder?.Finish(e);
        }), false));
    }

    private bool resuming;
    private static void Open(RunState state, DateTimeOffset now, bool loaded)
    {
        Stop();
        if (!Sharing.Store.Choice.Allowed || state == null || RunManager.Instance?.NetService?.Type == NetGameType.Replay ||
            LocalContext.GetMe(state.Players) is not { } player || !WorldBattle.IsHero(player)) return;
        string id = $"{state.Rng.StringSeed}|{state.AscensionLevel}|{player.Character.Id}";
        var mods = ModManager.Mods.Where(m => m.manifest != null).Select(m => m.manifest!).ToArray();
        string[] altered = ["Loadout", "FreeLoadout", "sts2_god_mod"];
        if (mods.Any(m => altered.Contains(m.id, StringComparer.OrdinalIgnoreCase)))
        {
            Sharing.Store.Checkpoint(id, null);
            return;
        }
        string[] known = ["HBRGOSakiMod", "BaseLib", "STS2-RitsuLib"];
        bool other = mods.Any(m => m.affectsGameplay && !known.Contains(m.id, StringComparer.OrdinalIgnoreCase));
        if (loaded)
        {
            if (Sharing.Store.Restore(id) is not { } existing) return;
            if (other) existing["integrity"]!["otherGameplayMods"] = true;
            active = new(state, player, id, new(existing, true)) { resuming = true };
            return;
        }
        Sharing.Store.Checkpoint(id, null);
        var seats = state.Players.ToList();
        var header = Json(new
        {
            startedAt = ShareStore.Stamp(now), character = player.Character.Id.ToString(), ascension = state.AscensionLevel,
            seed = state.Rng.StringSeed, gameMode = Snake(state.GameMode), modifiers = state.Modifiers.Select(m => m.Id.ToString()),
            rules = new { rollTiers = new { first = new { min = 50, max = 75 }, second = new { min = 76, max = 90 },
                third = new { min = 91, max = 99 } } },
            locale = LocManager.Instance?.Language, integrity = new { modifiers = Array.Empty<string>(), consoleUsed = false, otherGameplayMods = other },
            multiplayer = seats.Count < 2 ? null : new { playerCount = seats.Count, localSeat = seats.IndexOf(player),
                allies = seats.Where(p => p != player).Select(p => new { seat = seats.IndexOf(p), character = p.Character.Id.ToString() }) }
        });
        active = new(state, player, id, new(header));
        active.Save();
    }

    private void Save() => Sharing.Store.Checkpoint(key, book.Data);
    private static int[]? Position(MapPoint? p) => p == null ? null : [p.coord.col, p.coord.row];

    private static JsonObject Map(ActMap map) => Json(new
    {
        cols = map.GetColumnCount(), rows = map.GetRowCount(), start = Position(map.StartingMapPoint),
        boss = Position(map.BossMapPoint), secondBoss = Position(map.SecondBossMapPoint),
        nodes = map.GetAllMapPoints().Select(p => new { at = Position(p), type = Snake(p.PointType), next = p.Children.Select(Position) })
    });

    private int act = -1;
    private int floorNumber;
    private int gold;
    private void Visit(AbstractRoom room)
    {
        var point = run.CurrentMapPoint;
        if (point == null || run.TotalFloor < 1) return;
        if (floorNumber != run.TotalFloor) Summarize();
        if (act != run.CurrentActIndex)
        {
            act = run.CurrentActIndex;
            book.Act(act, run.Act.Id.ToString(), run.Map == null ? null : Map(run.Map));
        }
        if (floorNumber != run.TotalFloor) gold = me.Gold;
        floorNumber = run.TotalFloor;
        book.Enter(floorNumber, Math.Max(1, run.MapPointHistory.ElementAtOrDefault(act)?.Count ?? 1),
            Position(point), Snake(point.PointType), Snake(room.RoomType), room.ModelId?.ToString(), resuming);
        resuming = false;
        Save();
    }

    private JsonObject Stats()
    {
        var shield = me.GetRelic<DeflectorProtection>();
        return Json(new { hp = me.Creature.CurrentHp, maxHp = me.Creature.MaxHp, dp = shield?.Dp ?? 0,
            maxDp = shield?.MaxDp ?? 0, gold = me.Gold });
    }

    private JsonObject Extras()
    {
        if (ManualActions.Find(me) is not { } manual) return new();
        var gear = manual.Inventory;
        return Json(new
        {
            senses = new { madness = manual.Madness, leadershipCharm = manual.LeadershipCharm, talent = manual.Talent,
                gentleness = manual.Gentleness, mentalStrength = manual.MentalStrength, simplicity = manual.Simplicity },
            unspentSensePoints = manual.SixSensePoints,
            equipment = new
            {
                equipped = gear.Slots.Select((id, index) => new { id, index }).Where(slot => slot.id > 0),
                inventory = gear.Items.Select(item => new { itemId = item.Id, template = item.Key,
                    kind = Snake(item.Gear.Slot), stars = item.Gear.Stars, rolls = item.Rolls.ToArray(),
                    plus = item.Gems.Select(gem => new { stat = Snake(gem.Stat), level = gem.Level }) })
            }
        });
    }

    private void Summarize()
    {
        if (book.Floor is not { } floor || floorNumber == 0) return;
        var stats = Stats();
        stats["goldGained"] = Math.Max(0, me.Gold - gold);
        stats["goldSpent"] = Math.Max(0, gold - me.Gold);
        floor["stats"] = stats;
        floor["hbr"] = Extras();
        floor["choices"] ??= new JsonObject();
        var perAct = run.MapPointHistory.ElementAtOrDefault(act);
        var history = perAct?.ElementAtOrDefault((floor["actFloor"]?.GetValue<int>() ?? 0) - 1);
        if (history == null) return;
        var saved = history.GetEntry(me.NetId);
        if (saved == null) return;
        stats["goldGained"] = saved.GoldGained;
        stats["goldSpent"] = saved.GoldSpent;
        stats["damageTaken"] = saved.DamageTaken;
        stats["hpHealed"] = saved.HpHealed;
        stats["maxHpGained"] = saved.MaxHpGained;
        stats["maxHpLost"] = saved.MaxHpLost;
        var choices = floor["choices"]!;
        // Explicit field selection keeps multiplayer identities, arbitrary
        // model state and free text out of the history.
        if (saved.CardChoices is { Count: > 0 } offered)
        {
            var options = offered.Where(c => c.Card?.Id != null).Select(c => new
            {
                card = new { id = c.Card!.Id!.ToString(), upgrade = c.Card.CurrentUpgradeLevel }, c.wasPicked
            }).ToArray();
            var picked = options.Where(c => c.wasPicked).Select(c => c.card).ToArray();
            var source = book.Room?["type"]?.ToString() switch
            {
                "monster" or "boss" or "elite" => "reward", "event" => "event", "shop" => "shop", _ => "other"
            };
            choices["cardChoices"] = new JsonArray(Json(new
                { source, offered = options.Select(c => c.card), picked, skipped = picked.Length == 0 }));
        }
        void Models(string field, IEnumerable<(string? Id, bool Taken)>? entries)
        {
            if (entries == null) return;
            var items = entries.Where(c => !string.IsNullOrEmpty(c.Id)).ToArray();
            if (items.Length == 0) return;
            choices[field] = new JsonArray(Json(new { offered = items.Select(c => c.Id),
                picked = items.FirstOrDefault(c => c.Taken).Id }));
        }
        Models("relicChoices", saved.RelicChoices?.Select(c => (c.choice?.ToString(), c.wasPicked)));
        Models("potionChoices", saved.PotionChoices?.Select(c => (c.choice?.ToString(), c.wasPicked)));
        if (saved.AncientChoices is { Count: > 0 } ancients)
        {
            var options = ancients.Select(c => new { option = new { key = c.TextKey }, c.WasChosen }).ToArray();
            choices["ancientChoices"] = new JsonArray(Json(new { offered = options.Select(c => c.option),
                picked = options.FirstOrDefault(c => c.WasChosen)?.option }));
        }
        if (saved.EventChoices is { Count: > 0 } events)
            choices["eventChoices"] = JsonSerializer.SerializeToNode(events.Select(e => new
                { picked = new { key = e.Title?.LocEntryKey } }));
        choices["cardsGained"] = JsonSerializer.SerializeToNode(saved.CardsGained?.Select(c => new { id = c.Id?.ToString() }));
        choices["cardsRemoved"] = JsonSerializer.SerializeToNode(saved.CardsRemoved?.Select(c => new { id = c.Id?.ToString() }));
        choices["cardsUpgraded"] = JsonSerializer.SerializeToNode(saved.UpgradedCards?.Select(c => new { id = c.ToString() }));
        choices["cardsDowngraded"] = JsonSerializer.SerializeToNode(saved.DowngradedCards?.Select(c => new { id = c.ToString() }));
        choices["rest"] = JsonSerializer.SerializeToNode(saved.RestSiteChoices?.Select(choice => new { choice }));
    }

    private void Finish(RunEndedEvent ending)
    {
        string result = ending.IsAbandoned ? "abandoned" : ending.IsVictory ? "win" : "loss";
        EndFight(result);
        Summarize();
        var last = Stats();
        last["floor"] = run.TotalFloor;
        last["deck"] = JsonSerializer.SerializeToNode(me.Deck.Cards.Select(c => new
            { id = c.Id.ToString(), upgrade = c.CurrentUpgradeLevel, floorAdded = c.FloorAddedToDeck }));
        last["relics"] = JsonSerializer.SerializeToNode(me.Relics.Select(r => new
            { id = r.Id.ToString(), floorAdded = r.FloorAddedToDeck }));
        last["potions"] = JsonSerializer.SerializeToNode(me.Potions.Select(p => p.Id.ToString()));
        last["hbr"] = Extras();
        var history = RunManager.Instance?.History;
        JsonObject? cause = null;
        if (result == "loss" && history != null)
        {
            if (history.KilledByEncounter is { } killer && killer.Category != "NONE") cause = Json(new { encounter = killer.ToString() });
            else if (history.KilledByEvent is { } source && source.Category != "NONE") cause = Json(new { @event = source.ToString() });
        }
        if (ending.Run is { StartTime: > 0 } info)
            book.Data["startedAt"] = ShareStore.Stamp(DateTimeOffset.FromUnixTimeSeconds(info.StartTime));
        book.Finish(result, ending.OccurredAtUtc, ending.Run?.RunTime ?? 0, cause, last);
        bool queued = Sharing.Store.Enqueue(book.Data, Sharing.Mod, Sharing.Game, DateTimeOffset.UtcNow);
        Sharing.Store.Checkpoint(key, null);
        if (queued) Sharing.Flush();
    }
}
