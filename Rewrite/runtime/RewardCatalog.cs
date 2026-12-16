using System.Runtime.CompilerServices;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Relics;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

internal static class RewardCatalog
{
    internal static IReadOnlyList<Type> Relics { get; } =
    [
        typeof(Ketsu), typeof(SoulOfAnchor), typeof(DeflectorProtection), typeof(Overclock), typeof(RestorationMoment),
        typeof(GuideLittleHand), typeof(FeintLikeWind), typeof(FleetingClouds), typeof(ShieldLock),
        typeof(ElectronicSoldierManual31O),
        typeof(MetronomeThirtyOneO), typeof(MarkOfSeven), typeof(BoneChinaTeacup), typeof(SakuraSwordTassel),
        typeof(ScoreOfHaruhikage), typeof(MusicStand)
    ];

    internal static IReadOnlyList<Type> Cards { get; } = [typeof(RecallHbrgoSaki), typeof(AmnesiaHbrgoSaki)];
    private static readonly ConditionalWeakTable<CardModel, object> Copies = new();

    internal static bool HideRoll(Player? player) =>
        player != null && (player.Deck.Cards.Any(c => c is AmnesiaHbrgoSaki) ||
            player.PlayerCombatState?.AllCards.Any(c => c is AmnesiaHbrgoSaki && !c.HasBeenRemovedFromState) == true);

    internal static bool IsCopy(CardModel card) => card.IsDupe || Copies.TryGetValue(card, out _);
    internal static void RecordCopy(CardModel copy) => Copies.GetOrCreateValue(copy);

    internal static Situation Augment(Player owner, ThirtyOneOModel card, Situation input)
    {
        bool tassel = card.Rule.Id == Card.MagicSwordLuckySeven &&
            owner.GetRelic<SakuraSwordTassel>() is { Available: true };
        return input with
        {
            IsCopy = input.IsCopy || Copies.TryGetValue(card, out _),
            SevenMark = owner.GetRelic<MarkOfSeven>() is { Available: true },
            GuideAdvantage = owner.GetRelic<GuideLittleHand>() is { Available: true },
            AutomaticHits = RewardRules.LuckySevenHits(input.AutomaticHits, tassel)
        };
    }

    internal static async Task OnSwitch(Player player, PlayerChoiceContext context)
    {
        if (player.GetRelic<MetronomeThirtyOneO>() is { Available: true } metronome)
            await metronome.Switch(context);
        if (player.GetRelic<Ketsu>() is { IsMelted: false } upgraded)
            await upgraded.Switch();
    }

    internal static bool ClaimSwitch(Player owner, SwitchTracker tracker, ref SwitchCount ordinary)
    {
        if (!owner.Creature.IsAlive || CombatManager.Instance.IsEnding || owner.Creature.CombatState is not { } battle ||
            owner.PlayerCombatState is not { } active) return false;
        return tracker.TryClaim(active.TurnNumber, battle.CurrentSide == CombatSide.Enemy,
            DriveHost.CurrentToken(owner), ref ordinary);
    }

    internal static void Queue(Player owner, RollResult result)
    {
        GardenContent.TrackRoll(owner, result);
        if (owner.GetRelic<GuideLittleHand>() is { Available: true } guide && result.Pool.Count > 1)
            guide.Pulse();
        if (owner.GetRelic<MarkOfSeven>() is { Available: true } mark)
            mark.Reserve(result.Best.Raw);
        if (owner.GetRelic<ScoreOfHaruhikage>() is { Available: true } score)
            score.Reserve(result.Best);
    }

    internal static Task OnRoll(Player owner, PlayerChoiceContext context, RollResult result)
    {
        Queue(owner, result);
        return Settle(owner, context);
    }

    internal static async Task Settle(Player owner, PlayerChoiceContext context)
    {
        if (owner.GetRelic<MarkOfSeven>() is { Available: true } mark)
            StarterHost.RewardCharge(owner, mark.TakeCharge());
        if (owner.GetRelic<ScoreOfHaruhikage>() is { Available: true } score)
            await score.Resolve(context);
    }
}

public abstract class RewardRelic(RelicRarity grade, string icon = "relics/soul_of_anchor.png") : RelicModel
{
    public sealed override RelicRarity Rarity => grade;
    public sealed override string PackedIconPath => ImageHelper.GetImagePath(icon);
    protected sealed override string PackedIconOutlinePath => PackedIconPath;
    protected sealed override string BigIconPath => PackedIconPath;
    internal virtual bool Available => IsMutable && !IsMelted;
    protected static HoverTip Glossary(string term)
    {
        string entry = "HBR_CLASS_RELIC_" + term;
        return new(new LocString("static_hover_tips", entry + ".title"),
            new LocString("static_hover_tips", entry + ".description"));
    }
}

public abstract class SakiReward(RelicRarity grade) : RewardRelic(grade)
{
    internal override bool Available => base.Available && Owner.Character is Hero31O;
}
