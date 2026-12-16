using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Powers;

namespace HBRGOSakiMod.Runtime;

public sealed partial class StarterHost
{
    internal static Requirement CurrentMode(Player player)
    {
        var shared = SharedPlay.For(player)?.Mode ?? Requirement.None;
        if (shared == Requirement.Scythe) return shared;
        return Sessions.TryGetValue(player, out var host) && host.Active
            ? SharedRules.FromForm(host.fighter.Stance.Current) : shared;
    }

    internal static BowAttack BowPlan(Player player, bool all, int opponents)
    {
        var mode = CurrentMode(player);
        var active = Sessions.TryGetValue(player, out var host) && host.Active ? host.fighter : null;
        return BowAttack.Plan(mode, all, opponents, active?.Power(Card.DualSwordsEnhancement) > 0,
            active?.Power(Card.Unaccompanied) > 0);
    }

    internal static async Task EnterShared(Player player, SharedCard card, PlayerChoiceContext choices, SharedState state)
    {
        var desired = SharedRules.Mode(card.Spec.Id);
        var current = CurrentMode(player);
        if (desired == Requirement.None || current == desired) return;
        state.Mode = desired;
        if (Sessions.TryGetValue(player, out var host) && host.Active)
        {
            host.fighter.Stance = SharedRules.ChangeMode(host.fighter.Stance, current, desired);
            if (host.fighter.SwitchGivesStrength())
                await PowerCmd.Apply<StrengthPower>(choices, player.Creature, 1, player.Creature, card);
        }
        await RewardCatalog.OnSwitch(player, choices);
    }
}
