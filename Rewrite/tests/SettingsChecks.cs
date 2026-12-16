using HBRGOSakiMod.Settings;

namespace HBRGOSakiMod.Tests;

internal static class SettingsChecks
{
    internal static void Run()
    {
        CheckBulletin();
        foreach (var (text, expected) in new (string, int)[]
            { (" 57％",57), (" 9.5 % ",10), ("1,000%",1000), ("1.75e2",175), ("-8",0), ("1001",1000) })
            if (!SettingsInput.TryPercent(text, out int value) || value != expected)
                throw new InvalidDataException("Incorrect percentage for " + text);
        foreach (string? bad in new[] { null, "", "%", "32%%", "NaN", "-Infinity", "1e333", "some text" })
            if (SettingsInput.TryPercent(bad, out _)) throw new InvalidDataException("Accepted " + bad);

        foreach (var (size, direction, factor, expected) in new (int,int,float,int)[]
            { (150,1,1,160), (150,-1,.01f,149), (200,1,float.NaN,210), (150,1,12,250),
              (395,1,1,400), (50,-1,2,50), (int.MinValue,-1,2,50), (int.MaxValue,0,1,400) })
            if (SettingsInput.Resize(size, direction, factor) != expected)
                throw new InvalidDataException("Broken HP/DP resizing");
    }

    private static void CheckBulletin()
    {
        if (Bulletin.Rules.Count != 13 || !Bulletin.Rules.Any(rule => rule.Contains("2026")))
            throw new InvalidDataException("Challenge rules are incomplete");
        static byte[] Page(int author = PublicPage.OriginalPoster, int topic = PublicPage.Topic,
            int page = 2, int start = 5, string? message = null) =>
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                code = "0", tauthorid = "62906407", currentPage = page, totalPage = 2, perPage = 5,
                vrows = 10, tauthor = "楼主", tsubject = "离线测试",
                result = Enumerable.Range(start, 5).Select(i => new
                {
                    tid = topic, pid = 1024 + i, lou = i, author = new { uid = author },
                    postdate = "2026", content = message ?? $"<b>post-{i}</b>[img]test.png[/img]<script>bad</script>"
                })
            });
        var view = PublicPage.Parse(Page());
        if (view is not { Page: 2, Excerpts.Length: 4 } || !view.Excerpts[0].Contains("post-6") ||
            view.Excerpts.Any(text => text.Contains("test.png") || text.Contains("bad") || text.Contains('<')))
            throw new InvalidDataException("Author-only excerpts did not become plain text");
        foreach (byte[] invalid in new[] { Page(10), Page(topic: 42), Page(page: 1), Page(start: 3),
            Page(message: new string('a', 65537)), new byte[PublicPage.Limit + 1], "[]"u8.ToArray() })
            if (PublicPage.Parse(invalid) != null) throw new InvalidDataException("Accepted malformed post list");
    }
}
