using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;

namespace HBRGOSakiMod.Runtime;

internal static class GardenGuests
{
    private static IDisposable? start, load;
    internal static void Register()
    {
        start ??= RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(evt => Ensure(evt.RunState, evt.IsMultiplayer), false);
        load ??= RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(evt => Ensure(evt.RunState, evt.IsMultiplayer), false);
    }

    private static void Ensure(RunState run, bool multiplayer)
    {
        if (!run.Players.Any(WorldBattle.IsHero)) return;
        foreach (var player in run.Players)
        {
            bool guest = !WorldBattle.IsHero(player);
            if (guest && !multiplayer) continue;
            if (guest && ManualActions.Find(player) == null) Add<ElectronicSoldierManual>(player);
            if (!player.Relics.OfType<SoulOfAnchor>().Any())
            {
                if (guest) Add<GardenAnchor>(player);
                else Add<SoulOfAnchor>(player);
            }
            if (player.Character is HbrgoHotaru && player.GetRelic<Overclock>() == null) Add<Overclock>(player);
        }
    }

    private static void Add<T>(Player player) where T : RelicModel
    {
        var item = ModelDb.Relic<T>().ToMutable();
        item.FloorAddedToDeck = 1;
        player.AddRelicInternal(item);
    }
}
