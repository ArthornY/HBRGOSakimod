using HBRGOSakiMod.Chapter;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

internal static partial class ChapterNarara
{
    // The game opts into this read only at the pre-fight event. Direct
    // encounter creation, previews, loading and replays all use stored HP.
    internal static async Task Prepare(Player owner, int? floor = null)
    {
        var run = owner.RunState;
        if (floor is not > 0 && Entries.TryGetValue(run, out _)) return;
        var mode = RunManager.Instance?.NetService?.Type;
        bool single = run.Players.Count == 1 && mode == NetGameType.Singleplayer;
        // Multiplayer peers cannot assume that profile-local caches agree.
        int number = Narara.Floor(floor is > 0 ? floor : single ? ChapterContent.NararaFloor : null);
        if (FloorNumber.ShouldFetch(HBRGOSakiConfig.SyncNararaFloor, single, mode == NetGameType.Replay, floor))
        {
            var room = run.CurrentRoom;
            int? updated = await ReadFloor();
            if (room != run.CurrentRoom || RunManager.Instance?.DebugOnlyGetState() != run)
                throw new OperationCanceledException("The event closed during the floor lookup.");
            if (updated is > 0)
            {
                number = updated.Value;
                ChapterContent.Cache(number);
            }
        }
        Entries.Remove(run);
        Entries.Add(run, new Entry(number));
    }

    private static async Task<int?> ReadFloor()
    {
        using var handler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, UseDefaultCredentials = false };
        using var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(5),
            MaxResponseContentBufferSize = FloorNumber.MaximumBytes
        };
        using var form = new FormUrlEncodedContent([new("tid", "41989465"), new("page", "e")]);
        try
        {
            using var response = await client.PostAsync("https://ngabbs.com/app_api.php?__lib=post&__act=list", form);
            if (!response.IsSuccessStatusCode) return null;
            return FloorNumber.Read(await response.Content.ReadAsByteArrayAsync());
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException)
        {
            return null;
        }
    }
}
