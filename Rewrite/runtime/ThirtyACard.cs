using BaseLib.Utils.Attributes;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public abstract class PhantomCard : CardModel
{
    private protected PhantomCard(Song id) : this(Songs.ById[id]) { }
    private PhantomCard(Score song) : base(song.Cost,
        song.Kind switch { Group.Attack or Group.AreaAttack => CardType.Attack, Group.Power => CardType.Power,
            _ => CardType.Skill }, Enum.Parse<CardRarity>(song.Grade.ToString()),
        song.Id == Song.BindingRedemption ? PhantomAim.Either : song.Kind switch
        {
            Group.Attack or Group.TargetedSkill => TargetType.AnyEnemy,
            Group.AreaAttack => TargetType.AllEnemies,
            _ => TargetType.Self
        }) => Sheet = song;

    public Score Sheet { get; }
    public override string PortraitPath => ImageHelper.GetImagePath("packed/card_portraits/hbrgo_saki/" +
        Presentation.Portraits.Face(Sheet));
    public override string BetaPortraitPath => PortraitPath;
    protected override bool HasEnergyCostX => Sheet.Has(Trait.CostsX);
    // Mercy grants block by consuming DP but has no printed block flag.
    public override bool GainsBlock => Sheet.Id == Song.PuttingOnAirs ||
        Sheet.Id != Song.MercyAndCompassion && Sheet.Value("Block", IsUpgraded) > 0;
    private PhantomBattle? Battle => IsMutable && Owner != null ? ThirtyABridge.Battle(Owner) : null;
    protected override bool IsPlayable => Battle?.View.Allows(Sheet, IsUpgraded) == true;
    public override IEnumerable<CardKeyword> CanonicalKeywords
    {
        get
        {
            if (Sheet.Has(Trait.Keep)) yield return CardKeyword.Retain;
            if (Sheet.Has(Trait.Exhaust)) yield return CardKeyword.Exhaust;
        }
    }

    private sealed class BattleNumber(string name, decimal value) : DynamicVar(name, value)
    {
        public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
        {
            PreviewValue = card is PhantomCard { Battle: { } live } model
                ? Name == "RemainingActions" ? Math.Max(0, BaseValue - live.View.Actions)
                    : live.View.Damage(model.Sheet, card.IsUpgraded)
                : BaseValue;
        }
    }

    private IEnumerable<Stat> Values()
    {
        foreach (var item in Sheet.Stats)
        {
            yield return item;
            if (item.Key == "RequiredActions") yield return item with { Key = "RemainingActions" };
            if (item.Key == "CalculationBase") yield return item with { Key = "CalculatedDamage" };
        }
        if (Sheet.Id == Song.SacrificialAttack) yield return new("CalculatedDamage", 0);
    }

    protected override IEnumerable<DynamicVar> CanonicalVars => Values().Select<Stat, DynamicVar>(v => v.Key switch
    {
        "Block" => new BlockVar(v.Normal, ValueProp.Move),
        "Damage" or "ExtraDamage" => new DamageVar(v.Key, v.Normal, ValueProp.Move),
        "Energy" => new EnergyVar(v.Normal),
        "Cards" => new CardsVar(v.Normal),
        "CalculatedDamage" or "RemainingActions" => new BattleNumber(v.Key, v.Normal),
        _ => new IntVar(v.Key, v.Normal)
    });

    protected override void AddExtraArgsToDescription(LocString description)
    {
        base.AddExtraArgsToDescription(description);
        description.Add("FaceHits1", 1);
        description.Add("FaceHits2", 2);
        description.Add("energyPrefix", "hbrgosaki30a");
        description.Add("DefenseDownDuration", 1);
        description.Add("FragileDuration", 1);
        foreach (var v in Values())
        {
            var value = DynamicVars[v.Key].PreviewValue;
            if (v.Key == "FragilePower") description.Add("FragilePowerPercent", FragilePower.Strength((int)value));
            if (v.Key is "VulnerablePower" or "WeakPower") description.Add(v.Key + "Layers", (int)value);
            if (v.Key is "Recovery" or "HpLoss" or "DpLoss" or "UnbrokenRemnantPower")
                description.Add("Resource" + v.Key, (int)value);
            description.Add(v.Key + "Display", (int)value);
            description.Add(v.Key + "SkillDetail", "");
        }
    }

    protected override void OnUpgrade()
    {
        if (Sheet.UpgradedCost != Sheet.Cost) EnergyCost.UpgradeBy(Sheet.UpgradedCost - Sheet.Cost);
        if (Sheet.Has(Trait.KeepPlus)) AddKeyword(CardKeyword.Retain);
        if (Sheet.Has(Trait.ExhaustPlus)) AddKeyword(CardKeyword.Exhaust);
        if (Sheet.Has(Trait.InnatePlus)) AddKeyword(CardKeyword.Innate);
        foreach (var v in Values())
            if (v.Improved is int plus && plus != v.Normal) DynamicVars[v.Key].UpgradeValueBy(plus - v.Normal);
    }

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        ThirtyABridge.Play(choiceContext, cardPlay);
}

public abstract class PhantomOption(bool knowledge = false) : CardModel(knowledge ? -1 : 0, CardType.Skill,
    knowledge ? CardRarity.Token : CardRarity.Basic, TargetType.Self, shouldShowInCardLibrary: !knowledge)
{
    public override string PortraitPath => "res://images/packed/card_portraits/hbrgo_saki/phantom_white.tres";
    public override string BetaPortraitPath => PortraitPath;
    public override bool CanBeGeneratedInCombat => false;
    public override bool CanBeGeneratedByModifiers => false;
    protected override bool IsPlayable => false;
    public override string Title => Heading ?? base.Title;
    internal string? Heading { get; set; }
    internal string Summary { get; set; } = "";
    protected override void AddExtraArgsToDescription(LocString description) => description.Add("CardDescription", Summary);
}

[CustomID("PHANTOM_CHOICE_HBRGO_SAKI")]
public sealed class PhantomChoiceHbrgoSaki : PhantomOption
{
    internal PhantomEntry? Entry { get; set; }
}

[CustomID("PHANTOM_FUSION_EFFECT_CHOICE_HBRGO_SAKI")]
public sealed class PhantomFusionEffectChoiceHbrgoSaki : PhantomOption
{
    internal int Effect { get; set; }
}

[CustomID("PHANTOM_KNOWLEDGE_CHOICE_HBRGO_SAKI")]
public sealed class PhantomKnowledgeChoiceHbrgoSaki() : PhantomOption(knowledge: true)
{
    public override int MaxUpgradeLevel => 0;
    internal int Serial { get; set; }
}
