using HBRGOSakiMod.Story;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

internal static class StoryChecks
{
    internal static void Run()
    {
        if (MemoryDraw.Classify(0, 2, true) != StoryPoint.Ceremony ||
            MemoryDraw.Classify(0, 2, false) != StoryPoint.Ordinary ||
            MemoryDraw.Classify(1, 2, true) != StoryPoint.Ordinary ||
            MemoryDraw.Classify(0, 3, true) != StoryPoint.Memory ||
            MemoryDraw.Classify(2, 9, true) != StoryPoint.Memory ||
            MemoryDraw.Classify(3, 9, true) != StoryPoint.Ordinary)
            throw new InvalidDataException("Ceremony gateways must remain question marks.");
        var queue = new List<string> { "one", "memory", "two", "ceremony", "three" };
        int cursor = MemoryDraw.FilterQueue(queue, 7, item => item is "memory" or "ceremony");
        if (cursor != 4 || !queue.SequenceEqual(["one", "two", "three"]) || queue[cursor % queue.Count] != "two")
            throw new InvalidDataException("Dedicated stories changed the next ordinary event.");
        string[] pool = ["a", "b", "c"];
        if (MemoryDraw.Choose(pool, ["a"], _ => true, true, () => .2f) != "b" ||
            MemoryDraw.Choose(pool, [], _ => true, false, () => .3f) != null ||
            MemoryDraw.Choose(pool, [], _ => false, true, () => throw new Exception()) != null)
            throw new InvalidDataException("Weighted memories");
        var first = new Scene("start", "", "", [new("dialogue", "A", new string('a', 140), "", ""),
            new("thought", "", "B", "", "")], [new("next", "", "", "start", new Award("All", 2))], ["anon"]);
        var book = new StoryBook(1, "s", "", "memoryFragments", new(["HbrgoSaki31O"], [1], true, ["joined"]),
            new("", ""), "start", [first]);
        var reader = new Reading(book);
        if (reader.Select(0, "absent", out _) ||
            !reader.Select(0, "next", out var reward) || reward?.Apply(new SenseRun()).Levels.Sum != 12 ||
            reader.Select(0, "next", out _) || !reader.Select(1, "next", out reward) || reward != null)
            throw new InvalidDataException("Repeated page awards or stale dialogue.");
        StoryStageChecks.Run(book);
        MeetingChecks.Run();
        string[] party = ["HbrgoSaki31O"];
        if (!book.Eligible(1, party, [StoryBook.Prefix+"joined"]) || book.Eligible(2, party, ["joined"]) ||
            book.Eligible(1, party, []) || book.Eligible(1, party, ["joined", "s"]) ||
            !book.Eligible(1, party, ["joined", "s"], true)) throw new InvalidDataException("Story gates.");
    }

    internal static void Registration(Type storyEvent, IReadOnlyDictionary<string, Type> models)
    {
        // Shared events are registered by type. BaseLib's CustomID alone cannot
        // predict the ID that RitsuLib writes to the run's visited events.
        var registry = storyEvent.BaseType!.Assembly.GetType("STS2RitsuLib.Content.ModContentRegistry", true)!;
        var entry = registry.GetMethod("GetFixedPublicEntry", [typeof(string), typeof(Type)])!
            .CreateDelegate<Func<string, Type, string>>();
        foreach (string name in StoryBook.Names)
        {
            string expected = StoryBook.Prefix + name;
            var type = models[expected];
            string actual = entry("HBRGOSakiMod", type);
            if (!type.IsSubclassOf(storyEvent) || actual != expected)
                throw new InvalidDataException($"{type.Name} registers as {actual}, expected {expected}");
        }
        Console.WriteLine($"PASS  {StoryBook.Names.Length} RitsuLib story IDs match the scripts");
    }

    private static void CheckUnlocks(StoryBook book)
    {
        string ceremony = StoryBook.Prefix + StoryBook.Ceremony;
        foreach (var hero in new[] { "HbrgoSaki31O", "HbrgoSaki30A", "HbrgoHotaru" })
        {
            if (book.Id == StoryBook.Ceremony &&
                (!book.Eligible(1, [hero], []) || book.Eligible(1, [hero], [ceremony])))
                throw new InvalidDataException($"{hero} must see the joining ceremony once in act 1");
            if (!book.IsMemory) continue;
            if (book.Eligible(1, [hero], [], replay: true) || !book.Eligible(1, [hero], [ceremony]) ||
                !book.Eligible(2, [hero], [ceremony], replay: true) || !book.Eligible(3, [hero], [ceremony], replay: true))
                throw new InvalidDataException($"{book.Id} should unlock after the ceremony for {hero}");
        }
    }

    internal static void Assets(string directory)
    {
        int pages = 0, lines = 0, branches = 0, fights = 0;
        int memories = 0;
        var art = new HashSet<string> { Playback.Atlas, Playback.Pill, Playback.Highlight };
        int poses = 0, actors = 0, empty = 0, links = 0;
        foreach (string name in StoryBook.Names)
        {
            var book = StoryBook.Read(name, File.ReadAllText(Path.Combine(directory, StoryBook.FileName(name))));
            CheckUnlocks(book);
            if (book.IsMemory) memories++;
            MeetingChecks.Assets(book);
            var todo = new Queue<string>();
            todo.Enqueue(book.StartPage);
            HashSet<string> seen = [];
            while (todo.TryDequeue(out var next))
            {
                if (!seen.Add(next)) continue;
                var page = book.Page(next);
                pages++;
                lines += page.Lines.Length;
                StoryStageChecks.Page(book, page, art);
                if (page.Combined) links++;
                poses += page.Lines.Count(line => line.Characters is { Length: > 0 });
                actors += page.Lines.Sum(line => line.Characters?.Length ?? 0);
                empty += page.Lines.Count(line => line.Characters is { Length: 0 });
                foreach (var branch in page.Choices)
                {
                    branches++;
                    if (!string.IsNullOrEmpty(branch.Combat)) fights++;
                    _ = branch.Rewards.Apply(new SenseRun());
                    todo.Enqueue(branch.NextPage);
                }
            }
            if (seen.Count != book.Pages.Length) throw new InvalidDataException(name + " unreachable pages");
        }
        if (memories != 6) throw new InvalidDataException($"Expected six memories, found {memories}");
        Console.WriteLine("PASS  Joining ceremony unlocks six memories for 31O, 30A and Hotaru");
        var index = Path.GetFullPath(Path.Combine(directory, "../../../index.tsv"));
        var files = File.ReadLines(index).Select(row => row.Split('\t')[2]).ToHashSet(StringComparer.Ordinal);
        foreach (string path in art)
            if (!Garden.SoundCue.SafeResource(path, "res://images/") ||
                !files.Contains(path[6..]) && !files.Contains(path[6..] + ".import"))
                throw new InvalidDataException("Missing story image " + path);
        if (poses != 21 || actors != 27 || empty != 9 || links != 1)
            throw new InvalidDataException($"Story stage totals {poses}/{actors}/{empty}/{links}");
        Console.WriteLine($"PASS  {art.Count} story images, {poses} cast changes, {actors} actors, {empty} clears, 9 linked choices");
        if (fights != 1 || branches != 143 || lines != 267 || pages != 88) throw new InvalidDataException($"Story totals {pages}/{lines}/{branches}/{fights}");
        Console.WriteLine($"PASS  {StoryBook.Names.Length} story assets, {pages} pages, {lines} lines, {branches} choices");
    }
}
