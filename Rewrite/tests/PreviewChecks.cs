using System.Reflection;
using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;

namespace HBRGOSakiMod.Tests;

internal static class PreviewChecks
{
    public static void Run()
    {
        var state = new Situation(new Stance(Form.Dual, NextChases: true, Chases: 2, TotalChases: 5, Breaks: 3), 0)
        {
            DualGrowth = 6, BowGrowth = 8, Charge = 4, Growth = 12, Block = 9, Broken = 2
        };
        void Check(bool test, string detail)
        {
            if (!test) throw new InvalidOperationException(detail);
        }

        var shell = GhostPhase.Shield(Combatant.Enemy(136, 40, EncounterTier.Boss), 1, new EnemyScaling(), 0);
        var ghost = shell.TakeHit(new Hit(200)).After;
        Check(shell.MaxDp == 129 && GhostPhase.Tick(ghost, true) == ghost &&
            GhostPhase.Tick(ghost, false).BreakTurns == ghost.BreakTurns - 1 &&
            GhostPhase.HammerHits(false) == 1 && GhostPhase.HammerHits(true) == 2 &&
            GhostPhase.PiercingBonus(true, 3) == 6 && GhostPhase.Incoming(new Hit(10), true).Preview(ghost) == 15,
            "Tezuka permanent shell break and ghost modifiers");
        var both = state with { Energy = 3, Powers = state.Powers.Add(Card.Polyphony, 1) };
        var volley = Play.Plan(Card.SwitchingSlash, false, both)!.Effects.OfType<Attack>().Last();
        var boost = Play.Plan(Card.RollBoostStrike, true, both)!.Effects.OfType<Attack>().Last();
        var burst = Play.Plan(Card.ChargeBurst, true, both)!.Effects.OfType<Attack>().Single();
        Check(LiveEffects.Refresh(volley, both, 3, 4, 15, 3).Hits == 6 &&
            LiveEffects.Refresh(boost, both, 3, 4, 15, 3).Amount == 32 &&
            LiveEffects.Refresh(burst, both, 3, 4, 15, 3).Amount == 15, "live counters between attacks");
        Check(Play.Plan(Card.Reverb, true, both with { TargetBroken = true, PermanentBreak = true })!.Effects.Length == 0,
            "no extension for permanent break");
        Check(CardScaling.Applies(Form.Dual, state) && !CardScaling.Applies(Form.Bow, state), "inactive form");
        Check(CardScaling.Applies(Form.Bow, state with { Powers = state.Powers.Add(Card.Polyphony, 1) }),
            "both forms with polyphony");
        Check(CardScaling.Applies(Form.Bow, state with { Stance = default }), "no form selected");
        Check(Play.Quote(Card.RollBoostStrike, true, state) == null &&
            CardScaling.Bonus(Card.RollBoostStrike, Form.Dual, true, state) == 15, "preview without energy");
        foreach (var face in new[] { Form.Dual, Form.Bow })
        foreach (bool upgraded in new[] { false, true })
        {
            var input = state with { Energy = 3, Stance = state.Stance with { Current = face } };
            Attack Hit(Card id) => Play.Plan(id, upgraded, input)!.Effects.OfType<Attack>().Single();
            bool dual = face == Form.Dual;
            Check(Hit(Card.SwitchingSlash).Hits == 5, "exclude current chase and count broken opponents");
            Check(Hit(Card.RollBoostStrike).Amount == 8 + (dual ? 6 * (upgraded ? 3 : 2) : 3 * (upgraded ? 6 : 4)),
                "include the new chase in combat growth");
            Check(Hit(Card.Ritardando).Amount == (dual ? (upgraded ? 8 : 6) + 6 : (upgraded ? 16 : 12) + 8),
                "independent card growth");
            Check(Hit(Card.TrainingTime).Amount == (upgraded ? 25 : 22), "training growth");
            Check(Hit(Card.ChargeBurst).Amount == (upgraded ? 7 : 5) && Hit(Card.Cadence).Amount == 12,
                "charge after gain and before loss");
            Check(Hit(Card.EatPassersby).Amount == 18, "read block before removal");
        }
        Check(CardScaling.ExtraHits(Form.Dual, state with { Broken = 4 }) == 2 &&
            CardScaling.ExtraHits(Form.Bow, state with { Broken = 4 }) == 4, "distinct hit counters");
        Check(CardScaling.Bonus(Card.ChargeBurst, Form.Normal, true, state with { ChargeAfterGain = 9 }) == 9,
            "use committed result after amplification");
    }

    // The adapter embeds its own copy of the rules. Resolve its definitions by
    // public ID so the checks do not require a cast between the two assemblies.
    internal static void ValidateHost(Assembly runtime)
    {
        using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "contracts/card-variables.json")));
        var deck = runtime.GetType("HBRGOSakiMod.Cards.Deck", true)!;
        var byKey = deck.GetProperty("ByKey")!.GetValue(null)!;
        var lookup = deck.GetProperty("ByKey")!.PropertyType.GetProperty("Item")!;
        var display = runtime.GetType("HBRGOSakiMod.Runtime.CardDisplay", true)!;
        var values = display.GetMethod("Values", BindingFlags.NonPublic | BindingFlags.Static)!;
        var missing = new List<string>();
        int count = 0;
        foreach (string id in Deck.ByKey.Keys)
        {
            var spec = lookup.GetValue(byKey, [id]);
            var names = data.RootElement.GetProperty(id).EnumerateArray().Select(x => x.GetString()!).ToArray();
            count += names.Length;
            var basic = (Dictionary<string, int>)values.Invoke(null, [spec, false])!;
            var plus = (Dictionary<string, int>)values.Invoke(null, [spec, true])!;
            foreach (var key in names)
                if (!basic.ContainsKey(key) || !plus.ContainsKey(key)) missing.Add(id + "." + key);
            if (!basic.Keys.ToHashSet().SetEquals(plus.Keys)) missing.Add(id + ".upgrade");
        }
        if (missing.Count != 0) throw new InvalidDataException(string.Join(", ", missing));
        Console.WriteLine($"PASS  {count} localized variables across {Deck.ByKey.Count} cards and their upgrades");
    }
}
