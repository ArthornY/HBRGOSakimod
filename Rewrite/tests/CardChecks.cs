using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Runs;

namespace HBRGOSakiMod.Tests;

internal static class CardChecks
{
    static void Check(bool ok, string note) { if (!ok) throw new InvalidOperationException(note); }

    public static void Run()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/steam.json")));
        var cards = json.RootElement.GetProperty("cards").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Check(cards.Count == 407, "registered card count");
        using var labels = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/titles.zhs.json")));
        var titles = labels.RootElement;
        foreach (string key in cards.Keys)
            Check(!string.IsNullOrWhiteSpace(titles.GetProperty("cards").GetProperty(key).GetString()), key);
        foreach (var category in new[] { "RewardRelicTypes", "InternalRelicTypes", "PotionTypes" })
        {
            var names = titles.GetProperty(category == "PotionTypes" ? "potions" : "relics");
            foreach (var id in json.RootElement.GetProperty(category).EnumerateArray())
                Check(!string.IsNullOrWhiteSpace(names.GetProperty(id.GetString()!).GetString()), category);
        }
        foreach (var relic in Roster.All.SelectMany(hero => hero.Relics))
            Check(titles.GetProperty("relics").TryGetProperty(relic, out _), relic);
        foreach (var hero in Roster.All)
        foreach (string key in hero.Cards)
            Check(cards[key].GetProperty("pools").EnumerateArray().Any(p => p.GetString() == hero.Id.Split('_')[^1]
                || hero == Roster.Hotaru && p.GetString() == "Hotaru"), hero.Id + " " + key);
        Check(Roster.All.Single(x => x.Selectable) == Roster.ThirtyOneO, "redesign lock");
        Check(Roster.ThirtyOneO.Cards.Length == 11 && Roster.ThirtyOneO.Relics.Length == 4, "31O starter");
        Check(Deck.ByKey.Count == 90 && Deck.ByKey.Count == cards.Values.Count(c =>
            c.GetProperty("pools").EnumerateArray().Any(p => p.GetString() == "31O")), "pool count");
        int total = 0;
        foreach (var (key, spec) in Deck.ByKey)
        {
            var row = cards[key];
            Check(row.GetProperty("cost").GetInt32() == spec.Cost &&
                row.GetProperty("upgraded").GetInt32() == spec.UpgradedCost &&
                row.GetProperty("form").GetBoolean() == spec.UsesForm &&
                row.GetProperty("x").GetBoolean() == spec.CostsX &&
                row.GetProperty("kind").GetString() == spec.Kind.ToString() &&
                row.GetProperty("rarity").GetString() == spec.Rarity.ToString() &&
                row.GetProperty("target").GetString() == spec.Target.ToString(), key);
            var words = row.TryGetProperty("keywords", out var array)
                ? array.EnumerateArray().Select(x => x.GetString()).ToArray() : [];
            Check(spec.Retained(false) == words.Contains("Retain") && spec.Exhausts == words.Contains("Exhaust"), key);
            foreach (bool plus in new[] { false, true })
            foreach (var form in new[] { Form.Bow, Form.Dual })
            {
                var input = new Situation(new Stance(form, true), 3)
                {
                    Chosen = Form.Bow, MagicMode = spec.Id == Card.Feint, Swordhearts = 6, Block = 9, Charge = 4,
                    Broken = 1, AttackIncoming = true, TargetBroken = true, Living = 2,
                    AutoPlay = spec.Finisher, AutomaticHits = spec.Finisher ? 4 : -1
                };
                var plan = Play.Plan(spec.Id, plus, input);
                Check(plan is { Effects.Length: > 0 }, key);
                if (spec.UsesForm)
                    Check(Play.Plan(spec.Id, plus, input with { Stance = default }) == null, key);
                total++;
            }
        }
        Console.WriteLine($"      {total} card / upgrade / form combinations");
        var normal = new Situation(default, 3);
        var bow = normal with { Stance = new(Form.Bow), Living = 2 };
        var dual = normal with { Stance = new(Form.Dual) };
        var first = Play.Plan(Card.StrongBeat, false, dual)!;
        var second = Play.Plan(Card.StrongBeat, true, dual with { Stance = first.After })!;
        Check(first.Effects.Single() is Attack { Amount: 4, Hits: 2 } && first.Payment == new Payment(1, 0, false), "strong beat");
        Check(second.Payment == new Payment(0, 0, true) && second.Effects.Single() is Attack
            { Amount: 6, Hits: 2, Additional: [0.5m] } && !second.After.NextChases, "chase");
        Check(Play.Plan(Card.StrongBeat, true, bow)!.Effects.Single() is Attack
            { Amount: 10, Hits: 1, BreakPower: 2, Target: Target.AllEnemies, BowFactor: 1 }, "multi bow");
        Check(Play.Plan(Card.StrongBeat, false, bow with { Living = 1 })!.Effects.Single() is Attack
            { BowFactor: 1.25m }, "last opponent");
        Check(Play.Plan(Card.Desuwa, false, normal with { Roll = 75 })!.Effects.Length == 1 &&
            Play.Plan(Card.Desuwa, false, normal with { Roll = 76 })!.Effects.Length == 2, "desuwa strict boundary");
        Check(Play.Plan(Card.ChihayaClassmate, true, normal with { Chosen = Form.Dual })!.Effects is
            [Enter { Form: Form.Dual }, ActionEffect { Kind: ActionKind.DrawForm }], "choice and search");
        foreach (var source in new[] { Card.ChihayaClassmate, Card.ChangeHands, Card.GuardStance,
                     Card.Breath, Card.QuickSwitch, Card.FingerRoll, Card.Transpose })
        foreach (var choice in new[] { Form.Bow, Form.Dual, Form.Normal })
        {
            var plan = Play.Plan(source, false, normal with { Chosen = choice, CopiedX = 1 })!;
            Check(plan.After.Current == choice && plan.Effects.OfType<Enter>().Count() == (choice == Form.Normal ? 0 : 1),
                $"{source} form after selection {choice}");
            Check(plan.Effects.OfType<ActionEffect>().Count(a => a.Kind == ActionKind.DrawForm) ==
                (source == Card.ChihayaClassmate && choice != Form.Normal ? 1 : 0), $"{source} form search {choice}");
        }
        Check(Play.Plan(Card.ChihayaClassmate, false, bow)!.After.Current == Form.Bow,
            "no selection must preserve an existing form");
        Check(Play.Quote(Card.MagicSwordLuckySeven, true, normal) == null, "manual finisher");
        var both = bow with { Powers = bow.Powers.Add(Card.Polyphony, 1) };
        Check(Play.Plan(Card.Tuning, true, both)!.Effects is [ActionEffect { Amount: 3 },
            Status { Face: Form.Bow }, Status { Face: Form.Dual }], "one draw under polyphony");
        var mode = normal with { Energy = 1, Swordhearts = 4, MagicMode = true,
            Powers = normal.Powers.Add(Card.SwordheartClarity, 1) };
        Check(Play.Quote(Card.Karatake, false, mode) is { Hearts: 4, Energy: 1 }, "swordheart substitutes");
        Check(Play.Quote(Card.Karatake, false, mode with { Swordhearts = 3 }) is null, "insufficient hearts");
    }
}
