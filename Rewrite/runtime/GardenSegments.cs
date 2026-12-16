using System.Runtime.CompilerServices;
using HarmonyLib;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

internal static partial class GardenContent
{
    internal static bool AllowedAgain(CardModel origin) => origin is GardenCard
        { Actor: Member.Tsukasa, IsMutable: true, HasBeenRemovedFromState: false, Pile.Type: PileType.Deck } card &&
        card.U(1) && card.ProposalStage >= 0;

    internal static bool IsExtra(Player player) =>
        DriveHost.CurrentToken(player) != null || CombatManager.Instance.PlayersTakingExtraTurn.Contains(player);

    private static readonly ConditionalWeakTable<CardPlay, GardenHits> Plans = new();
    private static readonly ConditionalWeakTable<AttackCommand, Bonus> Commands = new();
    private sealed record Bonus(int Amount);

    internal static void BeginHits(CardPlay play, GardenBattle state)
    {
        var source = play.Card;
        var owner = source.Owner;
        if (source.Type != CardType.Attack || owner.Creature.CombatState is not { } battle ||
            battle.CurrentSide != CombatSide.Player && DriveHost.CurrentToken(owner) == null) return;
        if (!state.FirstAttackSpent && state.FirstAttack == null) state.FirstAttack = source;
        bool first = !state.FirstAttackSpent && state.FirstAttack == source;
        state.ActiveAttacks[source] = play;
        Plans.AddOrUpdate(play, new GardenHits(first && owner.GetRelic<Garden31E>() is { IsMelted: false } &&
            Team(owner).Count(Squad.E31) >= 2,
            IsExtra(owner) && Knows(owner, Member.Tsukasa, 6), play.IsFirstInSeries ? play.Resources.EnergySpent : 0));
        if (play.IsLastInSeries && first) state.FirstAttackSpent = true;
    }

    // Once for each attack command. A single all-enemies command receives the same count on each target.
    internal static int AdditionalHits(CardPlay play)
    {
        if (!Plans.TryGetValue(play, out var plan)) return 0;
        var state = State(play.Card.Owner);
        int inherited = state.Combo + state.NextHits;
        state.Combo = state.NextHits = 0;
        return plan.Next() + inherited;
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.ModifyAttackHitCount))]
    private static class NativeHits
    {
        private static void Postfix(AttackCommand attackCommand, ref decimal __result)
        {
            if (attackCommand.ModelSource is not CardModel { IsMutable: true, Type: CardType.Attack } card ||
                card.Owner is not { } player || attackCommand.Attacker != player.Creature ||
                !State(player).ActiveAttacks.TryGetValue(card, out var play)) return;
            __result += Commands.GetValue(attackCommand, _ => new(AdditionalHits(play))).Amount;
        }
    }
}
