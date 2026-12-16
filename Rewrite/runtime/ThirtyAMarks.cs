using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib;

namespace HBRGOSakiMod.Runtime;

public abstract class PhantomEffect(Song song) : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/atlases/power_atlas.sprites/phantom_power.tres";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override LocString Description
    {
        get
        {
            var text = base.Description;
            var battle = IsMutable && Owner?.Player is { } player ? ThirtyABridge.Battle(player) : null;
            if (song == Song.UnbrokenRemnant)
            {
                text.Add("ResourceAmount", IsMutable ? Amount : 10);
                text.Add("StrengthGain", battle?.BreakStrength ?? 2);
            }
            if (song == Song.LingeringOn) text.Add("InheritedDamageBonus", battle?.InheritedBonus ?? 0);
            return text;
        }
    }

    internal static void Register()
    {
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        registry.RegisterPower<ProofThroughPainPower>();
        registry.RegisterPower<MemoryRefluxPower>();
        registry.RegisterPower<RefuseToLeavePower>();
        registry.RegisterPower<SilentOfferingPower>();
        registry.RegisterPower<AwaitingReturnPower>();
        registry.RegisterPower<InMyNamePower>();
        registry.RegisterPower<UnbrokenRemnantPower>();
        registry.RegisterPower<EnduringAfterimagePower>();
        registry.RegisterPower<DevourRemainingLifePower>();
        registry.RegisterPower<PainResonancePower>();
        registry.RegisterPower<LetMeBearItPower>();
        registry.RegisterPower<EndlessPhantomPower>();
        registry.RegisterPower<LingeringLifePower>();
        registry.RegisterPower<PhantomFamiliarityPower>();
        registry.RegisterPower<ImmaculateDressPower>();
        registry.RegisterPower<PainOfHellfirePower>();
        registry.RegisterPower<PhantomTemporaryLevelPower>();
        registry.RegisterPower<EcstaticCorridorPower>();
    }
}

internal sealed partial class PhantomBattle
{
    internal int BreakStrength => strengthOnBreak;
    internal decimal InheritedBonus { get; private set; }

    private Task ShowPower(PlayerChoiceContext ctx, PhantomCard card, int amount) => card.Sheet.Id switch
    {
        Song.ProofThroughPain => PowerCmd.Apply<ProofThroughPainPower>(ctx, Self, amount, Self, card),
        Song.MemoryReflux => PowerCmd.Apply<MemoryRefluxPower>(ctx, Self, amount, Self, card),
        Song.RefuseToLeave => PowerCmd.Apply<RefuseToLeavePower>(ctx, Self, amount, Self, card),
        Song.SilentOffering => PowerCmd.Apply<SilentOfferingPower>(ctx, Self, amount, Self, card),
        Song.AwaitingReturn => PowerCmd.Apply<AwaitingReturnPower>(ctx, Self, amount, Self, card),
        Song.InMyName => PowerCmd.Apply<InMyNamePower>(ctx, Self, amount, Self, card),
        Song.UnbrokenRemnant => PowerCmd.Apply<UnbrokenRemnantPower>(ctx, Self, amount, Self, card),
        Song.EnduringAfterimage => PowerCmd.Apply<EnduringAfterimagePower>(ctx, Self, amount, Self, card),
        Song.DevourRemainingLife => PowerCmd.Apply<DevourRemainingLifePower>(ctx, Self, amount, Self, card),
        Song.PainResonance => PowerCmd.Apply<PainResonancePower>(ctx, Self, amount, Self, card),
        Song.LetMeBearIt => PowerCmd.Apply<LetMeBearItPower>(ctx, Self, amount, Self, card),
        Song.NeverEnding => PowerCmd.Apply<EndlessPhantomPower>(ctx, Self, amount, Self, card),
        Song.LingeringOn => PowerCmd.Apply<LingeringLifePower>(ctx, Self, amount, Self, card),
        Song.Familiarity => PowerCmd.Apply<PhantomFamiliarityPower>(ctx, Self, amount, Self, card),
        Song.ImmaculateDress => PowerCmd.Apply<ImmaculateDressPower>(ctx, Self, amount, Self, card),
        Song.PainOfHellfire => PowerCmd.Apply<PainOfHellfirePower>(ctx, Self, amount, Self, card),
        Song.NowIsTheTimeToReign => PowerCmd.Apply<PhantomTemporaryLevelPower>(ctx, Main ?? Self, active.Level, Self, card),
        Song.EcstaticCorridor => PowerCmd.Apply<EcstaticCorridorPower>(ctx, Self, amount, Self, card),
        _ => Task.CompletedTask
    };
}

[CustomID("PROOF_THROUGH_PAIN_POWER")]
public sealed class ProofThroughPainPower() : PhantomEffect(Song.ProofThroughPain);

[CustomID("MEMORY_REFLUX_POWER")]
public sealed class MemoryRefluxPower() : PhantomEffect(Song.MemoryReflux);

[CustomID("REFUSE_TO_LEAVE_POWER")]
public sealed class RefuseToLeavePower() : PhantomEffect(Song.RefuseToLeave);

[CustomID("SILENT_OFFERING_POWER")]
public sealed class SilentOfferingPower() : PhantomEffect(Song.SilentOffering);

[CustomID("AWAITING_RETURN_POWER")]
public sealed class AwaitingReturnPower() : PhantomEffect(Song.AwaitingReturn);

[CustomID("IN_MY_NAME_POWER")]
public sealed class InMyNamePower() : PhantomEffect(Song.InMyName);

[CustomID("UNBROKEN_REMNANT_POWER")]
public sealed class UnbrokenRemnantPower() : PhantomEffect(Song.UnbrokenRemnant);

[CustomID("ENDURING_AFTERIMAGE_POWER")]
public sealed class EnduringAfterimagePower() : PhantomEffect(Song.EnduringAfterimage);

[CustomID("DEVOUR_REMAINING_LIFE_POWER")]
public sealed class DevourRemainingLifePower() : PhantomEffect(Song.DevourRemainingLife);

[CustomID("PAIN_RESONANCE_POWER")]
public sealed class PainResonancePower() : PhantomEffect(Song.PainResonance);

[CustomID("LET_ME_BEAR_IT_POWER")]
public sealed class LetMeBearItPower() : PhantomEffect(Song.LetMeBearIt);

[CustomID("ENDLESS_PHANTOM_POWER")]
public sealed class EndlessPhantomPower() : PhantomEffect(Song.NeverEnding);

[CustomID("LINGERING_LIFE_POWER")]
public sealed class LingeringLifePower() : PhantomEffect(Song.LingeringOn);

[CustomID("PHANTOM_FAMILIARITY_POWER")]
public sealed class PhantomFamiliarityPower() : PhantomEffect(Song.Familiarity);

[CustomID("IMMACULATE_DRESS_POWER")]
public sealed class ImmaculateDressPower() : PhantomEffect(Song.ImmaculateDress);

[CustomID("PAIN_OF_HELLFIRE_POWER")]
public sealed class PainOfHellfirePower() : PhantomEffect(Song.PainOfHellfire);

[CustomID("PHANTOM_TEMPORARY_LEVEL_POWER")]
public sealed class PhantomTemporaryLevelPower() : PhantomEffect(Song.NowIsTheTimeToReign);

[CustomID("ECSTATIC_CORRIDOR_POWER")]
public sealed class EcstaticCorridorPower() : PhantomEffect(Song.EcstaticCorridor);
