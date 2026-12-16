using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

internal static class FighterChecks
{
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        var ledger = new Shared.SharedState();
        var forged = new Fighter(10, 4, ledger.Reserve);
        forged.AddCharge(11);
        Check(ledger.Charge == 11, "shared pool sees 31O charge");
        ledger.Reserve.Change(4);
        ledger.Charge = new SoulPayout(1, 0, 0, default).ChargeAfter(ledger.Charge);
        Check(forged.Charge == 7 && new Fighter(0).Charge == 0, "other pool critical spends post-play charge once");
        forged.GainHearts(5);
        Check(forged.Hearts == 11, "two forge stacks");
        forged.Apply(new(Card.SwordheartClarity, 1));
        forged.GainHearts(25);
        Check(forged.Hearts == 22, "clarity doubles forged capacity too");
        bool present = true;
        var twin = new Shared.SharedState { Mode = Shared.Requirement.Dual, TwinRune = () => present };
        Check(twin.CrimsonLoss(51) == 5, "twin rune provides virtual crimson");
        twin.GrantCrimson(2);
        twin.FinishTurn();
        twin.Mode = Shared.Requirement.None;
        Check(twin.Crimson == 2, "real crimson preserved across mode switch");
        present = false;
        twin.FinishTurn();
        Check(twin.Crimson == 1, "crimson duration resumes");
        var flags = new Fighter(0);
        foreach (var flag in new[] { Card.Musou, Card.Fortissimo, Card.Sostenuto, Card.Transpose,
            Card.Fermata, Card.Polyphony, Card.Cadenza })
        {
            flags.Apply(new(flag, 1));
            flags.Apply(new(flag, 1));
            Check(flags.Power(flag) == 1, "non-stacking power " + flag);
        }
        var ally = new Fighter(2);
        var second = new Fighter(3);
        var state = new Fighter(1);
        foreach (var player in new[] { ally, second, state }) player.Apply(new(Card.MagicSwordSharing, 77));
        ally.Apply(new(Card.MagicSwordSharing, 77));
        ally.OpenSword();
        Check(ally.SharedSwordBonus([ally, state]) == 0 && state.SharedSwordBonus([ally, state, second]) == 77,
            "sword sharing requires a different player in sword mode and does not stack on one holder");
        second.OpenSword();
        int shared = state.SharedSwordBonus([state, ally, second]);
        var dice = new SoulDice(() => 50);
        var request = new RollRequest(Overdrive.CardKind.Skill) { Modifiers = [new("MagicSwordSharing", shared)] };
        Check(dice.Roll(request).Best.Score == 127 &&
            dice.Roll(request with { Use = RollUse.AdvantageOnly }).Best.Score == 50,
            "combine ally percentages for plays but exclude advantage-only shield rolls");
        ally.Retreat();
        second.CloseSword();
        Check(state.SharedSwordBonus([ally, second]) == 0, "sharing stops when the sword closes");
        state.BeginTurn();
        state.Apply(new(Card.SwordheartClarity, 1));
        var payout = new SoulPayout(1, 0, 2, default);
        state.GainHearts(payout.HeartsGained(state.Hearts, true), scaled: true);
        Check(state.Hearts == 5, "clarity must not double an already scaled die reward");
        state.GainHearts(1);
        Check(state.Hearts == 7, "clarity scales a card gain");
        Check(state.OpenSword() && !state.OpenSword(), "one active sword");
        state.SpendHearts(2);
        state.GainHearts(7);
        Check(state.Hearts == 5 && !state.NeedsFinisher, "cannot earn hearts in sword mode");
        state.SpendHearts(12);
        Check(state.NeedsFinisher && state.CloseSword() == (7, true) && state.CloseSword() == null,
            "count only spent hearts and resolve once");
        state.GainHearts(3);
        state.OpenSword();
        state.SpendHearts(2);
        state.Retreat();
        Check(state.CloseSword() == null, "retreat skips automatic attacks");
        state.OpenSword();
        Check(state.CloseSword() == (0, false), "musou applies only on the first finish");
        state.Apply(new(Card.PerTurnCharge, 3));
        state.Apply(new(Card.Tuning, 1, Form.Bow));
        state.Apply(new(Card.Duet, 1, Form.Dual));
        state.Apply(new(Card.Transpose, 1));
        var old = state.Snapshot(3);
        state.EndTurn();
        state.BeginTurn();
        var now = state.Snapshot(3);
        Check(old.TunedBow && old.Has(Card.Transpose) && !now.TunedBow && !now.Has(Card.Transpose)
            && state.TakeEcho() == Form.Normal && now.Charge == 3, "snapshot immutability and buff duration");
        Check(state.OpenSword() && state.CloseSword() == (0, true), "new turn restores first finish");
        var foe = Combatant.Enemy(120, 4);
        var attack = new Attack(10, 2, Target.AnyEnemy, 1, 1, 1, []);
        var sequence = AttackSequence.Resolve(attack, [foe], 0, _ => 0, (_, _) => new Hit(10), false,
            refresh: _ => foe);
        using var strikes = sequence.GetEnumerator();
        Check(strikes.MoveNext() && strikes.Current.Result.BrokeDp, "first segment breaks");
        foe = strikes.Current.Result.After.GainDestruction(40);
        Check(strikes.MoveNext() && strikes.Current.Result.HpDamage == 14,
            "second segment observes initial destruction bonus");
        Check(!strikes.MoveNext(), "no additional hits");

        static Encounter Battle(params Card[] cards)
        {
            var deck = new DeckCycle(cards.Select(id => new BattleCard(id)), n => n - 1);
            var result = new Encounter(deck, Combatant.Player(35), [Combatant.Enemy(100, 40)],
                () => 1, _ => 0, Fate.FateRun.Start().FinishCombat(4, false));
            result.BeginTurn();
            return result;
        }

        var duet = Battle(Card.QuickSwitch, Card.Duet, Card.Strike);
        duet.TryPlay(duet.DeckCycle.Hand[0], choice: Form.Dual);
        duet.TryPlay(duet.DeckCycle.Hand[0]);
        duet.TryPlay(duet.DeckCycle.Hand[0]);
        Check(duet.Opponents[0].Dp == 28 && duet.History.Entries.Count == 3 && duet.Energy == 1,
            "duet repeats the attack without a second roll or cost");
        var repeated = Battle(Card.QuickSwitch, Card.Duet, Card.NextTurnEnergyStrike, Card.Strike, Card.Strike,
            Card.Strike, Card.Strike, Card.Strike);
        repeated.TryPlay(repeated.DeckCycle.Hand[0], choice: Form.Dual);
        repeated.TryPlay(repeated.DeckCycle.Hand[0]);
        repeated.TryPlay(repeated.DeckCycle.Hand[0]);
        Check(repeated.DeckCycle.Hand.Count == 5 && repeated.DeckCycle.Discard.Count == 3,
            "duet draws on both strikes but discards the attack once");
        var sword = Battle(Card.MagicSwordEnhancement, Card.Strike);
        sword.TryPlay(sword.DeckCycle.Hand[0]);
        Check(sword.OpenSword(), "sword toggle");
        sword.TryPlay(sword.DeckCycle.Hand[0]);
        Check(sword.Opponents[0].Hp == 98 && sword.Opponents[0].Dp > 0,
            "enhancement reaches HP while a shell remains");
        var next = Battle(Card.Cadenza, Card.Defend);
        next.TryPlay(next.DeckCycle.Hand[0]);
        Check(next.TryPlay(next.DeckCycle.Hand[0])?.Roll.Best.Critical == true && next.Power(Card.Cadenza) == 0,
            "cadenza applies on the next card only");
    }
}
