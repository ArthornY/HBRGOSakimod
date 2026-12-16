using System.Collections.Immutable;

namespace HBRGOSakiMod.Runs;

public sealed record Loadout(string Id, int Health, int Gold, bool Selectable,
    ImmutableArray<string> Cards, ImmutableArray<string> Relics);

public static class Roster
{
    private static readonly ImmutableArray<string> Basics =
        [.. Enumerable.Repeat("STRIKE_HBRGO_SAKI", 4), .. Enumerable.Repeat("DEFEND_HBRGO_SAKI", 4)];

    public static Loadout ThirtyOneO { get; } = new("HBRGO_SAKI_31O", 35, 99, true,
        [.. Basics, "CHIHAYA_CLASSMATE_HBRGO_SAKI", "STRONG_BEAT_HBRGO_SAKI", "MAGIC_SWORD_LUCKY_SEVEN_HBRGO_SAKI"],
        ["ELECTRONIC_SOLDIER_MANUAL_31O", "SOUL_OF_ANCHOR", "DEFLECTOR_PROTECTION", "OVERCLOCK"]);

    // Selectable describes the initial roster before profile unlocks.
    public static Loadout ThirtyA { get; } = new("HBRGO_SAKI_30A", 10, 99, false,
        [.. Basics, "STRENGTH_AMPLIFICATION_HBRGO_SAKI", "COMMAND_STRIKE_HBRGO_SAKI"],
        ["ELECTRONIC_SOLDIER_MANUAL", "MOMENT_OF_REIGN", "DEFLECTOR_PROTECTION", "OVERCLOCK"]);

    public static Loadout Hotaru { get; } = new("HBRGO_HOTARU", 30, 99, false,
        [.. Enumerable.Repeat("HOTARU_STRIKE", 4), .. Enumerable.Repeat("HOTARU_DEFEND", 4),
         "HOTARU_STIMULATE", "HOTARU_CHARGE"],
        ["HOTARU_ELECTRONIC_SOLDIER_MANUAL", "SOUL_OF_ANCHOR", "MILLSAGE",
         "HOTARU_IRIDESCENCE", "DEFLECTOR_PROTECTION", "OVERCLOCK"]);

    public static ImmutableArray<Loadout> All { get; } = [ThirtyOneO, ThirtyA, Hotaru];
}
