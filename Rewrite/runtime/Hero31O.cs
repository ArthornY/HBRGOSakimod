using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using Godot;
using HBRGOSakiMod.Runs;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using STS2RitsuLib.Scaffolding.Characters;

namespace HBRGOSakiMod.Runtime;

[CustomID("HBRGO_SAKI_31O")]
public sealed class Hero31O : HBRGOSakiMod.Core.Models.Characters.HbrgoSaki31O, IModCharacterVanillaSelectionPolicy
{
    private static Loadout Start => Roster.ThirtyOneO;
    public override int StartingHp => Start.Health;
    public override int StartingGold => Start.Gold;
    public override bool HideFromVanillaCharacterSelect => !Start.Selectable;
    public bool HideInCardLibraryCompendium => HideInCompendium;
    public override CharacterGender Gender => CharacterGender.Feminine;

    public override CardPoolModel CardPool => ModelDb.CardPool<HBRGOSaki31OCardPool>();
    public override PotionPoolModel PotionPool => ModelDb.PotionPool<HBRGOSaki31OPotionPool>();
    public override RelicPoolModel RelicPool => ModelDb.RelicPool<HBRGOSaki31ORelicPool>();

    // Resolve canonical models lazily. ModelDb is not populated when the mod initializer runs.
    public override IEnumerable<CardModel> StartingDeck => Start.Cards.Select(id =>
        ModelDb.GetById<CardModel>(ModelDb.GetId(ThirtyOneOBinding.Models[id])));

    public override IReadOnlyList<RelicModel> StartingRelics => Start.Relics.Select(id =>
        ModelDb.GetById<RelicModel>(ModelDb.GetId(Registration.Relics[id]))).ToArray();

    public override Color NameColor => new(0x5C8DFFFFu);
    public override Color DialogueColor => new(0x1C274AFFu);
    public override Color EnergyLabelOutlineColor => DialogueColor;
    public override Color RemoteTargetingLineOutline => DialogueColor;
    public override Color RemoteTargetingLineColor => NameColor;
    public override Color MapDrawingColor => NameColor;
    public override VfxColor SpeechBubbleColor => VfxColor.Cyan;
    public override List<string> GetArchitectAttackVfx() => ["vfx/vfx_attack_slash", "vfx/vfx_flying_slash"];
    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_ironclad";

    private const string Scenes = "res://scenes/";
    private const string Images = "res://images/";
    private const string Portrait = Images + "ui/top_panel/character_icon_hbrgo_saki";
    private const string Hand = Images + "ui/hands/multiplayer_hand_hbrgo_saki_";
    public override string CustomCharacterSelectBg => Scenes + "screens/char_select/char_select_bg_hbrgo_saki.tscn";
    public override string CustomCharacterSelectTransitionPath => "res://materials/transitions/hbrgo_saki_transition_mat.tres";
    protected override string CharacterSelectIconPath => Images + "packed/character_select/sakikowin.png";
    protected override string CharacterSelectLockedIconPath => CharacterSelectIconPath;
    public override string CustomIconPath => Scenes + "ui/character_icons/hbrgo_saki_icon.tscn";
    public override string CustomIconTexturePath => Portrait + ".png";
    public override string CustomIconOutlineTexturePath => Portrait + "_outline.png";
    public override string CustomMapMarkerPath => Images + "packed/map/icons/map_marker_hbrgo_saki.png";
    public override string CustomRestSiteAnimPath => Scenes + "rest_site/characters/hbrgo_saki_31o_rest_site.tscn";
    public override string CustomMerchantAnimPath => Scenes + "merchant/characters/hbrgo_saki_merchant.tscn";
    public override string CustomVisualPath => Scenes + "creature_visuals/hbrgo_saki.tscn";
    public override string CustomEnergyCounterPath => Scenes + "combat/energy_counters/hbrgo_saki_energy_counter.tscn";
    public override string CustomTrailPath => Scenes + "vfx/card_trail_hbrgo_saki.tscn";
    public override string CustomArmPointingTexturePath => Hand + "point.png";
    public override string CustomArmPaperTexturePath => Hand + "paper.png";
    public override string CustomArmRockTexturePath => Hand + "rock.png";
    public override string CustomArmScissorsTexturePath => Hand + "scissors.png";
}
