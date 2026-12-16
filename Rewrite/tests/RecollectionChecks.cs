using System.Text.Json;
using System.Text.Json.Serialization;
using HBRGOSakiMod.Garden;

namespace HBRGOSakiMod.Tests;

internal static class RecollectionChecks
{
    private static void Require(bool success, string detail)
    {
        if (!success) throw new InvalidDataException("Memory upgrade " + detail);
    }

    internal static void Run()
    {
        var stage = new Backdrop("background", "choice", "thought");
        Require(new Speech("thought", "").PortraitFor(stage) == "thought" &&
            new Speech("thought", "", Portrait: "override").PortraitFor(stage) == "override" &&
            new Speech("dialogue", "").PortraitFor(stage) == "", "portrait fallback");

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
        string runtime = Path.Combine(root, "runtime");
        string books = Path.Combine(runtime, "story/memory_upgrades");
        string previews = Path.Combine(root, "sources/garden/standalone/story/events");
        string[] actors = ["ruka", "tsukasa", "karen", "megumi", "tama"];
        var names = Directory.EnumerateFiles(books, "*.json").Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        Require(actors.All(id => names.Contains(id + ".json")), "recovered file names");
        var images = new HashSet<string>(StringComparer.Ordinal);
        var strict = new JsonSerializerOptions(Recollection.Json) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        int lines = 0, chapters = 0;
        foreach (var actor in actors)
        {
            string json = File.ReadAllText(Path.Combine(books, actor + ".json"));
            var book = Recollection.Parse(actor, json);
            // A preview page may contain branches, rewards and other event-only fields.
            // A forgiving deserializer alone would silently ignore them in a recollection.
            _ = JsonSerializer.Deserialize<Recollection>(json, strict);
            var memory = Gallery.ByActor[actor];
            Require(memory.BelongsTo(Squad.A31) && memory.Limit == 7 && book.Segments.Length == memory.Limit &&
                book.Find(0, "31o") == null && book.Find(8, "31o") == null, actor + " levels");
            using var preview = JsonDocument.Parse(File.ReadAllText(Path.Combine(previews, $"recall_{actor}_preview.json")));
            Require(preview.RootElement.GetProperty("id").GetString() == $"RECALL_{actor.ToUpperInvariant()}_PREVIEW",
                actor + " source preview");
            string background = preview.RootElement.GetProperty("presentation").GetProperty("background").GetString()!;
            var pages = preview.RootElement.GetProperty("pages").EnumerateArray().ToDictionary(p => p.GetProperty("id").GetString()!);
            for (int level = 1; level <= memory.Limit; level++)
            {
                string key = $"{actor}/{level}";
                var chapter = book.Find(level, "31o") ?? throw new InvalidDataException("Missing recollection " + key);
                Require(chapter.Perspectives is ["31o"] && book.Find(level, "31O") == chapter &&
                    book.Find(level, "30a") == null && book.Find(level, "hotaru") == null, key + " perspective");
                // Match R1–R7 by ID. Some source previews have a separate meeting page before R1.
                var page = pages[$"R{level}"];
                var original = page.GetProperty("lines").Deserialize<Speech[]>(Recollection.Json)!;
                static (string, string, string, string) Transcript(Speech l) => (l.Kind, l.Speaker, l.Text, l.Voice);
                Require(chapter.Lines.Select(Transcript).SequenceEqual(original.Select(Transcript)), key + " transcript");
                var backdrop = chapter.Presentation ?? book.Presentation;
                var source = page.TryGetProperty("background", out var bg) && bg.GetString() is { Length: > 0 } path
                    ? path : background;
                Require(backdrop.Background == source.Replace("res://images/story/", "res://images/story/memory_upgrades/"),
                    key + " starting background");
                CheckScene(key, chapter, backdrop, images);
                chapters++;
                lines += chapter.Lines.Length;
            }
        }
        Require(chapters == 35 && lines == 470 && images.Count == 157, $"totals {chapters}/{lines}/{images.Count}");
        CheckImages(runtime, images);
        Console.WriteLine($"      {actors.Length} memory books, {chapters} levels, {lines} lines, {images.Count} images");
    }

    private static void CheckScene(string key, Episode chapter, Backdrop stage, HashSet<string> images)
    {
        void Include(string? path)
        {
            if (!string.IsNullOrEmpty(path)) images.Add(path);
        }
        Include(stage.Background);
        Include(stage.ChoicePortrait);
        Include(stage.ThoughtPortrait);
        foreach (var line in chapter.Lines)
        {
            Include(line.Background);
            Include(line.PortraitFor(stage));
            if ((line.PortraitLayout ?? stage.PortraitLayout) is { } layout)
                Require(layout.Size > 0 && layout.ImageScale > 0, key + " portrait layout");
            foreach (var command in line.Direction ?? []) Include(command.Image);
            foreach (var figure in line.Characters ?? []) images.Add(figure.Image);
        }
    }

    internal static void CheckImages(string runtime, HashSet<string> images)
    {
        // Enumerate the actual case on disk. A mismatched filename may work on macOS but fail in a PCK.
        var paths = Directory.EnumerateFiles(Path.Combine(runtime, "images/story/memory_upgrades"), "*",
                SearchOption.AllDirectories)
            .Select(path => "res://" + Path.GetRelativePath(runtime, path).Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        foreach (string image in images)
        {
            Require(SoundCue.SafeResource(image, "res://images/") && paths.Contains(image), "missing " + image);
            using var file = File.OpenRead(Path.Combine(runtime, image[6..]));
            var header = new byte[24];
            file.ReadExactly(header);
            Require(header[0] == 137 && header.AsSpan(1, 7).SequenceEqual("PNG\r\n\x1a\n"u8) &&
                header.AsSpan(12, 4).SequenceEqual("IHDR"u8), "invalid image " + image);
        }
    }
}
