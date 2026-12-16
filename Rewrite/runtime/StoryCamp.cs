using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    internal void RetryCampStory() => MemoryGardenRestStorySeen = false;
}

// This story borrows the screen only. Keeping the RestSiteRoom on the room stack
// preserves the existing fire, its choices and the other players' rest actions.
[HarmonyPatch]
internal static class StoryCamp
{
    private sealed class Visit
    {
        public EventModel? Local;
        public Task? Closing;
    }

    private static readonly ConditionalWeakTable<RestSiteRoom, Visit> Visits = new();

    [HarmonyPatch(typeof(RestSiteRoom), nameof(RestSiteRoom.EnterInternal)), HarmonyPostfix]
    private static void Arrive(RestSiteRoom __instance, IRunState runState, bool isRestoringRoomStackBase, ref Task __result)
    {
        if (!isRestoringRoomStackBase) __result = Begin(__result, runState, __instance);
    }

    private static bool Current(IRunState run, RestSiteRoom camp) =>
        RunManager.Instance?.DebugOnlyGetState() == run && run.CurrentRoom == camp;

    private static async Task Begin(Task setup, IRunState run, RestSiteRoom camp)
    {
        await setup;
        if (!Current(run, camp) || Visits.TryGetValue(camp, out _) || NRun.Instance == null ||
            run.Players.FirstOrDefault(WorldBattle.IsHero) is not { } owner || !GardenContent.TryRestStory(owner)) return;
        var sync = RunManager.Instance.EventSynchronizer;
        var visit = Visits.GetOrCreateValue(camp);
        bool opened = false;
        try
        {
            var story = ModelDb.Event<ThebeginningHbrgoSaki>();
            await sync.AwaitPendingOptionTasks();
            await PreloadManager.LoadRoomEventAssets(story, run);
            if (!Current(run, camp) || NRun.Instance is not { } screen) return;
            sync.BeginEvent(story);
            visit.Local = sync.GetLocalEvent();
            screen.SetCurrentRoom(NEventRoom.Create(visit.Local, run, false));
            await visit.Local.AfterEventStarted();
            if (run is RunState state) state.AddVisitedEvent(story);
            opened = true;
        }
        catch (Exception ex)
        {
            Godot.GD.PushWarning("[HBRGOSakiMod] Could not show the camp story. " + ex.Message);
            if (Current(run, camp)) await Restore(run, camp, visit);
        }
        finally
        {
            if (!opened)
            {
                Visits.Remove(camp);
                foreach (var manual in run.Players.Select(ManualActions.Find).OfType<ElectronicSoldierManual31O>())
                    manual.RetryCampStory();
            }
        }
    }

    [HarmonyPatch(typeof(NEventRoom), nameof(NEventRoom.Proceed)), HarmonyPrefix]
    private static bool Proceed(ref Task __result)
    {
        var manager = RunManager.Instance;
        if (manager.DebugOnlyGetState() is not { } run) return true;
        if (run is { Act: HbrgoActFour, CurrentRoom: EventRoom { CanonicalEvent: InsidethedoorHbrgoSaki } })
        {
            if (manager.EventSynchronizer.GetLocalEvent() is InsidethedoorHbrgoSaki { IsFinished: true })
                manager.ActChangeSynchronizer.SetLocalPlayerReady();
            __result = Task.CompletedTask;
            return false;
        }
        if (run.CurrentRoom is not RestSiteRoom camp || !Visits.TryGetValue(camp, out var visit) ||
            visit.Local == null || manager.EventSynchronizer.GetLocalEvent() != visit.Local) return true;
        __result = Task.CompletedTask;
        if (visit.Local.IsFinished)
        {
            if (visit.Closing is not { IsCompleted: false }) visit.Closing = Restore(run, camp, visit);
            __result = visit.Closing;
        }
        return false;
    }

    private static async Task Restore(IRunState run, RestSiteRoom camp, Visit visit)
    {
        var sync = RunManager.Instance.EventSynchronizer;
        if (visit.Local != null)
        {
            await sync.AwaitPendingOptionTasks();
            if (!Current(run, camp) || sync.GetLocalEvent() != visit.Local) return;
            foreach (var item in sync.Events) item.EnsureCleanup();
        }
        await PreloadManager.LoadRoomRestSite(run.Act, camp.Options);
        if (!Current(run, camp)) return;
        await camp.Resume(new EventRoom(ModelDb.Event<ThebeginningHbrgoSaki>()), run);
        Visits.Remove(camp);
    }
}
