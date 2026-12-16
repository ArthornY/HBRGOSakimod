using Godot;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

// One queue per combat. Advancing the battle never waits for voices or UI.
public partial class CutInQueue : CanvasLayer
{
    private readonly Queue<(Interjection Line,int Row,int Raw)> waiting = new();
    private double delay;
    private Control board = null!;
    internal static void Enqueue(Interjection[] lines,int raw)
    {
        if (NCombatRoom.Instance is not { } room || !GodotObject.IsInstanceValid(room) || !room.IsInsideTree()) return;
        var queue = room.GetNodeOrNull<CutInQueue>("ThirtyOneA");
        if (queue == null)
        {
            queue = new CutInQueue { Name = "ThirtyOneA", Layer = 9 };
            room.AddChild(queue);
        }
        for (int i=0;i<Math.Min(4,lines.Length);i++) queue.waiting.Enqueue((lines[i],i,i == 0 ? raw : 0));
        queue.SetProcess(true);
    }

    public override void _Ready()
    {
        board = At(this,new Control(),new(0,0,1920,1080));
        void Fit() => board.Scale = GetViewport().GetVisibleRect().Size / new Vector2(1920,1080);
        Fit();
        GetViewport().SizeChanged += Fit;
        TreeExiting += () => GetViewport().SizeChanged -= Fit;
    }

    public override void _Process(double delta)
    {
        delay -= delta;
        if (delay > 0) return;
        if (!HBRGOSakiConfig.ThirtyOneACutInPresentation) waiting.Clear();
        if (!waiting.TryDequeue(out var next)) { SetProcess(false); return; }
        var line = next.Line;
        const string root = "res://images/ui/thirty_one_a_cutin/";
        var images = (line.Ec ?? []).Append(line.Expr).Where(e => !string.IsNullOrEmpty(e)).Distinct()
            .Select(e => root+line.C+"DefaultAdvCutIn"+e+".png").Where(path => ResourceLoader.Exists(path)).ToArray();
        if (images.Length == 0) return;
        var position = new Vector2(287,173+next.Row*86);
        var card = At(board,new Control(),new(position,new(620,260)));
        card.AddChild(new Polygon2D { Color = new("090610c7"),
            Polygon = [new(15,26),new(120,0),new(180,234),new(76,260)] });
        Image(card,images[System.Random.Shared.Next(images.Length)],new(0,0,194,260));
        card.AddChild(new Polygon2D { Position = new(165,68), Color = new("fffdf8"),
            Polygon = [new(0,52),new(32,0),new(460,0),new(432,104),new(28,104),new(37,70)] });
        var caption = Line(card,line.Cn.Replace('\n',' '),new(202,76,377,88),line.Cn.Length>30 ? 17 : 22,Ink,true,true);
        caption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        caption.MaxLinesVisible = line.Cn.Length>30 ? 4 : 3;
        Plate(card,new(23,221,165,36),new("0a0612e6"),Colors.Transparent,6);
        Line(card,line.N,new(23,221,165,36),19,new("f8d36a"),true,true);
        if (next.Raw > 0)
        {
            var die = Line(card,Tr("原始出目  ","Roll  ")+next.Raw,new(165,177,460,32),22,new("9be9ee"),true,true);
            die.AddThemeColorOverride("font_outline_color",Dusk);
            die.AddThemeConstantOverride("outline_size",4);
        }
        var voice = PresentationCue.Play(this,line.Voice);
        if (voice != null && AudioServer.GetBusIndex("Voice") >= 0) voice.Bus = "Voice";
        delay = Math.Max(.85,voice?.Stream?.GetLength() ?? .95);
        var tween = card.CreateTween();
        tween.TweenProperty(card,"position",position,.18).From(position+new Vector2(-768,13))
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(card,"modulate:a",1f,.18).From(0f);
        tween.TweenInterval(delay-.08);
        tween.TweenProperty(card,"position:x",position.X+96,.20);
        tween.Parallel().TweenProperty(card,"modulate:a",0f,.20);
        tween.TweenCallback(Callable.From(card.QueueFree));
    }
}
