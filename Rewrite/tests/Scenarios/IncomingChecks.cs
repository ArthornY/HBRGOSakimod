using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Runs;

namespace HBRGOSakiMod.Tests;

internal static class IncomingChecks
{
    private static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException(why);
    }

    private static Encounter Battle(params Card[] cards)
    {
        var deck = new DeckCycle(cards.Select(c => new BattleCard(c)), n => n - 1);
        var result = new Encounter(deck, Combatant.Player(35), [Combatant.Enemy(350, 0)],
            () => 1, _ => 0, FateRun.Start().FinishCombat(4, false)) { AttackIncoming = true };
        result.BeginTurn();
        return result;
    }

    public static void Run()
    {
        var combat = Battle(Card.Defend, Card.Kiriotoshi);
        combat.TryPlay(combat.DeckCycle.Hand[0]);
        combat.TryPlay(combat.DeckCycle.Hand[0]);
        combat.EndTurn();
        combat.BeginEnemyPhase();
        var results = combat.ReceiveAttack(0, new Hit(5), new Hit(100), new Hit(6));
        Check(results.Count == 3 && results[0].BlockSpent == 5 && results[1].BrokeDp && results[2].HpDamage == 6,
            "incoming command must resolve block, break and HP separately");
        Check(combat.Hero.Hp == 29 && combat.Opponents[0].Hp == 347, "only full block retaliates");
        Check(combat.WeakTurns == 1 && combat.VulnerableTurns == 1, "player DP break statuses");
        foreach (int amount in new[] { 4, 5 })
        {
            combat = Battle(Card.Defend);
            combat.TryPlay(combat.DeckCycle.Hand[0]);
            Check(combat.OpenSword(), "sword entry");
            var feint = combat.DeckCycle.Hand.Single(c => c.Id == Card.Feint);
            Check(combat.TryPlay(feint) != null, "play feint");
            combat.EndTurn();
            combat.BeginEnemyPhase();
            var result = combat.ReceiveAttack(0, new Hit(amount)).Single();
            Check(combat.Evades == 0 && combat.Opponents[0].Hp < 350, "one counter per attack");
            Check(amount == 4 ? combat.Hearts == 4 && result.Damage == 0 && combat.Hero.Block == 5
                              : combat.Hearts == 3 && result.Damage == 5 && combat.Hero.Block == 0,
                  "feint requires strictly more block");
        }

        combat = Battle(Card.SakuraRain);
        combat.TryPlay(combat.DeckCycle.Hand.Single());
        combat.OpenSword();
        combat.EndTurn();
        var hit = combat.ReceiveAttack(0, new Hit(12)).Single();
        Check(hit.DpDamage == 6 && combat.Hearts == 3, "sakura rain");
        combat.BeginTurn();
        Check(combat.Energy == 4 && combat.Hearts == 2, "magic upkeep");
        Check(combat.ReceiveAttack(0, new Hit(12)).Single().DpDamage == 12, "rain expires");
    }
}
