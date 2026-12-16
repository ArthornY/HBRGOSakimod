using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Reporting;
using HBRGOSakiMod.Senses;
using static HBRGOSakiMod.Reporting.RunBook;

namespace HBRGOSakiMod.Tests;

internal static class ReportingChecks
{
    private static void Check(bool valid, string cause)
    {
        if (!valid) throw new InvalidDataException("Reporting " + cause);
    }

    public static void Run()
    {
        bool fixedRoll = true;
        var dice = new SoulDice(() => 27, null, () => fixedRoll);
        Check(dice.Roll(new(CardKind.Attack) { ExtraDice = 3 }).Pool is [{ Raw: 100 }], "forced roll");
        fixedRoll = false;
        Check(dice.Roll(new(CardKind.Attack)).Best.Raw == 27, "restore ordinary dice");
        var dir = Directory.CreateTempSubdirectory("saki-tests-");
        try { Test(dir.FullName).GetAwaiter().GetResult(); }
        finally { dir.Delete(true); }
    }

    private static async Task Test(string folder)
    {
        var at = DateTimeOffset.UtcNow;
        var storage = new ShareStore(folder);
        var draft = new RunBook(Json(new { integrity = new { modifiers = Array.Empty<string>(), consoleUsed = false } }));
        draft.Act(0, "ACT.TEST", null);
        draft.Enter(1, 1, [1, 1], "monster", "monster", "ENCOUNTER.EXAMPLE", false);
        draft.BeginFight();
        draft.Event(1, Json(new { type = "draw" }), () => new());
        draft.Event(2, Json(new { type = "play" }), () => new());
        draft.EndFight("win", new(), new());
        Check(draft.Room!["combat"]!["rounds"]!.AsArray().Count == 2, "round transition");
        storage.Checkpoint("key", draft.Data);
        Check(!storage.Choice.Allowed && !storage.Enqueue(draft.Data, "1", "2", at) && !Directory.EnumerateFiles(folder).Any(), "opt in");
        storage.Decide(false);
        Check(new ShareStore(folder).Choice is { Allowed: false, Decision: 1 } && storage.Choice.Id == Guid.Empty,
            "declining generates no identifier");
        storage.Decide(true);
        var original = storage.Choice.Id;
        storage.Checkpoint("key", draft.Data);
        storage = new(folder);
        Check(storage.Restore("other") == null && storage.Choice.Allowed, "independent runs");
        var book = new RunBook(storage.Restore("key")!, true);
        book.Enter(1, 1, [1, 1], "monster", "monster", "ENCOUNTER.EXAMPLE", true);
        Check(book.Floor!["rooms"]!.AsArray().Count == 1 && book.Data["recorder"]!["sessions"]!.GetValue<int>() == 2, "resume");
        book.Finish("loss", at, 5, null, new());
        Check(!ShareStore.Eligible(book.Data), "early death");
        book.Enter(6, 6, [1, 6], "event", "event", "EVENT.EXAMPLE", false);
        Check(ShareStore.Eligible(book.Data), "completed loss");
        var malformed = book.Data.DeepClone().AsObject();
        malformed["floorReached"] = "6";
        Check(!ShareStore.Eligible(malformed), "invalid floor type");
        malformed["outcome"] = "win";
        malformed["integrity"]!["consoleUsed"] = 0;
        Check(!ShareStore.Eligible(malformed), "invalid integrity type");
        book.Data["integrity"]!["consoleUsed"] = true;
        Check(!ShareStore.Eligible(book.Data), "console");
        book.Data["integrity"]!["consoleUsed"] = false;
        book.Data["integrity"]!["modifiers"]!.AsArray().Add("loadout");
        Check(!ShareStore.Eligible(book.Data), "modified run");
        book.Data["integrity"]!["modifiers"] = new JsonArray();
        Check(storage.Enqueue(book.Data, "1.0", "2", at), "queue");
        int sent = 0;
        string? firstId = null;
        async Task<Receipt> Fake(byte[] buffer, CancellationToken ct)
        {
            using var gzip = new GZipStream(new MemoryStream(buffer), CompressionMode.Decompress);
            using var payload = await JsonDocument.ParseAsync(gzip, cancellationToken: ct);
            var json = payload.RootElement;
            string? id = json.GetProperty("uploadId").GetString();
            Check(json.GetProperty("installId").GetGuid() == original && json.GetProperty("schema").GetString() == "hbrgo-run/1"
                && json.GetProperty("run").GetProperty("floorReached").GetInt32() == 6 && !string.IsNullOrWhiteSpace(id), "wire format");
            if (firstId == null) firstId = id;
            else Check(firstId == id, "retry identity");
            return new(++sent == 1 ? 429 : 201);
        }
        await storage.Drain(at, Fake);
        await storage.Drain(at.AddSeconds(30), Fake);
        Check(sent == 1, "retry delay");
        await storage.Drain(at.AddMinutes(2), Fake);
        await storage.Drain(at.AddDays(1), Fake);
        Check(sent == 2 && !new Receipt(502).Permanent && new Receipt(422).Permanent, "retry handling");
        storage.Enqueue(book.Data, "1", "2", at);
        await storage.Drain(at.AddDays(31), Fake);
        Check(sent == 2, "expiry");
        storage.Enqueue(book.Data, "1", "2", at);
        var pending = storage.Drain(at, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new Receipt(500);
        });
        storage.Decide(false);
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        Check(storage.Restore("key") == null && !Directory.EnumerateFiles(folder, "*.pending").Any(), "cancel in flight");
        storage.Decide(true, true);
        Check(storage.Choice.Id != original && storage.Restore("key") == null, "rotate ID");

        string file = Path.Combine(folder, "sample.log");
        File.WriteAllText(file, "/home/abc/run\nauthorization: bearer abc\npassword=123\nsteamid=76561191234567890\n");
        var log = ReportLog.Capture(file, at, "/home/abc");
        Check(!Encoding.UTF8.GetString(log.Data).Contains("abc") && !Encoding.UTF8.GetString(log.Data).Contains("123") &&
            ReportLog.Capture(file, at.AddDays(1), "") == ReportLog.None, "home, credential and stale log filters");
        var report = new ProblemReport("test", "1", "2", log, [new([1, 2, 3], true)]);
        using var request = report.Request();
        using var retry = report.Request();
        Check(request.Headers.GetValues("Idempotency-Key").Single() == retry.Headers.GetValues("Idempotency-Key").Single()
            && request.Content is MultipartFormDataContent parts && parts.Count() == 3, "report form");
        try
        {
            using var invalid = new ProblemReport(" ", "", "", log, []).Request();
            throw new Exception("Missing description accepted");
        }
        catch (InvalidDataException) { }
    }
}
