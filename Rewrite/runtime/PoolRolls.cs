using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public sealed partial class StarterHost
{
    // Garden and shared cards belong to the player who played them. Reserve
    // consumable bonuses before effects can trigger another card.
    internal static RollResult RollPool(CardPlay play, SharedState state, RollRequest request)
    {
        var card = play.Card;
        var player = card.Owner;
        var self = player.Creature;
        var traits = request.Traits;
        if (player.Character is Hero31O) traits |= RollTraits.Saki31O;
        if (card.IsDupe) traits |= RollTraits.Copy;
        if (2L * self.CurrentHp < self.MaxHp) traits |= RollTraits.BelowHalfLife;
        traits |= CurrentMode(player) switch
        {
            Requirement.Bow => RollTraits.Bow,
            Requirement.Dual => RollTraits.DualSwords,
            _ => RollTraits.None
        };
        IReadOnlyList<RollModifier> modifiers;
        if (Sessions.TryGetValue(player, out var host) && host.Active)
        {
            modifiers = host.Modifiers(play);
            if (host.fighter.MagicMode) traits |= RollTraits.MagicSword;
            if (host.fighter.Power(Card.Fortissimo) > 0) traits |= RollTraits.Fortissimo;
            if (host.fighter.Power(Card.Cadenza) > 0)
            {
                traits |= RollTraits.Cadenza;
                host.fighter.ConsumeCadenza();
            }
        }
        else
        {
            modifiers = [.. EquipmentContent.Roll(player, card.Type), new("Garden", GardenContent.RollBonus(player))];
        }
        if (ThirtyABridge.Battle(player) is { } phantom)
            modifiers = [.. modifiers, new("Phantom", phantom.RollFlat, ModifierType.Flat)];
        var prepared = request with
        {
            Traits = traits, Charge = state.Charge,
            EnergySpent = play.IsFirstInSeries && !play.IsAutoPlay ? play.Resources.EnergySpent : 0,
            Advantage = request.Advantage + (player.GetRelic<GuideLittleHand>() is { Available: true } ? 1 : 0),
            Modifiers = [.. request.Modifiers, .. modifiers]
        };
        if (player.GetRelic<Millsage>()?.Live is { } guns)
            prepared = guns.AdjustRoll(prepared, play.IsFirstInSeries && !play.IsAutoPlay);
        return RollControl.Create(player).Roll(state.Prepare(prepared));
    }

    internal static async Task SettlePool(PlayerChoiceContext choices, CardPlay play, RollResult score)
    {
        var player = play.Card.Owner;
        var self = player.Creature;
        if (self.CombatState is not { } battle || SharedPlay.For(player) is not { } shared) return;
        var payout = new SoulPayout().Add(score);
        var active = Sessions.TryGetValue(player, out var host) && host.Active ? host.fighter : null;
        if (player.GetRelic<Millsage>()?.Live is { } guns)
            await guns.SettleShared(choices, score.Best.Critical);
        else shared.Charge = payout.ChargeAfter(shared.Charge, active?.Power(Card.Fermata) > 0);
        if (active is { MagicMode: false })
            active.GainHearts(payout.HeartsGained(active.Hearts, active.HeartFactor == 2, active.BonusCapacity), scaled: true);
        if (ManualActions.Find(player) is { } book) book.Senses = payout.Credit(book.Senses);
        bool Live() => self.IsAlive && self.CombatState == battle && battle.HittableEnemies.Count > 0;
        await payout.Fragments.ResolveAsync(Live,
            async n => await HostCommands.Damage(choices, self, n, ValueProp.Unpowered, self, null),
            async n =>
            {
                foreach (var enemy in battle.HittableEnemies.ToArray())
                    await FragilePower.Apply(choices, enemy, n, self, play.Card);
            }, async n => await CardPileCmd.Draw(choices, n, player));
        if (!Live()) return;
        int draw = score.Bonus.Draw;
        if (active != null && score.Best.Critical)
        {
            draw += active.Power(Card.Improvisation);
            int block = active.Power(Card.Accent);
            if (block > 0) await CreatureCmd.GainBlock(self, block, ValueProp.Move, play);
        }
        if (score.Bonus.Energy > 0 && Live()) await PlayerCmd.GainEnergy(score.Bonus.Energy, player);
        if (draw > 0 && Live()) await CardPileCmd.Draw(choices, draw, player);
    }
}
