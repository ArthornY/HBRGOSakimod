using System.Text.Json.Nodes;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Shared;
using HBRGOSakiMod.Story;
using HBRGOSakiMod.ThirtyA;
using HBRGOSakiMod.World;

namespace HBRGOSakiMod.Tests;

internal static class AssetChecks
{
    // The two options are used by seven source cards. Only Chihaya draws a form card.
    private static IEnumerable<(string Key, string Text)> FormText(string locale)
    {
        foreach (var (id, zh, en) in new[]
        {
            ("REPTURE_BOW_CHOICE_HBRGO_SAKI", "Rapture-弓", "Rapture — Bow"),
            ("REPTURE_DUAL_SWORDS_CHOICE_HBRGO_SAKI", "Rapture-双剑", "Rapture — Dual Swords")
        })
        {
            yield return (id + ".title", locale == "zhs" ? zh : en);
            yield return (id + ".description", locale == "zhs" ? $"进入[gold]{zh}[/gold]。" : $"Enter [gold]{en}[/gold].");
        }
    }

    internal static void CheckFormText()
    {
        foreach (var locale in new[] { "zhs", "eng" })
        {
            string path = Path.Combine(AppContext.BaseDirectory, "../../../../runtime/HBRGOSakiMod/localization", locale, "cards.json");
            var cards = JsonNode.Parse(File.ReadAllText(path))!;
            foreach (var (key, text) in FormText(locale))
                if (cards[key]?.ToString() != text) throw new InvalidDataException($"{locale} {key}");
        }
    }

    // These are the non-code changes needed in addition to the repository's
    // existing assets. Source images are decoded PNGs, not imported textures.
    private static void CheckRecoveredFiles(string text)
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../runtime"));
        string local = Path.Combine(root, "HBRGOSakiMod/localization");
        var files = Directory.GetFiles(local, "*.json", SearchOption.AllDirectories);
        if (files.Length != 16) throw new InvalidDataException("Incomplete localization changes");
        foreach (string file in files.Append(Path.Combine(root, "HBRGOSakiMod.json")))
        {
            var reference = Path.Combine(text, Path.GetRelativePath(root, file));
            var actual = JsonNode.Parse(File.ReadAllText(file))!;
            var baseline = JsonNode.Parse(File.ReadAllText(reference))!;
            if (Path.GetFileName(file) == "cards.json" && Directory.GetParent(file)!.Name is "zhs" or "eng")
                foreach (var (key, value) in FormText(Directory.GetParent(file)!.Name))
                    baseline[key] = value;
            if (Path.GetFileName(file) == "HBRGOSakiMod.json")
            {
                // A package increments the source version. The Workshop fixture stays pinned.
                if (!Version.TryParse(actual["version"]?.ToString(), out var current) || current.Revision < 0 ||
                    current < Version.Parse(baseline["version"]!.ToString()))
                    throw new InvalidDataException("Invalid package version");
                actual["version"] = baseline["version"]!.ToString();
                if (actual["min_game_version"] != null)
                {
                    if (!Version.TryParse(actual["min_game_version"]!.ToString(), out _))
                        throw new InvalidDataException("Invalid game version");
                    actual.AsObject().Remove("min_game_version");
                }
                // The split RitsuLib runtime needs a newer dependency than the original release.
                foreach (var dependency in actual["dependencies"]!.AsArray())
                {
                    var original = baseline["dependencies"]!.AsArray().Single(d =>
                        d!["id"]!.ToString() == dependency!["id"]!.ToString())!;
                    var minimum = Version.Parse(original["min_version"]!.ToString());
                    if (!Version.TryParse(dependency!["min_version"]?.ToString(), out var required) || required < minimum)
                        throw new InvalidDataException("Invalid minimum dependency version");
                    dependency["min_version"] = minimum.ToString();
                }
            }
            if (!JsonNode.DeepEquals(actual, baseline))
                throw new InvalidDataException("Workshop JSON differs: " + file);
        }
        const string scene = "scenes/rest_site/characters/hbrgo_saki_31o_rest_site.tscn";
        string content = File.ReadAllText(Path.Combine(root, scene));
        const string binding = "Core/Nodes/RestSite/NHBRGOSaki31ORestSiteCharacter.cs";
        if (!content.Contains("res://" + binding) || !File.Exists(Path.Combine(root, binding)))
            throw new InvalidDataException("Missing rest-site script");
        foreach (string key in new[] { "31o_rest", "31o_rest_shadow", "magic_sword" })
        {
            string path = $"images/characters/hbrgo_saki_{key}.png";
            string image = Path.Combine(root, path);
            using var source = File.OpenRead(image);
            var header = new byte[24];
            source.ReadExactly(header);
            if (header[0] != 137 || !header.AsSpan(1, 7).SequenceEqual("PNG\r\n\x1a\n"u8) ||
                !header.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
                !File.ReadAllText(image + ".import").Contains("res://" + path) ||
                key != "magic_sword" && !content.Contains("res://" + path))
                throw new InvalidDataException("Invalid or misbound portrait " + path);
        }
        Console.WriteLine("PASS  Source asset changes (manifest, 16 locale files, 3 textures, rest-site scene)");
    }

    internal static void Run(string staging)
    {
        var text = Path.Combine(staging, "text");
        CheckRecoveredFiles(text);
        var directory = Path.Combine(text, "story", "events");
        StoryChecks.Assets(directory);
        GardenChecks.AssetDirectory = Path.Combine(text, "data");

        static string Normalize(string path) =>
            path.EndsWith(".import", StringComparison.Ordinal) ? path[..^7] :
            path.EndsWith(".remap", StringComparison.Ordinal) ? path[..^6] : path;
        var index = File.ReadLines(Path.Combine(staging, "index.tsv"))
            .Select(row => Normalize(row.Split('\t')[2])).ToHashSet(StringComparer.Ordinal);
        var missing = new SortedSet<string>();
        void Check(string path)
        {
            string local = path.StartsWith("res://", StringComparison.Ordinal) ? path[6..] : path;
            if (!index.Contains(local)) missing.Add(local);
        }
        SceneChecks.CheckResources(Check);
        WorkshopHudChecks.Assets(Check, index);
        StoryEffectsChecks.Run(Path.Combine(text, "data"), Check);
        foreach (var rune in new[] { "doubleSwordsDouble", "changingSkyAspect", "anoko", "actuallyCancer" })
            Check($"images/relics/{rune}Rune.png");
        int portraits = 0;
        void Face(string name)
        {
            Check("images/packed/card_portraits/hbrgo_saki/" + name);
            portraits++;
        }
        foreach (var card in Deck.Definitions.Values)
            foreach (var form in new[] { Form.Normal, Form.Bow, Form.Dual }) Face(Portraits.Face(card, form));
        foreach (var sheet in Songs.All) Face(Portraits.Face(sheet));
        foreach (var shared in SharedCatalog.Order) Face(shared.Portrait);
        foreach (var card in Gallery.All) Face(card.Portrait);
        Face("phantom_white.tres");
        Face("recall_hbrgo_saki.png");
        Face("amnesia_hbrgo_saki.png");
        Face("red_crimson_extra_strike_hbrgo_saki_meme.png");
        Check("images/packed/card_portraits/hbrgo_hotaru/default_hotaru.jpg");
        foreach (var foe in Bestiary.Enemies) Check("scenes/creature_visuals/" + Portraits.Scene(foe.Id) + ".tscn");
        foreach (var gun in Enum.GetNames<Hotaru.Gun>())
            Check("scenes/creature_visuals/hotaru_cannon_" + gun.ToLowerInvariant() + ".tscn");
        foreach (string id in StoryBook.Names)
        {
            var file = StoryBook.FileName(id);
            Check("story/events/" + file);
            var book = StoryBook.Read(id, File.ReadAllText(Path.Combine(directory, file)));
            Check(book.Presentation.Background);
        }
        if (missing.Count > 0) throw new InvalidDataException("Missing PCK assets " + string.Join(", ", missing));
        Console.WriteLine($"PASS  PCK paths for {portraits + 1} portrait combinations, 48 creature scenes and 9 story backgrounds");
    }
}
