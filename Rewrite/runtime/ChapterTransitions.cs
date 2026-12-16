using System.Runtime.CompilerServices;
using HarmonyLib;
using HBRGOSakiMod.Chapter;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Saves;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
internal static class ChapterTransitions
{
    private sealed class Stage
    {
        internal Task? Pending;
        internal AbstractRoom? Voted;
    }

    private static readonly ConditionalWeakTable<RunState, Stage> Stages = new();

    private static bool FinalRoom(RunState run) => run.CurrentRoomCount == 1 &&
        run.CurrentRoom is CombatRoom { IsPreFinished:true, RoomType:RoomType.Boss } &&
        run.Map != null && run.CurrentMapCoord == (run.Map.SecondBossMapPoint ?? run.Map.BossMapPoint).coord;

    private static bool Extend(RunState run)
    {
        if (!Journey.Extend(run.GameMode == GameMode.Standard, run.Players.Any(WorldBattle.IsHero), run.IsGameOver,
            run.Acts.Any(a => a is HbrgoActFour), run.CurrentActIndex, run.Acts.Count)) return false;
        var set = AccessTools.PropertySetter(typeof(RunState), nameof(RunState.Acts));
        if (set == null) return false;
        var chapter = (HbrgoActFour)ModelDb.Act<HbrgoActFour>().ToMutable();
        var progress = ChapterContent.Progress;
        bool multiplayer = run.Players.Count > 1;
        // Do not advance the run's reward or map streams to generate the extra chapter.
        var rng = new Rng(run.Rng.Seed ^ 0x48425234u);
        chapter.GenerateRooms(rng, run.UnlockState, multiplayer);
        chapter.SetAncient();
        chapter.SetBossEncounter(WorldContent.Encounter(progress.Boss(multiplayer, rng.NextBool())));
        set.Invoke(run, [Array.AsReadOnly(run.Acts.Append(chapter).ToArray())]);
        ChapterContent.Save(progress.Start(multiplayer));
        return true;
    }

    [HarmonyPatch(typeof(RunManager), "EnterNextAct"), HarmonyPrefix]
    private static bool Advance(RunManager __instance, ref Task __result)
    {
        if (__instance.DebugOnlyGetState() is not { } run) return true;
        if (run.Act is not HbrgoActFour)
        {
            if (FinalRoom(run)) Extend(run);
            return true;
        }
        return End(__instance, run, ref __result);
    }

    [HarmonyPatch(typeof(RunManager), "WinRun"), HarmonyPrefix]
    private static bool Victory(RunManager __instance, ref Task __result)
    {
        if (__instance.DebugOnlyGetState() is not { } run || run.Players.Count != 1) return true;
        if (run.Act is HbrgoActFour) return End(__instance, run, ref __result);
        if (!Extend(run)) return true;
        var stage = Stages.GetOrCreateValue(run);
        stage.Pending = __result = __instance.EnterAct(run.Acts.Count - 1);
        return false;
    }

    private static bool End(RunManager manager, RunState run, ref Task result)
    {
        var stage = Stages.GetOrCreateValue(run);
        if (stage.Pending is { IsCompleted:false } pending)
        {
            result = pending;
            return false;
        }
        bool atDoor = run.CurrentRoom is EventRoom { CanonicalEvent:InsidethedoorHbrgoSaki };
        var events = manager.EventSynchronizer.Events;
        bool ready = atDoor && events.Any() && events.All(e => e.IsFinished);
        if (atDoor && !ready)
        {
            result = Task.CompletedTask;
            return false;
        }
        var fight = run.CurrentRoom as CombatRoom;
        var before = ChapterContent.Progress;
        var next = Journey.Finish(run.CurrentRoomCount == 1, fight is { IsPreFinished:true, RoomType:RoomType.Boss },
            fight?.Encounter is NararaShibaBoss, before.Narara, ready);
        if (next == Ending.Normal) return true;
        if (fight?.Encounter is FlatHandBoss or SkullFeatherBoss)
        {
            var hero = LocalContext.GetMe(run)?.Character switch
            {
                Hero31O => Traveler.ThirtyOneO,
                HbrgoSaki30A => Traveler.ThirtyA,
                _ => Traveler.Other
            };
            ChapterContent.Save(before.Defeat(fight.Encounter is FlatHandBoss, hero));
        }
        EventModel destination = next == Ending.Door ? ModelDb.Event<InsidethedoorHbrgoSaki>() : ModelDb.Event<TheArchitect>();
        stage.Pending = result = Visit(manager, run, destination);
        return false;
    }

    private static async Task Visit(RunManager manager, RunState run, EventModel model)
    {
        await manager.EventSynchronizer.AwaitPendingOptionTasks();
        var room = new EventRoom(model);
        var transition = NGame.Instance?.Transition;
        if (transition != null) await transition.RoomFadeOut();
        try
        {
            AccessTools.Method(typeof(RunManager), "ClearScreens").Invoke(manager, null);
            await (Task)AccessTools.Method(typeof(RunManager), "ExitCurrentRooms").Invoke(manager, null)!;
            if (run.CurrentMapPointHistoryEntry is { } history && history.Rooms.All(r => r.ModelId != room.ModelId))
                history.Rooms.Add(new MapPointRoomHistoryEntry { ModelId=room.ModelId, RoomType=room.RoomType });
            await SaveManager.Instance.SaveRun(room);
            if (manager.CombatReplayWriter is { IsEnabled:true } writer) writer.RecordInitialState(manager.ToSave(room));
            await manager.EnterRoom(room);
        }
        finally
        {
            if (transition != null) await transition.RoomFadeIn();
        }
    }

    // A second synchronized proceed happens in the same act after the door.
    // Reset the latch once for this room, never once per remote vote.
    [HarmonyPatch(typeof(ActChangeSynchronizer), nameof(ActChangeSynchronizer.OnPlayerReady)), HarmonyPrefix]
    private static void Vote(ActChangeSynchronizer __instance, Player player)
    {
        if (player.RunState is not RunState { Act:HbrgoActFour } run || run.CurrentRoom is not { } current) return;
        if (current is EventRoom { CanonicalEvent:InsidethedoorHbrgoSaki })
        {
            if (RunManager.Instance.EventSynchronizer.GetEventForPlayer(player)?.IsFinished != true) return;
        }
        else if (current is not CombatRoom { Encounter:NararaShibaBoss }) return;
        var stage = Stages.GetOrCreateValue(run);
        if (stage.Voted == current) return;
        stage.Voted = current;
        AccessTools.Field(typeof(ActChangeSynchronizer), "_lastTransitioningActIndex")?.SetValue(__instance, -1);
    }

    [HarmonyPatch(typeof(NRewardsScreen), "OnProceedButtonPressed"), HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static bool Resume(bool ____isTerminal, IRunState ____runState, NProceedButton ____proceedButton)
    {
        if (!____isTerminal || ____runState is not { Act:HbrgoActFour, CurrentRoomCount: >1,
            CurrentRoom:CombatRoom { IsPreFinished:true, ShouldResumeParentEventAfterCombat:true, Encounter:NararaShibaBoss } })
            return true;
        ____proceedButton.Disable();
#if STS2_0115
        RunManager.Instance.ProceedFromTerminalRewardsScreen();
#else
        TaskHelper.RunSafely(RunManager.Instance.ProceedFromTerminalRewardsScreen());
#endif
        return false;
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), nameof(NRestSiteCharacter._Ready))]
internal static class ChapterCamp
{
    // The vanilla character animation has only three act indices. Scope
    // the fallback to its synchronous scene setup, including exceptional exits.
    private static void Prefix(NRestSiteCharacter __instance, out RunState? __state)
    {
        __state = __instance.Player?.RunState is RunState { Act:HbrgoActFour } run ? run : null;
        if (__state != null) AccessTools.Field(typeof(RunState), "_currentActIndex")?.SetValue(__state, 2);
    }

    private static void Finalizer(RunState? __state)
    {
        if (__state != null) AccessTools.Field(typeof(RunState), "_currentActIndex")?.SetValue(__state, 3);
    }
}
