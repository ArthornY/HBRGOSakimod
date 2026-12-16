using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Story;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Content;
using STS2RitsuLib.Scaffolding.Content;

namespace HBRGOSakiMod.Runtime;

internal static class StoryContent
{
    internal static IReadOnlyList<Type> MemoryRooms { get; } =
    [
        typeof(CafeHbrgoSaki), typeof(CinemaHbrgoSaki), typeof(GymHbrgoSaki),
        typeof(LibraryHbrgoSaki), typeof(NarvyHbrgoSaki), typeof(StudioHbrgoSaki)
    ];

    internal static void Register()
    {
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        // Keep the original event order independent of the type names used to generate IDs.
        registry.RegisterSharedEvent<InsidethedoorHbrgoSaki>();
        registry.RegisterSharedEvent<JoiningCeremonyHbrgoSaki>();
        foreach (var type in MemoryRooms) registry.RegisterSharedEvent(type);
        registry.RegisterSharedEvent<ThebeginningHbrgoSaki>();
    }

    private static readonly Dictionary<string, StoryBook> Books = [];
    internal static StoryBook Get(string key)
    {
        if (!Books.TryGetValue(key, out var book))
        {
            string json = Godot.FileAccess.GetFileAsString("res://story/events/" + StoryBook.FileName(key));
            Books.Add(key, book = StoryBook.Read(key, json));
        }
        return book;
    }

    internal static bool CanRead(StoryBook book, RunState run, bool replay)
    {
        var party = run.Players.Select(p => p.Character switch
        {
            Hero31O => "HbrgoSaki31O", HbrgoSaki30A => "HbrgoSaki30A", HbrgoHotaru => "HbrgoHotaru", _ => ""
        });
        return book.Eligible(run.CurrentActIndex + 1, party, run.VisitedEventIds.Select(e => e.Entry), replay);
    }

    // Use the same event localization keys for the host UI and map history.
    // Dynamic descriptions also give the native layout a readable fallback if the stage is unavailable.
    private static readonly Dictionary<string, string> Captions = [];
    internal static LocString Text(string key, string text)
    {
        Captions[key] = text;
        return new LocString("events", key);
    }
    internal static bool Resolve(LocString words, ref string result)
    {
        if (words.LocTable == "settings_ui" && words.LocEntryKey.StartsWith("HBRGOSAKIMOD-SYNC_NARARA_FLOOR.", StringComparison.Ordinal))
        {
            result = words.LocEntryKey.EndsWith(".title", StringComparison.Ordinal)
                ? HudStyle.Tr("同步奈良良柴犬楼层", "Sync Narara Shiba floor")
                : HudStyle.Tr("仅单人对局进入战斗前向 NGA 查询公开楼层数字。关闭或查询失败时使用缓存，默认值为 53997。",
                    "In solo games, check the public floor number on NGA before the fight. Offline or disabled, use the cached number or 53997.");
            return false;
        }
        if (words.LocTable != "events" || !Captions.TryGetValue(words.LocEntryKey, out var text)) return true;
        result = text;
        return false;
    }
}

[HarmonyPatch(typeof(LocString), nameof(LocString.GetFormattedText))]
internal static class StoryCaption
{
    private static bool Prefix(LocString __instance, ref string __result) => StoryContent.Resolve(__instance, ref __result);
}

[HarmonyPatch(typeof(LocString), nameof(LocString.GetRawText))]
internal static class StoryRawCaption
{
    private static bool Prefix(LocString __instance, ref string __result) => StoryContent.Resolve(__instance, ref __result);
}

public abstract class StoryEvent(string key) : ModEventTemplate
{
    internal StoryBook Book => StoryContent.Get(key);
    private Reading reading = null!;
    private bool pending;
    private bool inBattle;
    private AbstractRoom? resumed;
    internal bool InCombat => inBattle;
    internal bool Suspended => pending || inBattle;
    internal Reading? Displayed { get; private set; }
    public override bool IsShared => Book.IsShared;
    public override EventAssetProfile AssetProfile => new(InitialPortraitPath: Book.Presentation.Background);
    public override LocString InitialDescription => PageDescription(Book.StartPage);
    public override bool IsAllowed(IRunState runState) => key is not (StoryBook.Door or StoryBook.Rest) &&
        runState is RunState run && StoryContent.CanRead(Book, run, false);

    private Reading BeginReading()
    {
        var book = Book;
        try
        {
            return new(book.ForReader(Owner?.Character is Hero31O, path =>
            {
                string file = "res://" + path;
                return Godot.FileAccess.FileExists(file) ? Godot.FileAccess.GetFileAsString(file) : null;
            }));
        }
        catch (Exception error) when (error is InvalidDataException or System.Text.Json.JsonException)
        {
            Godot.GD.PushWarning($"[HBRGOSakiMod] {key} encounter  {error.Message}");
            return new(book);
        }
    }

    protected override void SetInitialEventState(bool isPreFinished)
    {
        Displayed = null;
        resumed = null;
        if (isPreFinished) { base.SetInitialEventState(true); return; }
        reading = BeginReading();
        if (Owner != null) GardenContent.OpenMemory(Owner, this);
        pending = inBattle = false;
        Show();
    }
    protected override IReadOnlyList<EventOption> GenerateInitialOptions() => Options(reading ??= BeginReading());
    private void Show()
    {
        var page = reading.Current;
        if (page.MetCharacters is { Length: > 0 } met) GardenContent.RecordEncounters(Owner!, met);
        Displayed = reading;
        string text = page.Caption;
        string caption = ReferenceEquals(page, Book.Page(page.Id)) ? "caption" : "caption.31o";
        var description = string.IsNullOrWhiteSpace(text) ? PageDescription(page.Id) :
            StoryContent.Text($"{StoryBook.Prefix}{key}.pages.{page.Id}.{caption}", text);
        if (!reading.Finished) SetEventState(description, Options(reading));
        else if (Owner != null && GardenContent.OfferRevisit(Owner, this, reading.Met) && reading.OfferClaim())
            ClaimButton(description);
        else SetEventFinished(description);
    }

    private void ClaimButton(LocString description)
    {
        var cursor = reading;
        int version = cursor.Version;
        const string key = "HBR_MEMORY_GARDEN.repeatReward";
        SetEventState(description, [new EventOption(this, Collect,
            new LocString("rest_site_ui", key + ".title"), new LocString("rest_site_ui", key + ".description"), key, [])]);

        async Task Collect()
        {
            if (cursor != reading || Suspended || IsFinished || !cursor.ClaimDue || version != cursor.Version) return;
            pending = true;
            try
            {
                await GardenContent.Revisit(Owner!, this, cursor.Met);
                if (reading == cursor && cursor.EndClaim(version, true)) SetEventFinished(description);
            }
            catch
            {
                if (reading == cursor && cursor.EndClaim(version, false)) ClaimButton(description);
                throw;
            }
            finally { pending = false; }
        }
    }

    private EventOption[] Options(Reading cursor)
    {
        int version = cursor.Version;
        return cursor.Current.Choices.Select(choice =>
        {
            string id = $"{StoryBook.Prefix}{key}.pages.{cursor.Current.Id}.options.{choice.Id}";
            return new EventOption(this, () => Choose(cursor, version, choice), StoryContent.Text(id + ".title", choice.Text),
                StoryContent.Text(id + ".description", choice.Description), id, []);
        }).ToArray();
    }

    private async Task Choose(Reading cursor, int version, Branch choice)
    {
        var prior = cursor.Current;
        if (cursor != reading || Suspended || IsFinished || !reading.Select(version, choice.Id, out var award)) return;
        pending = true;
        try
        {
            bool fight = choice.Combat == "nararaShibaBoss";
            if (award != null) await StoryRewards.Pay(Owner!, award, fight);
            if (reading != cursor) return;
            if (!fight) { Show(); return; }
            inBattle = true;
            EnterCombatWithoutExitingEvent(WorldContent.Encounter("NARARA_SHIBA_BOSS").ToMutable(), [], true);
        }
        catch
        {
            inBattle = false;
            if (reading == cursor && cursor.RestorePage(version, prior)) Show();
            throw;
        }
        finally { pending = false; }
    }

    public override Task Resume(AbstractRoom exitedRoom)
    {
        if (exitedRoom == resumed || exitedRoom is not CombatRoom { Encounter: NararaShibaBoss } ||
            Book.AfterBattle("nararaShibaBoss") is not { } page) return Task.CompletedTask;

        // Only one branch enters this boss and its destination is terminal. Reconstruct
        // that page when the combat was loaded from a save, without repaying the branch.
        if (reading == null || reading.Current != page) reading = new(Book with { StartPage = page.Id });
        inBattle = pending = false;
        Show();
        resumed = exitedRoom;
        return Task.CompletedTask;
    }
}

// RitsuLib derives shared event IDs from type names even with a BaseLib CustomID.
// The scripts spell THEBEGINNING and INSIDETHEDOOR without internal underscores.
[CustomID(StoryBook.Prefix + StoryBook.Ceremony)]
public sealed class JoiningCeremonyHbrgoSaki() : StoryEvent(StoryBook.Ceremony);
[CustomID(StoryBook.Prefix + StoryBook.Rest)]
public sealed class ThebeginningHbrgoSaki() : StoryEvent(StoryBook.Rest);
[CustomID(StoryBook.Prefix + StoryBook.Door)]
public sealed class InsidethedoorHbrgoSaki() : StoryEvent(StoryBook.Door);
[CustomID(StoryBook.Prefix + "CAFE_HBRGO_SAKI")]
public sealed class CafeHbrgoSaki() : StoryEvent("CAFE_HBRGO_SAKI");
[CustomID(StoryBook.Prefix + "CINEMA_HBRGO_SAKI")]
public sealed class CinemaHbrgoSaki() : StoryEvent("CINEMA_HBRGO_SAKI");
[CustomID(StoryBook.Prefix + "GYM_HBRGO_SAKI")]
public sealed class GymHbrgoSaki() : StoryEvent("GYM_HBRGO_SAKI");
[CustomID(StoryBook.Prefix + "LIBRARY_HBRGO_SAKI")]
public sealed class LibraryHbrgoSaki() : StoryEvent("LIBRARY_HBRGO_SAKI");
[CustomID(StoryBook.Prefix + "NARVY_HBRGO_SAKI")]
public sealed class NarvyHbrgoSaki() : StoryEvent("NARVY_HBRGO_SAKI");
[CustomID(StoryBook.Prefix + "STUDIO_HBRGO_SAKI")]
public sealed class StudioHbrgoSaki() : StoryEvent("STUDIO_HBRGO_SAKI");
