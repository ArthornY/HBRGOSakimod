using Godot;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Shared;
using static HBRGOSakiMod.Runtime.ManualArt;

namespace HBRGOSakiMod.Runtime;

public partial class ManualOverlay
{
    private Action<bool> refreshExit = null!;
    private long Remaining => manual.Senses.Points - draft.Delta.Sum;
    private static readonly Color[] Palette =
        [new("d4a020"),new("b48cff"),new("ffc9de"),new("b9bdcf"),new("bfe6ff"),new("ff5a6e")];

    private void BuildPhone()
    {
        var shade = new ColorRect
        {
            Color = new("05080d99"), MouseFilter = MouseFilterEnum.Ignore,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/hbr_manual_backdrop.gdshader") }
        };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient { Colors = [new("0a101e33"),new("04060c99")] },
                Width = 256, Height = 144, Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new(.6f,.45f), FillTo = new(1.2f,.45f)
            }
        };
        AddChild(dim);
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        rig = Layer(this,0,0,1920,1080);
        var exit = Target(rig,"Exit",140,258,380,172,Close);
        close = exit;
        var backing = Art(exit,"ButtonDungeonExitDefault",0,0,380,172);
        var symbol = Art(exit,"IconExitDefault",45,41,90,90);
        symbol.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
        var label = Caption(exit,"关闭手册",34,new("f4e9f6"),150,64,160,44);
        refreshExit = hot =>
        {
            exit.Disabled = ManualActions.Waiting(owner);
            hot &= !exit.Disabled;
            backing.Texture = Load(exit.Disabled ? "ButtonDungeonExitDisable" :
                hot ? "ButtonDungeonExitAvtive" : "ButtonDungeonExitDefault");
            symbol.Texture = Load(hot ? "IconExitActive" : "IconExitDefault");
            symbol.Modulate = label.Modulate = new(1,1,1,exit.Disabled ? .45f : 1);
        };
        Highlight(exit,refreshExit);
        Art(rig,"DenchoFrame",467,-320,1270,1564);
        var clip = Layer(rig,516,-137,884,1180,true);
        canvas = Layer(clip,-516,137,1920,1080);
        flash = Patch(rig,"DenchoFrameFlash",497,-157,922,1220,128);
        flash.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        Art(rig,"DenchoRightHand",1414,600,620,744);
    }

    private void Flash()
    {
        illumination?.Kill();
        illumination = flash.CreateTween();
        illumination.TweenProperty(flash,"modulate:a",0,.34).From(.55);
    }

    private void Header(Control parent)
    {
        var back = Target(parent,"Back",540,32,64,64,Back,radius:32);
        defaultFocus = back;
        back.TooltipText = "返回";
        Frost(back);
        var arrow = Layer(back,0,0,64,64);
        arrow.Draw += () => arrow.DrawPolyline([new(39,16),new(23,32),new(39,48)],Ice,5,true);
        Caption(parent,Tabs[(int)page],36,Ice,624,38,334,56,HorizontalAlignment.Left);
        info = Caption(parent,"",23,Quiet,956,42,420,44,HorizontalAlignment.Right);
        Place(parent,new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Texture = new GradientTexture2D
            {
                Width = 256, Height = 2, Gradient = new Gradient
                {
                    Offsets = [0,.12f,.88f,1],
                    Colors = [new(Aqua,0),new(Aqua,.85f),new(Aqua,.85f),new(Aqua,0)]
                }
            }
        },540,112,836,2);
    }

    private static void Frost(Button target)
    {
        float size = target.Size.X;
        var layer = Layer(target,0,0,size,size);
        var center = target.Size * .5f;
        float r = size/2;
        bool hot = false;
        layer.Draw += () =>
        {
            if (hot) layer.DrawCircle(center,r+10,new("8cf0fa20"));
            layer.DrawCircle(center,r,new("78e3e64c"));
            layer.DrawCircle(center-new Vector2(0,r/4),r*.62f,new("78e3e61a"));
            layer.DrawArc(center,r-1,0,Mathf.Tau,80,new("bffcfb50"),1.5f,true);
            layer.DrawArc(center,r-1,3.46f,5.97f,48,new Color(Ice,hot ? .8f : .55f),2,true);
        };
        Highlight(target,on => { hot = on; layer.QueueRedraw(); });
    }

    private void DrawHome(Control home)
    {
        bool hotaru = owner.Character is HbrgoHotaru, thirty = owner.Character is HbrgoSaki30A;
        var rays = Layer(home,628,350,660,660);
        rays.PivotOffset = new(330,330);
        rays.Draw += () => DrawRays(rays);
        rays.CreateTween().SetLoops().TweenProperty(rays,"rotation",Mathf.Tau,160).From(0);
        if (!hotaru && !thirty)
        {
            var watermark = Layer(home,708,330,500,500);
            watermark.Modulate = new(1,1,1,.2f);
            watermark.Draw += () =>
            {
                var color = new Color("a9c6f2");
                watermark.DrawArc(new(250,240),196,2.05f,7.38f,120,color,5,true);
                foreach (float sign in new[] { -1f,1f })
                    watermark.DrawPolyline([new(250+sign*90,413),new(250+sign*90,453),
                        new(250+sign*195,453),new(250+sign*207,415)],color,5,true);
            };
        }
        Caption(home,"剩余人类计量  008065300",17,Quiet,560,12,320,26,HorizontalAlignment.Left);
        int unlocked = SenseRun.Order.Count(s => manual.Senses.Levels[s] >= 30);
        Caption(home,"兼具",26,Ice,648,104,70,36,HorizontalAlignment.Left);
        Caption(home,$"{unlocked} / 6",30,Colors.White,724,100,108,40,HorizontalAlignment.Left);
        Caption(home,"30级起",20,Quiet,866,104,100,36,HorizontalAlignment.Right);
        Plate(home,648,149,318,16,new("456b6680"),8);
        Plate(home,648,146,318,16,new("75a399cc"),8);
        if (unlocked > 0) Plate(home,648,146,53*unlocked,16,new("c7fcff"),8);
        Capsule(home,172,"res://images/ui/memory_garden.png","庭园升级点",manual.MemoryGardenUpgradePoints,false);
        Capsule(home,240,"IconHc","六感点数",Remaining,true);
        Portrait(home,hotaru,thirty);
        var apps = new List<ManualPage> { ManualPage.Senses,ManualPage.Equipment,ManualPage.Workshop,ManualPage.Glossary };
        if (hotaru) apps.Add(ManualPage.Cannons);
        if (!hotaru && !thirty) apps.Add(ManualPage.Fragments);
        float spacing = apps.Count < 5 ? 200 : 172;
        for (int i = 0; i < apps.Count; i++)
            Ring(home,apps[i],958+(i-(apps.Count-1)*.5f)*spacing,apps.Count < 5 ? 1 : .88f);

        var mini = Target(home,"Overview",808,530,300,300,() => SelectPage(ManualPage.Senses),radius:150);
        mini.TooltipText = "六感总览，点击分配六感点数";
        DrawRadar(mini,new(150,150),90,true);
        Art(home,"DenchoHeader",548,811,820,202);
        foreach (var id in SenseRun.Order)
        {
            int i = (int)id, value = manual.Senses.Levels[id], pending = draft.Delta[id];
            var point = new Vector2(150,150) + Axis(i)*116;
            string display = pending > 0 ? $"{value+pending} +{pending}" : value.ToString();
            Caption(mini,$"{Names[i]} {display}",18,Palette[i],point.X-88,point.Y-14,176,28,outline:true);
            var dock = Target(home,"Dock"+id,896+(i-2.5f)*132,826,124,170,() =>
            {
                selectedSense = id;
                SelectPage(ManualPage.Senses);
            });
            dock.TooltipText = SenseNotes[i];
            dock.AddThemeStyleboxOverride("hover",Shape(new("a9faff22"),18));
            Caption(dock,Names[i],24,Palette[i],0,4,124,34);
            Caption(dock,value.ToString(),52,Colors.White,0,38,124,66);
            if (value >= 30) Caption(dock,"兼具",18,Quiet,0,106,124,25);
            if (pending > 0) Caption(dock,$"待确认 +{pending}",19,Pink,0,133,124,28);
        }
    }

    private static void DrawRays(Control rays)
    {
        var random = new Random(310);
        var center = new Vector2(330,330);
        for (int i = 0; i < 200; i++)
        {
            var unit = Vector2.Right.Rotated(i*Mathf.Tau/200 + random.NextSingle()*.02f);
            var start = center + unit * random.Next(60,130);
            var length = 40 + 240*random.NextSingle()*random.NextSingle();
            rays.DrawLine(start,start + unit*length,new Color(Aqua,.12f+.38f*random.NextSingle()),1,true);
        }
        foreach (var (r,a,d,g) in new[] { (118,.5f,3,9),(196,.4f,2,12),(282,.3f,2,14),(318,.18f,1,8) })
            for (float t = 0; t < Mathf.Tau; t += (d+g)/(float)r)
                rays.DrawLine(center+Vector2.Right.Rotated(t)*r,center+Vector2.Right.Rotated(t+d/(float)r)*r,
                    new Color(Aqua,a),1,true);
    }

    private void Capsule(Control parent,int y,string icon,string title,long amount,bool interactive)
    {
        Plate(parent,657,y,294,52,new("1a293080"),26);
        var capsule = Target(parent,"Points"+y,640,y,294,52,() => SelectPage(ManualPage.Senses),!interactive,26);
        var style = Shape(new("182e3fcc"),26,new("80bebe"));
        capsule.AddThemeStyleboxOverride("disabled",style);
        capsule.AddThemeStyleboxOverride("normal",style);
        capsule.AddThemeStyleboxOverride("hover",Shape(new("386271"),26,Ice));
        Art(capsule,icon,-2,-4,60,60);
        Caption(capsule,title,21,Paper,62,0,150,52,HorizontalAlignment.Left);
        Caption(capsule,amount.ToString(),36,interactive && amount > 0 ? Pink : Colors.White,185,0,92,52,HorizontalAlignment.Right);
    }

    private void Portrait(Control parent,bool hotaru,bool thirty)
    {
        var portrait = Target(parent,"Portrait",1012,19,340,340,() => SelectPage(ManualPage.Senses),radius:170);
        Art(portrait,"Lotteryshadow",35,80,315,276);
        var mask = Plate(portrait,0,0,340,340,Colors.White,170);
        mask.ClipChildren = ClipChildrenMode.Only;
        string key = hotaru ? "face_hotaru" : thirty ? "face_30a" : StarterHost.CurrentMode(owner) switch
        {
            Requirement.Dual => "face_31o_dual", Requirement.Bow => "face_31o_bow",
            Requirement.Scythe => "face_30a", _ => "face_31o_normal"
        };
        Art(mask,key,0,0,340,340);
        Plate(portrait,0,0,340,340,Colors.Transparent,170,new("dbffff90"),3);
        var ring = Art(portrait,"DenchoBannerActive",-24,-24,388,388,.76f);
        var pulse = ring.CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        pulse.TweenProperty(ring,"modulate:a",.5,1.6);
        pulse.TweenProperty(ring,"modulate:a",.76,1.6);
        var shine = Art(portrait,"BtnDenchoLotteryAdditive",0,0,340,340,0);
        shine.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        Highlight(portrait,on => shine.Modulate = new(1,1,1,on ? .63f : 0));
        Patch(portrait,"DenchoGachaTextBox",20,266,300,44,22);
        Caption(portrait,hotaru ? "只记得，要去塔顶。" : thirty ? "「此刻、即是复权之刻。」" : "「千早同学？」",
            22,Paper,20,266,300,44);
    }

    private void Ring(Control parent,ManualPage app,float center,float scale)
    {
        var button = Target(parent,"Open"+app,center-89,361,178,178,() => SelectPage(app),radius:89);
        button.PivotOffset = new(89,89);
        button.Scale = Vector2.One * scale;
        Art(button,"BtnDenchoshadow",10,20,173,155);
        button.TooltipText = app switch
        {
            ManualPage.Senses => "分配六感点数，查看各项效果", ManualPage.Equipment => "装备增幅器、芯片和饰品",
            ManualPage.Workshop => "商店、炼金与出售", ManualPage.Cannons => "五门浮游炮的升级与通用规则",
            ManualPage.Fragments => "装卸命运碎片，查看裂痕和剑心", _ => "词条全解（Ctrl+F 搜索）"
        };
        if (app == ManualPage.Senses)
        {
            defaultFocus = button;
            var normal = Art(button,"BtnDenchoStatusNormal",0,-17,178,195);
            var active = Art(button,"BtnDenchoStatusActive",-29,-29,236,236,0);
            Highlight(button,on =>
            {
                active.Modulate = new(1,1,1,on ? 1 : 0);
                normal.Visible = !on;
            });
            if (Remaining > 0)
            {
                Art(button,"IconBatchNumber",130,16,44,44);
                Caption(button,Remaining > 99 ? "99+" : Remaining.ToString(),22,Colors.White,130,16,44,44);
            }
        }
        else
        {
            Frost(button);
            string key = app switch
            {
                ManualPage.Equipment => "icon_equipment", ManualPage.Workshop => "icon_shop",
                ManualPage.Cannons => "icon_cannon", ManualPage.Fragments => Dice + "fate_dice_glyph.png", _ => "icon_glossary"
            };
            if (app == ManualPage.Cannons) Art(button,key,19,34,140,56);
            else
            {
                var image = Art(button,key,47,20,84,84);
                if (app == ManualPage.Fragments) image.Modulate = new("7799cc");
                Art(Layer(button,47,104,84,26,true),key,0,0,84,84,.16f).FlipV = true;
            }
        }
        Caption(button,Tabs[(int)app],30,Colors.White,-20,120,218,40,outline:true);
    }
}
