using System.Text.Json;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Story;

namespace HBRGOSakiMod.Tests;

internal static class MeetingChecks
{
    internal static void Run()
    {
        var scene = new Scene("TAMA", "", "", [new("narration", "", "国见玉", "", "")],
            [new("claim", "Claim", "", "TAMA", new(CardChoices: 3))], ["tama"], Title: "国见玉");
        var book = new StoryBook(1, "NARVY_HBRGO_SAKI", "", "memoryFragments", new([], [], true, []),
            new("default", ""), scene.Id, [scene]);
        const string meeting = """
            {"id":"TAMA","background":"page","lines":[{"kind":"thought","text":"First line"}],
             "choices":[],"metCharacters":["other"]}
            """;
        var copy = book.ForReader(true, path => path.EndsWith("/tama.json", StringComparison.Ordinal) ? meeting : null);
        var reader = new Reading(copy);
        if (reader.Current.Background != "page" || reader.Current.Lines is not [{ Text:"First line" }] ||
            !reader.Met.SequenceEqual(["tama"]) || !reader.Select(0, "claim", out var gift) ||
            gift?.CardChoices != 3 || !reader.Select(1, "claim", out gift) || gift != null ||
            !ReferenceEquals(book.Pages[0], scene) || !ReferenceEquals(book.ForReader(false, Unexpected), book) ||
            !ReferenceEquals(book.ForReader(true, _ => null), book) ||
            !ReferenceEquals(copy.ForReader(true, Unexpected), copy))
            throw new InvalidDataException("Encounter replaced a reward, another perspective or an authored page");
        try
        {
            book.ForReader(true, _ => meeting.Replace("TAMA", "KAREN"));
            throw new InvalidOperationException("An unrelated encounter file was accepted");
        }
        catch (InvalidDataException) { }
        static string Unexpected(string path) => throw new InvalidOperationException("Unexpected encounter read " + path);

        string runtime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../runtime"));
        string events = Path.Combine(runtime, "../sources/garden/standalone/story/events");
        var images = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (actor, count) in new[] { ("tsukasa", 25), ("karen", 23), ("tama", 22) })
        {
            string name = $"story/memory_upgrades/encounters/{actor}.json";
            using var preview = JsonDocument.Parse(File.ReadAllText(Path.Combine(events, $"recall_{actor}_preview.json")));
            var expected = preview.RootElement.GetProperty("pages").EnumerateArray()
                .Single(p => p.GetProperty("id").GetString() == "MEET").GetProperty("lines").Deserialize<Line[]>(Recollection.Json)!;
            var page = JsonSerializer.Deserialize<Scene>(File.ReadAllText(Path.Combine(runtime, name)), Recollection.Json)!;
            static (string, string, string) Transcript(Line l) => (l.Kind, l.Speaker, l.Text);
            if (page.Id != actor.ToUpperInvariant() || page.Lines.Length != count ||
                !expected.Select(Transcript).SequenceEqual(page.Lines.Select(Transcript)) ||
                page.Choices?.Length > 0 || page.MetCharacters?.Length > 0)
                throw new InvalidDataException("Encounter preview " + name);
            if (string.IsNullOrWhiteSpace(page.ChoicePortrait) ||
                new Playback(book.Presentation, page).ChoiceFrame.Portrait != page.ChoicePortrait)
                throw new InvalidDataException("Missing meeting choice portrait " + actor);
            images.Add(page.ChoicePortrait);
            if (!string.IsNullOrEmpty(page.Background)) images.Add(page.Background);
            foreach (var player in page.Characters ?? []) images.Add(player.Image);
            foreach (var line in page.Lines)
            {
                if (!string.IsNullOrEmpty(line.Background)) images.Add(line.Background);
                if (!string.IsNullOrEmpty(line.Portrait)) images.Add(line.Portrait);
                foreach (var player in line.Characters ?? []) images.Add(player.Image);
            }
        }
        if (images.Count != 33) throw new InvalidDataException($"Meeting image count {images.Count}");
        RecollectionChecks.CheckImages(runtime, images);
        Console.WriteLine($"      3 encounter pages, 70 lines, {images.Count} images");
    }

    internal static void Assets(StoryBook original)
    {
        string? id = original.Id switch
        {
            "STUDIO_HBRGO_SAKI" => "TSUKASA",
            "GYM_HBRGO_SAKI" => "KAREN",
            "NARVY_HBRGO_SAKI" => "TAMA",
            _ => null
        };
        string runtime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../runtime"));
        var book = original.ForReader(true, path => File.ReadAllText(Path.Combine(runtime, path)));
        if (id == null)
        {
            if (!ReferenceEquals(book, original)) throw new InvalidDataException("Unexpected encounter " + book.Id);
            return;
        }
        var source = original.Page(id);
        var page = book.Page(id);
        if (source.Lines.Length != 1 || page.Lines.Length <= 1 || !ReferenceEquals(page.Choices, source.Choices) ||
            !ReferenceEquals(page.MetCharacters, source.MetCharacters) ||
            original.Pages.Any(p => p.Id != id && !ReferenceEquals(book.Page(p.Id), p)))
            throw new InvalidDataException("Encounter changed event routing " + id);
        StoryStageChecks.Page(book, page, []);
        var reader = new Reading(book);
        var choice = reader.Current.Choices.Single(c => c.NextPage == id);
        if (!reader.Select(0, choice.Id, out _) || reader.Current != page ||
            !reader.Select(1, "TAKE_REWARD", out var award) || award != source.Choices.Single().Rewards ||
            reader.Current.Id != source.Choices.Single().NextPage || !reader.Met.Contains(id.ToLowerInvariant()))
            throw new InvalidDataException("Encounter progress " + id);
    }
}
