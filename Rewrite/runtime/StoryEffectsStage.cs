using Godot;
using HBRGOSakiMod.Garden;
using static HBRGOSakiMod.Runtime.GardenArt;
using ResourceFile = Godot.FileAccess;

namespace HBRGOSakiMod.Runtime;

public partial class StoryEffectsStage : Control
{
    private static readonly Rect2 Canvas = new(0,0,1600,900);
    private static readonly Lazy<StoryEffects?> Catalog = new(() => Read<StoryEffects>("story_effects"));
    private static readonly Lazy<StoryVisuals?> Images = new(() => Read<StoryVisuals>("story_visuals"));
    private static T? Read<T>(string key) where T:class
    {
        string file = $"res://data/{key}.json";
        if (!ResourceFile.FileExists(file)) return null;
        try { return StoryVisuals.Parse<T>(ResourceFile.GetFileAsString(file)); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
        {
            GD.PushWarning("[HBRGOSakiMod] "+file+" "+ex.Message);
            return null;
        }
    }
    internal static Texture2D? Picture(string? path) =>
        SoundCue.SafeResource(path,"res://images/") ? GardenArt.Load(path!) : null;
    private Control world = null!, behind = null!, people = null!, front = null!, overlays = null!;
    private TextureRect scenery = null!;
    private TextureRect? still;
    private ColorRect fade = null!;
    private ShaderMaterial grade = null!;
    private readonly Dictionary<string,TextureRect> actors = [];
    private readonly Dictionary<string,StoryEffectsClip> clips = [];
    private readonly HashSet<string> inverted = [];
    private readonly Dictionary<Control,(Vector2 Amplitude,double Length,double Time,Vector2 Offset)> shaking = [];
    private readonly Dictionary<(ulong,string),Tween> animations = [];
    private Control? transient;
    private float crossFade;
    public override void _Ready()
    {
        ClipContents = true;
        world = At(this,new Control(),Canvas);
        scenery = At(world,new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, PivotOffset = Canvas.Size/2 },Canvas);
        behind = At(world,new Control(),Canvas);
        people = At(world,new Control(),Canvas);
        front = At(world,new Control(),Canvas);
        grade = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            uniform sampler2D screen : hint_screen_texture, filter_linear;
            uniform float desaturate=0.;
            uniform vec3 warmth=vec3(1.07,.74,.43);
            uniform float toning=0.;
            uniform float darken=0.;
            uniform float split=0.;
            uniform bool negative=false;
            void fragment(){
                vec3 pixel=texture(screen,SCREEN_UV).rgb;
                vec2 separation=vec2(.003*split,0.);
                pixel.r=texture(screen,SCREEN_UV-separation).r;
                pixel.b=texture(screen,SCREEN_UV+separation).b;
                vec3 mono=vec3(dot(pixel,vec3(.2126,.7152,.0722)));
                pixel=mix(pixel,mono,desaturate)*mix(vec3(1.),warmth,toning);
                pixel*=1.-darken*smoothstep(.15,.76,distance(UV,vec2(.5)));
                COLOR=vec4(negative ? vec3(1.)-pixel : pixel,1.);
            }
            """ } };
        At(world,new ColorRect { Material=grade },Canvas);
        overlays = At(this,new Control(),Canvas);
        fade = At(this,new ColorRect { Color=Colors.Black,Modulate=Colors.Transparent },Canvas);
    }

    private void To(GodotObject obj,string key,Variant value,float seconds,float easeIn=1,float easeOut=1)
    {
        var id = (obj.GetInstanceId(),key);
        if (animations.Remove(id,out var active) && active.IsValid()) active.Kill();
        if (seconds <= 0) { obj.SetIndexed(key,value); return; }
        Tween animation = obj is Node node ? node.CreateTween() : CreateTween();
        animations[id] = animation;
        animation.TweenProperty(obj,key,value,seconds).SetTrans(Tween.TransitionType.Sine)
            .SetEase(easeIn > easeOut ? Tween.EaseType.In : easeIn < easeOut ? Tween.EaseType.Out : Tween.EaseType.InOut);
        animation.TweenCallback(Callable.From(() => { animations.Remove(id); }));
    }

    private void Background(string path)
    {
        if (Picture(path) is not { } image || scenery.Texture == image) return;
        if (crossFade > 0 && scenery.Texture != null)
        {
            var previous = At(scenery,new TextureRect { Texture=scenery.Texture,
                ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize, StretchMode=scenery.StretchMode },Canvas);
            Expire(previous,0,crossFade);
        }
        scenery.Texture = image;
    }

    internal void Scene(Speech line,Backdrop initial,bool first)
    {
        Background(first && string.IsNullOrEmpty(line.Background) ? initial.Background : line.Background);
        // Portraits belong to the dialogue box. Only an explicit cast replaces the staged figures.
        if (line.Characters is { } cast)
        {
            var changed = new HashSet<string>();
            float Duration(string id) => crossFade > 0 ? crossFade :
                changed.Contains(id) ? initial.ExpressionFadeDuration : initial.CharacterFadeDuration;
            foreach (var entry in actors.ToArray())
            {
                var replacement = cast.FirstOrDefault(f => f.Id == entry.Key);
                if (replacement != null)
                {
                    if (Picture(replacement.Image) == entry.Value.Texture) continue;
                    changed.Add(entry.Key);
                }
                actors.Remove(entry.Key);
                To(entry.Value,"modulate:a",entry.Value.Modulate.A,0);
                Expire(entry.Value,0,Duration(entry.Key));
            }
            foreach (var figure in cast)
            {
                if (Picture(figure.Image) is not { } face) continue;
                float fadeTime = 0;
                if (!actors.TryGetValue(figure.Id,out var actor))
                {
                    actor = At(people,new TextureRect { Texture=face, ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize },default);
                    actors.Add(figure.Id,actor);
                    fadeTime = Duration(figure.Id);
                    actor.Modulate = new Color(1,1,1,0);
                    StoryEffectsFace.Install(actor,figure);
                }
                people.MoveChild(actor,-1);
                float h = Math.Clamp(figure.Height,1,3000);
                actor.FlipH = figure.FlipX;
                actor.Size = new(h * face.GetWidth()/face.GetHeight(),h);
                actor.PivotOffset = new(actor.Size.X/2,h);
                actor.ZIndex = 0;
                shaking.Remove(actor);
                To(actor,"position",new Vector2(figure.X,figure.Y)-actor.PivotOffset,0);
                To(actor,"scale",Vector2.One,0);
                To(actor,"modulate:a",figure.Opacity,fadeTime);
            }
        }
        crossFade = 0;
    }

    private void Camera(Direction d)
    {
        float offset = d.Offset ?? (d.Op == "stagePan" ? -80 : -100);
        float extra = d.Op switch { "panL" or "stagePan" => offset, "panR" => -offset, _ => 0 };
        float zoom = d.Op switch
        {
            "zoomIn" => d.Scale ?? 1.1f, "zoomOut" or "stageFixBg" => 1,
            "zoomShakeWithEffect" => scenery.Scale.X*1.27f, _ => scenery.Scale.X
        };
        float margin = 800*Math.Max(0,zoom-1);
        float shift = d.Position switch { "BG_LEFT" => margin, "BG_RIGHT" => -margin, _ => 0 };
        zoom = Math.Max(zoom,1+Math.Abs(extra)/960);
        To(scenery,"scale",Vector2.One*zoom,d.Seconds);
        To(scenery,"position",new Vector2(shift + extra*5/6,0),d.Seconds);
    }
    private void Actor(Direction d,TextureRect actor)
    {
        Vector2 displacement = new Vector2(d.X,-d.Y)*5/6;
        float time = d.Seconds;
        switch (d.Op)
        {
            case "show": case "hide": case "alpha":
                To(actor,"modulate:a",d.Op == "hide" ? 0f : d.Opacity,time); break;
            case "scale": case "zoomShakeWithEffect":
                To(actor,"scale",Vector2.One*(d.Scale ?? (d.Op == "scale" ? 1 : actor.Scale.X*1.1f)),time); break;
            case "moveBy": case "moveTo":
                var dest = d.Op == "moveBy" ? actor.Position : new Vector2(800,900)-actor.PivotOffset;
                To(actor,"position",dest+displacement,time,d.EaseIn,d.EaseOut);
                actor.ZIndex = Math.Clamp((int)d.Z+(d.Op == "moveBy" ? actor.ZIndex : 0),-5,5);
                break;
            case "appear": case "swelling":
                var start = actor.Position;
                bool rising = d.Op == "appear";
                if (rising) { actor.Position -= displacement; actor.Modulate=new Color(1,1,1,0); }
                To(actor,"position",rising ? start : start+displacement,time);
                To(actor,"scale",actor.Scale*(d.Scale ?? (rising ? 1 : 1.1f)),time);
                To(actor,"modulate:a",rising ? 1f : 0f,d.DisappearDuration ?? time);
                Blur(actor,d.Blur,time);
                break;
            case "blink": case "lipSync":
                if (actor.GetNodeOrNull<StoryEffectsFace>("Face") is { } face)
                {
                    if (d.Op == "blink") face.Blink = d.Enabled;
                    else face.Lip = d.Enabled;
                }
                break;
        }
    }
    private void Blur(TextureRect target,float amount,float duration)
    {
        if (target.Material is not ShaderMaterial material)
        {
            material = StoryChrome.Defocus();
            target.Material = material;
        }
        To(material,"shader_parameter/radius",amount,duration);
    }
    private void RemoveClip(string id)
    {
        if (clips.Remove(id,out var old)) old.QueueFree();
        if (inverted.Remove(id)) grade.SetShaderParameter("negative",inverted.Count != 0);
    }
    private void Effect(Direction d)
    {
        bool composite = d.Op != "effect";
        string key = composite ? "Adventure/LineWork/LineWork" : d.Name;
        string id = d.Op == "zoomShakeWithEffect" ? "lineWork_"+d.Target : d.Id.Length > 0 ? d.Id : "lineWork";
        RemoveClip(id);
        if (Catalog.Value?.Find(key) is not { } effect) { GD.PushWarning("Unknown story effect "+key); return; }
        if (effect.Filter == "invert")
        {
            inverted.Add(id);
            grade.SetShaderParameter("negative",true);
            return;
        }
        var layer = d.Layer == "BG" ? behind : front;
        var size = effect.Size is [var w,var h] ? new Vector2(w,h) : Canvas.Size;
        var origin = effect.Origin is [var x,var y] ? new Vector2(x,y) : Vector2.Zero;
        var clip = At(layer,new StoryEffectsClip { Scale=Vector2.One*(d.Scale ?? (composite ? .8f : 1f)) },
            new(new Vector2(d.X,d.Y)-origin,size));
        clip.Begin(effect,actors.GetValueOrDefault(d.Target));
        clips[id] = clip;
    }

    public override void _Process(double delta)
    {
        foreach (var (node,state) in shaking.ToArray())
        {
            if (!GodotObject.IsInstanceValid(node)) { shaking.Remove(node); continue; }
            node.Position -= state.Offset;
            double t = state.Time+delta;
            if (t >= state.Length) { shaking.Remove(node); continue; }
            Vector2 tremor = state.Amplitude*new Vector2(Mathf.Sin((float)t*71),Mathf.Cos((float)t*97))*6;
            node.Position += tremor;
            shaking[node] = (state.Amplitude,state.Length,t,tremor);
        }
    }
    private void Shake(Direction d)
    {
        Control node = d.Target == "background" ? scenery : d.Target == "foreground" ? people :
            actors.TryGetValue(d.Target,out var person) ? person : world;
        if (shaking.Remove(node,out var active)) node.Position -= active.Offset;
        if (d.Op == "stopShake") return;
        shaking[node] = (d.Op == "shakeXY" ? new(d.AmplitudeX,d.AmplitudeY) : Vector2.One*d.Amplitude,d.Seconds,0,Vector2.Zero);
    }
}
