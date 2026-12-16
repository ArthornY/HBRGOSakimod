using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    internal SortedDictionary<Member, int> DormantSkills()
    {
        if (string.IsNullOrEmpty(MemoryGardenDampenRestores)) return [];
        try { return JsonSerializer.Deserialize<SortedDictionary<Member, int>>(MemoryGardenDampenRestores) ?? []; }
        catch (JsonException) { return []; }
    }

    internal void DormantSkills(SortedDictionary<Member, int> pending) =>
        MemoryGardenDampenRestores = pending.Count == 0 ? "" : JsonSerializer.Serialize(pending);
}

internal static partial class GardenContent
{
    // A shared permanent order, one temporarily removed skill per kind for Dampen,
    // and a separate combat-only mask for Overwork. Never write the masked hand back as a deck.
    private static Skills Hidden(GardenCard card) =>
        card.Owner.Creature.CombatState?.ContainsCard(card) == true
            ? State(card.Owner).Suppressed.GetValueOrDefault(card.Actor) : default;

    private static Skills Reserved(GardenCard card)
    {
        var hidden = Hidden(card);
        if (ManualActions.Find(card.Owner)?.DormantSkills().TryGetValue(card.Actor, out int id) == true)
            return new Skills(hidden.Mask | 1 << id);
        return hidden;
    }

    private static int[] LearnedOrder(GardenCard card) => card.UpgradeEffectOrder.Take(card.CurrentUpgradeLevel).ToArray();

    private static int[] SavedOrder(ElectronicSoldierManual31O manual, GardenCard card)
    {
        var owned = Owned(manual.Owner, card.Actor) ?? card;
        return new Album(manual.MemoryGardenSharedUpgrades).Effects(card.Actor, LearnedOrder(owned));
    }

    internal static void SyncSkills(GardenCard card)
    {
        if (!card.IsMutable || card.HasBeenRemovedFromState || card.Owner == null ||
            ManualActions.Find(card.Owner) is not { } manual) return;
        card.ApplyOrder(Album.Visible(SavedOrder(manual, card), Hidden(card)));
    }

    private static void Commit(GardenCard card, int[] visible)
    {
        if (ManualActions.Find(card.Owner) is not { } manual) { card.ApplyOrder(visible); return; }
        var full = Album.Merge(card.Actor, SavedOrder(manual, card), visible, Hidden(card));
        Publish(manual, card.Actor, full);
        // Newly generated cards have a combat owner before they have a pile.
        card.ApplyOrder(Album.Visible(full, Hidden(card)));
    }

    internal static void GrantRandomSkills(GardenCard card, int count, Func<int, int> next)
    {
        SyncSkills(card);
        if (count <= 0) return;
        var path = SharedRules.MemoryEffects(card.Actor, count, next, LearnedOrder(card), Reserved(card));
        if (path.Length > card.CurrentUpgradeLevel) Commit(card, path);
    }

    private static int? LoseSkill(GardenCard card, bool forCombat)
    {
        SyncSkills(card);
        var order = LearnedOrder(card);
        Skills blocked = Reserved(card);
        if (forCombat) blocked = new Skills(blocked.Mask & ~Hidden(card).Mask);
        var pool = Album.Removable(card.Actor, order, blocked);
        if (pool.Length == 0) return null;
        int removed = pool.Length == 1 ? pool[0] : pool[card.Owner.RunState.Rng.Niche.NextInt(pool.Length)];
        if (forCombat)
        {
            var state = State(card.Owner);
            var hidden = new Skills(Hidden(card).Mask | 1 << removed);
            state.Suppressed[card.Actor] = hidden;
            if (card.Owner.PlayerCombatState is { } combat)
                foreach (var copy in combat.AllCards.OfType<GardenCard>().Where(c => c.Actor == card.Actor).ToArray())
                    copy.ApplyOrder(Album.Visible(LearnedOrder(copy), hidden));
            card.ApplyOrder(Album.Visible(order, hidden));
        }
        else Commit(card, order.Where(i => i != removed).ToArray());
        return removed;
    }

    internal static void Overwork(GardenCard card)
    {
        if (card.IsMutable && !card.HasBeenRemovedFromState && card.Owner.Creature.CombatState?.ContainsCard(card) == true)
            LoseSkill(card, true);
    }

    private static void Dampen(Player? player)
    {
        if (player?.PlayerCombatState is not { } combat || ManualActions.Find(player) is not { } manual) return;
        var pending = manual.DormantSkills();
        foreach (var card in combat.AllCards.OfType<GardenCard>().DistinctBy(c => c.Actor).ToArray())
        {
            if (pending.ContainsKey(card.Actor) || LoseSkill(card, false) is not { } skill) continue;
            pending[card.Actor] = skill;
            manual.DormantSkills(pending);
        }
    }

    private static void Wake(Player? player)
    {
        if (player == null || ManualActions.Find(player) is not { } manual ||
            string.IsNullOrEmpty(manual.MemoryGardenDampenRestores)) return;
        var pending = manual.DormantSkills();
        foreach (var (member, skill) in pending.ToArray())
        {
            if (!Enum.IsDefined(member)) continue;
            int[] known = new Album(manual.MemoryGardenSharedUpgrades).Effects(member);
            if (!known.Contains(skill))
            {
                if (!Skills.Read(known).Allows(member, skill)) continue;
                Publish(manual, member, [.. known, skill]);
            }
            pending.Remove(member);
        }
        manual.DormantSkills(pending);
    }

    [HarmonyPatch(typeof(CombatState), "AddCard", typeof(CardModel))]
    private static class CombatSkills
    {
        private static void Postfix(CardModel card)
        {
            if (card is GardenCard memory) SyncSkills(memory);
        }
    }

    [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.Upgrade), typeof(IEnumerable<CardModel>), typeof(CardPreviewStyle))]
    private static class OrdinaryUpgrades
    {
        private static void Prefix(ref IEnumerable<CardModel> cards) =>
            cards = cards.Where(card => card is not GardenCard);
    }

    [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.Downgrade))]
    private static class OrdinaryDowngrade
    {
        private static bool Prefix(CardModel card)
        {
            if (card is not GardenCard model || !card.IsMutable || card.HasBeenRemovedFromState ||
                card.Owner is not { } owner || !(owner.RunState.ContainsCard(card) ||
                    owner.Creature.CombatState?.ContainsCard(card) == true)) return true;
            if (!CombatManager.Instance.IsEnding && LoseSkill(model, false).HasValue && model.Pile?.Type == PileType.Deck)
                owner.RunState.CurrentMapPointHistoryEntry?.GetEntry(owner.NetId).DowngradedCards.Add(model.Id);
            return false;
        }
    }

    // Native Dampen iterates each physical card. Garden keeps one record per character.
    // The two vanilla random downgrades also exclude Garden cards from their draw.
    [HarmonyPatch]
    private static class OrdinaryCandidates
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var game = typeof(CardModel).Assembly;
            foreach (var (type, method) in new[]
            {
                (typeof(DampenPower), "AfterApplied"),
                (game.GetType("MegaCrit.Sts2.Core.Models.Events.WelcomeToWongos"), "Leave"),
                (game.GetType("MegaCrit.Sts2.Core.Models.Events.Reflections"), "TouchAMirror")
            })
            {
                if (type == null) continue;
                foreach (var closure in type.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                    foreach (var predicate in AccessTools.GetDeclaredMethods(closure))
                        if (predicate.Name.StartsWith("<" + method + ">", StringComparison.Ordinal) &&
                            predicate.ReturnType == typeof(bool) && predicate.GetParameters() is [{ ParameterType: var input }] &&
                            input == typeof(CardModel)) yield return predicate;
            }
        }
        private static void Postfix(CardModel __0, ref bool __result)
        {
            if (__0 is GardenCard) __result = false;
        }
    }

    [HarmonyPatch(typeof(DampenPower), nameof(DampenPower.AfterApplied))]
    private static class DampenStart
    {
        private static void Postfix(DampenPower __instance) => Dampen(__instance.Owner?.Player);
    }
    [HarmonyPatch(typeof(DampenPower), nameof(DampenPower.AfterRemoved))]
    private static class DampenEnd
    {
        private static void Postfix(Creature oldOwner) => Wake(oldOwner.Player);
    }
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCombatEnd))]
    private static class RestoreAfterBattle
    {
        private static void Prefix(ICombatState combatState)
        {
            foreach (var player in combatState.Players) Wake(player);
        }
    }
    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.Reset))]
    private static class RestoreOnReset
    {
        private static void Prefix(CombatManager __instance)
        {
            if (__instance.DebugOnlyGetState() is { } combat)
                foreach (var player in combat.Players) Wake(player);
        }
    }
}
