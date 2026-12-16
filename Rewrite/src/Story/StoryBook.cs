using System.Text.Json;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Story;

public sealed record Gate(string[] PartyCharacters, int[] Acts, bool OncePerRun, string[] AfterEventIds);
public sealed record Display(string Background, string ChoicePortrait, string ThoughtPortrait = "",
    PortraitLayout? PortraitLayout = null, string DialogueStyle = "original");
public sealed record Line(string Kind, string Speaker, string Text, string Portrait, string Background,
    PortraitLayout? PortraitLayout = null, Actor[]? Characters = null)
{
    public string Caption => string.IsNullOrWhiteSpace(Speaker) ? Text : $"【{Speaker}】{Text}";
}
public sealed record Award(string Sense = "", int SenseAmount = 0, int CardChoices = 0, string CardRarity = "",
    int Potions = 0, int CardRemovals = 0, int CardUpgrades = 0, bool HealFull = false, int MaxDp = 0)
{
    public SenseRun Apply(SenseRun run)
    {
        if (SenseAmount == 0) return run;
        Sense[] targets = Sense == "All" ? Enum.GetValues<Sense>() : [Enum.Parse<Sense>(Sense)];
        foreach (var target in targets)
            for (int i = 0; i < SenseAmount; i++) run = run.Increase(target) ?? run;
        return run;
    }
}

public sealed record Branch(string Id, string Text, string Description, string NextPage, Award Rewards, string? Combat = null);
public sealed record Scene(string Id, string ChoicePrompt, string Background, Line[] Lines, Branch[] Choices,
    string[]? MetCharacters, Actor[]? Characters = null, string? Title = null, string? ChoiceMode = null,
    string[]? ChoiceLeft = null, string[]? ChoiceRight = null, string? ChoicePortrait = null)
{
    public bool Combined => ChoiceMode == "combine" && ChoiceLeft is { Length: 3 } &&
        ChoiceRight is { Length: 3 } && Choices.Length == 9;
    public string Caption => string.Join("\n", Lines.Select(l => l.Caption).Append(ChoicePrompt)
        .Where(line => !string.IsNullOrWhiteSpace(line)));
}

public sealed record StoryBook(int SchemaVersion, string Id, string Title, string EventPool, Gate Conditions,
    Display Presentation, string StartPage, Scene[] Pages)
{
    public const string Prefix = "HBRGO_SAKI_MOD_EVENT_";
    public const string Ceremony = "JOINING_CEREMONY_HBRGO_SAKI";
    public const string Door = "INSIDETHEDOOR_HBRGO_SAKI";
    public const string Rest = "THEBEGINNING_HBRGO_SAKI";
    public static readonly string[] Names = [Ceremony, "CAFE_HBRGO_SAKI", "CINEMA_HBRGO_SAKI", "GYM_HBRGO_SAKI",
        "LIBRARY_HBRGO_SAKI", "NARVY_HBRGO_SAKI", "STUDIO_HBRGO_SAKI", Rest, Door];
    public static string FileName(string id) => id.ToLowerInvariant() + ".json";
    public Scene Page(string id) => Pages.Single(p => p.Id == id);
    public IEnumerable<string> EncounterPreview(Scene current, Branch branch)
    {
        var seen = new HashSet<string>();
        var actors = new HashSet<string>();
        for (var page = current; seen.Add(page.Id);)
        {
            foreach (var id in page.MetCharacters ?? [])
                if (actors.Add(id)) yield return id;
            if (page == current) page = Page(branch.NextPage);
            else if (page.Choices is [var step]) page = Page(step.NextPage);
            else yield break;
        }
    }

    public bool IsMemory => EventPool == "memoryFragments" && Id != Rest;
    public bool IsShared => !IsMemory || Id == Door || Pages.Any(p => p.Choices.Any(c => !string.IsNullOrEmpty(c.Combat)));
    public Scene? AfterBattle(string encounter)
    {
        if (string.IsNullOrEmpty(encounter)) return null;
        var destinations = Pages.SelectMany(scene => scene.Choices)
            .Where(branch => branch.Combat == encounter).Select(branch => branch.NextPage).Distinct().ToArray();
        return destinations is [var id] ? Page(id) : null;
    }
    public bool Eligible(int act, IEnumerable<string> heroes, IEnumerable<string> completed, bool replay = false)
    {
        var visited = completed.Select(v => v.StartsWith(Prefix, StringComparison.Ordinal) ? v[Prefix.Length..] : v).ToHashSet();
        return (Conditions.Acts.Length == 0 || Conditions.Acts.Contains(act)) &&
            (Conditions.PartyCharacters.Length == 0 || Conditions.PartyCharacters.Intersect(heroes).Any()) &&
            (replay || !Conditions.OncePerRun || !visited.Contains(Id)) && Conditions.AfterEventIds.All(visited.Contains);
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private sealed record Meeting(string Id, string Background, Actor[]? Characters, Line[] Lines, string? ChoicePortrait);

    // Only replace a name-only placeholder in this reader's copy. The host event owns
    // the choices, rewards, and met-character IDs even when the preview has its own.
    public StoryBook ForReader(bool is31O, Func<string, string?> read)
    {
        if (!is31O) return this;
        string? actor = Id switch
        {
            "STUDIO_HBRGO_SAKI" => "tsukasa",
            "GYM_HBRGO_SAKI" => "karen",
            "NARVY_HBRGO_SAKI" => "tama",
            _ => null
        };
        if (actor == null) return this;
        string id = actor.ToUpperInvariant();
        int index = Array.FindIndex(Pages, p => p.Id == id);
        if (index < 0 || Pages[index] is not
            { Lines: [{ Kind: "narration", Text: var label }], MetCharacters: [var met] } placeholder ||
            label != placeholder.Title || met != actor) return this;
        string path = $"story/memory_upgrades/encounters/{actor}.json";
        if (read(path) is not { } data) return this;
        var meeting = JsonSerializer.Deserialize<Meeting>(data.TrimStart('\uFEFF'), Options);
        if (meeting is not { Lines.Length: > 0 } || meeting.Id != id ||
            meeting.Lines.Any(l => l?.Text == null || l.Characters?.Any(a => a == null) == true) ||
            meeting.Characters?.Any(a => a == null) == true || meeting.Lines.All(l => string.IsNullOrWhiteSpace(l.Text)))
            throw new InvalidDataException(path);
        Scene[] pages = [.. Pages];
        pages[index] = placeholder with
        {
            Background = meeting.Background ?? placeholder.Background,
            Characters = meeting.Characters,
            Lines = meeting.Lines,
            ChoicePortrait = meeting.ChoicePortrait ?? placeholder.ChoicePortrait
        };
        return this with { Pages = pages };
    }

    public static StoryBook Read(string expected, string json)
    {
        var book = JsonSerializer.Deserialize<StoryBook>(json.TrimStart('\uFEFF'), Options);
        if (book is not { SchemaVersion: 1 } || book.Id != expected) throw new InvalidDataException(expected);
        var names = book.Pages.ToDictionary(p => p.Id);
        if (!names.ContainsKey(book.StartPage)) throw new InvalidDataException(book.StartPage);
        foreach (var page in book.Pages)
        {
            var seen = new HashSet<string>();
            foreach (var choice in page.Choices)
                if (!seen.Add(choice.Id) || !names.ContainsKey(choice.NextPage) ||
                    choice.Combat is not (null or "" or "nararaShibaBoss") ||
                    choice.Rewards.SenseAmount > 0 && choice.Rewards.Sense != "All" &&
                        !Enum.TryParse<Sense>(choice.Rewards.Sense, out _))
                    throw new InvalidDataException($"{book.Id}/{page.Id}/{choice.Id}");
        }
        return book;
    }
}

public sealed class Reading(StoryBook book)
{
    private readonly HashSet<(string, string)> paid = [];
    private readonly HashSet<string> met = new(StringComparer.Ordinal);
    public IEnumerable<string> Met => met.Union(Current.MetCharacters ?? []);
    public Scene Current { get; private set; } = book.Page(book.StartPage);
    public int Version { get; private set; }
    public bool Finished => Current.Choices.Length == 0;
    public bool ClaimDue { get; private set; }
    public bool Claimed { get; private set; }

    public bool OfferClaim()
    {
        if (!Finished || Claimed || ClaimDue) return false;
        ClaimDue = true;
        return true;
    }

    public bool EndClaim(int version, bool received)
    {
        if (!ClaimDue || version != Version) return false;
        Claimed = received;
        ClaimDue = !received;
        ++Version;
        return true;
    }

    // The receipt stays spent if a reward succeeded but the next scene or fight failed to open.
    public bool RestorePage(int version, Scene prior)
    {
        if (Version != version + 1 || book.Page(prior.Id) != prior) return false;
        Current = prior;
        ++Version;
        return true;
    }

    public bool Select(int version, string id, out Award? reward)
    {
        reward = null;
        if (Version != version || Current.Choices.SingleOrDefault(b => b.Id == id) is not { } branch) return false;
        if (paid.Add((Current.Id, id))) reward = branch.Rewards;
        met.UnionWith(Current.MetCharacters ?? []);
        Current = book.Page(branch.NextPage);
        ++Version;
        return true;
    }
}
