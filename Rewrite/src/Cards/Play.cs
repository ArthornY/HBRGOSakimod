using System.Collections.Immutable;
using HBRGOSakiMod.Overdrive;

namespace HBRGOSakiMod.Cards;

public readonly record struct Stance(Form Current = Form.Normal, bool NextChases = false,
    int Switches = 0, int Attacks = 0, int Chases = 0, int TotalChases = 0, int Breaks = 0)
{
    public Stance Enter(Form next) => Current == next ? this :
        this with { Current = next, NextChases = false, Switches = Switches + 1 };
    public Stance NewTurn() => this with { Attacks = 0, Chases = 0, Switches = 0 };
}

public sealed record Situation(Stance Stance, int Energy)
{
    public int Swordhearts { get; init; }
    public int Charge { get; init; }
    public bool SevenMark { get; init; }
    public bool GuideAdvantage { get; init; }
    public int Block { get; init; }
    public bool BelowHalfLife { get; init; }
    public bool AttackIncoming { get; init; }
    public bool Multiplayer { get; init; }
    public bool MagicMode { get; init; }
    public Form Chosen { get; init; }
    public int Living { get; init; } = 1;
    public int Broken { get; init; }
    public bool TargetBroken { get; init; }
    public int TargetDestruction { get; init; } = 100;
    public bool TargetVulnerableAndFragile { get; init; }
    public bool IsCritical { get; init; }
    public int Roll { get; init; }
    public int? ChargeAfterGain { get; init; }
    public int AutomaticHits { get; init; } = -1;
    public bool IsCopy { get; init; }
    public int? CopiedX { get; init; }
    // Present only after the host has settled all resources for the play.
    // Replays use the same ResourceInfo but spend no additional energy.
    public int? EnergySpent { get; init; }
    public bool PermanentBreak { get; init; }
    public bool AutoPlay { get; init; }
    public bool ReturnedThisTurn { get; init; }
    public int Growth { get; init; }
    public int DualGrowth { get; init; }
    public int BowGrowth { get; init; }
    public ImmutableDictionary<Card, int> Powers { get; init; } = ImmutableDictionary<Card, int>.Empty;
    public bool Has(Card id) => Powers.GetValueOrDefault(id) > 0;
    public bool TunedDual { get; init; }
    public bool TunedBow { get; init; }
    public bool Replay { get; init; }
    public Form Echo { get; init; }
    public bool DanceDual { get; init; }
    public bool DanceBow { get; init; }
}

public readonly record struct Payment(int Energy, int Hearts, bool Chase);
public sealed record PlayPlan(Payment Payment, Stance After, ImmutableArray<Effect> Effects);

/// <summary>A battle-local receipt per physical card. UI checks and nested
/// autoplays cannot spend or replace another play's swordheart payment.</summary>
public sealed class HeartPayments<TCard> where TCard : class
{
    private readonly Dictionary<TCard, int> pending = new(ReferenceEqualityComparer.Instance);

    public int EnergyDue(TCard card, int price, Situation state, bool commit)
    {
        if (commit) pending.Remove(card);
        if (price <= state.Energy || Play.Split(price, state) is not { Hearts: > 0 } quote) return price;
        if (commit) pending[card] = quote.Hearts;
        return quote.Energy;
    }

    public int Take(TCard card, bool automatic, bool first) =>
        !automatic && first && pending.Remove(card, out var hearts) ? hearts : 0;
}

public static partial class Play
{
    private static bool Follows(Card card, Situation state) => state.Stance.Current switch
    {
        Form.Dual => state.Stance.NextChases || state.DanceDual ||
            card == Card.OverclockUpgrade && state.Stance.Switches > 0,
        Form.Bow => state.Has(Card.Unaccompanied) && state.Stance.NextChases,
        _ => false
    };

    public static bool CanPlay(Card card, Situation state)
    {
        var spec = Deck.Definitions[card];
        if (state.Energy < 0 || state.EnergySpent < 0 || state.Swordhearts < 0 || state.CopiedX < 0) return false;
        if (spec.UsesForm && state.Stance.Current == Form.Normal) return false;
        if (spec.Finisher && (!state.AutoPlay || state.AutomaticHits < 0)) return false;
        if (card is Card.Fragile or Card.Feint && !state.AttackIncoming) return false;
        if (card == Card.Feint && !state.MagicMode) return false;
        if (card == Card.MagicSwordMode && (state.MagicMode || state.Swordhearts < 1)) return false;
        if (card == Card.Climax && state.Broken == 0) return false;
        return card != Card.AnswerPhrase || state.Replay ||
            (state.Stance.Current == Form.Dual ? Follows(card, state) : state.Broken > 0);
    }

    public static decimal AdjustCost(Card card, decimal price, Situation state)
    {
        var spec = Deck.Definitions[card];
        if (spec.CostsX || price <= 0) return price;
        if (spec.UsesForm && state.Has(Card.Transpose)) price--;
        if (card == Card.Finale) price -= state.Stance.Attacks;
        if (spec.Kind == CardKind.Attack && state.Stance.Current == Form.Dual && Follows(card, state)) price--;
        return Math.Max(0, price);
    }

    public static Payment? Quote(Card card, bool upgraded, Situation state)
    {
        if (!CanPlay(card, state)) return null;
        if (state.AutoPlay || state.Replay) return new Payment(0, 0, false);
        var spec = Deck.Definitions[card];
        bool chase = spec.Kind == CardKind.Attack && Follows(card, state);
        if (state.EnergySpent is { } spent) return new Payment(spent, 0, chase);
        if (spec.CostsX) return new Payment(state.Energy, 0, chase);
        int price = (int)AdjustCost(card, upgraded ? spec.UpgradedCost : spec.Cost, state);
        return Split(price, state, chase);
    }

    internal static Payment? Split(int cost, Situation state, bool chase = false)
    {
        if (cost < 0 || state.Energy < 0) return null;
        int energy = Math.Min(state.Energy, cost);
        int deficit = cost - energy;
        if (deficit != 0 && !state.MagicMode && !state.Has(Card.MagicSwordUniversality)) return null;
        long hearts = (long)deficit * (state.Has(Card.SwordheartClarity) ? 2 : 1);
        return hearts <= state.Swordhearts ? new Payment(energy, (int)hearts, chase) : null;
    }

    // A preview has no effects on the host. Payment, chase and the chosen form
    // are captured together so a nested autoplay cannot steal a pending chase.
    public static PlayPlan? Plan(Card card, bool upgraded, Situation state)
    {
        if (Quote(card, upgraded, state) is not { } payment) return null;
        var spec = Deck.Definitions[card];
        var s = state.Stance;
        bool attack = spec.Kind == CardKind.Attack;
        bool chains = card is Card.Pizzicato or Card.Legato;
        bool eligible = s.Current == Form.Dual || s.Current == Form.Bow && state.Has(Card.Unaccompanied);
        if (!state.AutoPlay && !state.Replay && eligible)
        {
            s = s with { NextChases = attack && (!payment.Chase || (s.Current == Form.Dual && chains)) };
        }
        if (attack && !state.Replay) s = s with { Attacks = s.Attacks + 1 };
        if (payment.Chase) s = s with { Chases = s.Chases + 1, TotalChases = s.TotalChases + 1 };

        var result = ImmutableArray.CreateBuilder<Effect>();
        var builder = new Resolution(state, spec, upgraded, payment, s, result);
        if (spec.UsesForm)
        {
            builder.Face(s.Current, false);
            if (state.Has(Card.Polyphony)) builder.Face(s.Current == Form.Dual ? Form.Bow : Form.Dual, true);
        }
        else builder.Single();
        return new(payment, builder.Position, result.ToImmutable());
    }
}
