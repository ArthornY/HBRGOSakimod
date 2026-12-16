using Godot;
using HBRGOSakiMod.Garden;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

public partial class StoryEffectsStage
{
    internal void Speak(string name,bool active)
    {
        foreach (var (id,node) in actors)
            if (node.GetNodeOrNull<StoryEffectsFace>("Face") is { } face)
                face.Speaking = active && (id == name || actors.Count == 1 ||
                    Gallery.ByActor.GetValueOrDefault(id)?.Name == name);
    }

    private static void Expire(Control target,double hold,double fade)
    {
        var timer = target.CreateTween();
        if (hold > 0) timer.TweenInterval(hold);
        timer.TweenProperty(target,"modulate:a",0f,Math.Max(.001,fade));
        timer.TweenCallback(Callable.From(target.QueueFree));
    }

    private static Label Words(Control parent,string words,Rect2 rect,int pixels,Color ink)
    {
        var label = Line(parent,words,rect,pixels,ink,true);
        label.AddThemeFontOverride("font",StoryChrome.Font);
        label.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        return label;
    }

    private static Control Bubble(Control parent,Direction d,Rect2 rect,bool anger)
    {
        var panel = At(parent,new Control(),rect);
        if (Images.Value is { } art)
        {
            var edge = anger ? art.BubbleAngryBorder : art.BubbleTalkBorder;
            At(panel,new NinePatchRect { Texture=Picture(anger ? art.BubbleAngry : art.BubbleTalk),
                Scale=Vector2.One/4,PatchMarginLeft=(int)edge.Left,PatchMarginRight=(int)edge.Right,
                PatchMarginTop=(int)edge.Top,PatchMarginBottom=(int)edge.Bottom },new(Vector2.Zero,rect.Size*4));
            At(panel,new TextureRect { Texture=Picture(anger ? art.BubbleNozzleAngry : art.BubbleNozzle),
                ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize, StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered },
                new(74,rect.Size.Y-19,82,52));
        }
        else Plate(panel,new(Vector2.Zero,rect.Size),Colors.White,Ink);
        Words(panel,d.Text,new(42,28,rect.Size.X-84,rect.Size.Y-56),d.Text.Length > 36 ? 26 : 32,Colors.Black);
        return panel;
    }

    private void CutIn(Direction d)
    {
        bool mini = d.Op == "miniCutIn";
        if (Images.Value is not { } art || art.Portrait(d) is not { } path || Picture(path) == null) return;
        var layer = At(overlays,new Control(),Canvas);
        transient = layer;
        var bounds = mini ? new Rect2(170,270,480,430) : new Rect2(110+(d.Offset ?? 0)*5/6,40,650,820);
        if (!mini && (!art.CutinsFramed || !string.IsNullOrEmpty(d.Image)))
        {
            var mask = Image(layer,art.CutinMask,bounds);
            mask.ClipChildren = ClipChildrenMode.Only;
            Image(mask,art.CutinBackground,new(Vector2.Zero,bounds.Size));
            Image(mask,path,new(Vector2.Zero,bounds.Size),1,true);
            Image(layer,art.CutinFrame,bounds);
        }
        else Image(layer,path,bounds,1,true);
        Bubble(layer,d,new(mini ? 600 : 710,mini ? 380 : 390,750,200),mini && d.Bubble == "Shout");
        layer.CreateTween().TweenProperty(layer,"position:x",0f,.2).From(-440f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void Still(Direction d)
    {
        bool show = d.Op == "showStill";
        Vector2 offset = (d.Offset ?? 200)*(d.Slide switch
        {
            "left"=>Vector2.Left, "right"=>Vector2.Right, "up"=>Vector2.Up, "down"=>Vector2.Down, _=>Vector2.Zero
        });
        float start = d.Motion == "zoomOut" ? 1.15f : 1, end = d.Motion == "zoomIn" ? 1.15f : 1;
        if (show)
        {
            still?.QueueFree();
            if (Picture(d.Image) == null) return;
            still = Image(front,d.Image,Canvas,0,true);
            still.Position = offset;
            still.Scale = Vector2.One*start;
        }
        if (still == null) return;
        To(still,"position",show ? Vector2.Zero : offset,d.Seconds);
        To(still,"scale",Vector2.One*end,d.Seconds);
        if (show) To(still,"modulate:a",1f,d.Seconds);
        else { Expire(still,0,d.Seconds); still=null; }
    }

    internal void Dismiss(float seconds)
    {
        if (transient != null) Expire(transient,0,seconds);
        transient = null;
    }

    internal float Execute(Direction d)
    {
        switch (d.Op)
        {
            case "background": Background(d.Image); break;
            case "fadeOut": case "whiteOut": case "fadeIn": case "whiteIn":
                fade.Color = d.Op.StartsWith("white") ? Colors.White : Colors.Black;
                bool cover = d.Op.EndsWith("Out");
                if (!cover) fade.Modulate = Colors.White;
                To(fade,"modulate:a",cover ? 1f : 0f,d.Seconds);
                return d.NoWait ? 0 : d.Seconds;
            case "wait": return d.Seconds;
            case "crossFade": crossFade = d.Seconds; break;
            case "shake": case "shakeXY": case "stopShake": Shake(d); break;
            case "zoomShakeWithEffect":
                Camera(d);
                if (actors.TryGetValue(d.Target,out var actor)) Actor(d,actor);
                Shake(d);
                Effect(d);
                break;
            case "zoomIn": case "zoomOut": case "stageFixBg": case "stagePan": case "panL": case "panR":
                Camera(d); break;
            case "effect": case "showEffectLineWork": Effect(d); break;
            case "effectRemove": RemoveClip(d.Id); break;
            case "showStill": case "hideStill": Still(d); break;
            case "sepia":
                var tint = d.Rgb ?? (d.Color == "SepiaColor1" ? new(1,.9f,.66f) : new StoryTint(1.07f,.74f,.43f));
                grade.SetShaderParameter("warmth",new Vector3(tint.R,tint.G,tint.B));
                To(grade,"shader_parameter/desaturate",d.Gray,d.Seconds);
                To(grade,"shader_parameter/toning",d.Sepia,d.Seconds);
                break;
            case "vignette": To(grade,"shader_parameter/darken",d.Intensity,d.Seconds); break;
            case "chromaticAberration": To(grade,"shader_parameter/split",d.Intensity,d.Seconds); break;
            case "blur":
                if (d.Scope == "background") Blur(scenery,d.Blur,d.Seconds);
                else foreach (var pair in actors)
                    if (d.Scope == "foreground" || d.Target == pair.Key) Blur(pair.Value,d.Blur,d.Seconds);
                break;
            case "cutIn": case "miniCutIn": CutIn(d); return d.Seconds;
            case "bubbleSeActNoWait": case "bubbleTalkAsync": case "bubbleAngerAsync":
                Vector2 origin = actors.TryGetValue(d.Target,out var target)
                    ? target.Position+new Vector2(target.Size.X/2-204,30) : new(560,260);
                var position = (origin+new Vector2(d.X,-d.Y)*5/6).Clamp(Vector2.Zero,new Vector2(1110,670));
                var bubble = Bubble(overlays,d,new(position,new(480,178)),d.Op == "bubbleAngerAsync");
                bubble.Scale = Vector2.One*(d.Scale ?? (d.Op == "bubbleSeActNoWait" ? .7f : 1f));
                Expire(bubble,d.Duration ?? Math.Clamp(d.Text.Length*.1f,1.5f,6),.22);
                break;
            case "showBlackTextInMiddle":
                transient = At(overlays,new ColorRect { Color=Colors.Black,Modulate=Colors.Transparent },Canvas);
                Words(transient,d.Text,new(200,220,1200,460),48,Colors.White);
                To(transient,"modulate:a",1f,d.FadeIn);
                return d.FadeIn;
            case "show": case "hide": case "moveBy": case "moveTo": case "scale":
            case "alpha": case "appear": case "swelling": case "blink": case "lipSync":
                if (actors.TryGetValue(d.Target,out var figure)) Actor(d,figure);
                break;
        }
        return 0;
    }
}
