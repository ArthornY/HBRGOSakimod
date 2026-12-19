using System.Globalization;

namespace HBRGOSakiMod.Story;

public sealed record PortraitLayout(float X = 46, float Y = 672, float Size = 184,
    float ImageScale = 1, float ImageOffsetX = 0, float ImageOffsetY = 0);

public readonly record struct Bounds(float X, float Y, float Width, float Height);

// All text bounds are relative to the clickable part of the pill, excluding its glow.
public readonly record struct AnswerLayout(float Width, bool HasDetails, bool HasVotes)
{
    public const float Height = 149;
    private float TextWidth => Width - 2 * 72 - (HasVotes ? 60 : 0);
    public Bounds Title => HasDetails ? new(72, 8, TextWidth, 58) : new(72, 12, TextWidth, Height - 24);
    public Bounds Details => new(72, 70, TextWidth, 68);
    public Bounds Votes => new(Width - 120, 48, 96, 52);
}

public sealed record Actor(string Id, string Image, float X, float Y, float Height, bool FlipX = false, float Opacity = 1)
{
    public Bounds Place(float width, float height)
    {
        if (height <= 0 || width <= 0 || Height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        float span = Height * width / height;
        return new(X - span / 2, Y - Height, span, Height);
    }
}

public sealed record Frame(string Background, IReadOnlyList<Actor> Cast, string Portrait, PortraitLayout Layout,
    string Speaker, string Text, bool Thought, int Line);

/// <summary>The reader owns its playback position. Only a real branch changes the shared event.</summary>
public sealed class Playback
{
    public const string Atlas = "res://images/ui/library/hbr_original_ui_atlas.png";
    public const string Pill = "res://images/ui/joining_ceremony/choice_pill.png";
    public const string Highlight = "res://images/ui/joining_ceremony/choice_pill_selected.png";
    public const int ChoicesPerPage = 3;
    private readonly List<Frame> frames = [];
    private readonly Scene scene;
    private readonly bool claim;
    private int[] boundaries = [];
    private double delay;
    private double count;
    public int Position { get; private set; }
    public int Length => frames.Count;
    public int Revision { get; private set; }
    public bool AtOptions => Position == Length;
    public int OptionPage { get; private set; }
    public int OptionPages => scene.Combined ? 1 : Math.Max(1, (scene.Choices.Length + ChoicesPerPage - 1) / ChoicesPerPage);
    public IEnumerable<int> OptionIndices => Enumerable.Range(0, scene.Choices.Length)
        .Skip(OptionPage * ChoicesPerPage).Take(ChoicesPerPage);
    public int? Left { get; private set; }
    public int? Right { get; private set; }
    public int? Combination => Left * 3 + Right;
    public bool Submitted { get; private set; }
    public Frame ChoiceFrame { get; }
    public Frame Current => AtOptions ? ChoiceFrame : frames[Position];
    public bool Complete => AtOptions || count >= boundaries.Length;
    public string Revealed => Complete ? Current.Text : Current.Text[..boundaries[(int)count]];

    public Playback(Display display, Scene scene, Func<string, bool>? fits = null,
        bool offerClaim = false, bool claimed = false)
    {
        this.scene = scene;
        claim = offerClaim;
        string image = string.IsNullOrWhiteSpace(scene.Background) ? display.Background : scene.Background;
        var layout = display.PortraitLayout ?? new PortraitLayout();
        var cast = scene.Characters ?? [];
        for (int i = 0; i < scene.Lines.Length; i++)
        {
            var line = scene.Lines[i];
            if (!string.IsNullOrWhiteSpace(line.Background)) image = line.Background;
            // A missing cast carries the last pose forward. An empty cast clears the stage.
            cast = line.Characters ?? cast;
            bool thought = line.Kind == "thought";
            var face = !string.IsNullOrWhiteSpace(line.Portrait) ? line.Portrait :
                thought ? display.ThoughtPortrait : "";
            foreach (string part in Split(line.Text.Replace("\r", ""), fits))
                frames.Add(new(image, cast, face, line.PortraitLayout ?? layout, line.Speaker, part, thought, i));
        }
        ChoiceFrame = new(image, cast, scene.ChoicePortrait ?? display.ChoicePortrait, layout, "", scene.ChoicePrompt, false, -1);
        Seek(claimed ? Length : 0);
    }

    public static IEnumerable<string> Split(string text, Func<string, bool>? fits)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        if (fits == null || fits(text)) { yield return text; yield break; }
        var stops = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToArray();
        int start = 0;
        while (start < stops.Length - 1)
        {
            int end = start + 1;
            while (end + 1 < stops.Length && fits(text[stops[start]..stops[end + 1]])) end++;
            yield return text[stops[start]..stops[end]];
            start = end;
            while (start < stops.Length - 1 && text[stops[start]] == '\n') start++;
        }
    }

    private void Seek(int index)
    {
        Position = index;
        boundaries = AtOptions ? [] : StringInfo.ParseCombiningCharacters(Current.Text);
        count = delay = 0;
        OptionPage = 0;
        Left = Right = null;
        Revision++;
    }

    public bool Tick(double delta, bool accelerate)
    {
        if (AtOptions || Submitted || delta <= 0) return false;
        if (!Complete)
        {
            int was = (int)count;
            count = Math.Min(boundaries.Length, count + delta * (accelerate ? 1600 : 42));
            return was != (int)count;
        }
        if (!accelerate) delay = 0;
        else if ((delay += delta) >= .08) return Next();
        return false;
    }

    public bool Next()
    {
        if (AtOptions || Submitted) return false;
        if (!Complete) count = boundaries.Length;
        else Seek(Position + 1);
        return true;
    }

    public bool Back()
    {
        if (Submitted || Position == 0) return false;
        Seek(Position - 1);
        count = boundaries.Length;
        return true;
    }

    public bool Turn(int direction)
    {
        if (Submitted || !AtOptions || direction is not (1 or -1)) return false;
        int page = OptionPage + direction;
        if (page < 0 || page >= OptionPages) return false;
        OptionPage = page;
        Revision++;
        return true;
    }

    public bool Link(bool right, int row)
    {
        if (Submitted || !AtOptions || !scene.Combined || row is < 0 or > 2 || right && Left == null) return false;
        if (right) Right = row;
        else { Left = row; Right = null; }
        Revision++;
        return true;
    }

    public bool ResetLink()
    {
        if (Submitted || !AtOptions || !scene.Combined) return false;
        Left = Right = null;
        Revision++;
        return true;
    }

    public bool Submit(int revision, int index)
    {
        if (!AtOptions || Submitted || revision != Revision) return false;
        bool valid = scene.Choices.Length == 0 ? index == (claim ? 0 : -1) :
            scene.Combined ? index == Combination : OptionIndices.Contains(index);
        if (valid) Submitted = true;
        return valid;
    }

    public void Retry()
    {
        if (!Submitted) return;
        Submitted = false;
        Revision++;
    }
}
