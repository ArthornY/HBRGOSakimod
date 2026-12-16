using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HBRGOSakiMod.Reporting;

public sealed record Screenshot(byte[] Bytes, bool Png);
public sealed record ReportLog(byte[] Data, bool Truncated, bool Present)
{
    public static ReportLog None { get; } = new([], false, false);
    private static readonly Regex PrivateLine = new(
        @"(?:\b(?:auth(?:orization)?|bearer|cookie|secret|password|api[_-]?key|(?:access|refresh)?[_-]?token|session[_-]?id)\b|steam(?:id|_id)|\b7656119\d{10}\b|https?://\S+\?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));

    public static ReportLog Capture(string path, DateTimeOffset started, string home)
    {
        if (new FileInfo(path) is not { Exists: true, LinkTarget: null } file ||
            file.LastWriteTimeUtc < started.UtcDateTime.AddSeconds(-5)) return None;
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        int count = (int)Math.Min(ProblemReport.MaxBytes, input.Length);
        input.Seek(-count, SeekOrigin.End);
        var bytes = new byte[count];
        input.ReadExactly(bytes);
        bool cut = input.Length > count;
        string raw = Encoding.UTF8.GetString(bytes);
        // A partial first line could have lost the sensitive field's name.
        if (cut) raw = raw.IndexOf('\n') is int lf && lf >= 0 ? raw[(lf + 1)..] : "";
        if (!string.IsNullOrWhiteSpace(home))
            raw = raw.Replace(home, "<home>", StringComparison.OrdinalIgnoreCase)
                .Replace(home.Replace('\\', '/'), "<home>", StringComparison.OrdinalIgnoreCase);
        var text = string.Join('\n', raw.Split('\n').Select(line => PrivateLine.IsMatch(line) ? "[redacted]" : line));
        byte[] safe = Encoding.UTF8.GetBytes(text);
        if (safe.Length > ProblemReport.MaxBytes)
        {
            int start = Array.IndexOf(safe, (byte)'\n', safe.Length - ProblemReport.MaxBytes);
            safe = start < 0 ? [] : safe[(start + 1)..];
            cut = true;
        }
        return new(safe, cut, true);
    }
}

public sealed class ProblemReport(string description, string mod, string game, ReportLog log, IReadOnlyList<Screenshot> images)
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public Guid Id { get; } = Guid.NewGuid();
    private readonly string created = ShareStore.Stamp(DateTimeOffset.UtcNow);

    public HttpRequestMessage Request()
    {
        if (description.Trim().Length is 0 or > 4000 || Encoding.UTF8.GetByteCount(description) > 16384 ||
            log.Data.Length > MaxBytes || images.Count > 9 || images.Any(i => i.Bytes.Length is 0 or > MaxBytes))
            throw new InvalidDataException("检查问题描述、日志和截图大小。");
        var meta = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "hbrgo-bug-report/1", reportId = Id, createdAt = created, modVersion = mod,
            gameVersion = game, description = description.Trim(),
            logStatus = !log.Present ? "missing" : log.Data.Length == 0 ? "empty" : "attached",
            logTruncated = log.Truncated
        });
        var form = new MultipartFormDataContent();
        void Part(string key, string media, byte[] bytes, string? filename = null)
        {
            var data = new ByteArrayContent(bytes);
            data.Headers.ContentType = new MediaTypeHeaderValue(media);
            if (filename == null) form.Add(data, key);
            else form.Add(data, key, filename);
        }
        Part("metadata", "application/json", meta);
        Part("log", "text/plain", log.Data, "session.log");
        for (int i = 0; i < images.Count; i++)
        {
            var shot = images[i];
            Part("screenshots", shot.Png ? "image/png" : "image/jpeg", shot.Bytes,
                $"screenshot-{i + 1:00}." + (shot.Png ? "png" : "jpg"));
        }
        if (form.Headers.ContentLength is null or > 22020096)
        {
            form.Dispose();
            throw new InvalidDataException("报告超过大小限制。");
        }
        var request = new HttpRequestMessage(HttpMethod.Post, "https://hbrgo.com/api/v1/bug-reports") { Content = form };
        request.Headers.Add("Idempotency-Key", Id.ToString());
        request.Headers.UserAgent.ParseAdd("HBRGOSakiMod-BugReport/1");
        return request;
    }

    public async Task Submit(CancellationToken token)
    {
        using var request = Request();
        using var client = ShareStore.Client(90);
        client.MaxResponseContentBufferSize = 32768;
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var data = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!data.RootElement.TryGetProperty("ok", out var success) || success.ValueKind != JsonValueKind.True ||
            !data.RootElement.TryGetProperty("reportId", out var id) || !id.TryGetGuid(out var received) || received != Id)
            throw new InvalidDataException("服务端未确认报告编号。");
    }
}
