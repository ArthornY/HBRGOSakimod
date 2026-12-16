using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

public static class DeckCycleChecks
{
    private static readonly RollBonus Plain = new(1, 1, 0, 0);

    private static void Check(bool ok, string rule)
    {
        if (!ok) throw new InvalidOperationException("Deck: " + rule);
    }

    private static int Keep(int n) => n - 1;

    private static PlayPlan Plan(BattleCard card, Situation state) =>
        Play.Plan(card.Id, card.Upgraded, card.Bind(state)) ?? throw new InvalidOperationException(card.Id.ToString());

    public static void Run()
    {
        Opening();
        DrawEffects();
        InHand();
        InstanceEffects();
        MagicSword();
    }

    private static void Opening()
    {
        int calls = 0;
        var deck = DeckCycle.Starter(n => { calls++; return Keep(n); });
        Check(deck.DrawPile.Count == 10 && calls == 9 && deck.Finisher.Id == Card.MagicSwordLuckySeven,
            "finisher outside shuffled starter");
        Check(deck.Draw(5) == 5 && deck.DrawPile.Count == 5, "opening hand");
        deck.EndTurn(Form.Normal);
        Check(deck.Draw(6) == 6 && calls == 13 && deck.Discard.Count == 0, "reshuffle on demand");
        Check(deck.Draw(20) == 4 && deck.Hand.Distinct().Count() == 10, "hand limit and instance identity");
        Check(deck.Hand.All(c => !c.Definition.Finisher), "no automatic cards");

        deck = new([new(Card.MagicSwordLuckySeven), new(Card.MagicSwordLuckySevenOpening, true),
            new(Card.Strike), new(Card.Anoko, true)], Keep);
        Check(deck.Finisher is { Id: Card.MagicSwordLuckySevenOpening, Upgraded: true }, "opening priority");
        Check(deck.Draw(1) == 1 && deck.Hand.Single().Id == Card.Anoko, "innate");
        var anoko = deck.Hand[0];
        deck.Resolve(anoko, Plan(anoko, new(default, 0)), new(1, 1, 1, 0));
        Check(deck.Hand.Count + deck.DrawPile.Count == 2 && deck.Hand.Count == 1 && deck.Discard.Count == 0 &&
              deck.Hand.Concat(deck.DrawPile).Count(c => c is { Id: Card.Meditation, Upgraded: true }) == 1,
              "power draw and one upgraded meditation");
    }

    private static void DrawEffects()
    {
        var deck = new DeckCycle([new(Card.ChihayaClassmate), new(Card.Strike), new(Card.StrongBeat)], Keep);
        deck.Draw(1);
        var choice = deck.Hand.Single();
        deck.Resolve(choice, Plan(choice, new(default, 1) { Chosen = Form.Bow }), Plain);
        Check(deck.Hand.Single().Id == Card.StrongBeat && deck.DrawPile.Single().Id == Card.Strike,
            "form search preserves other cards");
        deck.EndTurn(Form.Bow);
        Check(deck.DrawForm() == null && deck.Discard.Count == 2, "never search discard");

        foreach (bool broke in new[] { true, false })
        {
            var attack = new BattleCard(Card.NextTurnEnergyStrike);
            deck = new([attack, new(Card.Strike), new(Card.Defend), new(Card.Strike)], Keep);
            deck.Draw(1);
            attack = deck.Hand.Single();
            deck.Resolve(attack, Plan(attack, new(new(Form.Bow), 1)), new(1.3m, 1.3m, 0, 0), broke);
            Check(deck.Hand.Count == (broke ? 3 : 1), "bow break draw rounds once");
        }
        deck = new([new(Card.QuickSwitch)], Keep);
        deck.Draw(1);
        var quick = deck.Hand.Single();
        deck.Resolve(quick, Plan(quick, new(new(Form.Dual), 1)), Plain);
        Check(deck.Hand.Count == 0 && deck.Discard.Single() == quick, "draw cannot recycle resolving card");
    }

    private static void InHand()
    {
        var deck = new DeckCycle([new(Card.WholeNote), new(Card.Ritardando), new(Card.Climax, true),
            new(Card.Climax), new(Card.Strike)], Keep);
        deck.Draw(5);
        deck.EndTurn(Form.Dual);
        deck.EndTurn(Form.Bow);
        deck.EndTurn(Form.Normal);
        var retained = deck.Hand.Single(c => c.Id == Card.Ritardando);
        Check(deck.Hand.Count == 3 && deck.Discard.Count == 2 && retained.DualGrowth == 2 &&
              retained.BowGrowth == 4, "retain and independent face growth");
        Check(Plan(retained, new(new(Form.Dual), 1)).Effects.Single() is Attack { Amount: 8, Hits: 2 },
            "bind retained growth");
        var chase = new Situation(new(Form.Dual, true), 1);
        deck = new([new(Card.Pizzicato)], Keep);
        deck.Draw(1);
        var pizzicato = deck.Hand.Single();
        deck.Resolve(pizzicato, Plan(pizzicato, chase), Plain);
        Check(deck.Hand.Single().ReturnedThisTurn, "return to hand on chase");
        deck.Resolve(pizzicato, Plan(pizzicato, chase), Plain);
        Check(deck.Discard.Single() == pizzicato, "returns only once");
        deck.EndTurn(Form.Dual);
        Check(!pizzicato.ReturnedThisTurn, "next turn eligible");
    }

    private static void InstanceEffects()
    {
        var template = new BattleCard(Card.TrainingTime);
        var deck = new DeckCycle([template, template, new(Card.Arrangement), new(Card.Strike)], Keep);
        deck.Draw(3);
        var played = deck.Hand[0];
        deck.Resolve(played, Plan(played, new(default, 1) { IsCritical = true }), Plain);
        Check(played.Growth == 6 && deck.Hand[0].Growth == 0, "growth belongs to one instance");
        var arrangement = deck.Hand.Single(c => c.Id == Card.Arrangement);
        deck.Resolve(arrangement, Plan(arrangement, new(default, 3)), Plain);
        Check(deck.Exhaust.Single() == arrangement && !arrangement.Upgraded && !template.Upgraded &&
              deck.Hand.Concat(deck.DrawPile).Concat(deck.Discard).All(c => c.Upgraded), "combat-only upgrade");
        var criticalCopy = deck.CreateCopy(played);
        var rolled = Play.RollAndPlan(criticalCopy.Id, criticalCopy.Upgraded,
            criticalCopy.Bind(new(default, 2)), new SoulDice(() => 100), 1)!;
        Check(rolled.Roll.CriticalHearts == 0 && rolled.Plan.Payment.Energy == 0, "copies do not grant hearts");
        deck.Resolve(criticalCopy, rolled.Plan, rolled.Roll.Bonus);
        Check(played.Growth == 6 && criticalCopy.Growth == 12, "copy growth independent");
        var copy = deck.CreateCopy(new(Card.Arpeggio, true), 2);
        var plan = Plan(copy, new(new(Form.Dual), 0));
        Check(copy.IsCopy && plan.Payment.Energy == 0 && plan.Effects.Single() is Attack { Hits: 3 },
            "copy uses original X and upgrade");
        deck.Resolve(copy, plan, Plain);
        Check(deck.Discard.Single() == played && deck.Hand.Count == 1, "copy disappears");
        bool rejected = false;
        try { deck.Resolve(copy, plan, Plain); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "no replay of a consumed copy");
    }

    private static void MagicSword()
    {
        var deck = new DeckCycle([new(Card.MagicSwordMode), new(Card.Teleport), new(Card.Defend)], Keep);
        deck.Draw(2);
        var mode = deck.Hand[0];
        deck.Resolve(mode, Plan(mode, new(default, 1) { Swordhearts = 1 }), Plain);
        deck.AddFeint();
        Check(deck.Hand.Count(c => c.Id == Card.Feint) == 1 && deck.Exhaust.Single() == mode,
            "opening adds only one feint");
        var teleport = deck.Hand[0];
        deck.Resolve(teleport, Plan(teleport, new(default, 1) { MagicMode = true, Swordhearts = 4 }), Plain);
        Check(deck.Hand.Count == 0 && deck.Exhaust.Count == 2, "retreat removes feint");
        deck.AddFeint();
        deck.EndTurn(Form.Normal);
        deck.AddFeint();
        Check(deck.Hand.Count == 0 && deck.Discard.Single().Id == Card.Feint, "no duplicate in discard");
        deck.RemoveFeint();
        Check(deck.Discard.Count == 0, "external exit clears token");
    }
}
