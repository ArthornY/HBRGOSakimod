using System.Collections.Frozen;
using HBRGOSakiMod.Overdrive;
using static HBRGOSakiMod.Hotaru.Move;
using static HBRGOSakiMod.Hotaru.Aim;
using static HBRGOSakiMod.Hotaru.Rank;
using static HBRGOSakiMod.Overdrive.CardKind;

namespace HBRGOSakiMod.Hotaru;

public enum Aim { Self, Enemy, Cannon, Either, Maximum }
public enum Rank { Basic, Common, Uncommon, Rare, Token }
public readonly record struct Amount(string Name, int Normal, int? Improved = null)
{
    public int Read(bool upgraded) => upgraded ? Improved ?? Normal : Normal;
}

public sealed record Sheet(Move Id, CardKind Kind, Rank Grade, int Cost, Aim Target, params Amount[] Values)
{
    public string Key => "HOTARU_" + System.Text.Json.JsonNamingPolicy.SnakeCaseUpper.ConvertName(Id.ToString());
    public bool Legacy => Id >= Sacrifice;
    public bool X => Id is EchoesUnfinished or ExtendedCoda;
    public bool Exhaust => Id is Salvo or SeeYouAgain or Exhale or BurnWarmth or WaitOpportunity or Buoy or CountScars or
        LastBreath or LightPoints or AwaitReply or WakingCommand or FirstBeats or ReplayPain or OnlyThisBeat or CertainVoice
        or GiveYouChance or GiveYouWarmth or OneVoiceEnough or WarmEmptySeat or ExtendedCoda or UntilDawn or GentleTouch;
    public bool RetainOnUpgrade => Id is SeeYouAgain or BurnWarmth or WakingCommand or BloodstainedScreen or ReplayPain or CertainVoice;
    public int CostUpgrade => Id is MyHappiness or ConvergingFragments or LuckyFavor or ThreeBreaths or UnfadingScars or
        BreathingShelter or SilenceHere or TraceOldScar or OnlyThisBeat or GiveYouChance or InheritAnswer or GiveYouWarmth
        or OneVoiceEnough or ThirdKnock or GentleTouch ? -1 : 0;
    public int this[string name, bool upgraded] => Values.Single(x => x.Name == name).Read(upgraded);
}

public static class Library
{
    // Values are in native damage/block units. Store both printed values here so
    // tooltips and resolution share one source, including the zero-cost X cards.
    private static Amount D(int value, int? plus = null) => new("Damage", value, plus);
    private static Amount B(int value, int? plus = null) => new("Block", value, plus);
    private static Amount C(int value, int? plus = null) => new("Cards", value, plus);
    private static Amount Q(int value, int? plus = null) => new("ChargePower", value, plus);
    private static Amount E(int value, int? plus = null) => new("Energy", value, plus);
    private static Amount V(int value, int? plus = null) => new("VulnerablePower", value, plus);
    private static Amount F(int value, int? plus = null) => new("FragilePower", value, plus);
    private static Amount N(string name, int value, int? plus = null) => new(name, value, plus);

    private static readonly Sheet[] Ordered =
    [
        new(Strike, Attack, Basic, 1, Enemy, D(6,9)),
        new(Defend, Skill, Basic, 1, Self, B(5,8)),
        new(Stimulate, Skill, Basic, 1, Either),
        new(Charge, Skill, Basic, 1, Cannon, N("ExtraTriggers",1,2)),
        new(Echo, Skill, Common, 1, Self, N("BaseBlockBonus",0,2)),
        new(Salvo, Skill, Rare, 1, Enemy),
        new(Overcharge, Power, Rare, 2, Self, N("DamagePercent",100,150)),
        new(MyHappiness, Power, Rare, 2, Self, N("BaseValueGain",5,7)),
        new(MyCoffin, Power, Rare, 2, Self, N("SacrificePercent",100,200), N("RedemptionPercent",50,100)),
        new(UnendingContest, Skill, Rare, 0, Enemy, N("Contest",1,2)),
        new(SeeYouAgain, Skill, Rare, 1, Self, N("RecallLevel",4,6)),
        new(MyIndulgence, Power, Rare, 1, Self),
        new(Detonation, Skill, Common, 1, Enemy, V(1,2), F(1,2)),
        new(RiftLight, Attack, Common, 1, Enemy, D(7,10), C(1,2)),
        new(Knock, Attack, Common, 2, Enemy, D(14,18), N("BreakDamage",8)),
        new(Rekindle, Attack, Common, 1, Enemy, D(6,9), E(1)),
        new(ResonantFire, Attack, Common, 2, Enemy, D(8,12)),
        new(Handoff, Attack, Common, 1, Enemy, D(8), Q(1,2)),
        new(WarmPalms, Skill, Common, 1, Self, B(6,9), Q(1)),
        new(Exhale, Skill, Common, 0, Self, Q(3,4)),
        new(CoolingCycle, Skill, Common, 1, Self, C(1,2), Q(1)),
        new(LeaningOn, Skill, Common, 2, Cannon, B(8,12), N("ExtraTriggers",1)),
        new(BurnWarmth, Skill, Common, 0, Cannon, N("ExtraTriggers",1)),
        new(WaitOpportunity, Skill, Common, 0, Self, N("ActivationCount",1), B(0,4)),
        new(Buoy, Skill, Common, 0, Enemy, N("Times",1,2), N("WeakPower",1), V(1), F(1)),
        new(EchoLocation, Skill, Common, 1, Self, C(1), N("RollBonus",15,25)),
        new(PocketSort, Skill, Common, 1, Self, C(2,3)),
        new(SideBySide, Skill, Common, 1, Self, B(5), N("DamagePercent",10,15)),
        new(TripleScars, Attack, Uncommon, 1, Enemy, D(5,8), N("DebuffDamage",3)),
        new(DawnGap, Skill, Uncommon, 1, Enemy, V(2,3), F(2)),
        new(CountScars, Attack, Uncommon, 2, Enemy, D(18,25), E(1)),
        new(ConvergingFragments, Power, Uncommon, 2, Self, E(1)),
        new(TrailingSilence, Attack, Uncommon, 2, Enemy, D(8,11), N("Repeat",2), N("CostReduction",1)),
        new(FingertipHabit, Power, Uncommon, 2, Self, N("BaseGain",2,3)),
        new(BreathingRhythm, Skill, Uncommon, 1, Self, B(4,6), N("Attacks",3)),
        new(HeartWarmth, Skill, Uncommon, 1, Self, Q(2), B(5,9)),
        new(HesitationGap, Attack, Uncommon, 1, Enemy, D(8,12), Q(1)),
        new(LastBreath, Skill, Uncommon, 0, Self, Q(3,6), C(3)),
        new(LowEcho, Skill, Uncommon, 1, Self, B(10,15), N("RollBonus",40)),
        new(LuckyFavor, Power, Uncommon, 2, Self, E(1)),
        new(BeneathFracture, Attack, Uncommon, 2, Enemy, D(16,22), N("DebuffDamage",10)),
        new(LightPoints, Skill, Uncommon, 1, Cannon, N("Times",1,2)),
        new(AwaitReply, Skill, Uncommon, 1, Cannon, B(8,13), C(2)),
        new(WakingCommand, Skill, Uncommon, 1, Self, N("Activations",1), E(1)),
        new(StillCovered, Power, Uncommon, 1, Self, B(6,10)),
        new(CrossFracture, Attack, Uncommon, 2, Enemy, D(15,22)),
        new(AddLight, Skill, Uncommon, 1, Cannon, N("BaseGain",2,3), N("CriticalGain",2)),
        new(FirstBeats, Skill, Uncommon, 1, Self, N("BaseGain",1,2)),
        new(TrustLight, Skill, Uncommon, 1, Cannon, N("RollBonus",30,40)),
        new(BloodstainedScreen, Skill, Uncommon, 0, Self, C(1), B(5), Q(1), E(1)),
        new(ThreeBreaths, Power, Uncommon, 2, Self, C(1), Q(1)),
        new(NextPage, Skill, Uncommon, 2, Self, C(3,4), N("CostReduction",1)),
        new(IncompleteChord, Power, Rare, 2, Self, N("Percent",15,20)),
        new(TripleSilence, Power, Rare, 2, Self, N("Percent",50,75)),
        new(EchoingWounds, Skill, Rare, 1, Enemy, Q(2,3), D(10,14), B(10,14)),
        new(UnfadingScars, Power, Rare, 3, Self, N("EffectPercent",0,25)),
        new(ScarsPolyphony, Attack, Rare, 1, Enemy, D(4,6), N("MaxHits",4,6)),
        new(ReplayPain, Skill, Uncommon, 1, Self),
        new(BreathingShelter, Power, Rare, 2, Self, N("BlockReward",12), N("ExtraActions",1)),
        new(SilenceHere, Attack, Rare, 3, Enemy, D(30), N("DebuffDamage",5,7), N("CannonBoost",50)),
        new(SixSenseRemnants, Power, Rare, 2, Self, N("BaseGain",1,2), N("Charge",1)),
        new(TraceOldScar, Skill, Rare, 1, Self, N("CostReduction",1)),
        new(MissingOutline, Attack, Rare, 1, Enemy, D(1), N("DebuffDamage",3,5)),
        new(OnlyThisBeat, Skill, Rare, 2, Self, Q(8), N("RollPercent",20)),
        new(CertainVoice, Skill, Uncommon, 0, Self, C(1)),
        new(BreathAfterMiss, Power, Uncommon, 2, Self, N("MissLimit",2,3), Q(1), B(4,6), C(1)),
        new(GiveYouChance, Skill, Rare, 2, Cannon),
        new(InheritAnswer, Power, Uncommon, 3, Self),
        new(GiveYouWarmth, Skill, Rare, 1, Cannon, N("Charge",3)),
        new(FollowTrajectories, Attack, Rare, 2, Enemy, D(16,22), N("EchoDamage",4,6)),
        new(OneVoiceEnough, Skill, Uncommon, 2, Cannon, N("BonusPercent",50)),
        new(FarewellInertia, Power, Rare, 2, Self, N("CriticalLimit",2,3), N("BaseCharge",1), N("ExtraActions",1)),
        new(WarmEmptySeat, Skill, Rare, 0, Self, C(1), Q(1), N("ExhaustCards",0,2)),
        new(EchoesUnfinished, Attack, Rare, 0, Enemy, D(6,8), N("ExtraHits",1)),
        new(ExtendedCoda, Skill, Rare, 0, Cannon, N("ExtraActions",1,2)),
        new(BeatApart, Attack, Common, 1, Enemy, D(4,5), N("Repeat",2)),
        new(HeldWarmth, Attack, Common, 2, Enemy, D(14,18)),
        new(MomentOfCalm, Skill, Common, 1, Enemy, B(7,10), C(1)),
        new(VoiceFromLight, Skill, Uncommon, 1, Cannon, V(1), F(1,2)),
        new(StepUpward, Attack, Uncommon, 1, Enemy, D(8,12), N("ExtraActionDamage",3)),
        new(ThirdKnock, Power, Uncommon, 1, Self, N("Activations",1)),
        new(UnconsciousAim, Attack, Uncommon, 1, Enemy, D(10,15), C(1), B(6)),
        new(UntilDawn, Skill, Uncommon, 1, Self, E(2,3)),
        new(GentleTouch, Skill, Uncommon, 2, Enemy, N("WeakPower",1), V(1), F(1), C(1)),
        new(Sacrifice, Skill, Token, 0, Maximum),
        new(Redemption, Skill, Token, 3, Maximum),
        new(CannonChoiceToken, Skill, Token, 0, Self)
    ];

    public static IReadOnlyList<Sheet> All { get; } = Array.AsReadOnly(Ordered);
    public static FrozenDictionary<Move, Sheet> ByMove { get; } = Ordered.ToFrozenDictionary(s => s.Id);
}
