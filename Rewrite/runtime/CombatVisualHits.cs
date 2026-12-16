using Godot;
using HarmonyLib;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace HBRGOSakiMod.Runtime;

internal static partial class CombatVisual
{
    private static readonly AsyncLocal<Volley?> Slot = new();
    internal static Volley? Active => Slot.Value is { Closed: false } volley ? volley : null;
    private static bool Alive(Node? node) =>
        node != null && GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion();

    internal sealed class Volley(Player owner, NCombatRoom room)
    {
        internal readonly Player Owner = owner;
        internal readonly HitFigures<Creature> Damage = new();
        private readonly Dictionary<Creature, Vector2> points = [];
        private readonly HashSet<(object, string)> played = [];
        private readonly List<Node> early = [];
        internal bool Closed;
        internal bool CanPlay(object who, string cue) => played.Add((who, cue)) || !Damage.Combined;
        internal void Remember(Node? child)
        {
            if (child != null && !Damage.Combined) early.Add(child);
        }

        internal void Observe(Creature target, decimal amount, bool segment)
        {
            Damage.Report(target, amount, segment);
            if (!points.ContainsKey(target) && Alive(room) && room.GetCreatureNode(target) is { } node && Alive(node))
                points[target] = node.VfxSpawnPosition + Vector2.Up * 100;
        }

        internal void Finish()
        {
            if (Closed) return;
            Closed = true;
            if (!Damage.Combined || !Alive(room) || NCombatRoom.Instance != room) return;
            // A dynamic barrage can cross the threshold mid-animation.
            foreach (var node in early)
                if (Alive(node)) node.QueueFree();
            foreach (var (target, amount) in Damage.Totals)
                if (points.TryGetValue(target, out var at)) Number(room, at, amount, false);
        }

        internal async Task Follow(Task action)
        {
            try { await action; }
            finally { Safe(Finish); }
        }
    }

    private static void Safe(Action draw)
    {
        try { draw(); }
        catch (Exception error) { GD.PushWarning("[HBRGOSakiMod] Combat visual skipped. " + error.Message); }
    }

    internal static void Begin(CardModel card, out Volley? state)
    {
        state = null;
        if (Active != null || !card.IsMutable || card.Owner is not { } player || !WorldBattle.IsHero(player) ||
            TestMode.IsOn || NCombatRoom.Instance is not { } room || !Alive(room)) return;
        state = Slot.Value = new Volley(player, room);
    }

    internal static void End(Volley? state, ref Task action)
    {
        if (state == null) return;
        if (Slot.Value == state) Slot.Value = null;
        if (action is { IsCompleted: false }) action = state.Follow(action);
        else Safe(state.Finish);
    }

    internal static void Expected(decimal hits) => Active?.Damage.Expect(hits);
    internal static bool Unique(object key, string effect) => Active?.CanPlay(key, effect) != false;

    internal static void Settled(Player source, Creature target, HitResult result)
    {
        decimal guard = result.BlockSpent + result.DpDamage;
        if (guard <= 0 || TestMode.IsOn) return;
        Safe(() =>
        {
            if (NCombatRoom.Instance is not { } room || !Alive(room)) return;
            var batch = Active?.Owner == source ? Active : null;
            // An HP hit will be counted when the actual native number is emitted.
            batch?.Observe(target, guard, result.HpDamage <= 0);
            if (room.GetCreatureNode(target) is not { } node || !Alive(node)) return;
            if (result.BrokeDp && NBlockSparkVfx.Create(target) is { } crack) room.CombatVfxContainer.AddChild(crack);
            if (batch?.Damage.Combined != true)
            {
                var number = Number(room, node.VfxSpawnPosition + Vector2.Up * 100, guard, true);
                batch?.Remember(number);
            }
            if (result.HpDamage == 0 && !result.BrokeDp && NHitSparkVfx.Create(target) is { } flash)
                room.CombatVfxContainer.AddChild(flash);
        });
    }

    private static readonly System.Reflection.FieldInfo? Display = AccessTools.Field(typeof(NDamageNumVfx), "_text");
    private static NDamageNumVfx? Number(NCombatRoom room, Vector2 point, decimal damage, bool shield)
    {
        var number = NDamageNumVfx.Create(point, (int)Math.Clamp(damage, 0, int.MaxValue));
        if (number == null) return null;
        Display?.SetValue(number, PlayDamage<Player>.Display(damage));
        if (shield) number.SelfModulate = new Color("8deaff");
        room.CombatVfxContainer.AddChild(number);
        return number;
    }

    internal static bool Native(Creature target, DamageResult result)
    {
        if (!target.IsEnemy || Active is not { } batch) return true;
        Safe(() => batch.Observe(target,
            (decimal)result.UnblockedDamage + result.OverkillDamage + result.BlockedDamage, true));
        return !batch.Damage.Combined;
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class CombatVolley
{
    private static void Prefix(CardModel __instance, out CombatVisual.Volley? __state) =>
        CombatVisual.Begin(__instance, out __state);
    private static void Finalizer(CombatVisual.Volley? __state, ref Task __result) => CombatVisual.End(__state, ref __result);
}

[HarmonyPatch(typeof(NDamageNumVfx), nameof(NDamageNumVfx.Create), typeof(Creature), typeof(DamageResult))]
internal static class DamageFigures
{
    private static bool Prefix(Creature __0, DamageResult __1) => CombatVisual.Native(__0, __1);
    private static void Postfix(Creature __0, NDamageNumVfx? __result)
    {
        if (__0.IsEnemy) CombatVisual.Active?.Remember(__result);
    }
}

[HarmonyPatch]
internal static class BarrageEffects
{
    [HarmonyPatch(typeof(Hook), nameof(Hook.ModifyAttackHitCount)), HarmonyPostfix]
    private static void Count(decimal __result) => CombatVisual.Expected(__result);

    [HarmonyPatch(typeof(NGame), nameof(NGame.DoHitStop)), HarmonyPrefix]
    private static bool Pause(NGame __instance) => CombatVisual.Unique(__instance, "stop");

    [HarmonyPatch(typeof(NGame), nameof(NGame.ScreenShake)), HarmonyPrefix]
    private static bool Shake(NGame __instance) => CombatVisual.Unique(__instance, "shake");

    [HarmonyPatch(typeof(NHitSparkVfx), nameof(NHitSparkVfx.Create)), HarmonyPrefix]
    private static bool Spark(Creature __0) => CombatVisual.Unique(__0, "impact");

    [HarmonyPatch(typeof(NBlockSparkVfx), nameof(NBlockSparkVfx.Create)), HarmonyPrefix]
    private static bool Block(Creature __0) => CombatVisual.Unique(__0, "guard");

    [HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.TriggerAnim)), HarmonyPrefix]
    private static bool Trigger(Creature __0, string __1, ref Task __result)
    {
        if (__1 is not ("Attack" or "Hit") || CombatVisual.Unique(__0, __1)) return true;
        __result = Task.CompletedTask;
        return false;
    }

    [HarmonyPatch(typeof(Cmd), nameof(Cmd.CustomScaledWait), typeof(float), typeof(float), typeof(bool), typeof(CancellationToken)), HarmonyPrefix]
    private static bool Wait(float __0, float __1, CancellationToken __3, ref Task __result)
    {
        // Only bypass short combat pacing waits, leaving interactive prompts and death transitions alone.
        if (__0 > .1f || __1 > .2f || CombatVisual.Active?.Damage.Combined != true) return true;
        __result = __3.IsCancellationRequested ? Task.FromCanceled(__3) : Task.CompletedTask;
        return false;
    }
}
