using Godot;
using HBRGOSakiMod.Garden;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

public partial class StoryEffectsClip : Control
{
    private StoryEffect clip = null!;
    private Texture2D? image;
    private double age;
    private int frame = -1;
    private Control? follows;
    private Vector2 deltaFromActor;
    private readonly Dictionary<int,Texture2D?> buffer = [];
    internal void Begin(StoryEffect effect,Control? actor)
    {
        clip = effect;
        follows = actor;
        if (actor != null) deltaFromActor = Position-actor.Position;
        if (clip.Frames != null) Frame(0);
        else image = StoryEffectsStage.Picture(clip.Texture);
    }
    private void Frame(int index)
    {
        if (index == frame) return;
        frame = index;
        if (index < 0) { image=null; buffer.Clear(); return; }
        if (!buffer.TryGetValue(index,out image))
        {
            if (buffer.Count >= 4) buffer.Remove(buffer.Keys.First());
            buffer[index] = image = StoryEffectsStage.Picture(clip.Frames![index]);
        }
    }
    public override void _Process(double delta)
    {
        age += delta;
        if (GodotObject.IsInstanceValid(follows)) Position = follows!.Position+deltaFromActor;
        if (clip.Frames != null)
        {
            int next = clip.FrameAt(age);
            if (next == frame) return;
            Frame(next);
        }
        QueueRedraw();
    }
    public override void _Draw()
    {
        if (image == null) return;
        if (clip.Kind is not ("recollect" or "particles"))
        {
            DrawTextureRect(image,new(Vector2.Zero,Size),false);
            return;
        }
        for (int i=0;i<Math.Clamp(clip.Count,1,160);i++)
        {
            float t = ((float)age/Math.Max(.1f,clip.Lifetime)+.618034f*i)%1;
            float a = MathF.Sin(t*MathF.PI);
            float r = clip.ParticleSize*(.7f+i%9*.06f);
            var center = new Vector2(i*317%1600+Mathf.Cos(i*1.7f+t*4)*62,(i*83%900+900-t*420)%900);
            DrawTextureRect(image,new(center-Vector2.One*r/2,Vector2.One*r),false,new Color(1,.98f,.93f,a*.85f));
        }
    }
}

// Optional portrait crops are used only when supplied beside the portrait.
public partial class StoryEffectsFace : Control
{
    private sealed record Crop(string Image,float X,float Y);
    private sealed record Features(Crop? EyesClosed,Crop[]? Mouth,float BlinkMinimum=2,float BlinkMaximum=6,float BlinkDuration=.12f);
    private TextureRect? eyes;
    private readonly List<TextureRect> lips = [];
    private float blinkPeriod, blinkLength, time;
    internal bool Blink = true, Lip = true, Speaking;
    internal static void Install(TextureRect actor,Figure person)
    {
        string file = System.IO.Path.ChangeExtension(person.Image,"face.json");
        if (!Godot.FileAccess.FileExists(file)) return;
        Features spec;
        try { spec = StoryVisuals.Parse<Features>(Godot.FileAccess.GetFileAsString(file)); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException) { GD.PushWarning(ex.Message); return; }
        var surface = At(actor,new StoryEffectsFace { Name="Face", blinkPeriod=Math.Max(.4f,(spec.BlinkMinimum+spec.BlinkMaximum)/2),
            blinkLength=spec.BlinkDuration },new(Vector2.Zero,actor.Texture.GetSize()));
        void Fit()
        {
            surface.Scale = actor.Size/surface.Size*new Vector2(actor.FlipH ? -1 : 1,1);
            surface.Position = actor.FlipH ? Vector2.Right*actor.Size.X : Vector2.Zero;
        }
        actor.Resized += Fit;
        Fit();
        TextureRect? Add(Crop crop)
        {
            string path = crop.Image.StartsWith("res://") ? crop.Image : person.Image[..(person.Image.LastIndexOf('/')+1)]+crop.Image;
            if (StoryEffectsStage.Picture(path) is not { } bitmap) return null;
            return At(surface,new TextureRect { Texture=bitmap, Visible=false },new(new Vector2(crop.X,crop.Y),bitmap.GetSize()));
        }
        if (spec.EyesClosed is { } closed) surface.eyes = Add(closed);
        foreach (var mouth in spec.Mouth ?? []) if (Add(mouth) is { } patch) surface.lips.Add(patch);
    }
    public override void _Process(double delta)
    {
        time += (float)delta;
        if (eyes != null) eyes.Visible = Blink && time%blinkPeriod < blinkLength;
        int pose = Lip && Speaking ? (int)(time*11)%(lips.Count+1) : -1;
        for (int i=0;i<lips.Count;i++) lips[i].Visible = i == pose;
    }
}
