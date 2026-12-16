using Godot;
using HBRGOSakiMod.ThirtyA;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

internal static class RosterMedal
{
    internal static Control Create(Control parent,Vector2 at,PhantomEntry entry,int diameter,bool active,
        bool materials,bool chosen,Action? press)
    {
        int width = diameter+48;
        var frame = At(parent,new Control(),new(at,new(width,diameter+112)));
        var center = new Vector2(width/2f,diameter/2f+12);
        Rect2 Circle(float factor)
        {
            var size = Vector2.One*diameter*factor;
            return new(center-size/2,size);
        }
        string prefix = active ? "" : "black_birthday/";
        var halo = Image(frame,prefix+"ThumbnailHalo",Circle(1.46f),.8f);
        var portrait = Image(frame,"dimensionEnemyBg",Circle(1));
        portrait.ClipChildren = CanvasItem.ClipChildrenMode.Only;
        var surface = Plate(portrait,new(0,0,diameter,diameter),new("29133e"),new("a34279"),diameter/2);
        Image(surface,"DencyoEffect04",new(0,0,diameter,diameter),.7f);
        PhantomArt.Thumbnail(surface,entry.Monster);
        if (surface.GetChildren().OfType<TextureRect>().LastOrDefault() is { } image)
        {
            image.Size = Vector2.One*diameter;
            image.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        }
        Image(frame,"dimensionEnemyFrame",Circle(1.116f));
        var rim = Image(frame,prefix+"dimensionEnemyFrameActive",Circle(1.263f));
        var cursor = Image(frame,prefix+"CusorBattleChara",Circle(1.23f));
        void Highlight(bool hover)
        {
            halo.Visible = rim.Visible = cursor.Visible = active || chosen || hover || press == null;
            if (halo.Visible && !halo.HasMeta("rotating"))
            {
                halo.SetMeta("rotating",true);
                Spin(halo,23);
            }
        }
        Highlight(false);
        var badge = center+Vector2.One*diameter*.36f;
        float d = Math.Min(88,diameter*.37f);
        var level = Image(frame,active ? "dimensionClassFrameActive" : "dimensionClassFrame",
            new(badge-Vector2.One*d/2,Vector2.One*d));
        Line(level,"Lv.",new(0,d*.08f,d,d*.3f),14,Blush,true);
        Line(level,entry.Level.ToString(),new(0,d*.3f,d,d*.6f),24,Colors.White,true,true);
        if (entry.Upgrades > 0)
        {
            Image(frame,"IconBreakLimitBatchActive",new(18,diameter-38,42,42));
            Line(frame,"+"+entry.Upgrades,new(53,diameter-38,76,42),20,Blush);
        }
        int y = diameter+24;
        var plate = Plate(frame,new(10,y,width-20,40),Dusk,new("ffa6d661"),20);
        string name = ThirtyABridge.Find(entry.Monster)?.Title.GetFormattedText() ?? entry.Monster;
        Line(plate,name,new(6,0,width-32,40),20,Colors.White,true);
        var xp = At(frame,new ProgressBar { ShowPercentage=false, Value=entry.Progress, MaxValue=entry.Cost },
            new(26,y+50,width-52,10));
        xp.AddThemeStyleboxOverride("background",Fill(new("ffffff22"),new("ffa6d660"),5));
        xp.AddThemeStyleboxOverride("fill",Fill(new("e84f9c"),Blush,5));
        Line(frame,$"EXP   {entry.Progress} / {entry.Cost}",new(0,y+64,width,26),17,Blush,true);
        if (materials)
        {
            Image(frame,"CheckBoxButton",new(width-56,0,52,46));
            if (chosen) Image(frame,"CheckBoxMarker",new(width-50,4,42,33));
        }
        if (press == null) return frame;
        var button = Hit(frame,new(Vector2.Zero,frame.Size),press);
        button.MouseEntered += () => Highlight(true);
        button.MouseExited += () => Highlight(false);
        button.FocusEntered += () => Highlight(true);
        button.FocusExited += () => Highlight(false);
        return button;
    }
}
