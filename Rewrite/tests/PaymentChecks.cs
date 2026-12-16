using System.Reflection;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

internal static class PaymentChecks
{
    private static void Check(bool pass, string step)
    {
        if (!pass) throw new InvalidDataException($"Payment regression: {step}");
    }

    private sealed record Copy(Card Id);

    internal static void Run()
    {
        var empty = new Situation(default, 0);
        Check(Play.CanPlay(Card.Karatake, empty) && Play.Quote(Card.Karatake, false, empty) == null,
            "card requirements are independent of the native price");
        var free = empty with { EnergySpent = 0, MagicMode = true, Swordhearts = 6 };
        Check(Play.Plan(Card.Karatake, false, free)?.Payment == new Payment(0, 0, false),
            "free attack does not charge hearts");
        Check(Play.Plan(Card.StrongBeat, false, free) == null && Play.Plan(Card.Feint, false, free) == null,
            "payments cannot bypass form or attack-intent checks");
        var dice = new SoulDice(() => 10);
        foreach (int spent in new[] { 0, 1, 2, 3, 4 })
        {
            var paid = empty with { EnergySpent = spent };
            var roll = Play.RollAndPlan(Card.Karatake, false, paid, dice, 1)!;
            Check(roll.Plan.Payment == new Payment(spent, 0, false) && roll.Roll.Pool.Count == Math.Max(1, spent),
                "surcharge and discount retain native dice cost");
            var repeated = Play.RollAndPlan(Card.Karatake, false, paid with { Replay = true }, dice, 1)!;
            Check(repeated.Plan.Payment == default && repeated.Roll.Pool.Count == 1, "replay never pays twice");
        }

        var dual = new Situation(new(Form.Dual, NextChases: true, Attacks: 2), 0);
        dual = dual with { Powers = dual.Powers.Add(Card.Transpose, 1) };
        Check(Play.AdjustCost(Card.Finale, 6, dual) == 2 && Play.AdjustCost(Card.Finale, 1, dual) == 0 &&
            Play.AdjustCost(Card.Legato, 3.5m, dual) == 1.5m && Play.AdjustCost(Card.GuardStance, 3, dual) == 3,
            "stack discounts against incoming price");
        Check(Play.AdjustCost(Card.Arpeggio, 2, dual) == 2, "X price unchanged");
        foreach (bool auto in new[] { false, true })
        {
            var x = dual with { EnergySpent = 3, CopiedX = 3, Replay = !auto, AutoPlay = auto };
            var arpeggio = Play.Plan(Card.Arpeggio, true, x)!;
            Check(arpeggio.Payment.Energy == 0 && arpeggio.Effects.Single() is Attack { Hits: 4 },
                "copied or repeated X retains magnitude without another payment");
        }

        var encore = dual with { Energy = 4, Charge = 5, Block = 9, Echo = Form.Dual };
        PlayPlan Repeat(Card card, bool plus = false)
        {
            var rolled = Play.RollAndPlan(card, plus, encore, dice, 1)!;
            return Play.Echo(card, plus, encore, rolled)!;
        }
        foreach (bool plus in new[] { false, true })
        {
            Check(Repeat(Card.Cadence, plus).Effects.Length == 0 &&
                Repeat(Card.EatPassersby, plus).Effects.Length == 0, "duet cannot reuse spent charge or block");
            Check(Repeat(Card.ChargeBurst, plus).Effects.OfType<Attack>().Single().Amount == (plus ? 11 : 7),
                "duet uses both charge grants");
            Check(Repeat(Card.RollBoostStrike, plus).Effects.Single() is Attack a &&
                a.Amount == (plus ? 11 : 10) && a.Additional.Length == 0, "duet sees exactly one chase");
        }
        var doubleRoll = Play.RollAndPlan(Card.ChargeBurst, true, encore, new SoulDice(() => 100), 1)!;
        int gained = doubleRoll.Roll.Bonus.AmplifyCount(3);
        var duplicate = Play.Echo(Card.ChargeBurst, true, encore, doubleRoll)!;
        Check(duplicate.Effects[0] is ActionEffect grant && grant.Amount == gained &&
            duplicate.Effects[1] is Attack damage && damage.Amount == 5 + gained * 2,
            "echo repeats amplified grants using the committed die");
        var replay = Play.Plan(Card.Pizzicato, false, encore with { Replay = true, EnergySpent = 1 })!;
        Check(replay.Payment == default && replay.After == encore.Stance &&
            replay.Effects is [Attack { Additional.Length: 0 }], "replays cannot consume chase or return a card twice");
        Check(Play.Plan(Card.MagicSwordLuckySevenOpening, false, empty with { AutoPlay = true, AutomaticHits = 0 })!
            .Effects.Last() is ActionEffect { Kind: ActionKind.TriggerLuckySeven, Amount: 0 },
            "zero-heart finisher can receive the sword tassel bonus");

        var ledger = new HeartPayments<Copy>();
        var original = new Copy(Card.Karatake);
        var second = new Copy(Card.Karatake);
        var magic = empty with { MagicMode = true, Energy = 1, Swordhearts = 4 };
        var clear = magic with { Powers = magic.Powers.Add(Card.SwordheartClarity, 1) };
        int Query(Copy card, Situation view, int price, bool commit = true) =>
            ledger.EnergyDue(card, price, view, commit);
        int Take(Copy card) => ledger.Take(card, false, true);
        Check(Query(original, clear, 3, false) == 1 && Take(original) == 0, "preview cannot reserve hearts");
        Check(Query(original, clear, 3) == 1 && Query(second, magic, 2) == 1, "two physical cards");
        Check(Query(original, empty, 1, false) == 1 && ledger.Take(original, true, true) == 0 &&
            ledger.Take(original, false, false) == 0, "nested preview and replay leave the receipt alone");
        Check(Take(second) == 1 && Take(original) == 4 && Take(original) == 0, "one debit per play");
        Check(Query(original, clear with { Swordhearts = 3 }, 3) == 3 && Take(original) == 0,
            "insufficient hearts leave the native price for possible star payment");
        Check(Query(original, clear, int.MaxValue) == int.MaxValue && Take(original) == 0, "overflow");
        Check(Query(original, magic, 3) == 1 && Query(original, magic, 0) == 0 && Take(original) == 0,
            "a fresh spend supersedes an abandoned payment");
        var plain = magic with { MagicMode = false };
        Check(Query(original, plain, 2) == 2 && Take(original) == 0, "mode required");
        var universal = plain with { Powers = plain.Powers.Add(Card.MagicSwordUniversality, 1) };
        Check(Query(original, universal, 2) == 1 && Take(original) == 1, "universal payment outside mode");

        for (int energy = 0; energy <= 4; energy++)
        for (int hearts = 0; hearts <= 10; hearts++)
        for (int price = 0; price <= 7; price++)
        foreach (var view in new[] { plain, magic, clear, universal })
        {
            var state = view with { Energy = energy, Swordhearts = hearts };
            int cost = Math.Max(0, price - energy) * (view == clear ? 2 : 1);
            int debit = view != plain && cost <= hearts ? cost : 0;
            int expected = debit == 0 ? price : energy;
            Check(Query(original, state, price, false) == expected && Query(original, state, price) == expected &&
                Take(original) == debit && Take(original) == 0, "preview and commit agree");
        }
    }

    internal static void ValidateHost(Assembly runtime)
    {
        var adapter = runtime.GetType("HBRGOSakiMod.Runtime.PaymentHost", true)!;
        var card = runtime.GetType("HBRGOSakiMod.Runtime.ThirtyOneOModel", true)!.BaseType!;
        var hooks = adapter.GetNestedTypes(BindingFlags.NonPublic)
            .SelectMany(type => type.CustomAttributes)
            .Where(a => a.AttributeType.Name == "HarmonyPatch" && a.ConstructorArguments.Count == 2)
            .Select(a => ((Type)a.ConstructorArguments[0].Value!).GetMethod((string)a.ConstructorArguments[1].Value!)!)
            .ToDictionary(method => method.Name);
        var spend = hooks["SpendResources"];
        var enough = hooks["HasEnoughResourcesFor"];
        var price = hooks["GetWithModifiers"];
        Check(spend.DeclaringType == card && spend.ReturnType == typeof(Task<(int, int)>) &&
            spend.GetParameters().Length == 0 && enough.ReturnType == typeof(bool) &&
            enough.GetParameters()[0].Name == "card" && enough.GetParameters()[0].ParameterType == card &&
            price.ReturnType == typeof(int) && price.GetParameters().Single().Name == "modifiers" &&
            price.DeclaringType == card.GetProperty("EnergyCost")?.PropertyType, "host cost hook signatures");
        var manual = runtime.GetType("HBRGOSakiMod.Runtime.ElectronicSoldierManual31O", true)!;
        foreach (var method in new[] { "BeforeCardPlayed", "AfterCardPlayed" })
            Check(manual.GetMethod(method)?.DeclaringType == manual, method);
        Console.WriteLine("PASS  Native energy checks, payment and swordheart hooks");
    }
}
