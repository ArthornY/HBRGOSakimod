using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBRGOSakiMod.Reporting;

public sealed record Consent(Guid Id, int Decision, bool Enabled)
{
    public bool Allowed => Enabled && Decision == 1 && Id != Guid.Empty;
}

public sealed record Receipt(int Status, TimeSpan? Delay = null)
{
    public bool Permanent => Status is >= 200 and < 300 or 400 or 409 or 413 or 415 or 422;
    public TimeSpan Wait(int failures) => Delay is { } requested && requested > TimeSpan.Zero
        ? TimeSpan.FromSeconds(Math.Clamp(requested.TotalSeconds, 60, 21600))
        : TimeSpan.FromMinutes(Math.Min(360, Math.Pow(2, Math.Clamp(failures, 0, 9))));
}

// Nothing is recorded until the local player chooses to participate. The
// preference is separate from a run save, which may be shared with peers.
public sealed class ShareStore
{
    public const int Maximum = 16 * 1024 * 1024;
    public const int WireLimit = Maximum / 4;
    private readonly string root;
    private readonly object sync = new();
    private CancellationTokenSource stop = new();
    private bool sending;
    private string Config => Path.Combine(root, "choice.json");
    private string Active => Path.Combine(root, "active.json");
    public Consent Choice { get; private set; }

    public ShareStore(string path)
    {
        root = path;
        Choice = Read<Consent>(Config, 1024) ?? new(Guid.Empty, 0, false);
    }

    private static T? Read<T>(string file, int max)
    {
        try
        {
            if (new FileInfo(file) is not { Exists: true, LinkTarget: null } info || info.Length > max) return default;
            return JsonSerializer.Deserialize<T>(File.ReadAllBytes(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return default; }
    }

    private void Write(string file, byte[] data)
    {
        Directory.CreateDirectory(root);
        string temp = Path.Combine(root, Path.GetRandomFileName());
        try
        {
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(data);
            File.Move(temp, file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Decide(bool enabled, bool reset = false)
    {
        lock (sync)
        {
            var old = Choice;
            Guid id = reset || (enabled && old.Id == Guid.Empty) ? Guid.NewGuid() : old.Id;
            Choice = new(id, 1, enabled);
            if (!enabled || reset) CancelAndClear();
            Write(Config, JsonSerializer.SerializeToUtf8Bytes(Choice));
        }
    }

    public void Clear()
    {
        lock (sync) CancelAndClear();
    }

    private void CancelAndClear()
    {
        stop.Cancel();
        stop.Dispose();
        stop = new();
        if (!Directory.Exists(root)) return;
        File.Delete(Active);
        foreach (var path in Pending()) File.Delete(path);
    }

    public void Checkpoint(string key, JsonObject? run)
    {
        lock (sync)
        {
            if (!Choice.Allowed) return;
            if (run == null) { if (File.Exists(Active)) File.Delete(Active); return; }
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { key, installId = Choice.Id, run });
            if (bytes.Length <= Maximum) Write(Active, bytes);
            else if (File.Exists(Active)) File.Delete(Active);
        }
    }

    public JsonObject? Restore(string key)
    {
        lock (sync)
        {
            if (!Choice.Allowed || Read<JsonObject>(Active, Maximum) is not { } saved ||
                saved["key"]?.ToString() != key || saved["installId"]?.ToString() != Choice.Id.ToString()) return null;
            return saved["run"]?.DeepClone() as JsonObject;
        }
    }

    public static string Stamp(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",
        System.Globalization.CultureInfo.InvariantCulture);
    public static bool Eligible(JsonObject run) =>
        run["integrity"] is JsonObject flags && flags["consoleUsed"] is JsonValue status &&
        status.TryGetValue<bool>(out bool console) && !console &&
        flags["modifiers"] is JsonArray { Count: 0 } && run["outcome"]?.ToString() switch
        {
            "win" => true,
            "loss" or "abandoned" => run["floorReached"] is JsonValue floor &&
                floor.TryGetValue<int>(out int number) && number > 5,
            _ => false
        };

    private sealed record Delivery(Guid Id, Guid Owner, DateTimeOffset Created, DateTimeOffset Next,
        int Attempts, string ModVersion, string GameVersion, JsonObject Run);
    private IEnumerable<string> Pending() => !Directory.Exists(root) ? [] :
        Directory.EnumerateFiles(root, "*.pending").Where(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f), "N", out _))
            .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();

    public bool Enqueue(JsonObject run, string mod, string game, DateTimeOffset now)
    {
        lock (sync)
        {
            if (!Choice.Allowed || !Eligible(run)) return false;
            var job = new Delivery(Guid.NewGuid(), Choice.Id, now, now, 0, mod, game, run);
            var data = JsonSerializer.SerializeToUtf8Bytes(job);
            if (data.Length > Maximum) return false;
            Write(Path.Combine(root, job.Id.ToString("N") + ".pending"), data);
            foreach (var extra in Pending().Skip(50)) File.Delete(extra);
            return true;
        }
    }

    private static byte[]? Payload(Delivery job, DateTimeOffset now)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "hbrgo-run/1", uploadId = job.Id, installId = job.Owner,
            modVersion = job.ModVersion, gameVersion = job.GameVersion, uploadedAt = Stamp(now), run = job.Run
        });
        if (data.Length > Maximum) return null;
        using var compressed = new MemoryStream();
        using (var stream = new GZipStream(compressed, CompressionLevel.Optimal, true)) stream.Write(data);
        return compressed.Length > WireLimit ? null : compressed.ToArray();
    }

    public async Task Drain(DateTimeOffset now, Func<byte[], CancellationToken, Task<Receipt>> send)
    {
        CancellationToken cancellation;
        string[] files;
        lock (sync)
        {
            if (!Choice.Allowed || sending) return;
            cancellation = stop.Token;
            files = Pending().Reverse().ToArray();
            sending = true;
        }
        try
        {
            foreach (string path in files)
            {
                Delivery? job;
                lock (sync)
                {
                    if (cancellation.IsCancellationRequested) return;
                    job = Read<Delivery>(path, Maximum);
                    if (job == null || job.Owner != Choice.Id || job.Created < now.AddDays(-30) || job.Run == null ||
                        job.Id.ToString("N") != Path.GetFileNameWithoutExtension(path))
                    {
                        File.Delete(path);
                        continue;
                    }
                    if (job.Next > now) continue;
                }
                byte[]? data;
                try { data = Eligible(job.Run) ? Payload(job, now) : null; }
                catch (InvalidOperationException) { data = null; }
                Receipt reply;
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    reply = data == null ? new(413) : await send(data, cancellation).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
                catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException) { reply = new(0); }
                lock (sync)
                {
                    if (cancellation.IsCancellationRequested || !File.Exists(path)) continue;
                    if (reply.Permanent) File.Delete(path);
                    else
                    {
                        var retry = job with { Next = now + reply.Wait(job.Attempts), Attempts = job.Attempts + 1 };
                        Write(path, JsonSerializer.SerializeToUtf8Bytes(retry));
                        break;
                    }
                }
            }
        }
        finally { lock (sync) sending = false; }
    }

    internal static HttpClient Client(int seconds) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10)
    }) { Timeout = TimeSpan.FromSeconds(seconds) };

    public static async Task<Receipt> Send(byte[] payload, CancellationToken cancel)
    {
        using var client = Client(30);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://runs.hbrgo.com/api/v1/runs");
        request.Headers.UserAgent.ParseAdd("HBRGOSakiMod/1");
        request.Content = new ByteArrayContent(payload);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        request.Content.Headers.ContentEncoding.Add("gzip");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
        var hint = response.Headers.RetryAfter;
        return new((int)response.StatusCode, hint?.Delta ?? hint?.Date - DateTimeOffset.UtcNow);
    }
}
