using System.Reflection;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using Godot;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Runs;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.PotionPools;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib;
using STS2RitsuLib.Combat.CardTargeting;
using STS2RitsuLib.Content;
using STS2RitsuLib.Scaffolding.Characters;

namespace HBRGOSakiMod.Runtime;

internal static class HotaruContent
{
    internal static readonly Type[] Relics =
    [
        typeof(HotaruElectronicSoldierManual), typeof(Millsage), typeof(HotaruIridescence),
        typeof(CheersByTheSea), typeof(KanatasHomework), typeof(GiftFromAbove), typeof(TheLastStage),
        typeof(SmilingPanKeychain), typeof(StreetPiano)
    ];

    internal static readonly IReadOnlyDictionary<string,Type> Models = typeof(HotaruCard).Assembly
        .GetExportedTypes().Where(t => t.IsSubclassOf(typeof(HotaruCard)) && !t.IsAbstract)
        .Concat(Relics).ToDictionary(t => t.GetCustomAttribute<CustomIDAttribute>()!.ID, StringComparer.Ordinal);

    internal static void Register()
    {
        var content = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        foreach (var rule in Library.All)
        {
            var pool = rule.Legacy ? typeof(DeprecatedCardPool) : typeof(HbrgoHotaruCardPool);
            content.RegisterCard(pool, Models[rule.Key], ModelPublicEntryOptions.FromFullPublicEntry(rule.Key));
        }
        foreach (var relic in Relics)
        {
            string key = relic.GetCustomAttribute<CustomIDAttribute>()!.ID;
            content.RegisterRelic(typeof(HbrgoHotaruRelicPool), relic, ModelPublicEntryOptions.FromFullPublicEntry(key));
        }
        foreach (var type in HotaruPet.Models) content.RegisterMonster(type);
        content.RegisterPower<DodgePower>();
        content.RegisterPower<HotaruChargeDisplay>();
        content.RegisterPower<HotaruContestPower>();
        content.RegisterPower<HotaruContestSacrificePower>();
        content.RegisterPower<HotaruContestRedemptionPower>();
        content.RegisterPower<HotaruOverchargePower>();
        content.RegisterPower<HotaruMyHappinessPower>();
        content.RegisterPower<HotaruMyCoffinPower>();
        content.RegisterPower<HotaruMyIndulgencePower>();
        content.RegisterPower<HotaruConvergingFragmentsPower>();
        content.RegisterPower<HotaruFingertipHabitPower>();
        content.RegisterPower<HotaruLuckyFavorPower>();
        content.RegisterPower<HotaruStillCoveredPower>();
        content.RegisterPower<HotaruThreeBreathsPower>();
        content.RegisterPower<HotaruIncompleteChordPower>();
        content.RegisterPower<HotaruTripleSilencePower>();
        content.RegisterPower<HotaruUnfadingScarsPower>();
        content.RegisterPower<HotaruBreathingShelterPower>();
        content.RegisterPower<HotaruSixSenseRemnantsPower>();
        content.RegisterPower<HotaruBreathAfterMissPower>();
        content.RegisterPower<HotaruInheritAnswerPower>();
        content.RegisterPower<HotaruFarewellInertiaPower>();
        content.RegisterPower<HotaruThirdKnockPower>();
        content.RegisterPower<HotaruSoul>();
        content.RegisterPower<HotaruFinalSoul>();
        HotaruAim.Initialize();
    }
}

public sealed class HbrgoHotaruCardPool : CustomCardPoolModel
{
    public override string Title => "hbrgo_hotaru";
    public override string CardFrameMaterialPath => "card_frame_light_blue";
    public override string EnergyColorName => "hbrgohotaru";
    public override Color EnergyOutlineColor => new("494959");
    public override Color DeckEntryCardColor => new("d4d6ee");
    public override bool IsColorless => false;
    protected override IEnumerable<CardModel> FilterThroughEpochs(UnlockState unlockState, IEnumerable<CardModel> cards) =>
        cards.Where(c => c is HotaruCard { Rule.Legacy: false }).DistinctBy(c => c.Id);
}

public sealed class HbrgoHotaruRelicPool : HBRGOSakiRelicPool
{
    protected override IEnumerable<RelicModel> GenerateAllRelics() =>
        ModelDb.RelicPool<HBRGOSakiRelicPool>().AllRelics;
}

[CustomID("HBRGO_HOTARU")]
public sealed class HbrgoHotaru : CustomCharacterModel, IModCharacterVanillaSelectionPolicy
{
    private const string Scenes = "res://scenes/";
    private const string Arm = "res://images/ui/hands/multiplayer_hand_hbrgo_saki_";
    public override CharacterGender Gender => CharacterGender.Feminine;
    public override bool HideFromVanillaCharacterSelect => false;
    public override bool AllowInVanillaRandomCharacterSelect => !Chapter.Journey.RedesignLocked;
    public override bool HideInCompendium => false;
    protected override CharacterModel? UnlocksAfterRunAs => null;
    protected override IEnumerable<string> ExtraAssetPaths => base.ExtraAssetPaths.Concat(HotaruPet.Models
        .SelectMany(model => ModelDb.GetById<MonsterModel>(ModelDb.GetId(model)).AssetPaths)).Distinct(StringComparer.Ordinal);
    public bool HideInCardLibraryCompendium => false;
    public override int StartingHp => Roster.Hotaru.Health;
    public override int StartingGold => Roster.Hotaru.Gold;
    public override CardPoolModel CardPool => ModelDb.CardPool<HbrgoHotaruCardPool>();
    public override RelicPoolModel RelicPool => ModelDb.RelicPool<HbrgoHotaruRelicPool>();
    public override PotionPoolModel PotionPool => ModelDb.PotionPool<SharedPotionPool>();
    public override IEnumerable<CardModel> StartingDeck => Roster.Hotaru.Cards.Select(key =>
        ModelDb.GetById<CardModel>(ModelDb.GetId(HotaruContent.Models[key])));
    public override IReadOnlyList<RelicModel> StartingRelics =>
    [
        ModelDb.Relic<HotaruElectronicSoldierManual>(), ModelDb.Relic<SoulOfAnchor>(), ModelDb.Relic<Millsage>(),
        ModelDb.Relic<HotaruIridescence>(), ModelDb.Relic<DeflectorProtection>(), ModelDb.Relic<Overclock>()
    ];

    public override Color NameColor => new("d4d6ee");
    public override Color DialogueColor => new("494959");
    public override Color EnergyLabelOutlineColor => DialogueColor;
    public override Color RemoteTargetingLineOutline => DialogueColor;
    public override Color RemoteTargetingLineColor => NameColor;
    public override Color MapDrawingColor => NameColor;
    public override VfxColor SpeechBubbleColor => VfxColor.Cyan;
    public override List<string> GetArchitectAttackVfx() => ["vfx/vfx_attack_slash", "vfx/vfx_flying_slash"];
    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_ironclad";
    public override float AttackAnimDelay => .15f;
    public override float CastAnimDelay => .25f;
    public override string CustomIconTexturePath => "res://images/characters/hbrgo_hotaru/hotaru_icon.png";
    public override string CustomIconOutlineTexturePath => CustomIconTexturePath;
    public override string CustomCharacterSelectBg => Scenes + "screens/char_select/char_select_bg_hbrgo_hotaru.tscn";
    public override string CustomCharacterSelectTransitionPath => "res://materials/transitions/hbrgo_saki_transition_mat.tres";
    protected override string CharacterSelectIconPath => CustomIconTexturePath;
    protected override string CharacterSelectLockedIconPath => CustomIconTexturePath;
    public override string CustomIconPath => Scenes + "ui/character_icons/hbrgo_hotaru_icon.tscn";
    public override string CustomMapMarkerPath => CustomIconTexturePath;
    public override string CustomRestSiteAnimPath => Scenes + "rest_site/characters/hbrgo_hotaru_rest_site.tscn";
    public override string CustomMerchantAnimPath => Scenes + "merchant/characters/hbrgo_hotaru_merchant.tscn";
    public override string CustomVisualPath => Scenes + "creature_visuals/hbrgo_hotaru.tscn";
    public override string CustomEnergyCounterPath => Scenes + "combat/energy_counters/hbrgo_saki_energy_counter.tscn";
    public override string CustomTrailPath => Scenes + "vfx/card_trail_hbrgo_saki.tscn";
    public override string CustomArmPointingTexturePath => Arm + "point.png";
    public override string CustomArmPaperTexturePath => Arm + "paper.png";
    public override string CustomArmRockTexturePath => Arm + "rock.png";
    public override string CustomArmScissorsTexturePath => Arm + "scissors.png";
}

internal static class HotaruAim
{
    private static bool Own(Creature target, Player player) => target is { IsAlive:true, Monster:HotaruPet pet }
        && target.PetOwner == player && player.GetRelic<Millsage>()?.Live?.Pet(pet.Kind) == target;

    private const string Prefix = "HBRGOSakiMod.Hotaru.";
    internal static readonly TargetType Ordinary = CustomTargetType.RegisterSingleTargetType(
        Prefix + "OwnedCannon", "己方浮游炮", Own);
    internal static readonly TargetType Either = CustomTargetType.RegisterSingleTargetType(
        Prefix + "OwnedCannonOrEnemy", "己方浮游炮或敌人", (target, player) =>
            target is { IsEnemy:true, IsHittable:true } || Own(target, player));
    internal static readonly TargetType Maximum = CustomTargetType.RegisterSingleTargetType(
        Prefix + "MaxLevelOwnedCannon", "满级己方浮游炮", (target, player) => Own(target, player) &&
            player.GetRelic<Millsage>()!.Run.Level(((HotaruPet)target.Monster!).Kind) == 7);
    internal static void Initialize() => _ = Ordinary;
}

public abstract class HotaruCard : CardModel
{
    public Sheet Rule { get; }
    private protected HotaruCard(Move move) : this(Library.ByMove[move]) { }
    private HotaruCard(Sheet rule) : base(rule.Cost, Enum.Parse<CardType>(rule.Kind.ToString()),
        Enum.Parse<CardRarity>(rule.Grade.ToString()), rule.Target switch
        {
            Aim.Enemy => TargetType.AnyEnemy, Aim.Cannon => HotaruAim.Ordinary, Aim.Either => HotaruAim.Either,
            Aim.Maximum => HotaruAim.Maximum, _ => TargetType.Self
        }) => Rule = rule;

    public override string PortraitPath => "res://images/packed/card_portraits/hbrgo_hotaru/default_hotaru.jpg";
    public override string BetaPortraitPath => PortraitPath;
    public override int MaxUpgradeLevel => Rule.Legacy ? 0 : 1;
    protected override bool HasEnergyCostX => Rule.X;
    public override bool CanBeGeneratedInCombat => Rule.Id != Move.CannonChoiceToken;
    public override bool CanBeGeneratedByModifiers => !Rule.Legacy;
    public override TargetType TargetType => Rule.Id == Move.Salvo && IsUpgraded ? TargetType.Self : base.TargetType;
    public override bool GainsBlock => Rule.Id == Move.Echo || Rule.Values.Any(a => a.Name == "Block" && a.Read(IsUpgraded) > 0);
    protected override IEnumerable<IHoverTip> ExtraHoverTips
    {
        get
        {
            var id = Rule.Id;
            if (GainsBlock || id == Move.MyCoffin) yield return HoverTipFactory.Static(StaticHoverTip.Block);
            if (id == Move.MyCoffin) yield return HoverTipFactory.FromPower<DoomPower>();
            if (Rule.Values.Any(v => v.Name is "ChargePower" or "Charge" or "BaseCharge") ||
                id is Move.HeldWarmth or Move.Overcharge or Move.BurnWarmth)
                yield return HoverTipFactory.FromPower<HotaruChargeDisplay>();
            if (id == Move.UnendingContest)
                yield return Choice switch
                {
                    Retirement.Sacrifice => HoverTipFactory.FromPower<HotaruContestSacrificePower>(),
                    Retirement.Redemption => HoverTipFactory.FromPower<HotaruContestRedemptionPower>(),
                    _ => HoverTipFactory.FromPower<HotaruContestPower>()
                };
            bool trio = id is Move.EchoingWounds or Move.UnfadingScars or Move.CountScars or Move.GentleTouch
                or Move.IncompleteChord or Move.TripleSilence;
            if (trio || id is Move.HesitationGap or Move.BreathingShelter) yield return HoverTipFactory.FromPower<WeakPower>();
            if (trio || Rule.Values.Any(v => v.Name == "VulnerablePower")) yield return HoverTipFactory.FromPower<VulnerablePower>();
            if (trio || id is Move.RiftLight or Move.MomentOfCalm || Rule.Values.Any(v => v.Name == "FragilePower"))
                yield return HoverTipFactory.FromPower<FragilePower>();
        }
    }
    protected override HashSet<CardTag> CanonicalTags => Rule.Id switch
    {
        Move.Strike => [CardTag.Strike], Move.Defend => [CardTag.Defend], _ => []
    };
    public override IEnumerable<CardKeyword> CanonicalKeywords => Rule.Exhaust ? [CardKeyword.Exhaust] : [];

    protected override IEnumerable<DynamicVar> CanonicalVars => Rule.Values.Select<Amount,DynamicVar>(a => a.Name switch
    {
        "Damage" => new DamageVar(a.Normal, ValueProp.Move),
        "Block" => new BlockVar(a.Normal, Rule.Id is Move.BreathAfterMiss or Move.StillCovered or Move.BreathingRhythm
            ? ValueProp.Unpowered : ValueProp.Move),
        "Cards" => new CardsVar(a.Normal), "Energy" => new EnergyVar(a.Normal), _ => new IntVar(a.Name, a.Normal)
    });

    protected override void OnUpgrade()
    {
        if (Rule.RetainOnUpgrade) AddKeyword(CardKeyword.Retain);
        if (Rule.CostUpgrade != 0) EnergyCost.UpgradeBy(Rule.CostUpgrade);
        foreach (var value in Rule.Values)
            if (value.Improved is { } improved) DynamicVars[value.Name].UpgradeValueBy(improved - value.Normal);
    }

    internal string? ChoiceTitle { get; set; }
    internal string? ChoiceText { get; set; }
    private Millsage? Controller => IsMutable ? Owner?.GetRelic<Millsage>() : null;
    private Gun? Related => Rule.Id switch
    {
        Move.MyHappiness => Gun.Happiness, Move.MyCoffin => Gun.Coffin, Move.UnendingContest => Gun.Contest,
        Move.SeeYouAgain => Gun.Longing, Move.MyIndulgence => Gun.Absolution, _ => null
    };
    private Retirement Choice => Related is { } gun ? Controller?.Run.Fate(gun) ?? Retirement.None : Retirement.None;
    private string Suffix => Choice.ToString().ToLowerInvariant();
    public override string Title => ChoiceTitle ?? (Choice == Retirement.None ? base.Title :
        new LocString("cards", Rule.Key + "." + Suffix + "Title").GetFormattedText() + (IsUpgraded ? "+" : ""));

    internal LocString StatusDescription()
    {
        var text = Description;
        DynamicVars.AddTo(text);
        AddExtraArgsToDescription(text);
        return text;
    }

    protected override void AddExtraArgsToDescription(LocString description)
    {
        base.AddExtraArgsToDescription(description);
        description.Add("energyPrefix","hbrgohotaru");
        if (Rule.Id == Move.CannonChoiceToken) description.Add("CannonDescription", ChoiceText ?? "");
        if (Rule.Id == Move.StepUpward)
            description.Add("CurrentDamage", DynamicVars.Damage.BaseValue + (Controller?.Live?.ExtraActions ?? 0) *
                DynamicVars["ExtraActionDamage"].BaseValue);
        if (Related is not { } gun) return;
        string prefix = Rule.Key + "." + (Choice == Retirement.None ? "normal" : Suffix);
        var detail = new LocString("cards", prefix + "UpgradedDescription");
        if (!IsUpgraded || !detail.Exists()) detail = new("cards", prefix + "Description");
        DynamicVars.AddTo(detail);
        description.Add(gun switch
        {
            Gun.Longing => "SeeYouAgainDescription", Gun.Absolution => "IndulgenceDescription",
            _ => gun + "Description"
        }, detail);
    }

    protected override bool IsPlayable => Controller?.Live is { } host && Rule.Id switch
    {
        Move.BurnWarmth => host.Charge > 0 && host.Active.Length > 0,
        Move.CannonChoiceToken => false,
        Move.Sacrifice or Move.Redemption => host.Active.Any(g => host.Run.Level(g) == 7),
        Move.Exhale or Move.BloodstainedScreen => Owner.PlayerCombatState?.Hand.Cards.Any(c => c != this) == true,
        _ => Rule.Target != Aim.Cannon || host.Active.Length > 0
    };

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        Controller?.Live?.Play(choiceContext, cardPlay, this) ?? Task.CompletedTask;
}
