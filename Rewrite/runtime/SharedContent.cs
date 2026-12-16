using System.Reflection;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib;
using STS2RitsuLib.Content;
using STS2RitsuLib.Combat.CardTargeting;
using static HBRGOSakiMod.Shared.Technique;

namespace HBRGOSakiMod.Runtime;

internal static class SharedContent
{
    internal static readonly Dictionary<string, Type> Types = typeof(SharedCard).Assembly.GetExportedTypes()
        .Where(t => !t.IsAbstract && typeof(SharedCard).IsAssignableFrom(t))
        .ToDictionary(t => t.GetCustomAttribute<CustomIDAttribute>()!.ID);
    internal static void Register()
    {
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        _ = SongAim.Friendly;
        registry.RegisterPower<HangingArrows>();
        registry.RegisterPower<MidSummerCurse>();
        registry.RegisterPower<IzumiAnger>();
        foreach (var spec in SharedCatalog.Order)
        {
            var pool = spec.Pool switch
            {
                "Deprecated" => typeof(DeprecatedCardPool),
                "Status" => typeof(StatusCardPool),
                _ => typeof(HBRGOSakiCardPool)
            };
            registry.RegisterCard(pool, Types[spec.Key], ModelPublicEntryOptions.FromFullPublicEntry(spec.Key));
        }
    }
}

internal static class SongAim
{
    internal static readonly TargetType Friendly = CustomTargetType.RegisterSingleTargetType(
        "HBRGOSakiMod.FriendlyPlayerIncludingSelf", "友方玩家或幻影", (target, player) =>
            target is { IsAlive: true, IsHittable: true } && target.Side == player.Creature.Side &&
            (target.Player != null || target.PetOwner != null && target.HasPower<PhantomPower>()));
}

public abstract partial class SharedCard : CardModel
{
    private protected SharedCard(Technique id) : this(SharedCatalog.ById[id]) { }
    private SharedCard(PrintedCard spec) : base(spec.Price, Enum.Parse<CardType>(spec.Kind),
        Enum.Parse<CardRarity>(spec.Grade), spec.Target == "FriendlyPlayerOrPhantom"
            ? SongAim.Friendly : Enum.Parse<TargetType>(spec.Target),
        shouldShowInCardLibrary: spec.Id is not (RaptureScytheChoice or KuraRiceBall or PallasCatDoll or YingxiaFormationChoice))
        => Spec = spec;
    public PrintedCard Spec { get; }
    private Technique Move => Spec.Id;
    private const string PortraitRoot = "packed/card_portraits/hbrgo_saki/";
    private const string Alternate = "red_crimson_extra_strike_hbrgo_saki_meme.png";
    public override string PortraitPath => ImageHelper.GetImagePath(PortraitRoot +
        (Move == RedCrimsonExtraStrike && HBRGOSakiConfig.UseBigDogChewCardFace ? Alternate : Spec.Portrait));
    public override IEnumerable<string> AllPortraitPaths => Move == RedCrimsonExtraStrike
        ? [ImageHelper.GetImagePath(PortraitRoot + Spec.Portrait), ImageHelper.GetImagePath(PortraitRoot + Alternate)]
        : [PortraitPath];
    public override string BetaPortraitPath => PortraitPath;
    public override int MaxUpgradeLevel => Move switch
    {
        WithMe => 7,
        ShadowDanceSong or BlueSkySong or LostDaysSong => 2,
        HighSong or KuraRiceBall or PallasCatDoll or YingxiaFormationChoice or Overwork => 0,
        _ => 1
    };
    public override bool CanBeGeneratedInCombat => Move != YingxiaFormationChoice;
    public override bool CanBeGeneratedByModifiers => Move is not (KuraRiceBall or PallasCatDoll or YingxiaFormationChoice);
    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        Spec.Keywords.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<CardKeyword>);
    public override bool GainsBlock => Move is DrinkTea or ExtremeDodge or CoveringFire or MemoryCorridor or FatePoints or ResistanceBulwark;
    private int Amount(string key, bool plus)
    {
        var preview = new Context(0, 0, 10, 0, 80, false);
        return key switch
        {
            "DamageDisplay" => (int)SharedRules.Damage(Move, plus, preview with { Score = 0 }),
            "BlockDisplay" => (int)SharedRules.Block(Move, plus, preview),
            "Cards" when Move == IOnlyKnowWhatIKnow => plus ? 5 : 3,
            "Cards" when Move == NotAsItShouldBe => 3,
            "Cards" => SharedRules.Draw(Move, plus),
            "RollBonus" => Move == ExtremeDodge ? -10 : Move == Strengthen && !plus ? 10 : 20,
            "AdvantageDice" => 1, "RollUses" => Move == Strengthen ? (plus ? 4 : 3) : 2,
            "WeakPowerLayers" => 2, "WeakLayers" or "VulnerableLayers" => plus ? 3 : 2,
            "VulnerablePowerLayers" => Move == LastStand ? 2 : plus ? 5 : 3,
            "FragilePowerPercent" => (int)FragilePower.Strength(SharedRules.Fragility(Move, plus, preview with { Critical = true })),
            "FragileDuration" => 1, "Repeat" => plus ? 3 : 2, "ChargePower" => SharedRules.Charge(Move, plus, preview),
            "ResourceDpLoss" => SharedRules.PayDp(Move, plus, 100),
            "Energy" => Move is OverdrawMovement or ShadowDanceSong ? 2 : 1,
            "HangingShotPower" => SharedRules.Hanging(Move, plus), "FragileBonusPermille" => plus ? 12 : 6,
            "MaidCultivationPower" => 2, "OverclockPercent" => plus ? 200 : 150,
            "FragileDestructionThreshold" => plus ? 5 : 10,
            "MimicReminiscenceTemporaryStrengthPower" => plus ? 4 : 3,
            "MimicReminiscenceTemporaryDexterityPower" => plus ? 2 : 1,
            "FaceHits" => SharedRules.BaseHits(Move), "FaceHits1" => 1,
            "FaceDpSoulDamageDisplay" => plus ? 20 : 15, "CounterGainPercent" => plus ? 150 : 100,
            "DestructionRatePercent" => plus ? 200 : 150, "Gold" => plus ? 7 : 5,
            "AttackUpPercentDisplay" => Move == Live ? 30 : 35, "Turns" => plus ? 4 : 3,
            "HbrMoralePower" => plus ? 3 : 2, "StrengthPower" or "DexterityPower" => 3,
            "FatePower" => plus ? 2 : 1, "ResourceMaxHpLoss" => plus ? 6 : 3, "AngryIzumiYukiPower" => plus ? 2 : 3,
            "AccelerationPower" => plus ? 25 : 20, "CrimsonBladeFlowPower" => plus ? 3 : 2,
            "SensePercent" => plus ? 200 : 150, "OutgoingDamagePercent" => plus ? 75 : 50,
            "HighRollDamageDisplay" => 14, "CriticalDamageDisplay" => 77, "CounterGain" => plus ? 18 : 10,
            "RollPenalty" => plus ? 7 : 10, "DamagePerBowCardDisplay" => plus ? 3 : 2,
            "BowCardThreshold" => plus ? 3 : 5, "ThresholdVulnerablePowerLayers" => plus ? 4 : 3,
            "ThresholdFragileTotalPercent" => (int)FragilePower.Strength(plus ? 9 : 6),
            "MoonlightReplayPower" => 2, _ => 0
        };
    }
    private IEnumerable<string> Fields => Spec.Variables.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    private static bool TextField(string key) => key.EndsWith("SkillDetail", StringComparison.Ordinal) ||
        key is "UpgradeEffect" or "GardenUpgradeSuffix" or "GardenUpgradeDescription" or "SongDescription"
            or "RiceRecipients" or "FormationEffect" or "energyPrefix" or "hbrgoSakiEnergyPrefix";
    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            foreach (var key in Fields.Where(k => !TextField(k)))
            {
                int value = Amount(key, false);
                if (key == "Energy") yield return new EnergyVar(value);
                else yield return new IntVar(key, value);
            }
        }
    }
    protected override void AddExtraArgsToDescription(LocString description)
    {
        base.AddExtraArgsToDescription(description);
        foreach (string key in Fields.Where(TextField))
            description.Add(key, key switch
            {
                "UpgradeEffect" when IsUpgraded => "计数增加5。",
                "GardenUpgradeSuffix" when IsUpgraded => $"+{CurrentUpgradeLevel}",
                "GardenUpgradeDescription" when IsUpgraded =>
                    new LocString("cards", Spec.Key + ".randomUpgradeDescription").GetFormattedText(),
                "RiceRecipients" => this is KuraRiceBallHbrgoSaki { ForWholeTeam: true } ? "我方全体各" : "一名我方单位",
                "SongDescription" => Lyrics(),
                "FormationEffect" => "选择阵型。", "energyPrefix" or "hbrgoSakiEnergyPrefix" => "hbrgosaki",
                _ => ""
            });
    }
    protected override void OnUpgrade()
    {
        int change = SharedRules.ReduceCost(Move);
        if (change > 0) EnergyCost.UpgradeBy(-change);
        foreach (var key in Fields.Where(k => !TextField(k)))
        {
            int delta = Amount(key, true) - Amount(key, false);
            if (delta != 0) DynamicVars[key].UpgradeValueBy(delta);
        }
        if (Move is MimicSaviorStrike or Technique.Fate or NotAsItShouldBe or NoSelfInDream or DamageTransfer)
            AddKeyword(CardKeyword.Retain);
        if (Move is PowerRelease or Unfettered) AddKeyword(CardKeyword.Innate);
        if (Move == Imitate) RemoveKeyword(CardKeyword.Ethereal);
    }
}
