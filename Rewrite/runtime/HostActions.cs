using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

internal sealed class HostActions(PlayerChoiceContext choices, CardPlay play, EnemyBoard board,
    RollBonus bonus, Situation state, Func<Effect, ValueTask> modEffect, Func<Creature, Hit, Hit>? modifyHit)
{
    // CardPlay.ResultPile is init-only in the pinned game build. Set the original play's
    // destination so the host moves it exactly once, after all of its triggers finish.
    private static readonly Action<CardPlay, PileType>? SetDestination = typeof(CardPlay)
        .GetProperty(nameof(CardPlay.ResultPile))?.SetMethod?.CreateDelegate<Action<CardPlay, PileType>>();

    private Player Owner => play.Card.Owner;
    private Creature Self => Owner.Creature;
    private bool brokeLastAttack;
    public bool BrokenOnly { get; set; }
    internal int Breaks { get; private set; }
    internal DamageTotals Totals { get; private set; }

    private Creature[] Targets(Target mode)
    {
        var foes = board.Battle.HittableEnemies;
        return mode switch
        {
            Target.Self => [Self],
            Target.AllEnemies => [.. foes],
            Target.RandomEnemy when foes.Count != 0 => [foes[Owner.RunState.Rng.CombatTargets.NextInt(foes.Count)]],
            Target.AnyEnemy when play.Target is { IsAlive: true } target && foes.Contains(target) => [target],
            _ => []
        };
    }

    public async ValueTask Run(Effect effect)
    {
        switch (effect)
        {
            case Attack attack:
                await Strike(attack);
                break;
            case ActionEffect command:
                await Command(command);
                break;
            case AddMeditation add:
                var model = ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == Deck.Definitions[Card.Meditation].Key)
                    ?? throw new InvalidOperationException("Meditation must be registered before play.");
                var created = board.Battle.CreateCard(model, Owner);
                if (add.Upgraded || play.Card.DeckVersion?.IsUpgraded == true)
                    CardCmd.Upgrade(created, CardPreviewStyle.None);
                await CardPileCmd.AddGeneratedCardToCombat(created, PileType.Draw, Owner);
                break;
            default:
                await modEffect(effect);
                break;
        }
    }

    private async Task Strike(Attack attack)
    {
        brokeLastAttack = false;
        var enemies = board.Battle.HittableEnemies.ToArray();
        int selected = Array.IndexOf(enemies, play.Target);
        var targets = enemies.Select(board.Read).ToArray();
        if (play.Card is ThirtyOneOModel model && ThirtyOneOBinding.Resolve(model) is { } binding)
        {
            var live = binding.Host.Read(model);
            attack = LiveEffects.Refresh(attack, state, targets.Count(t => t.BreakTurns > 0),
                live.Stance.Breaks, live.Charge, targets.Length);
            if (attack.Amount <= 0) return;
        }
        decimal manual = state.MagicMode ? Owner.Deck.Cards.Count : 0;
        if (WorldAilment.Miss(Self,play.Card)) return;
        if (attack.Hits > 0 && enemies.Length != 0)
            attack = attack with { Hits = attack.Hits + GardenContent.AdditionalHits(play) };
        Hit BuildHit(int slot, decimal share)
        {
            var hit = new Hit(attack.Amount)
            {
                DpMultiplier = attack.DpFactor,
                BreakPower = attack.BreakPower,
                FormMultiplier = state.Stance.Current == Form.Normal ? .5m : attack.BowFactor,
                ManualPercent = manual,
                DestructionGainMultiplier = 1 + manual / 100m,
                FinalMultiplier = bonus.DamageAndBlock * share
            };
            // The final HP command is unpowered. Query the host's powered
            // modifiers once here, before choosing the block/DP/HP route.
            var target = enemies[slot];
            decimal flat = Self.GetPower<StrengthPower>()?.ModifyDamageAdditive(
                target, attack.Amount, ValueProp.Move, Self, play.Card) ?? 0;
            if (Owner.GetRelic<StrikeDummy>() is { IsMelted: false } dummy)
                flat += dummy.ModifyDamageAdditive(target, attack.Amount, ValueProp.Move, Self, play.Card);
            decimal weak = Self.GetPower<WeakPower>()?.ModifyDamageMultiplicative(
                target, attack.Amount + flat, ValueProp.Move, Self, play.Card) ?? 1;
            decimal vulnerable = target.GetPower<VulnerablePower>()?.ModifyDamageMultiplicative(
                target, attack.Amount + flat, ValueProp.Move, Self, play.Card) ?? 1;
            hit = EquipmentContent.Stats(Owner).Boost(hit.WithNativeModifiers(flat,weak,vulnerable),attack.Hits);
            hit = StormGuard.Adjust(target,hit);
            hit = GhostPhase.Incoming(hit, board.PermanentBreak(target));
            return GardenContent.Amplify(Owner, target, play.Card, SharedPlay.Boost(Owner, modifyHit?.Invoke(target, hit) ?? hit));
        }

        CombatVisual.Expected(attack.Hits + (attack.Additional.IsDefault ? 0 : attack.Additional.Length));
        var sequence = AttackSequence.Resolve(attack, targets, selected,
            Owner.RunState.Rng.CombatTargets.NextInt, BuildHit, state.Stance.Current == Form.Bow,
            BrokenOnly, slot => board.Read(enemies[slot]));
        foreach (var strike in sequence)
        {
            var enemy = enemies[strike.TargetIndex];
            if (!Self.IsAlive || Self.CombatState != board.Battle) break;
            if (!enemy.IsHittable) continue;
            await Impact(enemy, strike.Result);
            int hp = state.Powers.GetValueOrDefault(Card.MagicSwordEnhancement);
            if (state.MagicMode && strike.Result.DpDamage > 0 && hp > 0 && enemy.IsAlive)
                await Impact(enemy, board.Read(enemy).TakeHit(new Hit(hp) { Route = HitRoute.HpOnly }));
        }
    }

    private async Task Impact(Creature enemy, HitResult result)
    {
        result = WorldMonster.Filter(board, enemy, Owner, result, state.IsCritical);
        result = ChapterNarara.Filter(enemy, play.Card, result);
        Totals = Totals.Add(result);
        await WorldBattle.Settle(choices, Owner, play.Card, enemy, board, result);
        if (result.BrokeDp)
        {
            brokeLastAttack = true;
            Breaks++;
        }
    }

    private async Task Command(ActionEffect action)
    {
        int n = action.Amount;
        switch (action.Kind)
        {
            case ActionKind.Block:
                await CreatureCmd.GainBlock(Self, n * bonus.DamageAndBlock, ValueProp.Move, play);
                break;
            case ActionKind.RemoveBlock:
                await HostCommands.LoseBlock(choices, Self, n);
                break;
            case ActionKind.Energy:
                await PlayerCmd.GainEnergy(bonus.AmplifyCount(n), Owner);
                break;
            case ActionKind.Draw:
            case ActionKind.DrawIfDpBreak:
                int draws = action.Kind == ActionKind.Draw ? n : brokeLastAttack ? 2 : 1;
                await CardPileCmd.Draw(choices, bonus.AmplifyCount(draws), Owner);
                break;
            case ActionKind.DrawForm:
                var pile = Owner.PlayerCombatState!.DrawPile;
                var match = pile.Cards.FirstOrDefault(c => Deck.ByKey.TryGetValue(c.Id.Entry, out var rule) && rule.UsesForm);
                if (match != null)
                {
                    await CardPileCmd.Add(match, pile, CardPilePosition.Top, play.Card, skipVisuals: true);
                    await CardPileCmd.Draw(choices, Owner);
                }
                break;
            case ActionKind.UpgradeDeck:
                foreach (var card in Owner.PlayerCombatState!.AllCards.ToArray())
                    if (card != play.Card && card.IsUpgradable) CardCmd.Upgrade(card);
                break;
            case ActionKind.ReturnToHand:
                if (play.IsFirstInSeries)
                {
                    if (SetDestination == null) throw new MissingMemberException(nameof(CardPlay.ResultPile));
                    SetDestination(play, PileType.Hand);
                }
                break;
            case ActionKind.Weak: await Apply<WeakPower>(action); break;
            case ActionKind.Strength: await Apply<StrengthPower>(action); break;
            case ActionKind.Vulnerable: await Apply<VulnerablePower>(action); break;
            case ActionKind.EnergyNextTurn: await Apply<EnergyNextTurnPower>(action); break;
            case ActionKind.Buffer: await Apply<BufferPower>(action); break;
            case ActionKind.DamageUnpowered:
            case ActionKind.LoseDp:
                var damage = new Hit(action.Kind == ActionKind.LoseDp ? n : n * bonus.Values)
                {
                    Kind = HitKind.Fixed,
                    Route = action.Kind == ActionKind.LoseDp ? HitRoute.DpOnly : HitRoute.Normal
                };
                foreach (var target in Targets(action.Target))
                    await Impact(target, board.Read(target).TakeHit(GhostPhase.Incoming(damage, board.PermanentBreak(target))));
                break;
            case ActionKind.ExtendBreak:
            case ActionKind.DoubleDestruction:
                foreach (var target in Targets(action.Target))
                {
                    if (action.Kind == ActionKind.ExtendBreak && board.PermanentBreak(target)) continue;
                    var before = board.Read(target);
                    board.Store(target, action.Kind == ActionKind.ExtendBreak
                        ? before.ExtendBreak(n) : before.DoubleDestruction());
                }
                break;
            case ActionKind.Swordheart when n > 0:
                await modEffect(action with { Amount = bonus.AmplifyCount(n) });
                break;
            default:
                await modEffect(action);
                break;
        }
    }

    public async ValueTask Finish()
    {
        if (!Self.IsAlive || Self.CombatState != board.Battle) return;
        if (bonus.Draw > 0) await CardPileCmd.Draw(choices, bonus.Draw, Owner);
        if (bonus.Energy > 0 && Self.IsAlive) await PlayerCmd.GainEnergy(bonus.Energy, Owner);
    }

    private Task Apply<T>(ActionEffect command) where T : PowerModel =>
        PowerCmd.Apply<T>(choices, Targets(command.Target), command.Amount, Self, play.Card);
}
