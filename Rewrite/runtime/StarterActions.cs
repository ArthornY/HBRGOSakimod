using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public sealed partial class StarterHost
{
    private bool rain, redirect;
    private int shields, evasions;
    public static bool RainActive(Player owner) => Sessions.TryGetValue(owner, out var host) && host.rain;

    public static decimal ReduceHit(Player owner, decimal amount, ValueProp props, bool dryRun)
    {
        amount = GardenContent.Defend(owner, amount, props, dryRun);
        if (amount <= 0 || !props.IsPoweredAttack() || !Sessions.TryGetValue(owner, out var host)) return amount;
        var hit = new Hit(amount) { AttackPercent = host.rain ? -50 : 0 };
        if (host.shields > 0)
            hit = hit.WithStrongestShield(host.shields, host.RollShield(amount, props, dryRun));
        decimal net = hit.AttackMultiplier == 1 ? amount : decimal.Floor(amount * hit.AttackMultiplier);
        if (host.countering != null && !host.payForFeint && net > 0)
        {
            if (!props.HasFlag(ValueProp.Unblockable) && net < host.Self.Block)
            {
                if (!dryRun) host.RewardFeint();
                return 0;
            }
            if (!dryRun) host.payForFeint = true;
        }
        return net;
    }

    public Hit ModifyHit(Creature enemy, Hit hit)
    {
        hit = hit with { TemporaryPercent = hit.TemporaryPercent + (DriveHost.DamageFactor(owner) - 1) * 100 };
        return FragilePower.ModifyHit(enemy, hit, board.Read(enemy).BreakTurns > 0);
    }

    public async ValueTask HitSelf(PlayerChoiceContext choices, int damage)
    {
        // The deflector intercepts damage in the player's normal damage pipeline.
        if (Active && damage > 0)
            await HostCommands.Damage(choices, Self, damage, ValueProp.Unpowered, Self, null);
    }

    public void RolledHearts(int amount) => fighter.GainHearts(amount, scaled: true);

    public async ValueTask Apply(PlayerChoiceContext choices, CardPlay play, Effect effect)
    {
        if (!Active) return;
        switch (effect)
        {
            case Enter entering:
                if (SharedPlay.For(owner) is { } forms)
                    forms.Mode = HBRGOSakiMod.Shared.SharedRules.FromForm(entering.Form);
                if (fighter.SwitchGivesStrength())
                    await PowerCmd.Apply<StrengthPower>(choices, Self, 1, Self, play.Card);
                await RewardCatalog.OnSwitch(owner, choices);
                return;
            case Status buff:
                fighter.Apply(buff);
                if (buff.Source == Card.DoublePowers)
                    foreach (var enemy in board.Battle.HittableEnemies)
                        board.Store(enemy, board.Read(enemy).ConfigureDestruction(fighter.Power(buff.Source) + board.EquipmentCap));
                return;
            case ActionEffect action:
                await Command(choices, play, action);
                return;
            default: throw new InvalidOperationException($"Unexpected host effect {effect}");
        }
    }

    private async Task Command(PlayerChoiceContext choices, CardPlay play, ActionEffect action)
    {
        int n = action.Amount;
        switch (action.Kind)
        {
            case ActionKind.Swordheart:
                if (n > 0) fighter.GainHearts(n);
                else fighter.SpendHearts(-n);
                break;
            case ActionKind.Charge: fighter.AddCharge(n); break;
            case ActionKind.GrowCard: Track((ThirtyOneOModel)play.Card).Growth += n; break;
            case ActionKind.OverdrivePercent:
                if (owner.GetRelic<Overclock>() is { } clock) clock.Drive = clock.Drive.ChangeProgress(n);
                break;
            case ActionKind.ExtraInitialDestruction:
                if (play.Target is { IsAlive: true } enemy)
                    board.AddMomentum(enemy, n);
                break;
            case ActionKind.Fragile:
                var targets = board.Battle.HittableEnemies.Where(c =>
                    action.Target == Target.AllEnemies || play.Target == c).ToArray();
                foreach (var target in targets) await FragilePower.Apply(choices, target, n, Self, play.Card);
                break;
            case ActionKind.EnterMagicSword: await Open(); break;
            case ActionKind.Escape:
                fighter.Retreat();
                await RemoveFeints();
                break;
            case ActionKind.TriggerLuckySeven: await AutoFinish(choices, false, n, false); break;
            case ActionKind.StrongestShield: shields += n; break;
            case ActionKind.Evade: evasions += n; break;
            case ActionKind.RedirectAllies: redirect = true; break;
            default: throw new InvalidOperationException($"Unhandled mod effect {action.Kind}");
        }
    }

    private async Task<bool> Open()
    {
        if (!Active || !fighter.OpenSword()) return false;
        if (!owner.PlayerCombatState!.AllCards.Any(c => c is FeintHbrgoSaki))
            await CardPileCmd.AddGeneratedCardToCombat(board.Battle.CreateCard<FeintHbrgoSaki>(owner), PileType.Hand, owner);
        return true;
    }

    private async Task RemoveFeints()
    {
        if (!Active) return;
        foreach (var card in owner.PlayerCombatState!.AllCards.OfType<FeintHbrgoSaki>().ToArray())
            if (card.Pile is { IsCombatPile: true }) await CardPileCmd.RemoveFromCombat(card);
    }

    private async Task Finish(PlayerChoiceContext choices, bool ending = false)
    {
        if (fighter.CloseSword() is not { } finish) return;
        await RemoveFeints();
        bool opening = owner.Deck.Cards.Any(card => card is MagicSwordLuckySevenOpeningHbrgoSaki);
        await AutoFinish(choices, opening, finish.Hits, true);
        if (!HasTargets) return;
        if (finish.First)
        {
            fighter.GainHearts(fighter.Power(Card.Chiburi));
            if (fighter.Power(Card.Musou) > 0) return;
        }
        if (!ending && owner.PlayerCombatState?.Phase == PlayerTurnPhase.Play)
            PlayerCmd.EndTurn(owner, canBackOut: false);
    }

    private async Task AutoFinish(PlayerChoiceContext choices, bool opening, int hits, bool useDeck)
    {
        if (!HasTargets) return;
        ThirtyOneOModel card = opening ? board.Battle.CreateCard<MagicSwordLuckySevenOpeningHbrgoSaki>(owner)
            : board.Battle.CreateCard<MagicSwordLuckySevenHbrgoSaki>(owner);
        if (useDeck && owner.Deck.Cards.FirstOrDefault(c => c.GetType() == card.GetType()) is { } original)
        {
            card.DeckVersion = original;
            if (original.IsUpgraded) CardCmd.Upgrade(card, CardPreviewStyle.None);
        }
        automatic.Add(card, hits);
        try { await CardCmd.AutoPlay(choices, card, null); }
        finally
        {
            automatic.Remove(card);
            if (card.Pile is { IsCombatPile: true }) await CardPileCmd.RemoveFromCombat(card, skipVisuals: true);
        }
    }
}
