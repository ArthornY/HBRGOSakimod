using System.Collections.Immutable;

namespace HBRGOSakiMod.Chapter;

public enum Stop { Ancient, Shop, RestSite, Boss }
public enum Ending { Normal, Door, Architect }
public enum Traveler { Other, ThirtyOneO, ThirtyA }

public readonly record struct Progress(bool FlatHand, bool ForceSkull, bool ThirtyA, bool Narara)
{
    public Progress Defeat(bool flat, Traveler hero)
    {
        if (!flat && !FlatHand) return this;
        return new(true, ForceSkull || !FlatHand, ThirtyA || hero == Traveler.ThirtyOneO,
            Narara || hero == Traveler.ThirtyA);
    }

    public string Boss(bool multiplayer, bool drawSkull) =>
        !multiplayer && FlatHand && (ForceSkull || drawSkull) ? Journey.Skull : Journey.Hand;

    public Progress Start(bool multiplayer) => multiplayer ? this : this with { ForceSkull = false };
}

public static class Journey
{
    public static readonly bool RedesignLocked = true;
    public const string Hand = "FLAT_HAND_BOSS";
    public const string Skull = "SKULL_FEATHER_BOSS";
    public static ImmutableArray<Stop> Path { get; } = [Stop.Ancient, Stop.Shop, Stop.RestSite, Stop.RestSite, Stop.Boss];
    public static bool Extend(bool standard, bool qualified, bool ending, bool alreadyAdded, int index, int count) =>
        standard && qualified && !ending && !alreadyAdded && count > 0 && index == count - 1;

    public static Ending Finish(bool soloRoom, bool clearedBoss, bool nararaFight, bool knewDoor, bool finishedDoor) =>
        !soloRoom ? Ending.Normal : finishedDoor ? Ending.Architect : !clearedBoss ? Ending.Normal :
        knewDoor && !nararaFight ? Ending.Door : Ending.Architect;
}
