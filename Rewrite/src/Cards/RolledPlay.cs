using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Relics;

namespace HBRGOSakiMod.Cards;

public sealed record RolledPlay(PlayPlan Plan, RollResult Roll);

public static partial class Play
{
    // A duet repeats the committed attack without another cost, die roll or chase.
    public static PlayPlan? Echo(Card card, bool upgraded, Situation before, RolledPlay play, Situation? observed = null)
    {
        if (before.Echo == Form.Normal || before.Replay || Deck.Definitions[card].Kind != CardKind.Attack)
            return null;
        // Replaying the card repeats its commands, not the resource pool from before
        // the first hit. In particular Cadence and Eat Passersby already spent theirs.
        int charge = RewardRules.AddCharge(before.Charge, RewardRules.SevenCharge(before.SevenMark, play.Roll.Best.Raw));
        int block = before.Block, growth = before.Growth;
        foreach (var effect in play.Plan.Effects.OfType<ActionEffect>())
        {
            if (effect.Kind == ActionKind.Charge) charge = RewardRules.AddCharge(charge, effect.Amount);
            if (effect.Kind == ActionKind.RemoveBlock) block = Math.Max(0, block - effect.Amount);
            if (effect.Kind == ActionKind.GrowCard) growth += effect.Amount;
        }
        if (observed != null)
        {
            charge = observed.Charge;
            block = observed.Block;
            growth = observed.Growth;
        }
        var replay = before with
        {
            Stance = before.Stance with { TotalChases = play.Plan.After.TotalChases },
            AutoPlay = true, CopiedX = before.CopiedX ?? play.Plan.Payment.Energy, Replay = true,
            TunedBow = false, TunedDual = false, Roll = play.Roll.Best.Score, IsCritical = play.Roll.Best.Critical,
            Block = block, Growth = growth, Charge = charge,
            Living = observed?.Living ?? before.Living, Broken = observed?.Broken ?? before.Broken,
            ChargeAfterGain = card == Card.ChargeBurst
                ? RewardRules.AddCharge(charge, play.Roll.Bonus.AmplifyCount(upgraded ? 3 : 1)) : null
        };
        var plan = Plan(card, upgraded, replay);
        return plan == null ? null : Amplify(card, plan, play.Roll.Bonus);
    }

    /// <summary>Validate before advancing the combat random stream. The score is
    /// revealed only when the card is committed, never by Quote or Plan.</summary>
    public static RolledPlay? RollAndPlan(Card card, bool upgraded, Situation state, SoulDice dice,
        int round, IReadOnlyList<RollModifier>? modifiers = null, Shared.SharedState? shared = null)
    {
        if (Quote(card, upgraded, state) is not { } payment) return null;
        var spec = Deck.Definitions[card];
        var traits = RollTraits.Saki31O | (state.Stance.Current switch
        {
            Form.Dual => RollTraits.DualSwords, Form.Bow => RollTraits.Bow, _ => RollTraits.None
        });
        if (state.BelowHalfLife) traits |= RollTraits.BelowHalfLife;
        if (state.MagicMode) traits |= RollTraits.MagicSword;
        if (card != Card.Cadenza && state.Has(Card.Cadenza)) traits |= RollTraits.Cadenza;
        if (state.Has(Card.Fortissimo)) traits |= RollTraits.Fortissimo;
        if (state.IsCopy || state.CopiedX.HasValue) traits |= RollTraits.Copy;

        var request = new RollRequest(spec.Kind)
        {
            Traits = traits, Round = round, EnergySpent = payment.Energy, ExtraDice = spec.ExtraDice,
            Modifiers = modifiers ?? [], Charge = state.Charge, Advantage = state.GuideAdvantage ? 1 : 0
        };
        var roll = shared?.FateDraw > 0 ? RollResult.Disabled : dice.Roll(shared?.Prepare(request) ?? request);
        // Reserve the roll at its original threshold. The charge reward is already available to
        // this card's effects, and it is paid once by the owner of the combat state.
        int charge = Relics.RewardRules.AddCharge(state.Charge, Relics.RewardRules.SevenCharge(state.SevenMark, roll.Best.Raw));
        var input = state with
        {
            Charge = charge,
            Roll = roll.Best.Score, IsCritical = roll.Best.Critical,
            ChargeAfterGain = card == Card.ChargeBurst
                ? Relics.RewardRules.AddCharge(charge, roll.Bonus.AmplifyCount(upgraded ? 3 : 1)) : null
        };
        var plan = Plan(card, upgraded, input)!;
        return new(Amplify(card, plan, roll.Bonus), roll);
    }

    private static PlayPlan Amplify(Card card, PlayPlan plan, RollBonus bonus)
    {
        // Power applications are rounded per command. Crescendo duplicates
        // existing charge without attributing the gain to a card.
        Effect ApplyStacks(Effect effect)
        {
            if (effect is not ActionEffect { Amount: > 0 } action) return effect;
            bool scale = action.Kind switch
            {
                ActionKind.Charge => card != Card.Crescendo,
                ActionKind.Strength or ActionKind.EnergyNextTurn or ActionKind.Weak
                    or ActionKind.Vulnerable or ActionKind.Fragile or ActionKind.ExtraInitialDestruction
                    or ActionKind.ExtendBreak => true,
                _ => false
            };
            return scale ? action with { Amount = bonus.AmplifyCount(action.Amount) } : action;
        }
        return plan with { Effects = [.. plan.Effects.Select(ApplyStacks)] };
    }
}
