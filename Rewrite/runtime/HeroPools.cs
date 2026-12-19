using BaseLib.Abstracts;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.PotionPools;
using MegaCrit.Sts2.Core.Unlocks;
using STS2RitsuLib.Scaffolding.Characters;

namespace HBRGOSakiMod.Runtime;

// No selectable character owns the common pool. CardModel.Pool still needs to
// find its tokens for rendering, without making it a shared reward source.
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.AllCardPools), MethodType.Getter)]
internal static class CardPoolDiscovery
{
    private static void Postfix(ref IEnumerable<CardPoolModel> __result)
    {
        if (ModelDb.GetByIdOrNull<CardPoolModel>(ModelDb.GetId<HBRGOSakiCardPool>()) is HBRGOSakiCardPool pool)
            __result = IncludePool(__result, pool);
    }

    private static IEnumerable<CardPoolModel> IncludePool(IEnumerable<CardPoolModel> pools, CardPoolModel common)
    {
        bool found = false;
        foreach (var pool in pools)
        {
            found |= ReferenceEquals(pool, common);
            yield return pool;
        }
        if (!found) yield return common;
    }
}

// Pool names are part of the game's serialized model identity.
public class HBRGOSakiCardPool : CustomCardPoolModel
{
    public override bool IsColorless => false;
    public override string Title => "hbrgo_saki";
    public override Color EnergyOutlineColor => new(0x1C274AFFu);
    public override Color DeckEntryCardColor => new(0x7799CCFFu);
    public override string CardFrameMaterialPath => "card_frame_light_blue";
    public override string EnergyColorName => "hbrgosaki";

    internal static bool CanUnlock(string key)
    {
        if (Registration.IsChoice(key) || key is "RECALL_HBRGO_SAKI" or "AMNESIA_HBRGO_SAKI" or
            "RAPTURE_SCYTHE_CHOICE_HBRGO_SAKI" or "HIGH_SONG_HBRGO_SAKI" or "SHADOW_DANCE_SONG_HBRGO_SAKI"
            or "BLUE_SKY_SONG_HBRGO_SAKI" or "LOST_DAYS_SONG_HBRGO_SAKI" or "PHANTOM_CHOICE_HBRGO_SAKI"
            or "PHANTOM_KNOWLEDGE_CHOICE_HBRGO_SAKI") return false;
        return !Deck.ByKey.TryGetValue(key, out var spec) || spec.Rarity != Grade.Token &&
            spec.Id is not (Card.MagicSwordLuckySeven or Card.ChihayaClassmate or Card.Anoko);
    }

    protected override IEnumerable<CardModel> FilterThroughEpochs(UnlockState unlockState,
        IEnumerable<CardModel> cards) => cards.Where(c => CanUnlock(c.Id.Entry)).DistinctBy(c => c.Id);
}

public sealed class HBRGOSaki31OCardPool : HBRGOSakiCardPool, IModColorfulPhilosophersCardPool
{
    public override string Title => "hbrgo_saki_31o";
}

public class HBRGOSakiRelicPool : CustomRelicPoolModel
{
    public override Color LabOutlineColor => StsColors.blue;
    public override string EnergyColorName => "regent";
}

public sealed class HBRGOSaki31ORelicPool : HBRGOSakiRelicPool
{
    // The host appends the six class-specific rewards after this shared list.
    protected override IEnumerable<RelicModel> GenerateAllRelics() =>
        ModelDb.RelicPool<HBRGOSakiRelicPool>().AllRelics;
}

public class HBRGOSakiPotionPool : CustomPotionPoolModel
{
    public override Color LabOutlineColor => StsColors.blue;
    public override string EnergyColorName => "regent";

    // The game appends registered class potions to GenerateAllPotions on its own.
    private static PotionPoolModel Shared => ModelDb.PotionPool<SharedPotionPool>();
    protected override IEnumerable<PotionModel> GenerateAllPotions() => Shared.AllPotions;

    public override IEnumerable<PotionModel> GetUnlockedPotions(UnlockState unlockState)
    {
        var characterPotions = AllPotions.Where(p => !Shared.AllPotionIds.Contains(p.Id));
        return Shared.GetUnlockedPotions(unlockState).Concat(characterPotions).DistinctBy(p => p.Id);
    }
}

public sealed class HBRGOSaki31OPotionPool : HBRGOSakiPotionPool
{
    protected override IEnumerable<PotionModel> GenerateAllPotions() =>
        ModelDb.PotionPool<HBRGOSakiPotionPool>().AllPotions.DistinctBy(p => p.Id);
}
