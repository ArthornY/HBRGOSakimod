using System.Collections.Frozen;
using System.Reflection;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Runs;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib;
using STS2RitsuLib.Content;

namespace HBRGOSakiMod.Runtime;

[ModInitializer(nameof(Initialize))]
public static class Registration
{
    private const string ModName = "HBRGOSakiMod";
    private static readonly Lazy<bool> Installed = new(Install);

    // Keep the order of the original pool for seeded card generation. Never enumerate a hash map here.
    private static readonly Card[] Order =
    [
        Card.Strike, Card.Defend, Card.StrongBeat, Card.ChangeHands,
        Card.GuardStance, Card.Breath, Card.FingerRoll, Card.Transpose,
        Card.Polyphony, Card.Unaccompanied, Card.ArmorPierce, Card.Counterpoint,
        Card.Diminuendo, Card.Pizzicato, Card.Staccato, Card.Legato,
        Card.AnswerPhrase, Card.Chord, Card.Tutti, Card.Ritardando,
        Card.Retrograde, Card.Finale, Card.Tuning, Card.Sforzando,
        Card.Collapse, Card.Accompaniment, Card.Duet, Card.Crescendo,
        Card.Fermata, Card.Improvisation, Card.Cadence, Card.Fortissimo,
        Card.Cadenza, Card.Suburi, Card.Issen, Card.Chiburi,
        Card.Hokuto, Card.Musou, Card.Reverb, Card.Momentum,
        Card.Karatake, Card.Climax, Card.WholeNote, Card.Accent,
        Card.Kiriotoshi, Card.Sostenuto, Card.Fudou, Card.SightReading,
        Card.Marcato, Card.Anticipation, Card.Diligence, Card.Symphony,
        Card.Destiny, Card.Arrangement, Card.SwallowReversal, Card.QuickSwitch,
        Card.RestTime, Card.RapidCharge, Card.PerTurnCharge, Card.MagicSwordSharing,
        Card.Teleport, Card.NextTurnEnergyStrike, Card.RollBoostStrike, Card.FragileDoubleStrike,
        Card.BladeDance, Card.StrongShot, Card.Desuwa, Card.SwitchingSlash,
        Card.MagicSwordUniversality, Card.ChargeStrike, Card.SniperMode, Card.Arpeggio,
        Card.TrainingTime, Card.EatPassersby, Card.SwordheartClarity, Card.ChargeBurst,
        Card.DoublePowers, Card.Meditation, Card.OverclockUpgrade, Card.Swift,
        Card.DualSwordsEnhancement, Card.SakuraRain, Card.MagicSwordEnhancement, Card.Fragile,
        Card.MagicSwordLuckySevenOpening, Card.MagicSwordLuckySeven, Card.MagicSwordMode, Card.ChihayaClassmate,
        Card.Anoko, Card.Feint,
    ];

    private static string Key(Type type) => type.GetCustomAttribute<CustomIDAttribute>()?.ID
        ?? throw new InvalidOperationException($"Missing a stable ID for {type.FullName}.");

    internal static FrozenDictionary<string, Type> Relics { get; } =
        RewardCatalog.Relics.ToFrozenDictionary(Key, StringComparer.Ordinal);

    internal static Type RelicPoolFor(Type model) => typeof(SakiReward).IsAssignableFrom(model)
        ? typeof(HBRGOSaki31ORelicPool) : typeof(HBRGOSakiRelicPool);

    private static readonly Type[] Choices = [typeof(BowChoice), typeof(DualChoice)];
    private static readonly Type[] Potions = [typeof(DpPotionHbrgoSaki), typeof(FragilePotionHbrgoSaki)];
    private static readonly FrozenSet<string> ChoiceIds = Choices.Select(Key).ToFrozenSet(StringComparer.Ordinal);
    internal static bool IsChoice(string id) => ChoiceIds.Contains(id);

    // Validation is independent of the host database, whose entries do not exist until after startup.
    internal static void Validate()
    {
        var start = Roster.ThirtyOneO;
        var cards = ThirtyOneOBinding.Models;
        if (Key(typeof(Hero31O)) != start.Id || start.Cards.Any(id => !cards.ContainsKey(id)) ||
            start.Relics.Any(id => !Relics.ContainsKey(id)))
            throw new InvalidOperationException("31O starting models disagree with the roster.");
        if (Order.Length != Deck.Definitions.Count || Order.Distinct().Count() != Order.Length ||
            Order.Any(id => !cards.ContainsKey(Deck.Definitions[id].Key)) ||
            ChoiceIds.Count != Choices.Length || ChoiceIds.Overlaps(cards.Keys))
            throw new InvalidOperationException("Incomplete 31O card registration.");
    }

    public static void Initialize() => _ = Installed.Value;

    private static bool Install()
    {
        Validate();
        // The mod loader mounts the PCK separately. Register its C# scene types
        // before another mod can preload character or combat scenes.
        var assembly = typeof(Registration).Assembly;
        RitsuLibFramework.EnsureGodotScriptsRegistered(assembly, null);
        // BaseLib discovers the CustomCharacterModel. Registering a second copy would duplicate the hero.
        var registry = RitsuLibFramework.GetContentRegistry(ModName);
        var pool = typeof(HBRGOSaki31OCardPool);
        foreach (var card in Order)
        {
            string id = Deck.Definitions[card].Key;
            registry.RegisterCard(pool, ThirtyOneOBinding.Models[id], ModelPublicEntryOptions.FromFullPublicEntry(id));
        }
        ModHelper.AddModelToPool(typeof(HBRGOSaki30ACardPool), typeof(StrikeHbrgoSaki));
        ModHelper.AddModelToPool(typeof(HBRGOSaki30ACardPool), typeof(DefendHbrgoSaki));
        foreach (var choice in Choices)
            registry.RegisterCard(typeof(HBRGOSakiCardPool), choice, ModelPublicEntryOptions.FromFullPublicEntry(Key(choice)));
        foreach (var card in RewardCatalog.Cards)
        {
            var kind = card == typeof(AmnesiaHbrgoSaki) ? typeof(CurseCardPool) : typeof(HBRGOSakiCardPool);
            registry.RegisterCard(kind, card, ModelPublicEntryOptions.FromFullPublicEntry(Key(card)));
        }
        // Preserve Workshop order within each pool, including the shared starters.
        foreach (var relic in RewardCatalog.Relics)
            registry.RegisterRelic(RelicPoolFor(relic), relic, ModelPublicEntryOptions.FromFullPublicEntry(Key(relic)));
        foreach (var potion in Potions)
            registry.RegisterPotion(typeof(HBRGOSakiPotionPool), potion, ModelPublicEntryOptions.FromFullPublicEntry(Key(potion)));
        registry.RegisterPower<FragilePower>();
        registry.RegisterPower<AmnesiaDrawReductionPower>();
        registry.RegisterPower<ShieldLockPower>();
        ThirtyAContent.Register();
        HotaruContent.Register();
        GardenContent.Register();
        SharedContent.Register();
        WorldContent.Register();
        WorldStatus.Register();
        StoryContent.Register();
        ChapterContent.Register();
        EquipmentContent.Register();
        CombatBadges.Register();
        BattleControls.Register();
        ManualActions.Register();
        RunSurvey.Register();
        HextechLoader.Initialize();
        new Harmony(ModName).PatchAll(assembly);
        CursorEffects.EnsureInstalled();
        return true;
    }
}
