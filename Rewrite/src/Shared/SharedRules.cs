using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Senses;
using static HBRGOSakiMod.Shared.Technique;

namespace HBRGOSakiMod.Shared;

public enum Requirement { None, Bow, Dual, Scythe }
public readonly record struct Context(int Gauge, int Spent, int Dp, int Block, int Score, bool Critical,
    int Fragile = 0, int Destruction = 100, int BowCards = 0, bool Broken = false, decimal FragilePercent = 0);

// Snapshot the attack before any hit. Becoming the last living enemy in
// the middle of a spread attack must not grant the single-enemy multiplier.
public readonly record struct BowAttack(bool Spread, decimal Multiplier)
{
    public static BowAttack Plan(Requirement mode, bool all, int opponents, bool enhanced, bool unaccompanied = false)
    {
        if (mode != Requirement.Bow) return new(mode == Requirement.Dual && !all && unaccompanied, 1m);
        return new(!all, all || opponents == 1 ? enhanced ? 1.5m : 1.25m : 1m);
    }
}

public static class SharedRules
{
    public static int SongAmount(int stacks, int upgrades) => stacks > 0 ? stacks : Math.Clamp(upgrades, 0, 2) + 1;

    // With Me draws from the remaining legal upgrades after each choice.
    // Never spend another RNG value for a forced last selection.
    public static int[] MemoryEffects(Member actor, int upgrades, Func<int, int> next,
        int[]? existing = null, Skills reserved = default)
    {
        var entry = Gallery.Get(actor);
        List<int> path = [.. Album.Normalize(actor, existing ?? [])];
        int limit = Math.Min(entry.Limit - reserved.Count, path.Count + Math.Clamp(upgrades, 0, entry.Limit));
        while (path.Count < limit)
        {
            var known = Skills.Read(path);
            var eligible = Enumerable.Range(0, entry.Candidates).Where(i => known.CanLearn(actor, i, reserved)).ToArray();
            if (eligible.Length == 0) break;
            path.Add(eligible.Length == 1 ? eligible[0] : eligible[next(eligible.Length)]);
        }
        return [.. path];
    }

    public static int RedLevel(int count) => count switch { >= 160 => 6, >= 80 => 5, >= 55 => 4, >= 30 => 3, >= 15 => 2, _ => 1 };
    public static int ReduceCost(Technique id) => id is FocusedShot or Yo or SoulFinisher or BreakInsight
        or Synergy or Godspeed or MimicWillActivation or CommunicationMeeting or RemoveDp or EnergyDrain
        or ProtagonistPrivilege or MimicMoonlight ? 1 : 0;

    public static Requirement FromForm(Form form) => form switch
    {
        Form.Dual => Requirement.Dual, Form.Bow => Requirement.Bow, _ => Requirement.None
    };

    // A scythe is neither of the two 31O faces. Track it independently,
    // including the switch which starts from the neutral face.
    public static Stance ChangeMode(Stance before, Requirement current, Requirement desired)
    {
        if (desired == Requirement.None || current == desired) return before;
        var face = desired switch
        {
            Requirement.Bow => Form.Bow,
            Requirement.Dual => Form.Dual,
            _ => Form.Normal
        };
        return before with { Current = face, Switches = before.Switches + 1, NextChases = false };
    }

    public static Requirement Mode(Technique id) => id switch
    {
        SlideStep or MimicExorcismArrow or HangingShot or PiercingShot or MimicFullBodyShot or ChargedShot
            or DestinedArrow or MimicDivineCraft or MimicIceFlowerThousandArrows => Requirement.Bow,
        MimicThunderGale or MimicSaviorStrike or SelfSacrificeSlash or ConsecutiveSlash
            or MimicWillActivation or MimicDreamBubble => Requirement.Dual,
        SoulHarvest or SoulExplosion or ExtraGaugeStrike or ArmorBreakSoulStrike or SoulFinisher or DpSoulStrike
            => Requirement.Scythe,
        _ => Requirement.None
    };

    public static int PayDp(Technique id, bool plus, int available) => Math.Min(Math.Max(available, 0), id switch
    {
        OverdrawMovement => plus ? 10 : 15, SelfSacrificeSlash => plus ? 5 : 7, DpSoulStrike => 10,
        BeyondProtection => Math.Max(0, available), NoSelfInDream => Math.Max(0, available / 2), _ => 0
    });

    public static int Counter(Technique id, bool plus, Context c) => id switch
    {
        SoulIntimidation => plus ? -1 : -2, CollectSoul => plus ? 6 : 4, SoulBuffer => plus ? -5 : -8,
        PowerRelease when plus => 5, SoulHarvest => plus ? 4 : 2, SoulExplosion => -8,
        ArmorBreakSoulStrike => c.Fragile + (plus ? 3 : 0),
        DpSoulStrike => PayDp(id, plus, c.Dp) * (plus ? 3 : 2) / 2, _ => 0
    };

    public static int BaseHits(Technique id) => id switch { ConsecutiveSlash => 2, MimicDreamBubble => 4, _ => 1 };

    public static bool DirectAttack(Technique id, bool broken) =>
        SharedCatalog.ById[id].Kind == "Attack" && id is not (HangingShot or ChargedShot) &&
        (id != MimicFullBodyShot || broken);

    public static int Hits(Technique id, int appended, bool doubleHits) =>
        (int)Math.Min(int.MaxValue, (BaseHits(id) + (long)Math.Max(0, appended)) * (doubleHits ? 2 : 1));

    public static decimal FullBodyDestruction(decimal percent, bool upgraded) =>
        decimal.Floor(percent / (upgraded ? 5m : 10m));
    public static decimal Damage(Technique id, bool plus, Context c) => id switch
    {
        SlideStep => plus ? 14 : 9, MimicExorcismArrow => plus ? 12 : 8,
        MimicThunderGale => (plus ? 13 : 9) * (c.Broken ? (plus ? 1.5m : 1.3m) : 1),
        PiercingShot => 5 + c.Fragile * (plus ? 2m : 1), SoulHarvest => 6, SoulExplosion => c.Gauge / 2m,
        ExtraGaugeStrike => plus ? 9 : 6, MimicSaviorStrike => plus ? 13 : 9, SelfSacrificeSlash => c.Block / 2m,
        MimicFullBodyShot when c.Broken => c.FragilePercent / 10m,
        ConsecutiveSlash or MimicDreamBubble => plus ? 3 : 2, ArmorBreakSoulStrike => 9,
        SoulFinisher => c.Spent, DpSoulStrike => PayDp(id, plus, c.Dp) * (plus ? 2 : 1.5m),
        MimicEvilEyeTidalSlash => plus ? 19 : 14, RuinStrike => plus ? 6 : 4, DestinedArrow => 7,
        MimicDivineCraft => plus ? 11 : 8, FatePoints => c.Critical ? 77 : c.Score > 50 ? 14 : 1,
        Reap => c.Gauge / 3m, LastStand => 14, MimicIceFlowerThousandArrows => 21m + c.BowCards * (plus ? 3m : 2),
        _ => 0
    };

    public static int Fragility(Technique id, bool plus, Context c) => id switch
    {
        DoubleArmorBreak => plus ? 5 : 3, MimicExorcismArrow => plus ? 4 : 3, MimicThunderGale => 2,
        MimicFullBodyShot => plus ? 6 : 3,
        ArmorBreakSoulStrike when plus => 3, FatePoints when c.Critical => 5,
        MimicIceFlowerThousandArrows => (plus ? 5 : 3) + (c.BowCards >= (plus ? 3 : 5) ? (plus ? 4 : 3) : 0),
        _ => 0
    };

    public static int Draw(Technique id, bool plus) => id switch
    {
        SlideStep or CollectSoul or MimicWillActivation => 1, DrinkTea => plus ? 2 : 1,
        MemoryCorridor or QuickThinking => plus ? 3 : 2, SenseShatter => 3, BeyondProtection when plus => 2,
        Haste when plus => 3, _ => 0
    };

    public static decimal Block(Technique id, bool plus, Context c) => id switch
    {
        DrinkTea => plus ? 9 : 6, ExtremeDodge => plus ? 15 : 10, CoveringFire => plus ? 14 : 9,
        MemoryCorridor => plus ? 8 : 5, ResistanceBulwark => plus ? 5 : 3,
        FatePoints when !c.Critical && c.Score > 75 => 7, _ => 0
    };

    public static int Charge(Technique id, bool plus, Context c) => id switch
    {
        MemoryCorridor or Live => plus ? 3 : 2, MimicReminiscence when plus => 1,
        MimicSpecialMeal => plus ? 4 : 3, FatePoints when !c.Critical && c.Score > 75 => 1, _ => 0
    };

    public static int Hanging(Technique id, bool plus) => id switch
    {
        HangingShot => plus ? 22 : 15, ChargedShot => plus ? 10 : 7, _ => 0
    };
}

public sealed class SharedState
{
    public Requirement Mode { get; set; }
    public Presentation.PlayHistory Plays { get; } = new();
    public RollPowers Rolls { get; } = new();
    public int FateDraw { get; set; }
    public int LastStandDraw { get; set; }
    public bool Guaranteed { get; set; }
    public int Acceleration { get; set; }
    public int Penalty { get; set; }
    public ChargeReserve Reserve { get; } = new();
    public int Charge { get => Reserve.Amount; set => Reserve.Set(value); }
    public int Maids { get; set; }
    public int Combos { get; set; }
    public int CounterBonus { get; set; }
    public int Preparation { get; private set; }
    public int Song { get; set; }
    public int SongLevel => Math.Clamp(Song, 1, 3);
    public int SongStart { get; private set; } = 1;
    public int SongCap => Math.Max(3, SongStart);

    // Preparation and High Song have separate counters. The third preparation
    // creates one card at the initial song level, even on a three-stack opener.
    public bool PrepareSong(int amount)
    {
        if (Song > 0 || amount <= 0) return false;
        Preparation += Math.Min(3 - Preparation, amount);
        if (Preparation < 3) return false;
        Song = SongStart;
        return true;
    }

    public void RaiseSongStart() => SongStart = Math.Min(999_999_999, SongStart + 1);
    public void AddCriticalSongs(long criticals)
    {
        if (Song >= 3 && Song < SongCap)
            Song += (int)Math.Clamp(criticals, 0L, SongCap - Song);
    }

    public void ScheduleSong(Technique choice)
    {
        if (Song > 0) ReturnSongToDraw = choice == LostDaysSong;
    }
    public bool? ReturnSongToDraw { get; set; }
    public bool TinyMoments { get; set; }
    public int LostMelody { get; set; }
    public int BlueSkyBonus { get; set; }
    public bool Guard { get; set; }
    public Senses.AllRounder SenseBoost { get; set; }
    public void PrepareTurn()
    {
        TinyMoments = Guard = false;
        BlueSkyBonus = 0;
        if (ReturnSongToDraw.HasValue) Song = SongStart;
        else if (Song > 0 && Song < SongCap) Song++;
    }
    public int Moonlight { get; set; }
    private int crimson;
    public Func<bool>? TwinRune { get; init; }
    public int Crimson
    {
        get => crimson > 0 ? crimson : Mode == Requirement.Dual && TwinRune?.Invoke() == true ? 1 : 0;
        set => crimson = value;
    }

    public void GrantCrimson(int turns) => crimson += Math.Max(0, turns);
    public int Rounds { get; set; }
    public bool Transfer { get; set; }
    public bool Draining { get; set; }
    public bool Released { get; set; }
    public int Loan { get; set; }
    public int TemporaryStrength { get; set; }
    public int TemporaryDexterity { get; set; }
    public int AttackBoost { get; private set; }
    private int nextConcert;
    public void LiveConcert()
    {
        AttackBoost += 30;
        nextConcert += 30;
    }
    public int CrimsonLoss(int currentDp) => Crimson > 0 ? Math.Max(0, currentDp) / 10 : 0;
    public decimal Outgoing { get; set; } = 1;
    public int ManualPlays { get; set; }
    public bool Unfettered { get; set; }
    public bool Synergy { get; set; }
    public bool Focus { get; set; }
    public int BowCount { get; set; }
    public int DualCount { get; set; }
    public RollRequest Prepare(RollRequest request)
    {
        if (request.Use == RollUse.AdvantageOnly) return request;
        var traits = request.Traits;
        if (Crimson > 0) traits |= RollTraits.CrimsonBlade;
        if (TinyMoments) traits |= RollTraits.TinyMoments;
        if (Guaranteed) traits |= RollTraits.NextCritical;
        Guaranteed = false;
        var bonus = Acceleration - Penalty;
        return Rolls.Reserve(request with
        {
            Traits = traits, Advantage = request.Advantage + (Penalty > 0 ? 1 : 0),
            Modifiers = bonus == 0 ? request.Modifiers : [.. request.Modifiers, new("Shared", bonus)]
        });
    }

    public Requirement Count(Requirement form, bool copy)
    {
        if (!Synergy) return Requirement.None;
        if (form == Requirement.Bow && ++BowCount == 3) { BowCount = 0; return Requirement.Dual; }
        if (form == Requirement.Dual && !copy && ++DualCount == 3) { DualCount = 0; return Requirement.Bow; }
        return Requirement.None;
    }

    public void FinishTurn()
    {
        if (crimson > 0 && TwinRune?.Invoke() != true) crimson--;
        Draining = Transfer = false;
        TemporaryStrength = TemporaryDexterity = ManualPlays = 0;
        AttackBoost = nextConcert;
        nextConcert = 0;
    }
}
