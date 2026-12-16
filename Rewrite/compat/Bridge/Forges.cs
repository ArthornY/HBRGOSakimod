using HextechRunes;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Rooms;
using static HBRGOSakiMod.HextechCompat.HextechCompatEntry;

namespace HBRGOSakiMod.HextechCompat;

public abstract class SquadForge : HextechForgeBase
{
    protected int Copies => StackCount > 0 ? StackCount : 1;
    public sealed override bool IsAvailableForPlayer(Player player) => player != null && Effects.Is31OPlayer(player);
}

public sealed class SwordheartForge : SquadForge
{
    public int SwordheartMaximumBonus => Copies * 2;
}

public sealed class ChargeForge : SquadForge
{
    private const string Units = "ChargePower";
    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar(Units, 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [Effects.GetChargeHoverTip()];

    public override Task AfterEnergyResetLate(Player player)
    {
        if (Owner != player || player?.Creature.IsAlive != true) return Task.CompletedTask;
        var quantity = Copies * DynamicVars[Units].BaseValue;
        Flash();
        return Effects.ApplyCharge(player, quantity);
    }
}

public sealed class DpForge : SquadForge
{
    private const string Units = "MaxDp";
    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar(Units, 2)];

    public override Task AfterCombatEnd(CombatRoom room)
    {
        if (Owner is { } recipient && Effects.GainMaxDp(recipient, Copies * DynamicVars[Units].IntValue)) Flash();
        return Task.CompletedTask;
    }
}

public sealed class SixSenseForge : SquadForge
{
    public override bool HasUponPickupEffect => true;
    public override Task AfterObtained()
    {
        if (Owner is not { } hero || !Effects.CanOfferSixSenseReward(hero)) return Task.CompletedTask;
        Flash();
        return Effects.OfferSixSenseReward(hero);
    }
}
