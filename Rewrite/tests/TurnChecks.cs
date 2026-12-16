using HBRGOSakiMod.Overdrive;

namespace HBRGOSakiMod.Tests;

internal static class TurnChecks
{
    public static void Run()
    {
        RejectedAndCanceled();
        SharedTurn();
        CombatExit();
    }

    private static void Check(bool valid, string reason)
    {
        if (!valid) throw new InvalidOperationException($"OD turn failed: {reason}");
    }

    private static TurnSession<int> Party() => new(new PartyBudget().EnterAct(1),
        new Dictionary<ulong, TurnSeat<int>>
        {
            [8] = new(1, [1, 2], new Meter(2).Credit(450))
            {
                Draw = [3, 4], Discard = [5], Exhaust = [6], Unavailable = [7], Ready = true, ForcedReady = true
            },
            [9] = new(4, [11], new Meter(2).Credit(300)) { Draw = [12, 13] }
        });

    private static Dictionary<ulong, TurnDeck<int>> Decks() => new()
    {
        [8] = new([6, 3, 7, 4, 5, 2, 1], EnergyBonus: 1),
        [9] = new([13, 11, 12])
    };

    private static void RejectedAndCanceled()
    {
        var party = Party();
        var original = party.Players;
        var decks = Decks();
        Check(!party.Prepare(1, 8, 1, decks, false), "cannot interrupt a pending choice");
        Check(!party.Prepare(1, 8, 3, decks, true), "not enough charge");
        Check(!party.Prepare(1, 3, 1, decks, true), "unknown owner");
        decks.Remove(9);
        Check(!party.Prepare(1, 8, 1, decks, true), "cannot partially suspend the party");
        decks[9] = new([11, 11]);
        Check(!party.Prepare(1, 8, 1, decks, true), "duplicated origin ID");
        Check(party.Players == original && party.Proposed is null && party.Budget.Remaining == 3,
            "failed activation has no side effects");
        decks = Decks();
        Check(party.Prepare(1, 8, 1, decks, true), "opening proposal");
        Check(!party.Prepare(2, 9, 1, decks, true) && !party.Accept(2), "one pending activation");
        Check(party.Players == original && party.Budget.Remaining == 3, "proposal reserves no resources");
        Check(party.Cancel(1) && !party.Cancel(1) && !party.Accept(1), "cancel exactly once");
        Check(party.Players == original && party.Budget.Remaining == 3, "cancel preserves original state");
        Check(!party.Prepare(1, 8, 1, decks, true), "no replays of canceled activations");
        Check(party.Update(0, 9, original[9] with { Ready = true }) && !party.Prepare(2, 8, 1, decks, true),
            "all players have already ended");
    }

    private static void SharedTurn()
    {
        var party = Party();
        var decks = Decks();
        Check(party.Prepare(11, 8, 1, decks, true) && party.Accept(11), "owner can interrupt after voting");
        Check(party.Budget.Remaining == 2 && !party.Accept(11), "single shared payment");
        var a = party.Players[8];
        var b = party.Players[9];
        Check(a.Hand.SequenceEqual([3, 4, 5]) && a.Draw.SequenceEqual([2, 1]) && a.Energy == 3,
            "deal after filtering exhausted cards and used powers");
        Check(a.Discard.IsEmpty && a.Exhaust.IsEmpty && !a.Ready && !a.ForcedReady, "clean active state");
        Check(b.Hand.SequenceEqual([13, 11, 12]) && b.Energy == 2, "each ally gets a separate deal");
        Check(!party.Prepare(12, 9, 1, decks, true) && !party.Cancel(11), "no nesting or post-accept refund");
        Check(party.Promote(11, 3) && !party.Promote(11, 2) && party.Bonus.DamageFactor == 1.5m,
            "reward raises the active level and cannot downgrade it");
        Check(party.Players[8].Energy == 3 && party.Players[8].Hand.Length == 3, "no second entry deal");
        Check(party.Credit(11, 8, 32) && party.Credit(11, 9, 32), "both relic holders gain charge");
        Check(party.Update(11, 8, a with
        {
            Energy = 0, Hand = [5, 999], Exhaust = [3], Unavailable = [4], Removed = [2]
        }), "publish OD changes without overwriting meter");
        Check(party.Update(11, 9, b with { Energy = 0, Hand = [], Ready = true }), "second ally ends");
        Check(party.Finish(11) && !party.Finish(11), "settle once");
        a = party.Players[8];
        b = party.Players[9];
        Check(a.Energy == 1 && a.Ready && a.ForcedReady && a.Hand.SequenceEqual([1]),
            "restore old energy and votes without generated or removed cards");
        Check(a.Draw.SequenceEqual([3, 4]) && a.Discard.SequenceEqual([5]) && a.Exhaust.SequenceEqual([6]),
            "resume original pile order");
        Check(!b.Ready && b.Energy == 4 && b.Hand.SequenceEqual([11]), "original ally state");
        Check(a.Meter is { Active: 0, Charge: 282 } && b.Meter is { Active: 0, Charge: 332 },
            "only the initial paid level costs charge");
        Check(party.Prepare(12, 9, 1, decks, true) && party.Accept(12), "second owner");
        Check(party.Players[8].Hand.SequenceEqual([5, 1]), "OD exhaustion and used powers persist");
        Check(!party.Finish(11) && !party.Update(11, 8, a) && !party.Credit(11, 8, 100), "late callbacks");
        Check(party.Finish(12) && party.Budget.Remaining == 1, "second actor shares the budget");
    }

    private static void CombatExit()
    {
        var party = new TurnSession<int>(default, new Dictionary<ulong, TurnSeat<int>>
        {
            [8] = new(1, [1], new Meter(2)), [9] = new(4, [11])
        });
        Check(!party.Prepare(1, 9, 2, Decks(), true, reward: true), "only a relic holder can activate");
        Check(party.Prepare(1, 8, 2, Decks(), true, reward: true) && party.Accept(1),
            "free level does not require budget or charge");
        Check(party.Players[9].Energy == 2 && party.Players[9].Hand.Length == 3, "short deck, no relic");
        Check(party.Credit(1, 8, 30) && party.Update(1, 9, party.Players[9] with { Alive = false }), "ally death");
        Check(party.Finish(1) && party.Players[9].Hand.IsEmpty && !party.Players[9].Alive,
            "dead ally never regains a hand");
        Check(party.Players[8].Meter?.Charge == 30 && party.Budget.Remaining == 0, "reward retains charge");
        Check(party.Prepare(2, 8, 3, Decks(), true, reward: true) && party.Accept(2), "new free turn");
        Check(party.EndCombat(Victory.Boss) && !party.EndCombat(Victory.Boss) && !party.Finish(2),
            "combat end invalidates the suspended turn and pays once");
        Check(party.Phase == TurnPhase.Closed && party.Budget.Remaining == 3 &&
            party.Players[8].Meter is { Active: 0, Charge: 0 } && party.Players[8].Hand.IsEmpty,
            "combat teardown clears temporary state");
    }
}
