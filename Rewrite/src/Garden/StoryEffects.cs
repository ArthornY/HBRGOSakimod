using System.Text.Json;
using System.Text.Json.Serialization;

namespace HBRGOSakiMod.Garden;

public sealed record StoryTint(float R,float G,float B);
public sealed record Direction(string Op, string Cue = "", string Voice = "", float Volume = 1,
    float FadeIn = .5f, float FadeOut = .5f, float? Duration = null, string Image = "")
{
    public string Name { get; init; } = "";
    public string Id { get; init; } = "";
    public string Layer { get; init; } = "ForegroundEffect";
    public string Target { get; init; } = "screen";
    public string Scope { get; init; } = "background";
    public string Character { get; init; } = "";
    public string Outfit { get; init; } = "Default";
    public string Expression { get; init; } = "";
    public int Index { get; init; } = 1;
    public string Text { get; init; } = "";
    public string Bubble { get; init; } = "Normal";
    public string Motion { get; init; } = "";
    [JsonPropertyName("direction")] public string Slide { get; init; } = "";
    public string Position { get; init; } = "";
    public bool NoWait { get; init; }
    public bool Enabled { get; init; } = true;
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    public float? Scale { get; init; }
    public float? Offset { get; init; }
    public float Opacity { get; init; } = 1;
    public float Amplitude { get; init; } = 1;
    public float AmplitudeX { get; init; } = 1;
    public float AmplitudeY { get; init; } = 1;
    public float Gray { get; init; }
    public float Sepia { get; init; }
    public string Color { get; init; } = "SepiaColor2";
    public StoryTint? Rgb { get; init; }
    public float Intensity { get; init; }
    public float Blur { get; init; }
    public float EaseIn { get; init; } = 1;
    public float EaseOut { get; init; } = 1;
    public float? DisappearDuration { get; init; }
    public static IReadOnlyList<string> Operations { get; } = Array.AsReadOnly(
        ("scene fadeOut fadeIn whiteOut whiteIn wait crossFade show hide moveBy moveTo scale alpha appear swelling " +
         "shake shakeXY stopShake stageFixBg zoomIn zoomOut panL panR stagePan sepia vignette chromaticAberration " +
         "blur effect effectRemove cutIn bgm bgmStop se env envStop bubbleSeActNoWait bubbleTalkAsync bubbleAngerAsync " +
         "miniCutIn showStill hideStill showBlackTextInMiddle zoomShakeWithEffect showEffectLineWork blink lipSync").Split(' '));
    public bool Supported => Operations.Contains(Op) || Op is "stopBgm" or "stopEnv" or "voice" or "background";
    public float Seconds => Math.Clamp(Duration ?? Op switch
    {
        "fadeOut" or "fadeIn" or "whiteOut" or "whiteIn" or "shake" or "shakeXY" => 1,
        "zoomIn" or "zoomOut" or "panL" or "panR" or "stagePan" => 3,
        "crossFade" => .01f, "show" => .5f, "cutIn" => 2.5f, "appear" or "swelling" => .3f,
        "zoomShakeWithEffect" => .26f, _ => 0
    },0,600);
}

public sealed record StoryEffect(string Kind, string[]? Frames = null, int Fps = 24, bool Loop = false,
    string? Texture = null, int Count = 80, float ParticleSize = 30, float Lifetime = 5,
    string? Filter = null, int[]? Size = null, float[]? Origin = null, string? AliasOf = null)
{
    // Never build an array of decoded 1600x900 textures for a long cut.
    public int FrameAt(double time)
    {
        if (Frames is not { Length:>0 } || Fps <= 0 || time < 0 || !double.IsFinite(time)) return -1;
        double frame = Math.Floor(Fps*time);
        return Loop ? (int)(frame%Frames.Length) : frame < Frames.Length ? (int)frame : -1;
    }
    public IEnumerable<string> Resources => Frames ?? (Texture == null ? [] : [Texture]);
}
public sealed record StoryEffects(int SchemaVersion,Dictionary<string,StoryEffect> Effects)
{
    public StoryEffect? Find(string name) => SchemaVersion == 1 ? Effects.GetValueOrDefault(name) : null;
}

public sealed record BubbleBorder(float Left,float Top,float Right,float Bottom);
public sealed record StoryFont(string Path);
public sealed record StoryVisuals(int SchemaVersion,Dictionary<string,string> Cutins,Dictionary<string,string> MiniCutins,
    bool CutinsFramed,string CutinFrame,string CutinMask,string CutinBackground,string BubbleTalk,string BubbleAngry,
    BubbleBorder BubbleTalkBorder,BubbleBorder BubbleAngryBorder,string BubbleNozzle,string BubbleNozzleAngry,
    Dictionary<string,string> CharacterIds,Dictionary<string,StoryFont> Fonts)
{
    public IEnumerable<string> Resources => Cutins.Values.Concat(MiniCutins.Values).Concat(
        [CutinFrame,CutinMask,CutinBackground,BubbleTalk,BubbleAngry,BubbleNozzle,BubbleNozzleAngry]);
    public string? Portrait(Direction cue)
    {
        if (SchemaVersion != 1) return null;
        if (SoundCue.SafeResource(cue.Image,"res://images/")) return cue.Image;
        var table = cue.Op == "miniCutIn" ? MiniCutins : Cutins;
        string suffix = cue.Op == "miniCutIn" ? $"/{cue.Index:00}" : $"/{cue.Outfit}/{cue.Expression}";
        if (table.TryGetValue(cue.Character+suffix,out var direct)) return direct;
        foreach (var actor in CharacterIds)
            if (actor.Value == cue.Character && table.TryGetValue(actor.Key+suffix,out var mapped)) return mapped;
        return null;
    }

    public static T Parse<T>(string data) where T:class =>
        JsonSerializer.Deserialize<T>(data.TrimStart('\uFEFF'),Recollection.Json) ?? throw new InvalidDataException(typeof(T).Name);
}
