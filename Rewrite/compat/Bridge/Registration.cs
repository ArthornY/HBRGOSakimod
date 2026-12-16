using System.Reflection;
using HextechRunes;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using static HextechRunes.HextechRarityTier;

namespace HBRGOSakiMod.HextechCompat;

// Bind once, before registering any models. Calls during combat remain
// strongly typed and do not need reflection or a reference to the main DLL.
internal sealed class MainModBridge(Type effects)
{
    private static T Bind<T>(Type source, string name) where T : Delegate
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        var method = source.GetMethod(name, flags) ?? throw new MissingMethodException(source.FullName, name);
        return method.CreateDelegate<T>();
    }

    internal readonly Func<Player, bool> Is31OPlayer = Bind<Func<Player, bool>>(effects, nameof(Is31OPlayer));
    internal readonly Func<IHoverTip> GetChargeHoverTip = Bind<Func<IHoverTip>>(effects, nameof(GetChargeHoverTip));
    internal readonly Func<Player, decimal, Task> ApplyCharge = Bind<Func<Player, decimal, Task>>(effects, nameof(ApplyCharge));
    internal readonly Func<Player, int, bool> GainMaxDp = Bind<Func<Player, int, bool>>(effects, nameof(GainMaxDp));
    internal readonly Func<Player, bool> CanOfferSixSenseReward = Bind<Func<Player, bool>>(effects, nameof(CanOfferSixSenseReward));
    internal readonly Func<Player, Task> OfferSixSenseReward = Bind<Func<Player, Task>>(effects, nameof(OfferSixSenseReward));
    internal readonly Func<Player, bool> HasBowMode = Bind<Func<Player, bool>>(effects, nameof(HasBowMode));
    internal readonly Func<CardModel, bool> IsBowFormCard = Bind<Func<CardModel, bool>>(effects, nameof(IsBowFormCard));
    internal readonly Func<Player, Task> TransformChihayaToAnoko = Bind<Func<Player, Task>>(effects, nameof(TransformChihayaToAnoko));
    internal readonly Func<Player, Task> TransformCurseAndStatusCardsToEternalYo =
        Bind<Func<Player, Task>>(effects, nameof(TransformCurseAndStatusCardsToEternalYo));
    internal readonly Func<Player, CardModel> CreateEternalYo = Bind<Func<Player, CardModel>>(effects, nameof(CreateEternalYo));
    internal readonly Func<Player, Task> SwapMaxHpAndDp = Bind<Func<Player, Task>>(effects, nameof(SwapMaxHpAndDp));
}

public static class HextechCompatEntry
{
    private const string Assets = "HBRGOSakiMod";
    private static readonly HashSet<Type> Registered = [];
    internal static MainModBridge Effects { get; private set; } = null!;

    private static void Forge<T>(HextechRarityTier tier) where T : HextechForgeBase
    {
        if (Registered.Contains(typeof(T))) return;
        HextechRunesApi.RegisterForge<T>(tier, Assets);
        Registered.Add(typeof(T));
    }

    private static void Rune<T>(string category = "COMPREHENSIVE", HextechRarityTier tier = Prismatic,
        PlayerRuneFlags flags = PlayerRuneFlags.None) where T : HextechRelicBase
    {
        if (Registered.Contains(typeof(T))) return;
        HextechRunesApi.RegisterPlayerRune<T>(tier, flags, null, 0, category, Assets);
        Registered.Add(typeof(T));
    }

    public static void RegisterAll(Type effects)
    {
        lock (Registered)
        {
            Effects ??= new MainModBridge(effects);
            Forge<SwordheartForge>(Prismatic);
            Forge<ChargeForge>(Prismatic);
            Forge<DpForge>(Gold);
            Forge<SixSenseForge>(Silver);
            Rune<DoubleSwordsDoubleRune>("OUTPUT");
            Rune<ChangingSkyAspectRune>();
            Rune<AnokoRune>();
            Rune<SuperTropicalHellRune>();
            Rune<ActuallyCancerRune>("SURVIVAL", Silver, PlayerRuneFlags.AttributeConversionExclusive);
        }
    }
}
