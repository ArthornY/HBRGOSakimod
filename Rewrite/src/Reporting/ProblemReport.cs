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
        // The intake requires UTF-8 text without NULs. Strip them before matching private fields.
        string raw = Encoding.UTF8.GetString(bytes).Replace("\0", "");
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

    // The dialog keeps the original snapshots until the user replaces them.
    public bool Matches(string text, ReportLog snapshot, IReadOnlyList<Screenshot> shots) =>
        description.Trim() == text.Trim() && log == snapshot && images.SequenceEqual(shots);

    public HttpRequestMessage Request()
    {
        if (description.Trim().Length is 0 or > 4000 || Encoding.UTF8.GetByteCount(description) > 16384 ||
            (!log.Present && log.Data.Length != 0) || log.Data.Length > MaxBytes ||
            images.Count > 9 || images.Any(i => i.Bytes.Length is 0 or > MaxBytes))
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
            // workerd's formData() needs quoted names and filenames. The .NET
            // Add(content, name, filename) overload emits bare tokens and filename*.
            data.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
            {
                Name = $"\"{key}\"",
                FileName = filename == null ? null : $"\"{filename}\""
            };
            form.Add(data);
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

    public async Task Submit(CancellationToken token, HttpMessageHandler? handler = null)
    {
        using var request = Request();
        using var client = handler == null ? ShareStore.Client(90) : new HttpClient(handler, disposeHandler: false);
        client.MaxResponseContentBufferSize = 32768;
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        int status = (int)response.StatusCode;
        string? code = null;
        try
        {
            using var data = JsonDocument.Parse(bytes);
            var root = data.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (status is 200 or 201 &&
                    root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True &&
                    root.TryGetProperty("reportId", out var id) && id.ValueKind == JsonValueKind.String &&
                    id.TryGetGuid(out var received) && received == Id &&
                    root.TryGetProperty("duplicate", out var duplicate) &&
                    duplicate.ValueKind == (status == 200 ? JsonValueKind.True : JsonValueKind.False)) return;
                if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.String)
                    code = value.GetString();
            }
        }
        catch (JsonException) { /* A proxy may return HTML. Keep the HTTP status. */ }
        throw new ReportFailure(status, code, response.Headers.RetryAfter?.Delta);
    }
}

// Only display local text. Neither a server message nor a transport exception
// should expose submitted content, URLs or credentials in the dialog or logs.
public sealed class ReportFailure(int status, string? code, TimeSpan? retryAfter) : Exception
{
    public bool IdConflict => status == 409 && code == "report_id_conflict";

    public override string Message
    {
        get
        {
            string reason = (status, code) switch
            {
                (>= 200 and < 300, _) => "网站没有确认本次报告编号，请重试。",
                (400, "invalid_multipart") => "网站无法解析报告附件，请检查模组版本。",
                (400, "invalid_log") => "日志格式无效，请取消附加日志后重试。",
                (400, "invalid_image") => "截图格式无效，请更换截图。",
                (400, "invalid_description") => "请检查问题描述的长度和特殊字符。",
                (400 or 415 or 422, _) => "报告格式未通过检查，请检查描述和附件。",
                (409, _) when IdConflict => "报告编号已被占用，重试将使用新编号。",
                (413, _) => "附件过大，请减少截图或取消附加日志。",
                (429, _) => "发送过于频繁。",
                (503, "report_processing") => "网站仍在处理本次报告。",
                (503, "capacity_reached") => "网站接收报告的容量已满。",
                (503, _) => "报告服务暂时不可用。",
                _ => "网站暂时无法接收报告，请稍后重试。"
            };
            if (status is 429 or 503)
                reason += retryAfter is { TotalSeconds: > 0 } delay
                    ? $"请在 {Math.Ceiling(delay.TotalSeconds)} 秒后重试。" : "请稍后重试。";
            return $"{reason}（HTTP {status}）";
        }
    }
}
