using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

// Pin only future previews. An unvisited chest behind the party ceases
// reserving anything without a round trip through the live relic bag.
internal static class GardenTreasure
{
    private sealed class Chest(RunState run)
    {
        internal RunState Run { get; } = run;
        internal Queue<string> Forecast { get; } = new(GardenScout.Here(run)?.Loot ?? []);
        internal HashSet<ModelId> Visible { get; } = [];
        internal HashSet<ulong> Asked { get; } = [];
        internal Task LastChoice { get; set; } = Task.CompletedTask;
    }
    private sealed class Award
    {
        internal readonly TaskCompletionSource<RelicModel> Selection =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly HashSet<RelicGrabBag> Mirrors = new(ReferenceEqualityComparer.Instance);
        internal RelicModel? Selected;
        internal void Commit(RelicModel selected)
        {
            Selected = selected;
            foreach (var bag in Mirrors) bag.MoveToFallback(selected);
            Mirrors.Clear();
        }
    }
    private static readonly ConditionalWeakTable<TreasureRoomRelicSynchronizer, Chest> Rooms = new();
    private static readonly ConditionalWeakTable<RelicModel, Award> Awards = new();
    private static readonly AsyncLocal<Chest?> Generating = new();
    private static readonly AsyncLocal<bool> Granting = new();
    internal static bool InsideGrant => Granting.Value;

    [HarmonyPatch(typeof(TreasureRoomRelicSynchronizer), nameof(TreasureRoomRelicSynchronizer.BeginRelicPicking))]
    private static class Begin
    {
        private static void Prefix(TreasureRoomRelicSynchronizer __instance)
        {
            Rooms.Remove(__instance);
            Generating.Value = null;
            if (RunManager.Instance.DebugOnlyGetState() is not { CurrentRoom: TreasureRoom } run ||
                !run.Players.Any(WorldBattle.IsHero)) return;
            var chest = new Chest(run);
            Rooms.Add(__instance, chest);
            Generating.Value = chest;
        }
        private static void Postfix(TreasureRoomRelicSynchronizer __instance)
        {
            if (Generating.Value is { } chest)
                foreach (var relic in __instance.CurrentRelics ?? []) chest.Visible.Add(relic.Id);
        }
        private static void Finalizer() => Generating.Value = null;
    }

    [HarmonyPatch(typeof(RelicGrabBag), nameof(RelicGrabBag.PullFromFront), typeof(RelicRarity), typeof(IRunState))]
    private static class PreviewedDraw
    {
        private static bool Prefix(RelicGrabBag __instance, IRunState runState, ref RelicModel __result)
        {
            if (Generating.Value is not { } chest || chest.Run != runState ||
                __instance != chest.Run.SharedRelicGrabBag || !chest.Forecast.TryDequeue(out var id)) return true;
            var model = GardenScout.Relic(id);
            if (model == null || !__instance.Contains(model) || !model.IsAllowed(runState) ||
                runState.Players.Any(p => p.Relics.Any(r => r.Id == model.Id))) return true;
            __instance.Remove(model);
            __result = model;
            return false;
        }
    }

    private static void Filter(RelicGrabBag bag, IRunState state, ref Func<RelicModel, bool>? filter)
    {
        if (state is not RunState run || bag != run.SharedRelicGrabBag || !run.Players.Any(p => p.GetRelic<Garden31D>() != null))
            return;
        var original = filter;
        filter = r => !GardenScout.Reserved(run, r.Id.Entry) && (original?.Invoke(r) ?? true);
    }

    [HarmonyPatch(typeof(RelicGrabBag), nameof(RelicGrabBag.PullFromFront), typeof(RelicRarity),
        typeof(Func<RelicModel, bool>), typeof(IRunState))]
    private static class Front
    {
        private static void Prefix(RelicGrabBag __instance, ref Func<RelicModel, bool>? filter, IRunState runState) =>
            Filter(__instance, runState, ref filter);
    }
    [HarmonyPatch(typeof(RelicGrabBag), nameof(RelicGrabBag.PullFromBack), typeof(RelicRarity),
        typeof(Func<RelicModel, bool>), typeof(IRunState))]
    private static class Back
    {
        private static void Prefix(RelicGrabBag __instance, ref Func<RelicModel, bool>? filter, IRunState runState) =>
            Filter(__instance, runState, ref filter);
    }

    // The game distributes all multiplayer votes first. Queue at most one
    // native relic choice per recipient after that distribution is known.
    [HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Obtain), typeof(RelicModel), typeof(Player), typeof(int))]
    private static class Choose
    {
        private static bool Prefix(RelicModel relic, Player player, int index, ref Task<RelicModel> __result)
        {
            if (Granting.Value || player.RunState is not RunState { CurrentRoom: TreasureRoom } run ||
                RunManager.Instance.TreasureRoomRelicSynchronizer is not { } sync ||
                !Rooms.TryGetValue(sync, out var chest) || chest.Run != run || !chest.Visible.Contains(relic.Id) ||
                !GardenContent.Knows(player, Member.Isuzu, 6)) return true;
            if (Awards.TryGetValue(relic, out var prior))
            {
                __result = prior.Selection.Task;
                return false;
            }
            if (!chest.Asked.Add(player.NetId)) return true;
            var ticket = new Award();
            Awards.Add(relic, ticket);
            chest.LastChoice = Resolve(chest.LastChoice, chest, ticket, player, relic, index);
            __result = ticket.Selection.Task;
            return false;
        }
    }
    private static async Task Resolve(Task previous, Chest chest, Award award, Player player, RelicModel original, int index)
    {
        RelicModel selected = original;
        RelicModel? extra = null;
        try
        {
            await previous;
            var run = chest.Run;
            if (run.CurrentRoom is TreasureRoom && GardenContent.Knows(player, Member.Isuzu, 6))
            {
                var rarity = RelicFactory.RollRarity(run.Rng.TreasureRoomRelics);
                extra = run.SharedRelicGrabBag.PullFromFront(rarity, r => !chest.Visible.Contains(r.Id), run);
                if (extra != null)
                {
                    var chosen = await RelicSelectCmd.FromChooseARelicScreen(player, [original, extra]);
                    if (chosen?.Id == extra.Id && GardenContent.Knows(player, Member.Isuzu, 6))
                        selected = extra.ToMutable();
                }
            }
            award.Commit(selected);
            Granting.Value = true;
            try { award.Selection.TrySetResult(await RelicCmd.Obtain(selected, player, index)); }
            finally { Granting.Value = false; }
        }
        catch (Exception error) { award.Selection.TrySetException(error); }
        finally
        {
            if (extra != null) GiveBack(chest.Run, selected == original ? extra : original);
        }
    }

    private static void GiveBack(RunState run, RelicModel unused)
    {
        var bag = run.SharedRelicGrabBag;
        var model = ModelDb.GetById<RelicModel>(unused.Id);
        if (bag.Contains(model) || run.Players.Any(p => p.Relics.Any(r => r.Id == model.Id))) return;
        var saved = bag.ToSerializable();
        if (!saved.RelicIdLists.TryGetValue(model.Rarity, out var list)) saved.RelicIdLists[model.Rarity] = list = [];
        if (list.Contains(model.Id)) return;
        list.Add(model.Id);
        bag.LoadFromSerializable(saved);
    }

    [HarmonyPatch(typeof(RelicGrabBag), nameof(RelicGrabBag.MoveToFallback))]
    private static class DeferFallback
    {
        private static bool Prefix(RelicGrabBag __instance, ref RelicModel toRemove)
        {
            if (!Awards.TryGetValue(toRemove, out var ticket)) return true;
            if (ticket.Selected != null) { toRemove = ticket.Selected; return true; }
            ticket.Mirrors.Add(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(NRelicInventory), nameof(NRelicInventory.AnimateRelic))]
    private static class DeferAnimation
    {
        private static bool Prefix(NRelicInventory __instance, RelicModel relic, Vector2? startPosition, Vector2? startScale)
        {
            if (!Awards.TryGetValue(relic, out var ticket) || ticket.Selected == relic) return true;
            TaskHelper.RunSafely(Show(__instance, ticket.Selection.Task, startPosition, startScale));
            return false;
        }
        private static async Task Show(NRelicInventory inventory, Task<RelicModel> grant, Vector2? point, Vector2? scale)
        {
            var model = await grant;
            if (GodotObject.IsInstanceValid(inventory) && inventory.IsInsideTree()) inventory.AnimateRelic(model, point, scale);
        }
    }
}
