using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Runs;

namespace HBRGOSakiMod.Tests;

internal static class EncounterChecks
{
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private static int Keep(int maximum) => maximum - 1;

    private static Encounter Start(int[] rolls, BattleCard[] cards, Combatant[] enemies, int draw = 5, FateRun? fate = null)
    {
        var queue = new Queue<int>(rolls);
        var combat = new Encounter(new DeckCycle(cards, Keep), Combatant.Player(35), enemies, queue.Dequeue, Keep, fate);
        combat.BeginTurn(draw: draw);
        return combat;
    }

    public static void Run()
    {
        var combat = Start([11, 12, 13], [new(Card.ChihayaClassmate), new(Card.Strike),
            new(Card.Defend), new(Card.StrongBeat)], [Combatant.Enemy(100, 5)], 2);
        var hand = combat.DeckCycle.Hand;
        var choice = hand[0];
        Require(combat.TryPlay(hand[1], 3) == null && combat.History.Entries.Count == 0, "invalid input must not roll");
        combat.TryPlay(choice, choice: Form.Dual);
        Require(hand.Count == 2 && hand[1].Id == Card.StrongBeat && combat.Energy == 2, "draw matching after switch");
        Require(combat.TryPlay(choice) == null && combat.History.Entries.Count == 1, "cannot play stale card");
        combat.TryPlay(hand[0]);
        Require(combat.Opponents[0] is { Dp: 0, Hp: 100, BreakTurns: 2 }, "break stops overflow");
        var chase = combat.TryPlay(hand[0])!;
        Require(chase.Plan.Payment is { Energy: 0, Chase: true } && combat.Stance is { Breaks: 1, Chases: 1 },
            "chase after break");
        Require(combat.Opponents[0] is { Hp: 90, DestructionPercent: 110 } && combat.Drive.Charge == 24,
            "three hits after DP, OD credits settled values");

        var plan = Play.Plan(Card.StrongShot, false, new(new(Form.Bow), 2) { Living = 2 })!;
        var volley = (Attack)plan.Effects.Single();
        Require(volley is { Target: Target.AllEnemies, BowFactor: 1 } &&
            volley.CountFor(200, true) == 5 && volley.CountFor(100, false) == 3, "per-target bow hits");

        combat = Start([22, 23, 24], [new(Card.QuickSwitch), new(Card.StrongShot)],
            [Combatant.Enemy(100, 1), Combatant.Enemy(100, 0)], 1);
        combat.TryPlay(combat.DeckCycle.Hand[0], choice: Form.Bow);
        combat.TryPlay(combat.DeckCycle.Hand[0]);
        Require(combat.Opponents[0].Hp == 92 && combat.Opponents[1].Hp == 88, "simultaneous hit count snapshot");

        var power = FateRun.Start().FinishCombat(2, false);
        combat = Start([20], [new(Card.Karatake), new(Card.Strike)], [Combatant.Enemy(500, 0)], fate: power);
        Require(combat.OpenSword() && !combat.OpenSword(), "one opening");
        Require(combat.DeckCycle.Hand.Count(c => c.Id == Card.Feint) == 1, "feint granted");
        Require(Play.Quote(Card.Feint, false, new(default, 0) { AttackIncoming = true }) == null, "feint requires mode");
        combat.FinishSword();
        Require(combat.TurnEnded && combat.DeckCycle.Discard.All(c => c.Id != Card.Feint), "finish clears feint");

        combat = Start([100], [new(Card.ChargeBurst)], [Combatant.Enemy(100, 0)]);
        combat.TryPlay(combat.DeckCycle.Hand[0]);
        Require(combat.Senses.Pending == 1 && combat.Charge == 1 && combat.Hearts == 2,
            "critical grants hearts, charges before halving, queues growth");

        combat = Start([9, 10], [new(Card.ChihayaClassmate, true), new(Card.Defend), new(Card.Legato)],
            [Combatant.Enemy(150, 40)], 1);
        combat.TryPlay(combat.DeckCycle.Hand[0], choice: Form.Bow);
        Require(combat.Energy == 3 && combat.DeckCycle.Hand.Single().Id == Card.Legato, "upgrade and selective draw");
        combat.EndTurn();
        combat.BeginTurn();
        Require(combat.Round == 2 && combat.Stance is { Current: Form.Bow, Switches: 0 }, "turn scope");
    }
}
