using System.Reflection;
using System.Runtime.CompilerServices;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Relics;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

internal static class RewardChecks
{
    internal static void Run()
    {
        MarkAndGuide();
        Switches();
        Manual();
        EventCards();
        RestAndShield();
    }

    private static void Expect(bool condition, string requirement)
    {
        if (!condition) throw new InvalidOperationException("Relics: " + requirement);
    }

    // Use the game's save implementation with uninitialized models. This exercises inheritance
    // without constructing a player, opening a run, or touching any save file.
    internal static void ValidateHost(Assembly runtime)
    {
        var starter = runtime.GetType("HBRGOSakiMod.Runtime.ElectronicSoldierManual31O", true)!;
        var upgrade = runtime.GetType("HBRGOSakiMod.Runtime.Ketsu", true)!;
        var game = starter.BaseType!.BaseType!.Assembly;
        var cache = game.GetType("MegaCrit.Sts2.Core.Saves.Runs.SavedPropertiesTypeCache", true)!;
        var save = game.GetType("MegaCrit.Sts2.Core.Saves.Runs.SavedProperties", true)!;
        foreach (var modelType in runtime.GetExportedTypes().Where(t => !t.IsAbstract))
        foreach (var field in modelType.GetProperties().Where(p => p.DeclaringType!.Assembly == runtime &&
                 p.CustomAttributes.Any(a => a.AttributeType.Name == "SavedPropertyAttribute")))
            Expect(field.CanWrite, $"save setter missing on {modelType.Name}.{field.Name}");
        var anchor = runtime.GetType("HBRGOSakiMod.Runtime.SoulOfAnchor", true)!;
        var garden = runtime.GetType("HBRGOSakiMod.Runtime.GardenAnchor", true)!;
        foreach (var model in new[] { starter, upgrade, anchor, garden })
        {
            cache.GetMethod("InjectTypeIntoCache")!.Invoke(null, [model]);
            var fields = model.GetProperties().Where(p => p.DeclaringType!.Assembly == runtime &&
                p.CustomAttributes.Any(a => a.AttributeType.Name == "SavedPropertyAttribute")).ToArray();
            var source = RuntimeHelpers.GetUninitializedObject(model);
            foreach (var field in fields)
            {
                Expect(field.CanWrite, $"save setter missing on {model.Name}.{field.Name}");
                object sample = field.PropertyType == typeof(int) ? 7 : field.PropertyType == typeof(bool) ? true : field.Name;
                field.SetValue(source, sample);
            }
            if (anchor.IsAssignableFrom(model))
            {
                var observe = anchor.GetMethod("Observe", BindingFlags.Instance | BindingFlags.NonPublic)!;
                observe.Invoke(source, [1005.4m]);
                observe.Invoke(source, [9m]);
                Expect(fields.Single(f => f.Name == "RunPeakTotalDamageData").GetValue(source) is "1005.4",
                    "run peak survives a smaller play");
            }
            var serialized = save.GetMethod("FromInternal")!.Invoke(null, [source, null]);
            var copy = RuntimeHelpers.GetUninitializedObject(model);
            save.GetMethod("FillInternal")!.Invoke(serialized, [copy]);
            Expect(fields.All(f => Equals(f.GetValue(copy), f.GetValue(source))), $"{model.Name} save roundtrip");
            Console.WriteLine($"PASS  {model.Name} round-trip ({fields.Length} saved fields)");
            if (model != starter) continue;
            var converted = RuntimeHelpers.GetUninitializedObject(upgrade);
            upgrade.GetMethod("UpgradeFrom", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(converted, [copy]);
            object? Read(string field) => upgrade.GetProperty(field)!.GetValue(converted);
            Expect(Read("SixSensePoints") is 49 && Read("Talent") is 0 && Read("SixSenseAllocationRevision") is 8
                && Read("HbrFateDiceData") is "HbrFateDiceData" && Read("MemoryGardenMetCharacters") is "MemoryGardenMetCharacters",
                "starter replacement refunds points and carries fate and garden data");
        }
    }

    private static void MarkAndGuide()
    {
        var state = new Situation(default, 3) { SevenMark = true };
        RolledPlay Cast(int raw, Card id = Card.ChargeBurst) =>
            Play.RollAndPlan(id, false, state, new SoulDice(() => raw), 1)!;
        var burst = Cast(7);
        Expect(burst.Plan.Effects.OfType<Attack>().Single().Amount == 3, "burst includes the marked roll");
        Expect(burst.Plan.Effects.OfType<ActionEffect>().Single(a => a.Kind == ActionKind.Charge).Amount == 1,
            "burst emits only its own charge, with the mark paid separately");
        Expect(Cast(98).Roll is { Threshold: 100, Best.Critical: false }, "mark cannot upgrade the current roll");
        Expect(Cast(8).Plan.Effects.OfType<Attack>().Single().Amount == 1, "unmarked roll");
        Expect(Cast(7, Card.Crescendo).Plan.Effects.OfType<ActionEffect>().Single().Amount == 2,
            "charge duplication sees the award immediately");
        Expect(RewardRules.SevenCharge(false, 7) == 0 && RewardRules.SevenCharge(true, 0) == 0 &&
            RewardRules.SevenCharge(true, 105) == 0, "mark only accepts equipped natural D100 results");
        Expect(RewardRules.AddCharge(int.MaxValue, 2) == int.MaxValue, "charge overflow");
        var pool = new Queue<int>([7, 8]);
        var advantage = Play.RollAndPlan(Card.ChargeBurst, false, state with { GuideAdvantage = true },
            new SoulDice(pool.Dequeue), 1, [new RollModifier("test", 6, ModifierType.Flat)])!;
        Expect(advantage.Roll is { Pool.Count: 2, Best.Raw: 8, Best.Score: 14 } &&
            advantage.Plan.Effects.OfType<Attack>().Single().Amount == 1, "neither a discarded seven nor a modified fourteen pays");
        var fate = new FateCombat(FateRun.Start().Acquire(Fragment.AllIn));
        var blocked = Play.RollAndPlan(Card.Strike, false, state with { GuideAdvantage = true },
            new SoulDice(() => 20, fate), 1)!;
        Expect(blocked.Roll.Pool.Count == 1, "All In disables Guide");
        var critical = Cast(100).Roll.Best;
        Expect(RewardRules.FirstCritical(false, critical) && !RewardRules.FirstCritical(true, critical) &&
            !RewardRules.FirstCritical(false, burst.Roll.Best), "first critical per combat");
        Expect(RewardRules.LuckySevenHits(-1, true) == -1 && RewardRules.LuckySevenHits(0, true) == 3 &&
            RewardRules.LuckySevenHits(3, true) == 6 && RewardRules.LuckySevenHits(3, false) == 3, "tassel");
    }

    private static void Switches()
    {
        var tracker = new SwitchTracker();
        SwitchCount usual = default;
        object od = new();
        bool Claim(int turn, bool enemy = false, object? token = null) =>
            tracker.TryClaim(turn, enemy, token, ref usual);
        Expect(!Claim(0) && Claim(1) && !Claim(1), "first regular switch");
        Expect(Claim(1, token: od) && !Claim(1, token: od) && Claim(1, true, od), "OD switch per side");
        Expect(Claim(1, token: new()) && !Claim(1) && Claim(1, true) && !Claim(1, true), "resumed regular turn");
        Expect(!new SwitchTracker().TryClaim(1, false, null, ref usual) && Claim(2), "saved side and next turn");
        Expect(RewardRules.OfferMusicStand(1, false, false) && !RewardRules.OfferMusicStand(1, true, false)
            && !RewardRules.OfferMusicStand(1, false, true) && !RewardRules.OfferMusicStand(2, false, false), "music stand");
    }

    private static void Manual()
    {
        var manual = new SenseRun(new(1, 2, 3, 4, 5, 6), 7, 15, true, false, 1, 0);
        var next = RewardRules.ConvertManual(manual);
        Expect(next is { Points: 28, Pending: 1, Started: true, Revision: 16 } && next.Levels == default,
            "Ketsu refunds allocated points and keeps pending drops");
        Expect(next.Start(_ => throw new InvalidOperationException()) == next, "Ketsu cannot reroll starting points");
        var paid = next.Win(Victory.Elite, _ => 0, ketsu: true);
        Expect(paid.Points == 32 && paid.Win(Victory.Elite, _ => 0, ketsu: true) == paid, "Ketsu elite bonus once");
        var full = new SenseRun(new(99, 99, 99, 99, 99, 99), revision: int.MaxValue);
        Expect(RewardRules.ConvertManual(full) is { Points: 594, Revision: int.MaxValue }, "full refund at cap");
    }

    private static void EventCards()
    {
        var plays = new[] { ("A", 1, 0), ("B", 0, 0), ("A", 1, 1), ("A", 2, 0) };
        var picks = RewardRules.RecallChoices(plays, p => (p.Item1, p.Item2));
        Expect(picks.SequenceEqual([plays[2], plays[1], plays[3]]), "Recall keeps latest per card and enchantment");
        float NoRoll() => throw new InvalidOperationException("Unexpected Neow roll");
        Expect(!RewardRules.CanOfferClouds(1, 3, NoRoll) && !RewardRules.CanOfferClouds(0, 2, NoRoll),
            "Neow leaves other starts and RNG alone");
        Expect(RewardRules.CanOfferClouds(0, 3, () => .249f) && !RewardRules.CanOfferClouds(0, 3, () => .25f),
            "Neow offer probability");
        Expect(RewardRules.ReduceDraw(2, 3) == 0 && RewardRules.ReduceDraw(5.5m, 2) == 3.5m, "Amnesia draw floor");
    }

    private static void RestAndShield()
    {
        var rest = Combatant.Player(80, 160).WithResources(50, 20).Rest(24);
        Expect(rest.Dp == 68, "normal rest heals DP by the HP heal ratio");
        Expect(rest.RecoverDp(RewardRules.TeacupRecovery(rest.MaxDp, rest.Dp)).After.Dp == 160,
            "teacup's separate heal is limited by missing DP");
        Expect(RewardRules.TeacupRecovery(100, 20) == 80 && RewardRules.TeacupRecovery(100, 0) == 0 &&
            RewardRules.TeacupRecovery(100, 115) == 0, "Steam teacup fills missing unbroken DP");
        Expect(RewardRules.ShieldChange(3, -5, true) == -3 && RewardRules.ShieldChange(3, -2, true) == -2 &&
            RewardRules.ShieldChange(3, 4, true) == 0 && RewardRules.ShieldChange(3, -1, false) == 0,
            "shield layers only fall to the owner's commands");
        var check = new ShieldCheck(1, 2, 3, 4, 5, 1, 7, 8, "body", "foe", "card", 12.5m, 6);
        Expect(check.Seed(0) == 4121340354U && check.Seed(1) == 4121340355U, "shield deterministic die seeds");
        int Sample(uint seed) => seed == check.Seed(0) ? 40 : 98;
        var fate = FateRun.Start();
        var success = check.Resolve(Sample, new(fate), 2, false, true);
        Expect(success is { Pool.Count: 2, Best.Critical: true } && RewardRules.SevenCharge(true, success.Best.Raw) == 2,
            "shield advantage can trigger both mark and score");
        var plain = check.Resolve(Sample, new(fate.Acquire(Fragment.AllIn)), 2, false, true);
        Expect(plain is { Pool.Count: 1, Best.Raw: 40 }, "All In blocks shield advantage");
    }
}
