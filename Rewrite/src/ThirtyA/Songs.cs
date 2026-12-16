using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using HBRGOSakiMod.Cards;

namespace HBRGOSakiMod.ThirtyA;

public enum Song
{
    MimicCursedScythe,
    StrengthAmplification,
    CommandStrike,
    Obsessive,
    ReturnToMe,
    AlreadyWeightless,
    Embrace,
    BindingRedemption,
    AsIfAtoning,
    JoyfulCaptive,
    ReadyToGo,
    Deliberation,
    SoulImpact,
    ChargeUpSlash,
    SacrificialAttack,
    ProofThroughPain,
    TogetherAtTheEnd,
    MemoryReflux,
    AwaitingEcho,
    EmberRecovery,
    EchoSlash,
    StandAlone,
    ShelterTheAfterimage,
    PainTransmission,
    StandInFront,
    ActInYourStead,
    ArcSweep,
    LoneAssault,
    GatherWarmth,
    PressOnThroughPain,
    ChargeInReserve,
    PierceTheSilence,
    BorrowedEdge,
    RefuseToLeave,
    SilentOffering,
    AwaitingReturn,
    InMyName,
    UnbrokenRemnant,
    BorrowLifeTogether,
    ScarLedger,
    BuryYesterday,
    DefyFateStrike,
    EnduringAfterimage,
    DevourRemainingLife,
    PainResonance,
    LetMeBearIt,
    MadlyInfatuated,
    ShakeTheAbyss,
    ScorchingImpatience,
    CoordinatedAttack,
    Sweep,
    PuttingOnAirs,
    SoundOfSilence,
    EntrustToMe,
    CastEverythingAside,
    HowRidiculous,
    MercyAndCompassion,
    AtTheBeginning,
    FallingContinually,
    HolyOne,
    Restless,
    VisitingPain,
    RapidCharging,
    NeverEnding,
    TranscendSelf,
    LingeringOn,
    Familiarity,
    ImmaculateDress,
    PainOfHellfire,
    UglyEnding,
    TowardTheEnd,
    FinalSorrow,
    KillKiss,
    DeathToYou,
    WorldThatWillCome,
    DevoutPrayer,
    PuzzlePiece,
    AllThingsInNature,
    PitchBlackAllure,
    OverflowingSorrow,
    OpenDestiny,
    Gluttony,
    NowIsTheTimeToReign,
    ShadowOfDeath,
    DistantPrayer,
    EcstaticCorridor
}

public enum Group { Attack, AreaAttack, Skill, TargetedSkill, Power }

[Flags]
public enum Trait
{
    None = 0, Keep = 1, KeepPlus = 2, InnatePlus = 4, Exhaust = 8, ExhaustPlus = 16,
    Live = 32, Fallen = 64, Material = 128, Active = 256, Minions = 512,
    Roster = 1024, Known = 2048, CostsX = 4096
}

public readonly record struct Stat(string Key, int Normal, int? Improved = null)
{
    public int Read(bool plus) => plus ? Improved ?? Normal : Normal;
}

public readonly record struct SongState(bool Live, bool Fallen, bool Active, int Minions, int Materials,
    int SpareLevels, bool Any, bool Known, int Actions, int Hits, int Level, int Highest)
{
    public bool Allows(Score card, bool plus)
    {
        if (card.Has(Trait.Live) && !Live || card.Has(Trait.Fallen) && !Fallen ||
            card.Has(Trait.Active) && !Active || card.Has(Trait.Minions) && Minions < 1 ||
            card.Has(Trait.Material) && Materials < 1 || card.Has(Trait.Roster) && !Any ||
            card.Has(Trait.Known) && !Known) return false;
        return Actions >= card.Value("RequiredActions", plus) && SpareLevels >= card.Value("RequiredLevels", plus);
    }

    public decimal Damage(Score card, bool plus)
    {
        int N(string key) => card.Value(key, plus);
        return card.Id switch
        {
            Song.ScarLedger => N("CalculationBase") + Math.Min(N("BonusCap"), (decimal)Hits * N("ExtraDamage")),
            Song.BuryYesterday => N("CalculationBase") + (decimal)Highest * N("ExtraDamage"),
            Song.SacrificialAttack => (decimal)Level * N("ExtraDamage"),
            _ => N("Damage")
        };
    }
}

public sealed record Score(Song Id, Group Kind, Grade Grade, int Cost, int UpgradedCost,
    Trait Traits, ImmutableArray<Stat> Stats)
{
    public string Key => JsonNamingPolicy.SnakeCaseUpper.ConvertName(Id.ToString()) + "_HBRGO_SAKI";
    public bool Has(Trait flag) => (Traits & flag) != 0;
    public int Value(string key, bool plus) => Stats.FirstOrDefault(s => s.Key == key).Read(plus);
}

public static class Songs
{
    // Native damage and block units, ordered by the class pool for seeded rewards.
    public static ImmutableArray<Score> All { get; } =
    [
        new(Song.MimicCursedScythe, Group.Attack, Grade.Common, 1, 1, Trait.None, [new("Damage", 6, 9), new("WeakPower", 1), new("VulnerablePower", 1)]),
        new(Song.StrengthAmplification, Group.Skill, Grade.Basic, 1, 1, Trait.Live, [new("VigorPower", 3, 5)]),
        new(Song.CommandStrike, Group.Skill, Grade.Basic, 1, 1, Trait.Live | Trait.KeepPlus, []),
        new(Song.Obsessive, Group.Attack, Grade.Common, 2, 2, Trait.None, [new("Damage", 6, 9), new("FragilePower", 3), new("VulnerablePower", 3)]),
        new(Song.ReturnToMe, Group.Attack, Grade.Common, 1, 1, Trait.Live | Trait.Exhaust, [new("Damage", 3, 6)]),
        new(Song.AlreadyWeightless, Group.Skill, Grade.Common, 1, 1, Trait.Material | Trait.Exhaust | Trait.Live | Trait.Active, [new("ExperienceMultiplier", 3), new("DamageBonusPercent", 0, 2)]),
        new(Song.Embrace, Group.Skill, Grade.Common, 1, 0, Trait.Fallen | Trait.Exhaust, [new("ReviveReduction", 2)]),
        new(Song.BindingRedemption, Group.TargetedSkill, Grade.Common, 1, 1, Trait.Exhaust, [new("Recovery", 6, 9), new("StrengthPower", 3, 4)]),
        new(Song.AsIfAtoning, Group.Skill, Grade.Common, 0, 0, Trait.None, [new("Cards", 2, 3)]),
        new(Song.JoyfulCaptive, Group.Skill, Grade.Common, 1, 0, Trait.None, [new("Cards", 3)]),
        new(Song.ReadyToGo, Group.Skill, Grade.Common, 0, 0, Trait.InnatePlus, [new("Energy", 2)]),
        new(Song.Deliberation, Group.Skill, Grade.Common, 1, 1, Trait.None, []),
        new(Song.SoulImpact, Group.AreaAttack, Grade.Common, 0, 0, Trait.None, [new("Damage", 10, 14)]),
        new(Song.ChargeUpSlash, Group.Attack, Grade.Common, 1, 1, Trait.None, [new("Damage", 6, 8), new("ChargeUpSlashNextTurnPower", 3, 4)]),
        new(Song.SacrificialAttack, Group.Attack, Grade.Uncommon, 1, 1, Trait.Active | Trait.Live, [new("ExtraDamage", 5, 7)]),
        new(Song.ProofThroughPain, Group.Power, Grade.Rare, 1, 1, Trait.None, [new("ProofThroughPainPower", 2, 3)]),
        new(Song.TogetherAtTheEnd, Group.Attack, Grade.Rare, 1, 1, Trait.Keep, [new("Damage", 12, 16)]),
        new(Song.MemoryReflux, Group.Power, Grade.Uncommon, 1, 1, Trait.None, [new("MemoryRefluxPower", 1, 2)]),
        new(Song.AwaitingEcho, Group.Skill, Grade.Uncommon, 1, 1, Trait.None, [new("Block", 8, 11), new("Cards", 2)]),
        new(Song.EmberRecovery, Group.Skill, Grade.Uncommon, 0, 0, Trait.Live, [new("Recovery", 6, 9)]),
        new(Song.EchoSlash, Group.Attack, Grade.Common, 1, 1, Trait.None, [new("Damage", 6, 9), new("ExtraDamage", 6)]),
        new(Song.StandAlone, Group.Skill, Grade.Common, 1, 1, Trait.None, [new("Block", 10), new("Cards", 1, 2)]),
        new(Song.ShelterTheAfterimage, Group.Attack, Grade.Common, 1, 1, Trait.None, [new("Damage", 6, 9), new("Recovery", 4)]),
        new(Song.PainTransmission, Group.Attack, Grade.Common, 1, 1, Trait.Live, [new("Damage", 12, 16), new("HpLoss", 3)]),
        new(Song.StandInFront, Group.Attack, Grade.Common, 1, 1, Trait.None, [new("Damage", 5, 7), new("Block", 5, 7)]),
        new(Song.ActInYourStead, Group.Attack, Grade.Common, 0, 0, Trait.None, [new("Damage", 4, 6), new("BonusDamage", 3)]),
        new(Song.ArcSweep, Group.AreaAttack, Grade.Common, 1, 1, Trait.None, [new("Damage", 5, 8)]),
        new(Song.LoneAssault, Group.Attack, Grade.Common, 1, 1, Trait.None, [new("Damage", 8, 11)]),
        new(Song.GatherWarmth, Group.Attack, Grade.Uncommon, 1, 1, Trait.None, [new("Damage", 8, 11), new("ChargePower", 3)]),
        new(Song.PressOnThroughPain, Group.Skill, Grade.Uncommon, 1, 1, Trait.Live, [new("Block", 16, 21), new("HpLoss", 2)]),
        new(Song.ChargeInReserve, Group.Skill, Grade.Uncommon, 1, 1, Trait.None, [new("ChargePower", 2), new("ChargeInReserveNextTurnPower", 2, 3)]),
        new(Song.PierceTheSilence, Group.Attack, Grade.Uncommon, 1, 1, Trait.None, [new("Damage", 9, 12), new("ChargePower", 2)]),
        new(Song.BorrowedEdge, Group.Attack, Grade.Uncommon, 1, 1, Trait.Live, [new("Damage", 5, 8), new("DpLoss", 6)]),
        new(Song.RefuseToLeave, Group.Power, Grade.Uncommon, 1, 1, Trait.None, [new("RefuseToLeavePower", 10, 14)]),
        new(Song.SilentOffering, Group.Power, Grade.Uncommon, 1, 1, Trait.None, [new("SilentOfferingPower", 2, 3)]),
        new(Song.AwaitingReturn, Group.Power, Grade.Uncommon, 1, 1, Trait.None, [new("AwaitingReturnPower", 2, 4)]),
        new(Song.InMyName, Group.Power, Grade.Rare, 2, 2, Trait.None, [new("InMyNamePower", 1, 2)]),
        new(Song.UnbrokenRemnant, Group.Power, Grade.Rare, 1, 1, Trait.None, [new("UnbrokenRemnantPower", 10, 14), new("StrengthPower", 2, 4)]),
        new(Song.BorrowLifeTogether, Group.Skill, Grade.Rare, 1, 0, Trait.Live | Trait.Exhaust, [new("HpLoss", 1)]),
        new(Song.ScarLedger, Group.Attack, Grade.Rare, 2, 2, Trait.Keep, [new("CalculationBase", 12, 16), new("ExtraDamage", 5, 8), new("BonusCap", 50, 80)]),
        new(Song.BuryYesterday, Group.AreaAttack, Grade.Rare, 2, 2, Trait.None, [new("CalculationBase", 12, 18), new("ExtraDamage", 6, 9)]),
        new(Song.DefyFateStrike, Group.Attack, Grade.Rare, 0, 0, Trait.CostsX, [new("Damage", 7, 10), new("PhantomHits", 1, 2)]),
        new(Song.EnduringAfterimage, Group.Power, Grade.Rare, 2, 1, Trait.None, []),
        new(Song.DevourRemainingLife, Group.Power, Grade.Rare, 2, 1, Trait.None, []),
        new(Song.PainResonance, Group.Power, Grade.Rare, 2, 1, Trait.None, [new("PainResonancePower", 6, 9)]),
        new(Song.LetMeBearIt, Group.Power, Grade.Rare, 2, 1, Trait.None, []),
        new(Song.MadlyInfatuated, Group.Skill, Grade.Rare, 2, 1, Trait.Fallen | Trait.Keep | Trait.Exhaust, []),
        new(Song.ShakeTheAbyss, Group.Attack, Grade.Uncommon, 1, 1, Trait.Live, [new("Cards", 1, 2)]),
        new(Song.ScorchingImpatience, Group.Attack, Grade.Uncommon, 1, 1, Trait.Live, [new("Damage", 6), new("ChargePower", 2, 4)]),
        new(Song.CoordinatedAttack, Group.Attack, Grade.Uncommon, 1, 1, Trait.Live, [new("Damage", 6), new("BonusSegments", 0, 1)]),
        new(Song.Sweep, Group.AreaAttack, Grade.Uncommon, 1, 1, Trait.KeepPlus | Trait.Live, [new("Damage", 6)]),
        new(Song.PuttingOnAirs, Group.Skill, Grade.Uncommon, 2, 2, Trait.Live, []),
        new(Song.SoundOfSilence, Group.TargetedSkill, Grade.Uncommon, 1, 1, Trait.Exhaust, [new("FragilePower", 5, 8)]),
        new(Song.EntrustToMe, Group.Skill, Grade.Uncommon, 1, 1, Trait.Live, [new("Block", 0, 9)]),
        new(Song.CastEverythingAside, Group.Skill, Grade.Uncommon, 1, 0, Trait.Exhaust, []),
        new(Song.HowRidiculous, Group.TargetedSkill, Grade.Uncommon, 1, 1, Trait.Exhaust | Trait.Live, [new("TargetStrengthLoss", 3, 4), new("PhantomStrength", 1, 2)]),
        new(Song.MercyAndCompassion, Group.Skill, Grade.Uncommon, 0, 0, Trait.None, [new("Block", 12, 18), new("DpLoss", 5)]),
        new(Song.AtTheBeginning, Group.Skill, Grade.Uncommon, 1, 1, Trait.Exhaust | Trait.Roster, [new("Experience", 10, 15)]),
        new(Song.FallingContinually, Group.TargetedSkill, Grade.Uncommon, 1, 1, Trait.None, [new("FallingContinuallyPower", 3, 4)]),
        new(Song.HolyOne, Group.Skill, Grade.Uncommon, 0, 0, Trait.Live, [new("HpLoss", 2), new("Energy", 2, 3)]),
        new(Song.Restless, Group.Skill, Grade.Uncommon, 1, 0, Trait.Minions, []),
        new(Song.VisitingPain, Group.Skill, Grade.Uncommon, 1, 1, Trait.Live | Trait.ExhaustPlus, []),
        new(Song.RapidCharging, Group.Skill, Grade.Uncommon, 1, 1, Trait.Live, [new("HpLoss", 3), new("ChargePower", 3, 4)]),
        new(Song.NeverEnding, Group.Power, Grade.Uncommon, 2, 2, Trait.InnatePlus, []),
        new(Song.TranscendSelf, Group.Power, Grade.Uncommon, 1, 1, Trait.Live, [new("StrengthDivisor", 2, 1)]),
        new(Song.LingeringOn, Group.Power, Grade.Uncommon, 1, 0, Trait.None, [new("LingeringLifePower", 1)]),
        new(Song.Familiarity, Group.Power, Grade.Uncommon, 1, 1, Trait.InnatePlus, []),
        new(Song.ImmaculateDress, Group.Power, Grade.Uncommon, 1, 1, Trait.InnatePlus, [new("ImmaculateDressPower", 1)]),
        new(Song.PainOfHellfire, Group.Power, Grade.Uncommon, 1, 1, Trait.None, [new("PainOfHellfirePower", 3, 5)]),
        new(Song.UglyEnding, Group.AreaAttack, Grade.Rare, 2, 2, Trait.Minions | Trait.KeepPlus, [new("Damage", 9), new("PermanentDamageBonus", 3), new("Experience", 3)]),
        new(Song.TowardTheEnd, Group.Skill, Grade.Rare, 1, 0, Trait.Exhaust | Trait.Live, []),
        new(Song.FinalSorrow, Group.Attack, Grade.Rare, 1, 1, Trait.None, [new("Damage", 10, 16)]),
        new(Song.KillKiss, Group.Attack, Grade.Rare, 2, 1, Trait.Exhaust | Trait.Live | Trait.Active, [new("Damage", 12), new("VulnerablePower", 3), new("FragilePower", 3)]),
        new(Song.DeathToYou, Group.Attack, Grade.Rare, 1, 1, Trait.None, [new("Damage", 10, 14), new("FallingContinuallyPower", 4, 6)]),
        new(Song.WorldThatWillCome, Group.Skill, Grade.Rare, 3, 3, Trait.None, [new("RequiredActions", 40, 30)]),
        new(Song.DevoutPrayer, Group.Skill, Grade.Rare, 0, 0, Trait.Exhaust, [new("ChargePower", 2, 4)]),
        new(Song.PuzzlePiece, Group.Skill, Grade.Rare, 1, 0, Trait.Exhaust | Trait.Known, []),
        new(Song.AllThingsInNature, Group.Skill, Grade.Rare, 1, 1, Trait.Exhaust, [new("StartingLevel", 1, 2)]),
        new(Song.PitchBlackAllure, Group.Skill, Grade.Rare, 1, 0, Trait.Live | Trait.Exhaust, [new("IntangiblePower", 2)]),
        new(Song.OverflowingSorrow, Group.Skill, Grade.Uncommon, 1, 1, Trait.Live | Trait.Active, [new("DamageBonusPerLevel", 3, 4)]),
        new(Song.OpenDestiny, Group.Skill, Grade.Rare, 1, 1, Trait.None, [new("RequiredLevels", 3, 2)]),
        new(Song.Gluttony, Group.Skill, Grade.Uncommon, 1, 1, Trait.Material | Trait.Exhaust | Trait.Live | Trait.Active, [new("FusionCount", 2), new("ExperienceMultiplier", 1, 2)]),
        new(Song.NowIsTheTimeToReign, Group.Power, Grade.Rare, 6, 6, Trait.Live | Trait.KeepPlus, []),
        new(Song.ShadowOfDeath, Group.Power, Grade.Rare, 1, 1, Trait.InnatePlus | Trait.Live | Trait.Active, []),
        new(Song.DistantPrayer, Group.Skill, Grade.Ancient, 0, 0, Trait.Exhaust, [new("RequiredLevels", 3, 2)]),
        new(Song.EcstaticCorridor, Group.Power, Grade.Ancient, 1, 1, Trait.InnatePlus, [new("EcstaticCorridorPower", 1)]),
    ];

    public static FrozenDictionary<Song, Score> ById { get; } = All.ToFrozenDictionary(s => s.Id);
}
