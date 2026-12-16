using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

public abstract class ThirtyOneOModel : CardModel
{
    private protected ThirtyOneOModel(Card id) : this(Deck.Definitions[id]) { }

    private ThirtyOneOModel(Definition spec) : base(spec.Cost, spec.Kind switch
    {
        CardKind.Attack => CardType.Attack,
        CardKind.Skill => CardType.Skill,
        CardKind.Power => CardType.Power,
        _ => throw new ArgumentException("Unsupported card type.")
    }, Enum.Parse<CardRarity>(spec.Rarity.ToString()), Enum.Parse<TargetType>(spec.Target.ToString()),
        shouldShowInCardLibrary: spec.Rarity != Grade.Token)
    {
        Rule = spec;
    }

    public Definition Rule { get; }
    protected override bool HasEnergyCostX => Rule.CostsX;
    public override int MaxUpgradeLevel => Rule.CanUpgrade ? 1 : 0;
    public override bool CanBeGeneratedInCombat => Rule.Id != Card.Anoko && base.CanBeGeneratedInCombat;
    public override bool GainsBlock => Rule.Id is Card.Defend or Card.Counterpoint or Card.Desuwa
        or Card.Diminuendo or Card.GuardStance or Card.SightReading or Card.WholeNote
        or Card.Fragile or Card.Fudou or Card.Teleport;

    protected override HashSet<CardTag> CanonicalTags => Rule.Id switch
    {
        Card.Strike => [CardTag.Strike],
        Card.Defend => [CardTag.Defend],
        _ => []
    };

    public override IEnumerable<CardKeyword> CanonicalKeywords
    {
        get
        {
            if (Rule.Exhausts) yield return CardKeyword.Exhaust;
            if (Rule.Retained(false)) yield return CardKeyword.Retain;
            if (Rule.Innate(false)) yield return CardKeyword.Innate;
        }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars => CardDisplay.Vars(Rule);

    protected override void OnUpgrade()
    {
        if (Rule.Cost != Rule.UpgradedCost) EnergyCost.UpgradeBy(Rule.UpgradedCost - Rule.Cost);
        if (!Rule.Retained(false) && Rule.Retained(true)) AddKeyword(CardKeyword.Retain);
        if (!Rule.Innate(false) && Rule.Innate(true)) AddKeyword(CardKeyword.Innate);
        CardDisplay.Upgrade(Rule, DynamicVars);
    }

    public override string PortraitPath
    {
        get
        {
            var current = Rule.Id == Card.Strike ? ThirtyOneOBinding.Resolve(this) : null;
            return CardDisplay.Portrait(Rule, current?.Host.Read(this).Stance.Current ?? Form.Normal);
        }
    }
    public override string BetaPortraitPath => PortraitPath;
    public override IEnumerable<string> AllPortraitPaths => Rule.Id == Card.Strike
        ? Enum.GetValues<Form>().Select(form => CardDisplay.Portrait(Rule, form))
        : [PortraitPath];

    // The host already checks the final price, including stars. Check only
    // card-specific requirements here so even a fully discounted play works.
    private bool MeetsRequirements(bool automatic)
    {
        if (Rule.Id is Card.Strike or Card.Defend && ThirtyABridge.IsActive(this)) return true;
        if (ThirtyOneOBinding.Resolve(this) is not { } binding) return false;
        var state = binding.Host.Read(this) with { AutoPlay = automatic };
        return Play.CanPlay(Rule.Id, binding.Session.Capture(this, null, state));
    }

    protected override bool IsPlayable => !Rule.Finisher && MeetsRequirements(false);

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType) =>
        card != this || MeetsRequirements(autoPlayType != AutoPlayType.None);

    // Work from the incoming price, which already includes local and ordinary
    // global modifiers. Re-querying EnergyCost here would recurse.
    public override bool TryModifyEnergyCostInCombatLate(CardModel card, decimal amount, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (card != this || amount <= 0 || Rule.CostsX || ThirtyOneOBinding.Resolve(this) is not { } binding)
            return false;
        modifiedAmount = Play.AdjustCost(Rule.Id, amount, binding.Host.Read(this));
        return modifiedAmount != amount;
    }

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Rule.Id is Card.Strike or Card.Defend && ThirtyABridge.IsActive(this))
            return ThirtyABridge.Play(choiceContext, cardPlay);
        var binding = ThirtyOneOBinding.Resolve(this)
            ?? throw new InvalidOperationException("No active 31O encounter is bound to this player.");
        return binding.Execute(this, choiceContext, cardPlay);
    }
}
