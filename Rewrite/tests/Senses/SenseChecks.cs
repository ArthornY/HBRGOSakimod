using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

public static class SenseChecks
{
    public static void Run()
    {
        Growth();
        AllocationRules();
        Grades();
        DicePool();
        FateIntegration();
        Settlement();
    }

    private static void Check(bool ok, string rule)
    {
        if (!ok) throw new InvalidOperationException("Senses: " + rule);
    }

    private static void Growth()
    {
        var rolls = new Queue<int>([0, 2, 5]);
        var initial = new SenseRun().Start(count =>
        {
            Check(count == 6, "initial six-way split");
            return rolls.Dequeue();
        });
        Check(initial.Levels == new Levels(5, 5, 0, 3, 2, 0), "three independent initial pairs");
        Check(initial.Start(_ => throw new Exception()) == initial, "seed once");

        foreach (var (room, points) in new[] { (Victory.Normal, 1), (Victory.Elite, 2), (Victory.Boss, 4) })
        {
            var after = initial.BeginCombat().Win(room, _ => 0);
            Check(after.Levels == new Levels(5, 6, 0, 3, 3, 1), "one increase per pair");
            Check(after.Points == points, "room payout");
            Check(after.Win(room, _ => throw new Exception()) == after, "no duplicate rewards");
        }

        var queued = initial.Queue(2, 3);
        var ketsu = queued.Win(Victory.Elite, _ => 1, ketsu: true);
        Check(ketsu.Points == 5 && ketsu.Levels.Sum == 36, "Ketsu and pending payouts");
        Check(ketsu.BeginCombat().Pending == 0 && !ketsu.BeginCombat().Settled, "combat reset");

        var capped = new SenseRun(new(99, 99, 98, 99, 99, 98)).Grant(int.MaxValue);
        Check(capped.Points == 2, "remaining capacity");
        var full = capped.Win(Victory.Boss, size =>
        {
            Check(size == 1, "only eligible senses consume RNG");
            return 0;
        });
        Check(full.Points == 0 && full.Levels.Sum == 594 && full.MemoryTier == 9, "full sheet");
        Check(full.Increase(Sense.Talent) is null && full.Increase(Sense.Talent, true)?.Levels.Talent == 100,
            "only explicit bonuses bypass cap");
        var choices = capped.Offer([Sense.Talent, Sense.Gentleness, Sense.Gentleness], l => l.Reverse());
        Check(choices.SequenceEqual([Sense.Gentleness, Sense.Madness]), "drop full and duplicate choices");
        Check(capped.Offer([], l => l.Reverse(), true, true).Count == 4, "extended choices");
        Check(full.Levels.Effective(Sense.Madness, AllRounder.Basic, true) == 111.375m, "effective madness");
        Check(full.Levels.Effective(Sense.Gentleness, AllRounder.Enhanced, true) == 247.5m, "effective gentleness");
    }

    private static void AllocationRules()
    {
        var run = new SenseRun(points: 59);
        Check(run.MemoryTier == 0 && run.Grant(1).MemoryTier == 1, "unspent points count toward memory");
        run = run.Grant(1);
        var draft = new Allocation(run.Revision).Adjust(run, Sense.Talent, 1)
            .Adjust(run, Sense.Madness, 1).Adjust(run, Sense.Talent, -1);
        var next = run.TryAllocate(draft.Revision, draft.Delta) ?? throw new Exception("valid allocation");
        Check(next.Points == 59 && next.Revision == 1 && next.Levels.Madness == 1 && next.MemoryTier == 1,
            "atomic spend preserves memory tier");
        Check(next.TryAllocate(0, draft.Delta) is null && draft.Sync(next).Delta.Sum == 0, "stale revision");
        Check(next.TryAllocate(1, new(1, -1, 1, 0, 0, 0)) is null &&
              next.TryAllocate(1, new(0, 0, 0, 0, 0, 60)) is null &&
              next.TryAllocate(1, default) is null && next.Points == 59, "reject invalid spend");
        var narrow = new SenseRun(new(98, 0, 0, 0, 0, 0), 2);
        Check(narrow.TryAllocate(0, new(2, 0, 0, 0, 0, 0)) is null, "no overshoot");
        var trimmed = new Allocation(0, new(2, 2, 2, 2, 2, 2)).Sync(narrow);
        Check(trimmed.Delta == new Levels(1, 1, 0, 0, 0, 0), "reconcile budget and cap");
    }

    private static void Grades()
    {
        // Release 1.4.0.15 keyword thresholds. Verify every unmodified D100 outcome.
        var observed = new int[5];
        for (int face = 1; face <= 100; face++)
        {
            var roll = new SoulDice(() => face).Roll(new(CardKind.Skill));
            observed[(int)roll.Best.Grade]++;
        }
        Check(observed.SequenceEqual([49, 26, 15, 9, 1]), "unmodified tier distribution");
        var values = new[] { 1m, 1.15m, 1.20m, 1.30m, 2m };
        var rewards = new[] { (0, 0), (1, 0), (1, 1), (2, 1), (2, 2) };
        foreach (var grade in Enum.GetValues<RollGrade>())
        {
            var power = RollBonus.For(CardKind.Power, grade, 0, true);
            var attack = RollBonus.For(CardKind.Attack, grade, 0, true);
            Check((power.Draw, power.Energy) == rewards[(int)grade] && power.Values == 1, "power rewards");
            Check(attack.Values == values[(int)grade] && attack.DamageAndBlock == attack.Values * 2,
                "mirror affects damage and block only");
        }
        Check(RollBonus.For(CardKind.Skill, RollGrade.First, 0, false).AmplifyCount(10) == 12, "round 11.5 up");
        var traits = RollTraits.CrimsonBlade | RollTraits.TinyMoments | RollTraits.Fortissimo;
        Check(RollBonus.For(CardKind.Attack, RollGrade.Critical, traits, false).Values == 9, "critical bonus stacking");
        Check(RollBonus.For(CardKind.Power, RollGrade.Critical, traits, false).Draw == 8, "critical power rewards");
        Check(SoulDice.Score(43, [new("A", 20), new("B", 7, ModifierType.Flat), new("C", -5),
            new("Echo", 4, ModifierType.Echo)]) == 62, "flat, net percent, round, echo");
        Check(SoulDice.Score(5, [new("Penalty", -150)]) == -3, "negative midpoint away from zero");
        Check(SoulDice.Score(100, [new("Huge", int.MaxValue)]) == int.MaxValue, "clamped result");
    }

    private static void DicePool()
    {
        var request = new RollRequest(CardKind.Attack) { EnergySpent = 2, ExtraDice = 1, Advantage = 1,
            Charge = 5, Traits = RollTraits.Saki31O };
        var sequence = new Queue<int>([7, 14, 95, 95]);
        var roll = new SoulDice(sequence.Dequeue).Roll(request);
        Check(roll.Threshold == 95 && roll.Winner == 2 && roll.Discarded.Select(d => d.Raw).SequenceEqual([7,14,95]),
            "paid and bonus dice, stable ties");
        Check(roll.RegularHearts == 2 && roll.CriticalHearts == 2, "discarded sevens and winning critical");
        var penalized = new SoulDice(() => 100).Roll(new(CardKind.Skill) { Modifiers = [new("Miss", -100)] });
        Check(penalized.Best.Score == 0 && penalized.Best.Critical, "natural critical survives penalties");
        var raised = new SoulDice(() => 1).Roll(new(CardKind.Skill) { Modifiers = [new("Gain", 776, ModifierType.Flat)] });
        Check(raised.Best.Score == 777 && raised.Best.Grade == RollGrade.Third, "modified 777 is not critical");

        var inversion = new Queue<int>([100, 5, 100, 5]);
        var reduced = new RollRequest(CardKind.Attack) { Advantage = 1, Modifiers = [new("Reverse", -200)] };
        var dice = new SoulDice(inversion.Dequeue);
        Check(dice.Roll(reduced).Best.Raw == 100, "critical priority");
        Check(dice.Roll(reduced with { Use = RollUse.Contest }).Best.Raw == 5, "contest ranks by score");
        var fixedDice = new SoulDice(() => throw new Exception("fixed and inherited rolls skip RNG"));
        var forced = request with { Traits = RollTraits.NextCritical, Modifiers = [
            new("Counted", 10, Scope: ModifierScope.Counted), new("Beat", 20, Scope: ModifierScope.ThisBeat),
            new("Gear", 10, ModifierType.Flat), new("Echo", 5, ModifierType.Echo)] };
        Check(fixedDice.Roll(forced).Best.Score == 135, "guaranteed critical");
        Check(fixedDice.Roll(forced with { Traits = RollTraits.FixedHundred }).Best.Score == 125, "fixed roll");
        var inherited = fixedDice.Roll(request with { Inherited = new Die(4, 66, RollGrade.Critical) });
        Check(inherited.Pool.Count == 1 && inherited.Best == new Die(4, 4, RollGrade.Critical), "inherit raw and critical");
        Check(fixedDice.Threshold(request with { Charge = int.MaxValue }) == 1, "critical range saturates");
    }

    private static void FateIntegration()
    {
        var lucky = new FateCombat(FateRun.Start().Acquire(Fragment.LuckyNumbers).Acquire(Fragment.SwordSong));
        var request = new RollRequest(CardKind.Attack) { Traits = RollTraits.Saki31O | RollTraits.DualSwords };
        var forced = new SoulDice(() => 7, lucky).Roll(request);
        Check(forced.Best == new Die(7, 100, RollGrade.Critical) && !forced.NaturalCritical &&
              forced.CriticalHearts == 4 && forced.RegularHearts == 0, "lucky numbers plus sword song");
        var allIn = new FateCombat(FateRun.Start().Acquire(Fragment.AllIn));
        var stream = new Queue<int>([50, 100, 90]);
        var single = new SoulDice(stream.Dequeue, allIn).Roll(request with { EnergySpent = 3, Advantage = 1 });
        Check(stream.Count == 0 && single.Pool.Count == 1 && single.Best.Score == 58, "all-in draw order");
        var first = new FateCombat(FateRun.Start().Acquire(Fragment.FirstMove).Acquire(Fragment.Mirror));
        var mirror = new SoulDice(() => 88, first);
        Check(mirror.Roll(request).Pool.Count == 2 && mirror.Roll(request).Pool.Count == 1, "first roll only");
        Check(mirror.Roll(request with { Round = 2 }).Bonus.DamageAndBlock == 2.4m, "mirror with tier two");
        var magic = new SoulDice(() => 70).Roll(request with { Traits = RollTraits.Saki31O | RollTraits.MagicSword });
        Check(magic.Best.Score == 124 && !magic.Best.Critical && magic.RegularHearts == 0, "magic sword percent");
    }

    private static void Settlement()
    {
        var request = new RollRequest(CardKind.Attack) { Traits = RollTraits.Saki31O, EnergySpent = 1 };
        var powers = new RollPowers();
        powers.AddPercent(5, 1);
        powers.AddPercent(5, 1);
        powers.AddDice(1, 1);
        powers.Double();
        var dice = new SoulDice(() => 100);
        Check(powers.Percent == 10 && powers.Percent == 10, "reading the roll bonus preserves its uses and ignores dice");
        var first = dice.Roll(powers.Reserve(request));
        Check(powers.Percent == 10, "equal roll bonuses share duration");
        var second = dice.Roll(powers.Reserve(request));
        Check(powers.Percent == 0, "spent bonus leaves the status panel");
        Check(first.Pool.Count == 3 && first.Best.Score == 110 && second.Pool.Count == 1 &&
              second.Best.Score == 110 && powers.Reserve(request).Modifiers.Count == 0, "counted bonuses");
        var journal = new RollHistory();
        journal.Record("First", first);
        journal.Record("Second", second);
        Check(journal.Criticals == 2 && journal.Last == 110, "combat history");
        var tally = new SoulPayout().Add(first).Add(second);
        Check(tally.ChargeAfter(11) == 2 && tally.ChargeAfter(11, true) == 11, "deferred charge loss");
        Check(tally.Credit(new SenseRun()).Pending == 2, "one pending reward per critical");
        Check(tally.HeartsGained(6) == 1 && tally.HeartsGained(6, clarity: true) == 8, "swordheart capacity");
    }
}
