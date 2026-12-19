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
        File.WriteAllText(file, "/home/abc/run\nauthorization: bearer abc\npass\0word=123\nsteamid=76561191234567890\n");
        var log = ReportLog.Capture(file, at, "/home/abc");
        Check(!log.Data.Contains((byte)0) && !Encoding.UTF8.GetString(log.Data).Contains("abc") &&
            !Encoding.UTF8.GetString(log.Data).Contains("123") &&
            ReportLog.Capture(file, at.AddDays(1), "") == ReportLog.None, "home, credential and stale log filters");
        var png = new Screenshot([1, 2, 3], true);
        var jpg = new Screenshot([4, 5], false);
        var report = new ProblemReport("test", "1", "2", log, [png, jpg]);
        using var request = report.Request();
        using var retry = report.Request();
        Check(request.Headers.GetValues("Idempotency-Key").Single() == retry.Headers.GetValues("Idempotency-Key").Single()
            && request.Content is MultipartFormDataContent parts && parts.Count() == 4, "report form");
        Check(report.Matches("test", log, [png, jpg]) && !report.Matches("edited", log, [png, jpg]) &&
            !report.Matches("test", ReportLog.None, [png, jpg]) && !report.Matches("test", log, [jpg, png]),
            "only retry identical drafts, never restore a log after closing");
        // Check the actual serialized form, including the quotes required by workerd.
        string wire = Encoding.Latin1.GetString(await request.Content!.ReadAsByteArrayAsync());
        Check(wire.Split("\r\n").Where(line => line.StartsWith("Content-Disposition:")).SequenceEqual([
            "Content-Disposition: form-data; name=\"metadata\"",
            "Content-Disposition: form-data; name=\"log\"; filename=\"session.log\"",
            "Content-Disposition: form-data; name=\"screenshots\"; filename=\"screenshot-01.png\"",
            "Content-Disposition: form-data; name=\"screenshots\"; filename=\"screenshot-02.jpg\""
        ]), "quoted field and file names without filename*");
        await CheckSubmission();
        try
        {
            using var inconsistent = new ProblemReport("1", "1", "2", log with { Present = false }, []).Request();
            throw new Exception("Included data from a missing log");
        }
        catch (InvalidDataException) { }
        try
        {
            using var invalid = new ProblemReport(" ", "", "", log, []).Request();
            throw new Exception("Missing description accepted");
        }
        catch (InvalidDataException) { }
    }

    private static async Task CheckSubmission()
    {
        var report = new ProblemReport("1", "1.4.0.18", "v0.115.0", ReportLog.None, []);
        using var fake = new ReportHandler(report.Id);
        string Receipt(bool duplicate, Guid? id = null) =>
            JsonSerializer.Serialize(new { ok = true, reportId = id ?? report.Id, duplicate });
        async Task Send(int status, string body)
        {
            fake.Status = status;
            fake.Body = body;
            await report.Submit(CancellationToken.None, fake);
        }
        async Task Reject(int status, string body, string hint, bool conflict = false)
        {
            try { await Send(status, body); }
            catch (ReportFailure error)
            {
                Check(error.Message.Contains(hint) && !error.Message.Contains("private") &&
                    error.IdConflict == conflict, "safe response for " + status);
                return;
            }
            throw new InvalidDataException("Accepted invalid report receipt " + status);
        }
        await Reject(400, """{"error":{"code":"invalid_multipart","message":"private"}}""", "附件");
        await Reject(429, """{"error":{"code":"rate_limited"}}""", "60 秒");
        await Reject(503, """{"error":{"code":"report_processing"}}""", "仍在处理");
        await Reject(503, """{"error":{"code":"storage_unavailable"}}""", "不可用。请在 60 秒");
        await Reject(502, "<html>private</html>", "502");
        await Reject(409, """{"error":{"code":"report_id_conflict"}}""", "新编号", true);
        await Reject(201, Receipt(false, Guid.NewGuid()), "没有确认");
        await Reject(200, Receipt(false), "没有确认");
        await Reject(201, """{"ok":true,"reportId":42}""", "没有确认");
        await Reject(200, "private", "没有确认");
        await Reject(200, JsonSerializer.Serialize(new { ok = false, reportId = report.Id, duplicate = true }), "没有确认");
        await Reject(202, Receipt(false), "没有确认");
        await Send(201, Receipt(false));
        await Send(200, Receipt(true));
        try
        {
            await report.Submit(new CancellationToken(canceled: true), fake);
            throw new Exception("Canceled report was confirmed");
        }
        catch (OperationCanceledException) { }
    }

    private sealed class ReportHandler(Guid id) : HttpMessageHandler
    {
        public int Status;
        public string Body = "";
        private string? metadata;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Check(request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri == "https://hbrgo.com/api/v1/bug-reports" &&
                request.Headers.GetValues("Idempotency-Key").Single() == id.ToString(), "endpoint and retry key");
            var parts = ((MultipartFormDataContent)request.Content!).ToArray();
            string current = await parts[0].ReadAsStringAsync(token);
            using var parsed = JsonDocument.Parse(current);
            var root = parsed.RootElement;
            Check((metadata ??= current) == current && root.GetProperty("reportId").GetGuid() == id &&
                root.GetProperty("description").GetString() == "1" && root.GetProperty("logStatus").GetString() == "missing" &&
                parts.Length == 2 && parts[1].Headers.ContentDisposition!.FileName == "\"session.log\"" &&
                (await parts[1].ReadAsByteArrayAsync(token)).Length == 0, "stable metadata, empty log and zero images");
            var response = new HttpResponseMessage((System.Net.HttpStatusCode)Status) { Content = new StringContent(Body) };
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(60));
            return response;
        }
    }
}
