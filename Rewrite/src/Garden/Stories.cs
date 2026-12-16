using System.Text.Json;
using HBRGOSakiMod.Story;

namespace HBRGOSakiMod.Garden;

public sealed record Backdrop(string Background, string ChoicePortrait = "", string ThoughtPortrait = "",
    PortraitLayout? PortraitLayout = null, string DialogueStyle = "original",
    float CharacterFadeDuration = .3f, float ExpressionFadeDuration = .3f);
public sealed record Figure(string Id, string Image, float X = 800, float Y = 900, float Height = 820,
    bool FlipX = false, float Opacity = 1, string VoiceCharacter = "");
public sealed record Speech(string Kind, string Text, string Speaker = "", string Voice = "", string Portrait = "",
    string Background = "", Figure[]? Characters = null, Direction[]? Direction = null, PortraitLayout? PortraitLayout = null)
{
    public string PortraitFor(Backdrop stage) => !string.IsNullOrEmpty(Portrait) ? Portrait :
        Kind == "thought" ? stage.ThoughtPortrait : "";
}
public sealed record Episode(int Level, string[] Perspectives, Speech[] Lines, Backdrop? Presentation = null);
public sealed record Recollection(int SchemaVersion, string CharacterId, Backdrop Presentation, Episode[] Segments)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Recollection Parse(string actor, string json)
    {
        var book = JsonSerializer.Deserialize<Recollection>(json.TrimStart('\uFEFF'), Json);
        if (book is not { SchemaVersion: 1, Presentation: not null, Segments: not null } ||
            book.CharacterId != actor || !Gallery.ByActor.ContainsKey(actor)) throw new InvalidDataException(actor);
        ValidateStage(book.Presentation);
        var used = new HashSet<(string, int)>();
        foreach (var episode in book.Segments)
        {
            if (episode is not { Level: >= 1 and <= 7, Lines.Length: > 0, Perspectives.Length: > 0 })
                throw new InvalidDataException(actor);
            if (episode.Presentation != null) ValidateStage(episode.Presentation);
            foreach (var line in episode.Lines)
            {
                if (line == null || line.Kind is not ("narration" or "thought" or "dialogue") || line.Speaker == null ||
                    line.Text == null || (string.IsNullOrWhiteSpace(line.Text) && line.Direction is not { Length: > 0 }) ||
                    !OptionalImage(line.Background) || !OptionalImage(line.Portrait))
                    throw new InvalidDataException($"Invalid dialogue in {actor} level {episode.Level}");
                var ids = new HashSet<string>();
                foreach (var figure in line.Characters ?? [])
                    if (figure == null || string.IsNullOrWhiteSpace(figure.Id) || !ids.Add(figure.Id) ||
                        !SoundCue.SafeResource(figure.Image, "res://images/") || !float.IsFinite(figure.Height) ||
                        figure.Height <= 0 || !float.IsFinite(figure.X) || !float.IsFinite(figure.Y) ||
                        figure.Opacity is not (>= 0 and <= 1))
                        throw new InvalidDataException($"Invalid cast in {actor} level {episode.Level}");
                foreach (var command in line.Direction ?? [])
                    if (command is not { Supported: true } || !OptionalImage(command.Image))
                        throw new InvalidDataException("Invalid story operation " + command?.Op);
            }
            foreach (var perspective in episode.Perspectives)
                if (perspective?.ToLowerInvariant() is not ("31o" or "30a" or "hotaru") ||
                    !used.Add((perspective.ToLowerInvariant(), episode.Level))) throw new InvalidDataException(actor);
        }
        return book;
    }
    private static bool OptionalImage(string? path) => string.IsNullOrEmpty(path) || SoundCue.SafeResource(path, "res://images/");
    private static void ValidateStage(Backdrop stage)
    {
        if (!SoundCue.SafeResource(stage.Background, "res://images/") || !OptionalImage(stage.ChoicePortrait) ||
            !OptionalImage(stage.ThoughtPortrait) || stage.ExpressionFadeDuration is not (>= 0 and <= 60) ||
            stage.CharacterFadeDuration is not (>= 0 and <= 60))
            throw new InvalidDataException("Invalid story presentation");
    }
    public Episode? Find(int level, string perspective) => Segments.FirstOrDefault(e => e.Level == level &&
        e.Perspectives.Contains(perspective, StringComparer.OrdinalIgnoreCase));
}

public sealed record SoundCue(string Path, int SampleRate, long? LoopStart, long? LoopEnd)
{
    public bool Valid => SafeResource(Path, "res://sounds/") && Path.EndsWith(".ogg", StringComparison.Ordinal)
        && SampleRate > 0 && (LoopStart == null || LoopStart >= 0 && LoopEnd > LoopStart);
    public static bool SafeResource(string? path, string prefix) => !string.IsNullOrWhiteSpace(path) &&
        path.StartsWith(prefix, StringComparison.Ordinal) && !path.Contains("..", StringComparison.Ordinal)
        && !path.Contains('\\') && !path.Contains('\0');
}
public sealed record SoundIndex(Dictionary<string, SoundCue> Cues)
{
    public string? Resolve(string key)
    {
        if (string.IsNullOrEmpty(key) || !key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) return null;
        if (Cues.TryGetValue(key, out var cue)) return cue.Valid ? cue.Path : null;
        return "res://sounds/thirty_one_a_cutin/" + key + ".ogg";
    }
}

public sealed record Interjection(string K, string C, string N, string Cn, string Voice, string[]? Ec,
    string? Drop, string? Cond, bool CondActive, bool ReplyOnly, string? Role, string? Expr = null)
{
    public Member? Speaker => C switch
    {
        "RKayamori" => Member.Ruka, "TTojo" => Member.Tsukasa, "MAikawa" => Member.Megumi,
        "TKunimi" => Member.Tama, "YIzumi" => Member.Yuki, "Karen" or "KAsakura" => Member.Karen, _ => null
    };
    public bool Ready => !string.IsNullOrEmpty(Cn) && string.IsNullOrEmpty(Drop) && string.IsNullOrEmpty(Cond);
}
public sealed record Exchange(bool Def, Interjection[] Steps);
public sealed record Chatter(Interjection[] Lines, Exchange[] Chains)
{
    public Interjection[] Pick(Member member, RosterSet team, bool live, Func<int, int> draw, int raw = 0)
    {
        var eligible = Lines.Where(l => l.Speaker == member && l.Ready && !l.ReplyOnly &&
            (l.Role == "Live") == live).ToArray();
        if (member == Member.Tsukasa && raw > 0)
        {
            string role = raw >= 76 ? "中了" : "没中";
            var reactions = eligible.Where(line => line.Role == role).ToArray();
            if (reactions.Length != 0) eligible = reactions;
        }
        if (eligible.Length == 0) return [];
        var line = eligible[draw(eligible.Length)];
        var pairs = Chains.Where(c => c.Def && c.Steps.Length > 1 && c.Steps[0].K == line.K &&
            c.Steps.Skip(1).All(r => r.Ready && r.Speaker is { } id && team.Has(id))).ToArray();
        if (pairs.Length == 0) return [line];
        return [line, ..pairs[draw(pairs.Length)].Steps.Skip(1)];
    }
}
