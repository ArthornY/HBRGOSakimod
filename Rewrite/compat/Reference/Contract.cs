using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;

namespace HextechRunes;

// Metadata only. There is intentionally no executable Hextech API here.
// These numeric values and the nullable pool argument form the external ABI.
public enum HextechRarityTier { Silver, Gold, Prismatic }
public enum PlayerRuneFlags { None, AttributeConversionExclusive = 2 }
public enum PlayerRuneCharacterPool { }

public abstract class HextechRelicBase : RelicModel
{
    public sealed override RelicRarity Rarity => throw new NotSupportedException();
    public virtual bool IsAvailableForPlayer(Player player) => throw new NotSupportedException();
}

public abstract class HextechForgeBase : HextechRelicBase;

public static class HextechRunesApi
{
    public static void RegisterForge<T>(HextechRarityTier tier, string assets)
        where T : HextechForgeBase => throw new NotSupportedException();

    public static void RegisterPlayerRune<T>(HextechRarityTier tier, PlayerRuneFlags flags,
        PlayerRuneCharacterPool? pool, int order, string group, string assets)
        where T : HextechRelicBase => throw new NotSupportedException();
}
