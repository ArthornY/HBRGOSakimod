using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HBRGOSakiMod.Settings;

public static class Bulletin
{
    public const string Title = "HBRGO高分挑战第0期";
    public static readonly IReadOnlyList<string> Rules = Array.AsReadOnly(new[]
    {
        "不得使用游戏修改器。",
        "不得使用工具筛选种子。",
        "开局后，配置菜单内的怪物数值只准上调。",
        "其他模组不得影响游戏玩法。",
        "前三名奖金依次为 200、100、50。",
        "按单张牌造成的最高伤害排名。",
        "本期投稿已于 2026 年 10 月 7 日 23:59 截止。",
        "须录制整局游戏。电脑无法录制时可用手机。",
        "投稿邮箱为 arthornforreal@gmail.com，邮件主题为“HBRGO高分挑战第0期”。",
        "除遇到严重游戏故障外，须见到建筑师。",
        "也可将视频上传至 Bilibili，标题须包含“HBRGO高分挑战第0期”。",
        "不得下调敌人的伤害。",
        "开局前须在录像中展示已启用的模组。"
    });
}

// Only keep a bounded, plain-text excerpt. No image fetching, cookies, user
// profile objects, executable markup or external links are part of the view.
public sealed record PublicPage(string Subject, string Author, int Page, string[] Excerpts)
{
    public const int Limit = 2 * 1024 * 1024;
    public const int Topic = 41989465, OriginalPoster = 62906407;

    private static long Number(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var field) &&
        long.TryParse(field.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : -1;

    private static string Text(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static string Plain(string value, int length)
    {
        static string Strip(string text, string pattern, string replacement) =>
            Regex.Replace(text, pattern, replacement, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant |
                RegexOptions.Singleline, TimeSpan.FromMilliseconds(60));
        string plain = WebUtility.HtmlDecode(value);
        plain = Strip(plain, @"<(script|style|iframe)\b[^>]*>.*?</\1\s*>", "");
        plain = Strip(plain, @"\[img[^\]]*\].*?\[/img\]", " [图片] ");
        plain = Strip(plain, @"<[^>]*>|\[/?(?:[a-z]+|\*)[^\]]*\]|[\p{Cc}\p{Cf}]", " ");
        plain = Strip(plain, @"\s+", " ").Trim();
        if (plain.Length <= length) return plain;
        int cut = char.IsHighSurrogate(plain[length - 1]) ? length - 1 : length;
        return plain[..cut] + "…";
    }

    public static PublicPage? Parse(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > Limit) return null;
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 40 });
            var root = document.RootElement;
            if (Number(root, "code") != 0 || Number(root, "tauthorid") != OriginalPoster) return null;
            long total = Number(root, "vrows"), size = Number(root, "perPage"), page = Number(root, "currentPage");
            if (total is <= 0 or > int.MaxValue || size is < 1 or > 100 ||
                page != Number(root, "totalPage") || page != 1 + (total - 1) / size ||
                !root.TryGetProperty("result", out var posts) || posts.ValueKind != JsonValueKind.Array ||
                posts.GetArrayLength() != 1 + (total - 1) % size) return null;
            int count = posts.GetArrayLength(), remaining = 262144;
            var last = new List<string>(4);
            for (int i = 0; i < count; i++)
            {
                var post = posts[i];
                if (Number(post, "tid") != Topic || Number(post, "pid") < 0 ||
                    Number(post, "lou") != total - count + i ||
                    !post.TryGetProperty("author", out var author) || Number(author, "uid") != OriginalPoster)
                    return null;
                string body = Text(post, "content"), date = Text(post, "postdate");
                if (body.Length > 65536 || date.Length > 100 || (remaining -= body.Length) < 0) return null;
                if (count - i <= 4) last.Add($"{Plain(date, 32)}\n{Plain(body, 420)}");
            }
            return new(Plain(Text(root, "tsubject"), 100), Plain(Text(root, "tauthor"), 40), (int)page, last.ToArray());
        }
        catch (Exception ex) when (ex is JsonException or RegexMatchTimeoutException or InvalidOperationException)
        {
            return null;
        }
    }
}
