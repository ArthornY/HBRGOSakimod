using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Senses;
using static HBRGOSakiMod.Cards.ActionKind;

namespace HBRGOSakiMod.Runs;

public sealed partial class Encounter
{
    public int BufferCharges { get; private set; }
    public int ShieldCharges { get; private set; }
    public int Evades { get; private set; }

    private void AddLayers(int target, ActionKind key, int amount) =>
        debuffs[target][key] = Layers(target, key) + amount;

    private void ResolveEffects(PlayPlan plan, int target, RollBonus bonus, bool brokenOnly)
    {
        foreach (var effect in plan.Effects)
        {
            if (Over) break;
            switch (effect)
            {
                case Enter:
                    if (fighter.SwitchGivesStrength()) Strength++;
                    break;
                case Attack attack:
                    Strike(attack, target, bonus, brokenOnly);
                    break;
                case Status status:
                    fighter.Apply(status);
                    if (status.Source == Card.DoublePowers)
                        for (int i = 0; i < enemies.Length; i++)
                            enemies[i] = enemies[i].ConfigureDestruction(Power(status.Source));
                    break;
                case ActionEffect action when action.Target != Target.Self:
                    for (int i = 0; i < enemies.Length; i++)
                    {
                        if (!enemies[i].IsAlive || (brokenOnly && enemies[i].BreakTurns == 0)) continue;
                        if (action.Target == Target.AllEnemies || i == target)
                            AgainstEnemy(i, action, bonus);
                    }
                    break;
                case ActionEffect action:
                    OnSelf(action, target, bonus);
                    break;
            }
        }
    }

    private void OnSelf(ActionEffect effect, int target, RollBonus bonus)
    {
        int n = effect.Amount;
        switch (effect.Kind)
        {
            case ActionKind.Block: Hero = Hero.GainBlock(n * bonus.DamageAndBlock); break;
            case RemoveBlock:
                Hero = Hero.WithResources(Hero.Hp, Hero.Dp, Hero.Block - n, Hero.DpCeilingPercent);
                break;
            case ActionKind.Charge: fighter.AddCharge(n); break;
            case EnergyNextTurn: bonusEnergy += n; break;
            case ActionKind.Energy: Energy += bonus.AmplifyCount(n); break;
            case ActionKind.Strength: Strength += n; break;
            case Swordheart:
                if (n < 0) SpendHearts(-n);
                else fighter.GainHearts(bonus.AmplifyCount(n));
                break;
            case EnterMagicSword: fighter.OpenSword(); break;
            case Escape: fighter.Retreat(); break;
            case OverdrivePercent: Drive = Drive.ChangeProgress(n); break;
            case TriggerLuckySeven:
                var seven = Play.Plan(Card.MagicSwordLuckySeven, false,
                    Snapshot(target) with { AutoPlay = true, AutomaticHits = n });
                if (seven != null) ResolveEffects(seven, target, new(1, 1, 0, 0), false);
                break;
            case ActionKind.Buffer: BufferCharges += n; break;
            case StrongestShield: ShieldCharges += n; break;
            case Evade: Evades += n; break;
            // Resolve pile operations once, after the DP break result is known.
            case Draw or DrawForm or DrawIfDpBreak or UpgradeDeck or GrowCard or ReturnToHand: break;
            default: throw new InvalidOperationException($"Unexpected single-player effect {effect.Kind}");
        }
    }

    private void AgainstEnemy(int i, ActionEffect effect, RollBonus bonus)
    {
        var enemy = enemies[i];
        switch (effect.Kind)
        {
            case DamageUnpowered:
                Settle(i, enemy.TakeHit(new Hit(effect.Amount * bonus.Values) { Kind = HitKind.Fixed }));
                break;
            case LoseDp: Settle(i, enemy.TakeHit(new Hit(effect.Amount) { Route = HitRoute.DpOnly })); break;
            case ExtendBreak: enemies[i] = enemy.ExtendBreak(effect.Amount); break;
            case DoubleDestruction: enemies[i] = enemy.DoubleDestruction(); break;
            default: AddLayers(i, effect.Kind, effect.Amount); break;
        }
    }

    private void Strike(Attack attack, int target, RollBonus bonus, bool brokenOnly)
    {
        bool bow = Stance.Current == Form.Bow;
        Hit Make(int i, decimal share)
        {
            decimal fragile = 0;
            if (enemies[i].BreakTurns > 0 && Layers(i, Fragile) > 0)
                fragile = 30m * (decimal)Math.Pow(1.25, Math.Min(80, Layers(i, Fragile) - 1));
            return new Hit(attack.Amount)
            {
                DpMultiplier = attack.DpFactor, BreakPower = attack.BreakPower,
                FormMultiplier = Stance.Current == Form.Normal ? 0.5m : attack.BowFactor,
                ManualPercent = MagicMode ? deckSize : 0,
                TemporaryPercent = (Drive.Bonus.DamageFactor - 1) * 100, DefenseDownPercent = fragile,
                DestructionGainMultiplier = MagicMode ? 1 + deckSize / 100m : 1,
                FinalMultiplier = share * bonus.DamageAndBlock
            }.WithNativeModifiers(Strength, WeakTurns > 0 ? .75m : 1m, Layers(i, Vulnerable) > 0 ? 1.5m : 1m);
        }
        foreach (var strike in AttackSequence.Resolve(attack, enemies, target, choose, Make, bow, brokenOnly, i => enemies[i]))
        {
            int i = strike.TargetIndex;
            Settle(i, strike.Result);
            int bonusHp = Power(Card.MagicSwordEnhancement);
            if (MagicMode && strike.Result.DpDamage > 0 && bonusHp > 0 && enemies[i].IsAlive)
                Settle(i, enemies[i].TakeHit(new Hit(bonusHp) { Route = HitRoute.HpOnly }));
        }
    }

    private void Settle(int i, HitResult result)
    {
        enemies[i] = result.After;
        Drive = Drive.Credit(result.Settled);
        if (!result.BrokeDp) return;
        AddLayers(i, Weak, result.WeakApplied);
        fighter.Stance = Stance with { Breaks = Stance.Breaks + 1 };
        if (Stance.Current == Form.Bow) Hero = Hero.GainBlock(8 * Power(Card.Accompaniment));
        if (debuffs[i].Remove(ExtraInitialDestruction, out int increase))
            enemies[i] = enemies[i].GainDestruction(increase);
    }
}
