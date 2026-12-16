using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Relics;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;

namespace HBRGOSakiMod.Runtime;

[CustomID("FLEETING_CLOUDS")]
public sealed class FleetingClouds() : RewardRelic(RelicRarity.Ancient, "relics/fleeting_clouds.png")
{
    public override bool HasUponPickupEffect => true;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [.. HoverTipFactory.FromCardWithCardHoverTips<RecallHbrgoSaki>(),
         .. HoverTipFactory.FromCardWithCardHoverTips<AmnesiaHbrgoSaki>()];

    public override async Task AfterObtained()
    {
        var run = Owner.RunState;
        CardModel[] cards = [run.CreateCard<RecallHbrgoSaki>(Owner), run.CreateCard<AmnesiaHbrgoSaki>(Owner)];
        var added = await CardPileCmd.Add(cards, PileType.Deck);
        CardCmd.PreviewCardPileAdd(added, 2);
    }
}

[HarmonyPatch(typeof(Neow), "GenerateInitialOptions")]
internal static class RewardCloudsOption
{
    private static readonly Action<AncientEventModel> Finish =
        AccessTools.Method(typeof(AncientEventModel), "Done").CreateDelegate<Action<AncientEventModel>>();

    private static void Postfix(Neow __instance, ref IReadOnlyList<EventOption> __result)
    {
        var player = __instance.Owner;
        if (player?.Character is not Hero31O ||
            !RewardRules.CanOfferClouds(player.RunState.Modifiers.Count, __result.Count, () => __instance.Rng.NextFloat()))
            return;
        var gift = (FleetingClouds)ModelDb.Relic<FleetingClouds>().ToMutable();
        gift.Owner = player;
        var options = __result.ToArray();
        string label = "NEOW.pages.INITIAL.options." + gift.Id.Entry;
        options[^1] = EventOption.FromRelic(gift, __instance, async () =>
        {
            await RelicCmd.Obtain(gift, player);
            Finish(__instance);
        }, label);
        __result = options;
    }
}

[CustomID("RECALL_HBRGO_SAKI")]
public sealed class RecallHbrgoSaki() : CardModel(1, CardType.Skill, CardRarity.Rare, TargetType.Self)
{
    public override string PortraitPath => ImageHelper.GetImagePath("packed/card_portraits/hbrgo_saki/recall_hbrgo_saki.png");
    public override string BetaPortraitPath => PortraitPath;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);

    protected override async Task OnPlay(PlayerChoiceContext choices, CardPlay play)
    {
        if (Owner.Creature.CombatState is not { } board) return;
        var played = CombatManager.Instance.History.CardPlaysFinished
            .Select(entry => entry.CardPlay)
            .Where(p => p.IsFirstInSeries && p.Card is not RecallHbrgoSaki && p.Card.Owner == Owner)
            .Select(p => p.Card);
        var sources = RewardRules.RecallChoices(played, c => (c.Id, c.Enchantment?.Id));
        if (sources.Length == 0) return;

        // Temporary choices must leave combat state on cancellation, including exceptions.
        List<CardModel> previews = [];
        CardModel? kept = null;
        try
        {
            foreach (var source in sources)
            {
                var preview = CardModel.FromSerializable(source.ToSerializable());
                board.AddCard(preview, Owner);
                previews.Add(preview);
                RewardCatalog.RecordCopy(preview);
                preview.AfterCreated();
            }
            var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
            var selected = (await CardSelectCmd.FromSimpleGrid(choices, previews, Owner, prefs)).FirstOrDefault();
            if (selected == null || !previews.Contains(selected) || Owner.Creature.CombatState != board) return;
            await CardPileCmd.AddGeneratedCardToCombat(selected, PileType.Hand, Owner);
            kept = selected;
        }
        finally
        {
            foreach (var preview in previews)
                if (preview != kept && !preview.HasBeenRemovedFromState && preview.Pile == null)
                    preview.RemoveFromState();
        }
    }
}

[CustomID("AMNESIA_HBRGO_SAKI")]
public sealed class AmnesiaHbrgoSaki() : CardModel(-1, CardType.Curse, CardRarity.Curse, TargetType.None)
{
    public override int MaxUpgradeLevel => 0;
    public override string PortraitPath => ImageHelper.GetImagePath("packed/card_portraits/hbrgo_saki/amnesia_hbrgo_saki.png");
    public override string BetaPortraitPath => PortraitPath;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<AmnesiaDrawReductionPower>(1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<AmnesiaDrawReductionPower>()];

    public override async Task AfterCardDrawn(PlayerChoiceContext choices, CardModel card, bool fromHandDraw)
    {
        if (card != this) return;
        await Cmd.Wait(.25f);
        var creature = Owner.Creature;
        await PowerCmd.Apply<AmnesiaDrawReductionPower>(choices, creature,
            DynamicVars[nameof(AmnesiaDrawReductionPower)].BaseValue, creature, this);
    }
}

[CustomID("AMNESIA_DRAW_REDUCTION_POWER")]
public sealed class AmnesiaDrawReductionPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.None;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/amnesia_draw_reduction_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    public override decimal ModifyHandDraw(Player player, decimal count) => Owner.Player != player
        ? count : RewardRules.ReduceDraw(count, AmountOnTurnStart);

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        int spent = Math.Min(Amount, AmountOnTurnStart);
        if (spent <= 0 || !participants.Contains(Owner)) return Task.CompletedTask;
        Flash();
        return PowerCmd.ModifyAmount(new ThrowingPlayerChoiceContext(), this, -spent, null, null);
    }
}
