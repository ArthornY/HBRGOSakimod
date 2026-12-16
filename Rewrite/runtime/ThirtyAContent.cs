using System.Reflection;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using Godot;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Unlocks;
using STS2RitsuLib;
using STS2RitsuLib.Combat.CardTargeting;
using STS2RitsuLib.Content;
using STS2RitsuLib.Scaffolding.Characters;

namespace HBRGOSakiMod.Runtime;

internal static class ThirtyAContent
{
    internal static readonly Type[] Relics = [typeof(ElectronicSoldierManual), typeof(MomentOfReign),
        typeof(BecomeGodHbrgoSaki), typeof(LetterArrivesThirtyA), typeof(FormerFoesThirtyA), typeof(CheckmateThirtyA),
        typeof(TicketStubThirtyA), typeof(PhantomsOfBygoneDaysThirtyA), typeof(ShelterRationCouponThirtyA)];
    internal static readonly Type[] Options = [typeof(PhantomChoiceHbrgoSaki), typeof(PhantomFusionEffectChoiceHbrgoSaki),
        typeof(PhantomKnowledgeChoiceHbrgoSaki)];
    private static string Key(Type t) => t.GetCustomAttribute<CustomIDAttribute>()!.ID;
    internal static readonly Dictionary<string, Type> Models = typeof(PhantomCard).Assembly.GetExportedTypes()
        .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(PhantomCard))).ToDictionary(Key, StringComparer.Ordinal);

    internal static void Register()
    {
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        _ = PhantomAim.Either;
        foreach (var song in Songs.All)
            registry.RegisterCard(typeof(HBRGOSaki30ACardPool), Models[song.Key],
                ModelPublicEntryOptions.FromFullPublicEntry(song.Key));
        foreach (var choice in Options)
            registry.RegisterCard(typeof(HBRGOSakiCardPool), choice, ModelPublicEntryOptions.FromFullPublicEntry(Key(choice)));
        foreach (var relic in Relics)
        {
            var pool = relic.IsSubclassOf(typeof(ThirtyAReward)) ? typeof(HBRGOSaki30ARelicPool) : typeof(HBRGOSakiRelicPool);
            registry.RegisterRelic(pool, relic, ModelPublicEntryOptions.FromFullPublicEntry(Key(relic)));
        }
        registry.RegisterPower<PhantomPower>();
        registry.RegisterPower<PhantomHighDimensionalShellPower>();
        registry.RegisterPower<FallingContinuallyPower>();
        registry.RegisterPower<PhantomPollutionPower>();
        registry.RegisterPower<PhantomNextTurnStrengthLossPower>();
        PhantomEffect.Register();
        ThirtyAInventory.Register();
    }
}

internal static class PhantomAim
{
    internal static readonly TargetType Either = CustomTargetType.RegisterSingleTargetType(
        "HBRGOSakiMod.OwnedPhantomOrEnemy", "自己的幻影或敌人",
        (target, player) => target is { IsAlive:true, IsHittable:true } &&
            (target.IsEnemy || target == ThirtyABridge.Phantom(player)));
}

public sealed class HBRGOSaki30ACardPool : HBRGOSakiCardPool, IModColorfulPhilosophersCardPool
{
    public override string Title => "hbrgo_saki_30a";
    public override string EnergyColorName => "hbrgosaki30a";
    public override Color EnergyOutlineColor => new(0x1C274AFFu);
    protected override IEnumerable<CardModel> FilterThroughEpochs(UnlockState unlockState, IEnumerable<CardModel> cards) =>
        cards.Where(card => card is PhantomCard or StrikeHbrgoSaki or DefendHbrgoSaki).DistinctBy(card => card.Id);
}

public sealed class HBRGOSaki30ARelicPool : HBRGOSakiRelicPool
{
    protected override IEnumerable<RelicModel> GenerateAllRelics() => ModelDb.RelicPool<HBRGOSakiRelicPool>().AllRelics;
}

public sealed class HBRGOSaki30APotionPool : HBRGOSakiPotionPool
{
    protected override IEnumerable<PotionModel> GenerateAllPotions() =>
        ModelDb.PotionPool<HBRGOSakiPotionPool>().AllPotions.DistinctBy(model => model.Id);
}

[CustomID("HBRGO_SAKI_30A")]
public sealed class HbrgoSaki30A : CustomCharacterModel, IModCharacterVanillaSelectionPolicy
{
    public override bool HideFromVanillaCharacterSelect => !ChapterContent.ThirtyAUnlocked;
    public override bool AllowInVanillaRandomCharacterSelect => false;
    public override bool HideInCompendium => !ChapterContent.ThirtyAUnlocked;
    public bool HideInCardLibraryCompendium => !ChapterContent.ThirtyAUnlocked;
    public override int StartingHp => Roster.ThirtyA.Health;
    public override int StartingGold => Roster.ThirtyA.Gold;
    public override CharacterGender Gender => CharacterGender.Feminine;
    public override CardPoolModel CardPool => ModelDb.CardPool<HBRGOSaki30ACardPool>();
    public override PotionPoolModel PotionPool => ModelDb.PotionPool<HBRGOSaki30APotionPool>();
    public override RelicPoolModel RelicPool => ModelDb.RelicPool<HBRGOSaki30ARelicPool>();
    public override IEnumerable<CardModel> StartingDeck => Roster.ThirtyA.Cards.Select(key =>
        ModelDb.GetById<CardModel>(ModelDb.GetId(ThirtyAContent.Models.TryGetValue(key, out var model) ?
            model : ThirtyOneOBinding.Models[key])));
    public override IReadOnlyList<RelicModel> StartingRelics =>
        [ModelDb.Relic<ElectronicSoldierManual>(), ModelDb.Relic<MomentOfReign>(),
         ModelDb.Relic<DeflectorProtection>(), ModelDb.Relic<Overclock>()];

    public override Color NameColor => new(0xCE5275FFu);
    public override Color DialogueColor => new(0x3D0716FFu);
    public override Color EnergyLabelOutlineColor => DialogueColor;
    public override Color RemoteTargetingLineOutline => DialogueColor;
    public override Color RemoteTargetingLineColor => NameColor;
    public override Color MapDrawingColor => NameColor;
    public override VfxColor SpeechBubbleColor => VfxColor.Cyan;
    public override List<string> GetArchitectAttackVfx() => ["vfx/vfx_attack_slash", "vfx/vfx_flying_slash"];
    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_ironclad";
    private const string Scene = "res://scenes/", Image = "res://images/";
    private const string Hand = Image + "ui/hands/multiplayer_hand_hbrgo_saki_";
    public override string CustomCharacterSelectBg => Scene + "screens/char_select/char_select_bg_hbrgo_saki_30a.tscn";
    public override string CustomCharacterSelectTransitionPath => "res://materials/transitions/hbrgo_saki_transition_mat.tres";
    protected override string CharacterSelectIconPath => Image + "packed/character_select/sakikowin.png";
    protected override string CharacterSelectLockedIconPath => CharacterSelectIconPath;
    public override string CustomIconPath => Scene + "ui/character_icons/hbrgo_saki_icon.tscn";
    public override string CustomIconTexturePath => Image + "ui/top_panel/character_icon_hbrgo_saki.png";
    public override string CustomIconOutlineTexturePath => Image + "ui/top_panel/character_icon_hbrgo_saki_outline.png";
    public override string CustomMapMarkerPath => Image + "packed/map/icons/map_marker_hbrgo_saki.png";
    public override string CustomRestSiteAnimPath => Scene + "rest_site/characters/hbrgo_saki_rest_site.tscn";
    public override string CustomMerchantAnimPath => Scene + "merchant/characters/hbrgo_saki_merchant.tscn";
    public override string CustomVisualPath => Scene + "creature_visuals/hbrgo_saki.tscn";
    public override string CustomEnergyCounterPath => Scene + "combat/energy_counters/hbrgo_saki_energy_counter.tscn";
    public override string CustomTrailPath => Scene + "vfx/card_trail_hbrgo_saki.tscn";
    public override string CustomArmPointingTexturePath => Hand + "point.png";
    public override string CustomArmPaperTexturePath => Hand + "paper.png";
    public override string CustomArmRockTexturePath => Hand + "rock.png";
    public override string CustomArmScissorsTexturePath => Hand + "scissors.png";
}
