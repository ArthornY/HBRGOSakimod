using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Runs;

/// <summary>One physical instance. Identical cards can grow and return to hand independently.</summary>
public sealed class BattleCard(Card id, bool upgraded = false)
{
    public Card Id { get; } = id;
    public Definition Definition => Deck.Definitions[Id];
    public bool Upgraded { get; private set; } = upgraded && Deck.Definitions[id].CanUpgrade;
    public bool IsCopy { get; private init; }
    public int? CopiedX { get; private init; }
    public int Growth { get; internal set; }
    public int DualGrowth { get; internal set; }
    public int BowGrowth { get; internal set; }
    public bool ReturnedThisTurn { get; internal set; }

    internal void Upgrade() => Upgraded = Definition.CanUpgrade;

    internal BattleCard Copy(int? energy) => new(Id, Upgraded)
    {
        IsCopy = true,
        CopiedX = Definition.CostsX ? energy : null,
        Growth = Growth,
        DualGrowth = DualGrowth,
        BowGrowth = BowGrowth
    };

    public Situation Bind(Situation state) => state with
    {
        ReturnedThisTurn = ReturnedThisTurn,
        Growth = Growth,
        DualGrowth = DualGrowth,
        BowGrowth = BowGrowth,
        IsCopy = IsCopy,
        CopiedX = CopiedX,
        AutoPlay = state.AutoPlay || IsCopy || Definition.Finisher
    };
}

/// <summary>31O battle piles. DrawPile[0] is the next draw. Supply a shuffle stream with an
/// exclusive upper bound, separate from the combat D100 stream. Construction leaves the hand empty.</summary>
public sealed class DeckCycle
{
    private readonly Func<int, int> next;
    private readonly List<BattleCard> hand = [], draw = [], discard = [], exhaust = [];
    private readonly HashSet<BattleCard> copies = [];

    public int DeckSize { get; private set; }
    public int HandLimit { get; }
    public IReadOnlyList<BattleCard> Hand { get; }
    public IReadOnlyList<BattleCard> DrawPile { get; }
    public IReadOnlyList<BattleCard> Discard { get; }
    public IReadOnlyList<BattleCard> Exhaust { get; }
    public BattleCard Finisher { get; }

    public static DeckCycle Starter(Func<int, int> next, int handLimit = 10) =>
        new(Roster.ThirtyOneO.Cards.Select(key => new BattleCard(Deck.ByKey[key].Id)), next, handLimit);

    public DeckCycle(IEnumerable<BattleCard> cards, Func<int, int> next, int handLimit = 10)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(handLimit);
        this.next = next;
        HandLimit = handLimit;
        Hand = hand.AsReadOnly();
        DrawPile = draw.AsReadOnly();
        Discard = discard.AsReadOnly();
        Exhaust = exhaust.AsReadOnly();

        // Never mutate the permanent deck. The opening replaces the ordinary finisher,
        // and its secondary Lucky Seven is generated separately when resolving the attack.
        BattleCard? opening = null, seven = null;
        foreach (var template in cards)
        {
            DeckSize++;
            var item = new BattleCard(template.Id, template.Upgraded);
            switch (item.Id)
            {
                case Card.MagicSwordLuckySevenOpening: opening ??= item; break;
                case Card.MagicSwordLuckySeven: seven ??= item; break;
                default: draw.Add(item); break;
            }
        }
        Finisher = opening ?? seven ?? new BattleCard(Card.MagicSwordLuckySeven);
        Shuffle(draw);
        var innate = draw.Where(c => c.Definition.Innate(c.Upgraded)).ToList();
        draw.RemoveAll(c => c.Definition.Innate(c.Upgraded));
        draw.InsertRange(0, innate);
    }

    private void Shuffle(List<BattleCard> pile)
    {
        for (int size = pile.Count; size > 1; size--)
        {
            int selected = next(size);
            if ((uint)selected >= size) throw new InvalidOperationException("Invalid shuffle index.");
            (pile[selected], pile[size - 1]) = (pile[size - 1], pile[selected]);
        }
    }

    public int Draw(int count)
    {
        int taken = 0;
        while (taken < count && hand.Count < HandLimit)
        {
            if (draw.Count == 0)
            {
                if (discard.Count == 0) break;
                Shuffle(discard);
                draw.AddRange(discard);
                discard.Clear();
            }
            hand.Add(draw[0]);
            draw.RemoveAt(0);
            taken++;
        }
        return taken;
    }

    public BattleCard? DrawForm()
    {
        // Targeted searches never trigger a shuffle or draw a fallback card.
        if (hand.Count >= HandLimit) return null;
        int index = draw.FindIndex(card => card.Definition.UsesForm);
        if (index < 0) return null;
        var card = draw[index];
        draw.RemoveAt(index);
        hand.Add(card);
        return card;
    }

    private IEnumerable<BattleCard> CardsInPiles() => hand.Concat(draw).Concat(discard).Concat(exhaust);

    public void AddFeint()
    {
        if (CardsInPiles().Any(c => c.Id == Card.Feint)) return;
        var destination = hand.Count < HandLimit ? hand : discard;
        destination.Add(new(Card.Feint));
    }

    public void RemoveFeint()
    {
        hand.RemoveAll(c => c.Id == Card.Feint);
        draw.RemoveAll(c => c.Id == Card.Feint);
        discard.RemoveAll(c => c.Id == Card.Feint);
        exhaust.RemoveAll(c => c.Id == Card.Feint);
        copies.RemoveWhere(c => c.Id == Card.Feint);
    }

    public BattleCard CreateCopy(BattleCard card, int? copiedX = null)
    {
        if (card.Definition.Finisher || copiedX < 0) throw new ArgumentException("Invalid copy request.");
        var copy = card.Copy(copiedX);
        copies.Add(copy);
        return copy;
    }

    /// <summary>Consume a confirmed play. Only pile effects are processed here.
    /// Supply the bow attack's break result before resolving its conditional draw.</summary>
    public void Resolve(BattleCard card, PlayPlan plan, RollBonus bonus, bool brokeDp = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        bool taken = card.IsCopy ? copies.Remove(card) : hand.Remove(card);
        if (!taken) throw new InvalidOperationException("Card is not available for this play.");

        bool returnToHand = false;
        foreach (var effect in plan.Effects)
        {
            switch (effect)
            {
                case AddMeditation add:
                    draw.Add(new(Card.Meditation, add.Upgraded));
                    break;
                case ActionEffect action:
                    switch (action.Kind)
                    {
                        case ActionKind.Draw: Draw(bonus.AmplifyCount(action.Amount)); break;
                        case ActionKind.DrawForm: DrawForm(); break;
                        case ActionKind.DrawIfDpBreak: Draw(bonus.AmplifyCount(brokeDp ? 2 : 1)); break;
                        case ActionKind.EnterMagicSword: AddFeint(); break;
                        case ActionKind.Escape: RemoveFeint(); break;
                        case ActionKind.GrowCard: card.Growth += action.Amount; break;
                        case ActionKind.UpgradeDeck:
                            foreach (var other in CardsInPiles()) other.Upgrade();
                            break;
                        case ActionKind.ReturnToHand:
                            returnToHand = !card.ReturnedThisTurn;
                            card.ReturnedThisTurn = true;
                            break;
                    }
                    break;
            }
        }

        if (card.Definition.Kind == CardKind.Power) Draw(bonus.Draw);
        if (card.IsCopy || card.Definition.Kind == CardKind.Power) return;
        if (card.Definition.Exhausts) exhaust.Add(card);
        else if (returnToHand && hand.Count < HandLimit) hand.Add(card);
        else discard.Add(card);
    }

    public void EndTurn(Form current)
    {
        foreach (var card in CardsInPiles()) card.ReturnedThisTurn = false;
        foreach (var card in hand)
        {
            if (card.Id == Card.Ritardando)
            {
                if (current == Form.Dual) card.DualGrowth += 2;
                if (current == Form.Bow) card.BowGrowth += 4;
            }
            if (!card.Definition.Retained(card.Upgraded)) discard.Add(card);
        }
        hand.RemoveAll(c => !c.Definition.Retained(c.Upgraded));
        copies.Clear();
    }
}
