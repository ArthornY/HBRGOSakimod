using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Relics;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

[CustomID("METRONOME_THIRTY_ONE_O")]
public sealed class MetronomeThirtyOneO() : SakiReward(RelicRarity.Common)
{
    private SwitchTracker tracker = new();
    [SavedProperty] public int LastOrdinaryTurn { get; private set; } = -1;
    [SavedProperty] public int OrdinaryTurnSides { get; private set; }
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [Glossary("MODE_SWITCH")];

    public override Task BeforeCombatStart()
    {
        tracker = new();
        (LastOrdinaryTurn, OrdinaryTurnSides) = (-1, 0);
        return Task.CompletedTask;
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        tracker = new();
    }

    internal async Task Switch(PlayerChoiceContext choices)
    {
        var ordinary = new SwitchCount(LastOrdinaryTurn, OrdinaryTurnSides);
        if (!RewardCatalog.ClaimSwitch(Owner, tracker, ref ordinary)) return;
        (LastOrdinaryTurn, OrdinaryTurnSides) = ordinary;
        Flash();
        await CardPileCmd.Draw(choices, Owner);
    }
}

[CustomID("MARK_OF_SEVEN")]
public sealed class MarkOfSeven() : SakiReward(RelicRarity.Uncommon)
{
    [SavedProperty] public int PendingCharge { get; private set; }
    public override Task BeforeCombatStart()
    {
        PendingCharge = 0;
        return Task.CompletedTask;
    }

    internal void Reserve(int raw) => PendingCharge = Math.Min(999_999_999,
        RewardRules.AddCharge(PendingCharge, RewardRules.SevenCharge(true, raw)));

    internal int TakeCharge()
    {
        int charge = PendingCharge;
        if (charge <= 0) return 0;
        PendingCharge = 0;
        Flash();
        return charge;
    }
}

[CustomID("BONE_CHINA_TEACUP")]
public sealed class BoneChinaTeacup() : SakiReward(RelicRarity.Uncommon)
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [Glossary("SIX_SENSE_POINTS")];
    public override Task AfterRestSiteHeal(Player player, bool isMimicked)
    {
        if (Available && !isMimicked && player == Owner)
        {
            Flash();
            if (player.Relics.OfType<ElectronicSoldierManual31O>().FirstOrDefault() is { } manual)
                manual.Senses = manual.Senses.Grant(1);
            if (player.GetRelic<DeflectorProtection>() is { } shield)
            {
                var state = shield.Resources;
                shield.Recover(RewardRules.TeacupRecovery(state.MaxDp, state.Dp));
            }
        }
        return Task.CompletedTask;
    }
}

[CustomID("SAKURA_SWORD_TASSEL")]
public sealed class SakuraSwordTassel() : SakiReward(RelicRarity.Rare)
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<MagicSwordLuckySevenHbrgoSaki>()];
}

[CustomID("SCORE_OF_HARUHIKAGE")]
public sealed class ScoreOfHaruhikage() : SakiReward(RelicRarity.Rare)
{
    [SavedProperty] public bool TriggeredThisCombat { get; private set; }
    [SavedProperty] public bool RewardPending { get; private set; }
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [Glossary("CRITICAL_SUCCESS")];

    public override Task BeforeCombatStart()
    {
        TriggeredThisCombat = RewardPending = false;
        return Task.CompletedTask;
    }

    internal void Reserve(Die best)
    {
        if (RewardRules.FirstCritical(TriggeredThisCombat, best))
            TriggeredThisCombat = RewardPending = true;
    }

    internal async Task Resolve(PlayerChoiceContext choices)
    {
        if (!RewardPending || !Owner.Creature.IsAlive) return;
        RewardPending = false;
        Flash();
        await PlayerCmd.GainEnergy(2, Owner);
        await CardPileCmd.Draw(choices, 2, Owner);
    }
}

[CustomID("MUSIC_STAND")]
public sealed class MusicStand() : SakiReward(RelicRarity.Shop)
{
    [SavedProperty] public bool OfferedThisCombat { get; private set; }
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [Glossary("FORM_CARD")];

    public override Task BeforeCombatStart()
    {
        OfferedThisCombat = false;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choices, Player player)
    {
        if (player != Owner || !Available || player.PlayerCombatState is not { } combat ||
            !RewardRules.OfferMusicStand(combat.TurnNumber, DriveHost.CurrentToken(player) != null, OfferedThisCombat))
            return;
        OfferedThisCombat = true;
        var pile = combat.DrawPile;
        bool Eligible(CardModel model) => model is ThirtyOneOModel { Rule.UsesForm: true } &&
            model.Owner == player && model.Pile == pile;
        if (!pile.Cards.Any(Eligible)) return;
        var prefs = new CardSelectorPrefs(new LocString("relics", Id.Entry + ".selectionPrompt"), 1);
        var selection = await CardSelectCmd.FromCombatPile(choices, pile, player, prefs, Eligible);
        if (player.PlayerCombatState != combat || selection.FirstOrDefault() is not { } chosen || !Eligible(chosen)) return;
        Flash();
        await CardPileCmd.Add(chosen, PileType.Hand);
    }
}
