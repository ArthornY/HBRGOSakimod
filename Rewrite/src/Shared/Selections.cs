using HBRGOSakiMod.Cards;
using static HBRGOSakiMod.Shared.Technique;

namespace HBRGOSakiMod.Shared;

/// <summary>Rules for selecting cards, without any references to combat piles or UI.</summary>
public static class Selections
{
    public static bool ArrowOption(Technique candidate) =>
        candidate != DestinedArrow && SharedRules.Mode(candidate) == Requirement.Bow;

    public static bool ForDraw(PrintedCard card, Requirement desired) =>
        desired is Requirement.Dual or Requirement.Bow &&
        card.Pool != "Deprecated" && SharedRules.Mode(card.Id) == desired;

    public static bool ForUnfettered(PrintedCard card, Requirement desired, bool exhausts) =>
        card.Kind == "Attack" && !exhausts && ForDraw(card, desired);

    public static Requirement Opposite(Form stance, bool first, bool attack, bool copied, bool generated) =>
        !first || !attack || copied || generated ? Requirement.None : stance switch
        {
            Form.Bow => Requirement.Dual,
            Form.Dual => Requirement.Bow,
            _ => Requirement.None
        };

    public static bool Imitable(bool thisTurn, bool first, bool sameOwner, bool imitate) =>
        thisTurn && first && sameOwner && !imitate;

    public static bool ReuseTarget(bool alive, bool friendly, bool anyEnemy, bool anyAlly) =>
        alive && (friendly ? anyAlly : anyEnemy);

    public static int ReturnCount(bool upgraded, int available) => Math.Clamp(available, 0, upgraded ? 5 : 3);

    // Each addition to the top moves the previous card down one position.
    public static IEnumerable<T> PushOrder<T>(IEnumerable<T> selection) => selection.Reverse();

    public static bool WaiveEnergy(int stacks, decimal price, bool x) =>
        stacks > 0 && !x && decimal.Truncate(price) > 1;

    public static bool SpendWaiver(bool wasFree, bool autoPlay, bool first, bool x) =>
        wasFree && !autoPlay && first && !x;

    public static bool Replay(int charges, bool autoPlay) => charges > 0 && !autoPlay;
}
